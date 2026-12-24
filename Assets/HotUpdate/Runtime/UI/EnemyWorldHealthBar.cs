using UnityEngine;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 敌人世界空间头顶血条组件：在 TopDownCamera 之后对齐摄像机朝向，
    /// 支持残影缓降、低血脉动、死亡隐藏与对象池/复活即时吸附复位。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(120)]
    public sealed class EnemyWorldHealthBar : MonoBehaviour, ISpawnedEnemy
    {
        private const float CameraResolveInterval = 0.5f;
        private const float FillWriteEpsilon = 0.0005f;
        private const float SnapEpsilon = 0.0005f;

        [Header("引用")]
        [SerializeField] private ZombieController _zombie;
        [SerializeField] private Canvas _canvas;
        [SerializeField] private GameObject _visualRoot;
        [SerializeField] private Image _healthFillImage;
        [SerializeField] private Image _damageTrailImage;

        [Header("显示策略")]
        [SerializeField] private bool _hideWhenFullHealth = false;
        [SerializeField] private bool _hideOnDeath = true;

        [Header("血条平滑与残影")]
        [SerializeField, Min(0.1f)] private float _fillLerpSpeed = 14f;
        [SerializeField, Min(0f)] private float _trailDelay = 0.22f;
        [SerializeField, Min(0.1f)] private float _trailLerpSpeed = 3.5f;

        [Header("颜色配置")]
        [SerializeField] private Color _normalFillColor = new Color(0.92f, 0.16f, 0.22f, 1f);
        [SerializeField] private Color _lowHealthFillColor = new Color(1.0f, 0.34f, 0.22f, 1f);
        [SerializeField, Range(0f, 1f)] private float _lowHealthThreshold = 0.5f;
        [SerializeField, Min(0f)] private float _lowHealthPulseSpeed = 6.0f;
        [SerializeField] private Color _trailColor = new Color(1.0f, 0.78f, 0.32f, 0.95f);

        private Camera _cachedCamera;
        private float _nextCameraResolveTime;
        private bool _subscribed;
        private bool _isVisible;
        private bool _suppressedByHud;
        private bool _occludedByScreenEdge;
        private float _targetFill = 1f;
        private float _displayedFill = 1f;
        private float _trailFill = 1f;
        private float _lastWrittenFill = -1f;
        private float _lastWrittenTrail = -1f;
        private float _trailDelayTimer;
        private float _pulsePhase;

        /// <summary>血条视觉层当前是否可见（被顶部 HUD 接管隐藏时返回 false）。</summary>
        public bool IsVisible => _isVisible && !_suppressedByHud;

        /// <summary>当前是否被顶部屏幕空间 HUD 抑制隐藏。</summary>
        public bool IsSuppressedByHud => _suppressedByHud;

        /// <summary>当前目标血量比例（0~1）。</summary>
        public float TargetFillAmount => _targetFill;

        /// <summary>当前主血条显示比例（0~1）。</summary>
        public float DisplayedFillAmount => _displayedFill;

        /// <summary>当前伤害残影条显示比例（0~1）。</summary>
        public float TrailFillAmount => _trailFill;

        private void Awake()
        {
            EnsureReferences();
            DisableAllRaycastTargets();
            ApplyStaticColors();
            SnapToCurrentHealth();
        }

        private void OnEnable()
        {
            EnsureReferences();
            Subscribe();
            SnapToCurrentHealth();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (!_isVisible || _suppressedByHud)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (Mathf.Abs(_displayedFill - _targetFill) > SnapEpsilon)
            {
                float t = 1f - Mathf.Exp(-_fillLerpSpeed * dt);
                _displayedFill = Mathf.Lerp(_displayedFill, _targetFill, t);
                if (Mathf.Abs(_displayedFill - _targetFill) <= SnapEpsilon)
                {
                    _displayedFill = _targetFill;
                }
            }
            else
            {
                _displayedFill = _targetFill;
            }

            if (_trailFill < _displayedFill)
            {
                _trailFill = _displayedFill;
                _trailDelayTimer = 0f;
            }
            else if (_trailFill > _displayedFill)
            {
                if (_trailDelayTimer > 0f)
                {
                    _trailDelayTimer = Mathf.Max(0f, _trailDelayTimer - dt);
                }
                else
                {
                    float trailT = 1f - Mathf.Exp(-_trailLerpSpeed * dt);
                    _trailFill = Mathf.Lerp(_trailFill, _displayedFill, trailT);
                    if (_trailFill - _displayedFill <= SnapEpsilon)
                    {
                        _trailFill = _displayedFill;
                    }
                }
            }

            ApplyFillAmounts(force: false);
            UpdateHealthFillColor(dt);
        }

        private void LateUpdate()
        {
            if (!_isVisible || _suppressedByHud)
            {
                return;
            }

            Camera cam = GetActiveCamera();
            if (cam != null)
            {
                Vector3 vp = cam.WorldToViewportPoint(transform.position);
                bool outOfView = vp.z <= 0.1f || vp.x < 0.02f || vp.x > 0.98f || vp.y < 0.02f || vp.y > 0.94f;
                bool inTopRightUtilityZone = vp.x > 0.74f && vp.y > 0.86f;
                bool inTopCenterWaveZone = vp.x > 0.26f && vp.x < 0.74f && vp.y > 0.82f;
                bool shouldOcclude = outOfView || inTopRightUtilityZone || inTopCenterWaveZone;

                if (shouldOcclude != _occludedByScreenEdge)
                {
                    _occludedByScreenEdge = shouldOcclude;
                    ApplyEffectiveVisibility();
                }

                if (!_occludedByScreenEdge)
                {
                    transform.rotation = cam.transform.rotation;
                }
            }
        }

        /// <summary>
        /// 设置是否由顶部屏幕空间 HUD 接管显示并抑制世界空间血条。
        /// </summary>
        public void SetSuppressedByHud(bool suppressed)
        {
            if (_suppressedByHud == suppressed)
            {
                return;
            }

            _suppressedByHud = suppressed;
            ApplyEffectiveVisibility();
        }

        /// <inheritdoc />
        public void OnSpawnedFromPool(EnemySpawnContext spawnContext)
        {
            EnsureReferences();
            _suppressedByHud = false;
            _occludedByScreenEdge = false;
            SnapToCurrentHealth();
        }

        /// <inheritdoc />
        public void OnDespawnedToPool()
        {
            EnsureReferences();
            _suppressedByHud = false;
            _occludedByScreenEdge = false;
            _trailDelayTimer = 0f;
            SetVisible(false);
        }

        private void EnsureReferences()
        {
            if (_zombie == null)
            {
                _zombie = GetComponentInParent<ZombieController>();
            }

            if (_canvas == null)
            {
                _canvas = GetComponent<Canvas>();
            }
        }

        private void DisableAllRaycastTargets()
        {
            Graphic[] graphics = GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                {
                    graphics[i].raycastTarget = false;
                }
            }
        }

        private void ApplyStaticColors()
        {
            if (_damageTrailImage != null)
            {
                _damageTrailImage.color = _trailColor;
            }

            if (_healthFillImage != null)
            {
                _healthFillImage.color = _normalFillColor;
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
            if (damage <= 0f)
            {
                return;
            }

            float newNormalized = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
            if (newNormalized < _trailFill - FillWriteEpsilon)
            {
                _trailDelayTimer = _trailDelay;
            }

            _targetFill = newNormalized;

            if (currentHealth <= 0f && _hideOnDeath)
            {
                SetVisible(false);
                return;
            }

            UpdateVisibilityForAliveHealth(newNormalized);
        }

        private void HandleDied(ZombieController zombie)
        {
            _targetFill = 0f;
            if (_hideOnDeath)
            {
                SetVisible(false);
            }
        }

        private void HandleReset(ZombieController zombie)
        {
            SnapToCurrentHealth();
        }

        private void SnapToCurrentHealth()
        {
            if (_zombie == null)
            {
                _targetFill = 1f;
                _displayedFill = 1f;
                _trailFill = 1f;
                _trailDelayTimer = 0f;
                _pulsePhase = 0f;
                ApplyFillAmounts(force: true);
                SetVisible(!_hideWhenFullHealth);
                return;
            }

            bool isDead = _zombie.IsDead;
            float normalized = isDead ? 0f : _zombie.NormalizedHealth;

            _targetFill = normalized;
            _displayedFill = normalized;
            _trailFill = normalized;
            _trailDelayTimer = 0f;
            _pulsePhase = 0f;

            ApplyFillAmounts(force: true);

            if (_healthFillImage != null)
            {
                _healthFillImage.color = normalized <= _lowHealthThreshold ? _lowHealthFillColor : _normalFillColor;
            }

            if (isDead && _hideOnDeath)
            {
                SetVisible(false);
            }
            else
            {
                UpdateVisibilityForAliveHealth(normalized);
            }
        }

        private void UpdateVisibilityForAliveHealth(float normalized)
        {
            bool shouldShow = !_hideWhenFullHealth || normalized < 0.9999f;
            SetVisible(shouldShow);
        }

        private void SetVisible(bool visible)
        {
            _isVisible = visible;
            ApplyEffectiveVisibility();
        }

        private void ApplyEffectiveVisibility()
        {
            bool effectiveVisible = _isVisible && !_suppressedByHud && !_occludedByScreenEdge;
            if (_visualRoot != null)
            {
                if (_visualRoot.activeSelf != effectiveVisible)
                {
                    _visualRoot.SetActive(effectiveVisible);
                }
            }
            else if (_canvas != null)
            {
                if (_canvas.enabled != effectiveVisible)
                {
                    _canvas.enabled = effectiveVisible;
                }
            }
        }

        private void ApplyFillAmounts(bool force)
        {
            if (_healthFillImage != null && (force || Mathf.Abs(_lastWrittenFill - _displayedFill) > FillWriteEpsilon))
            {
                _healthFillImage.fillAmount = _displayedFill;
                _lastWrittenFill = _displayedFill;
            }

            if (_damageTrailImage != null && (force || Mathf.Abs(_lastWrittenTrail - _trailFill) > FillWriteEpsilon))
            {
                _damageTrailImage.fillAmount = _trailFill;
                _lastWrittenTrail = _trailFill;
            }
        }

        private void UpdateHealthFillColor(float dt)
        {
            if (_healthFillImage == null)
            {
                return;
            }

            if (_targetFill <= _lowHealthThreshold && _targetFill > 0f)
            {
                _pulsePhase += dt * _lowHealthPulseSpeed;
                float pulse = 0.5f + 0.5f * Mathf.Sin(_pulsePhase);
                _healthFillImage.color = Color.Lerp(_normalFillColor, _lowHealthFillColor, pulse);
            }
            else
            {
                _pulsePhase = 0f;
                if (_healthFillImage.color != _normalFillColor)
                {
                    _healthFillImage.color = _normalFillColor;
                }
            }
        }

        private Camera GetActiveCamera()
        {
            if (_cachedCamera != null && _cachedCamera.isActiveAndEnabled)
            {
                return _cachedCamera;
            }

            if (Time.unscaledTime >= _nextCameraResolveTime)
            {
                _cachedCamera = Camera.main;
                _nextCameraResolveTime = Time.unscaledTime + CameraResolveInterval;
            }

            return _cachedCamera;
        }
    }
}
