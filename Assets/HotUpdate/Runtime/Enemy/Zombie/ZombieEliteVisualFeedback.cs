using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 精英僵尸视觉泛红反馈组件：基于 MaterialPropertyBlock 零分配驱动常态暗红呼吸、
    /// 低血量狂暴泛红脉动、受击瞬时猩红闪光与死亡余烬衰减，并在池复用与复活时完整复位。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombieEliteVisualFeedback : MonoBehaviour, ISpawnedEnemy
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorPropertyId = Shader.PropertyToID("_EmissionColor");

        [Header("引用")]
        [SerializeField] private ZombieController _zombie;
        [SerializeField] private Renderer[] _targetRenderers;

        [Header("常态精英泛红")]
        [SerializeField] private Color _normalBaseColor = new Color(1.0f, 0.84f, 0.84f, 1.0f);
        [SerializeField, ColorUsage(true, true)] private Color _normalEmissionColor = new Color(0.16f, 0.015f, 0.015f, 1.0f);
        [SerializeField, Min(0f)] private float _idlePulseAmplitude = 0.25f;
        [SerializeField, Min(0f)] private float _idlePulseSpeed = 1.8f;

        [Header("低血量狂暴泛红（仅视觉）")]
        [SerializeField, Range(0f, 1f)] private float _lowHealthThreshold = 0.5f;
        [SerializeField] private Color _lowHealthBaseColor = new Color(1.0f, 0.58f, 0.56f, 1.0f);
        [SerializeField, ColorUsage(true, true)] private Color _lowHealthEmissionColor = new Color(0.48f, 0.03f, 0.025f, 1.0f);
        [SerializeField, Min(0f)] private float _lowHealthPulseSpeed = 5.5f;

        [Header("受击瞬时闪红")]
        [SerializeField, Min(0.01f)] private float _hitFlashDuration = 0.12f;
        [SerializeField] private Color _hitFlashBaseColor = new Color(1.0f, 0.42f, 0.40f, 1.0f);
        [SerializeField, ColorUsage(true, true)] private Color _hitFlashEmissionColor = new Color(1.15f, 0.10f, 0.08f, 1.0f);

        [Header("死亡余烬衰减")]
        [SerializeField, Min(0.01f)] private float _deathFadeDuration = 0.45f;
        [SerializeField] private Color _deadBaseColor = new Color(0.62f, 0.56f, 0.56f, 1.0f);

        private MaterialPropertyBlock _propertyBlock;
        private bool _subscribed;
        private bool _isLowHealthVisualActive;
        private bool _isDead;
        private bool _deathFadeCompleted;
        private float _hitFlashTimer;
        private float _deathFadeElapsed;
        private float _pulsePhase;
        private Color _deathStartBaseColor;
        private Color _deathStartEmissionColor;
        private Color _currentAppliedBaseColor;
        private Color _currentAppliedEmissionColor;

        /// <summary>当前是否处于低血量狂暴泛红视觉状态。</summary>
        public bool IsLowHealthVisualActive => _isLowHealthVisualActive;

        /// <summary>当前受击闪红归一化强度（0~1）。</summary>
        public float HitFlashNormalized =>
            _hitFlashDuration > 0.0001f ? Mathf.Clamp01(_hitFlashTimer / _hitFlashDuration) : 0f;

        /// <summary>当前已写入渲染器的基础色。</summary>
        public Color CurrentAppliedBaseColor => _currentAppliedBaseColor;

        /// <summary>当前已写入渲染器的自发光色。</summary>
        public Color CurrentAppliedEmissionColor => _currentAppliedEmissionColor;

        private void Awake()
        {
            EnsureReferences();
            ResetVisualState();
        }

        private void OnEnable()
        {
            EnsureReferences();
            Subscribe();
            SyncWithZombieState();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_isDead)
            {
                if (_deathFadeCompleted)
                {
                    return;
                }

                if (_deathFadeElapsed < _deathFadeDuration)
                {
                    _deathFadeElapsed = Mathf.Min(_deathFadeDuration, _deathFadeElapsed + dt);
                }

                float t = _deathFadeDuration > 0.0001f ? Mathf.Clamp01(_deathFadeElapsed / _deathFadeDuration) : 1f;
                Color baseCol = Color.Lerp(_deathStartBaseColor, _deadBaseColor, t);
                Color emissionCol = Color.Lerp(_deathStartEmissionColor, Color.black, t);
                ApplyColors(baseCol, emissionCol);

                if (t >= 1f)
                {
                    _deathFadeCompleted = true;
                }

                return;
            }

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Mathf.Max(0f, _hitFlashTimer - dt);
            }

            float normalizedHealth = _zombie != null ? _zombie.NormalizedHealth : 1f;
            _isLowHealthVisualActive = normalizedHealth <= _lowHealthThreshold;

            float pulseSpeed = _isLowHealthVisualActive ? _lowHealthPulseSpeed : _idlePulseSpeed;
            _pulsePhase += dt * pulseSpeed;
            EvaluateAndApplyAliveColors(normalizedHealth);
        }

        /// <inheritdoc />
        public void OnSpawnedFromPool(EnemySpawnContext spawnContext)
        {
            EnsureReferences();
            ResetVisualState();
        }

        /// <inheritdoc />
        public void OnDespawnedToPool()
        {
            EnsureReferences();
            ResetVisualState();
        }

        private void EnsureReferences()
        {
            if (_zombie == null)
            {
                _zombie = GetComponent<ZombieController>();
            }

            if (_targetRenderers == null || _targetRenderers.Length == 0)
            {
                SkinnedMeshRenderer[] skinned = GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (skinned != null && skinned.Length > 0)
                {
                    var renderers = new Renderer[skinned.Length];
                    for (int i = 0; i < skinned.Length; i++)
                    {
                        renderers[i] = skinned[i];
                    }

                    _targetRenderers = renderers;
                }
            }

            if (_propertyBlock == null)
            {
                _propertyBlock = new MaterialPropertyBlock();
            }
        }

        private void Subscribe()
        {
            if (_zombie == null || _subscribed)
            {
                return;
            }

            _zombie.OnDamaged += HandleDamaged;
            _zombie.OnDied += HandleDied;
            _zombie.OnReset += HandleReset;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (_zombie == null || !_subscribed)
            {
                return;
            }

            _zombie.OnDamaged -= HandleDamaged;
            _zombie.OnDied -= HandleDied;
            _zombie.OnReset -= HandleReset;
            _subscribed = false;
        }

        private void HandleDamaged(ZombieController zombie, float damage, float currentHealth, float maxHealth)
        {
            if (_isDead || damage <= 0f)
            {
                return;
            }

            float normalizedHealth = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
            _isLowHealthVisualActive = normalizedHealth <= _lowHealthThreshold;

            if (currentHealth <= 0f)
            {
                return;
            }

            _hitFlashTimer = Mathf.Max(0.01f, _hitFlashDuration);
            EvaluateAndApplyAliveColors(normalizedHealth);
        }

        private void HandleDied(ZombieController zombie)
        {
            _isDead = true;
            _deathFadeCompleted = false;
            _isLowHealthVisualActive = false;
            _hitFlashTimer = 0f;
            _deathFadeElapsed = 0f;
            _deathStartBaseColor = _currentAppliedBaseColor;
            _deathStartEmissionColor = _currentAppliedEmissionColor;
        }

        private void HandleReset(ZombieController zombie)
        {
            ResetVisualState();
        }

        private void SyncWithZombieState()
        {
            if (_zombie == null)
            {
                ResetVisualState();
                return;
            }

            if (_zombie.IsDead)
            {
                _isDead = true;
                _deathFadeCompleted = true;
                _isLowHealthVisualActive = false;
                _hitFlashTimer = 0f;
                _deathFadeElapsed = _deathFadeDuration;
                ApplyColors(_deadBaseColor, Color.black);
                return;
            }

            _isDead = false;
            _deathFadeCompleted = false;
            _deathFadeElapsed = 0f;
            float normalizedHealth = _zombie.NormalizedHealth;
            _isLowHealthVisualActive = normalizedHealth <= _lowHealthThreshold;
            EvaluateAndApplyAliveColors(normalizedHealth);
        }

        private void ResetVisualState()
        {
            _isDead = false;
            _deathFadeCompleted = false;
            _isLowHealthVisualActive = false;
            _hitFlashTimer = 0f;
            _deathFadeElapsed = 0f;
            _pulsePhase = 0f;
            ApplyColors(_normalBaseColor, _normalEmissionColor);
        }

        private void EvaluateAndApplyAliveColors(float normalizedHealth)
        {
            float pulseWave = 0.5f + 0.5f * Mathf.Sin(_pulsePhase);

            Color baseColor = _normalBaseColor;
            Color emissionColor = _normalEmissionColor * (1f + (pulseWave - 0.5f) * 2f * _idlePulseAmplitude);

            if (_isLowHealthVisualActive)
            {
                float lossRatio = _lowHealthThreshold > 0.0001f
                    ? Mathf.Clamp01((_lowHealthThreshold - normalizedHealth) / _lowHealthThreshold)
                    : 1f;
                float lowBlend = Mathf.Lerp(0.35f, 1f, lossRatio);

                baseColor = Color.Lerp(_normalBaseColor, _lowHealthBaseColor, lowBlend);

                float ragePulse = Mathf.Lerp(0.65f, 1.35f, pulseWave);
                Color lowEmissionTarget = _lowHealthEmissionColor * ragePulse;
                emissionColor = Color.Lerp(emissionColor, lowEmissionTarget, lowBlend);
            }

            float flashT = HitFlashNormalized;
            if (flashT > 0f)
            {
                baseColor = Color.Lerp(baseColor, _hitFlashBaseColor, flashT);
                emissionColor = Color.Lerp(emissionColor, _hitFlashEmissionColor, flashT);
            }

            ApplyColors(baseColor, emissionColor);
        }

        private void ApplyColors(Color baseColor, Color emissionColor)
        {
            _currentAppliedBaseColor = baseColor;
            _currentAppliedEmissionColor = emissionColor;

            if (_targetRenderers == null || _targetRenderers.Length == 0)
            {
                return;
            }

            if (_propertyBlock == null)
            {
                _propertyBlock = new MaterialPropertyBlock();
            }

            for (int i = 0; i < _targetRenderers.Length; i++)
            {
                Renderer r = _targetRenderers[i];
                if (r == null)
                {
                    continue;
                }

                r.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetColor(BaseColorPropertyId, baseColor);
                _propertyBlock.SetColor(EmissionColorPropertyId, emissionColor);
                r.SetPropertyBlock(_propertyBlock);
            }
        }
    }
}
