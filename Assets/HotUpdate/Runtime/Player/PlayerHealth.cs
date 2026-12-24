using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家生命值组件：实现通用受击接口 IDamageable，驱动玩家控制器受击/死亡状态并对外广播血量变化。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHealth : MonoBehaviour, IDamageable
    {
        /// <summary>
        /// 生命值变化回调委托（避免热更泛型触发 HybridCLR AOT 补充问题）。
        /// </summary>
        /// <param name="currentHealth">变化后的当前血量。</param>
        /// <param name="maxHealth">当前最大血量。</param>
        /// <param name="delta">本次变化量（受伤为负、治疗为正、上限调整或重置为差值）。</param>
        public delegate void HealthChangedHandler(float currentHealth, float maxHealth, float delta);

        /// <summary>
        /// 护盾值变化回调委托（避免热更泛型触发 HybridCLR AOT 补充问题）。
        /// </summary>
        /// <param name="currentShield">变化后的当前护盾。</param>
        /// <param name="maxShield">当前最大护盾上限。</param>
        /// <param name="delta">本次变化量（消耗为负、增加为正、重置为 0）。</param>
        public delegate void ShieldChangedHandler(float currentShield, float maxShield, float delta);

        /// <summary>
        /// 玩家死亡回调委托。
        /// </summary>
        /// <param name="health">死亡的玩家生命组件。</param>
        public delegate void PlayerDiedHandler(PlayerHealth health);

        /// <summary>生命值或最大生命值变化事件。</summary>
        public event HealthChangedHandler OnHealthChanged;

        /// <summary>临时护盾变化事件。</summary>
        public event ShieldChangedHandler OnShieldChanged;

        /// <summary>玩家生命归零死亡事件。</summary>
        public event PlayerDiedHandler OnDied;

        [Header("引用与基础属性")]
        [SerializeField] private PlayerController _playerController;
        [SerializeField, Min(1f)] private float _maxHealth = 100f;
        [SerializeField, Min(0f)] private float _invulnerabilityDuration = 0.8f;
        [SerializeField] private bool _triggerPlayerHitOnDamage = true;

        [Header("受击与死亡音效")]
        [SerializeField] private AudioSource _voiceAudioSource;
        [SerializeField] private AudioClip _hurtClip;
        [SerializeField] private AudioClip _deathClip;
        [SerializeField, Range(0f, 1f)] private float _hurtVolume = 0.65f;
        [SerializeField, Range(0f, 1f)] private float _deathVolume = 0.78f;
        [SerializeField, Range(0.5f, 1.5f)] private float _hurtPitchMin = 0.95f;
        [SerializeField, Range(0.5f, 1.5f)] private float _hurtPitchMax = 1.05f;
        [SerializeField, Range(0.5f, 1.5f)] private float _deathPitchMin = 0.97f;
        [SerializeField, Range(0.5f, 1.5f)] private float _deathPitchMax = 1.03f;
        [SerializeField, Min(0f)] private float _hurtClipStartOffset = 0.038f;
        [SerializeField, Min(0f)] private float _deathClipStartOffset = 0.078f;
        [SerializeField, Min(0f)] private float _hurtAudioCooldown = 0.12f;

        private enum VoiceAudioKind
        {
            None = 0,
            Hurt = 1,
            Death = 2
        }

        private bool _isInitialized;
        private bool _isAlive = true;
        private float _currentHealth;
        private float _currentShield;
        private float _lastDamageTime = -999f;
        private float _damageReductionRatio;
        private float _baseDamageReductionRatio;
        private float _incomingDamageMultiplier = 1f;
        private float _tempInvulnerableUntilTime = -999f;

        private VoiceAudioKind _activeVoiceKind;
        private bool _voicePausedByTimeScale;
        private float _lastHurtAudioUnscaledTime = -999f;
        private Transform _runtimeVoiceAudioChild;

        /// <summary>玩家独立人声音频源（与 PistolWeapon 根声道隔离）。</summary>
        public AudioSource VoiceAudioSource => _voiceAudioSource;

        /// <summary>玩家受击痛呼音效剪辑。</summary>
        public AudioClip HurtClip => _hurtClip;

        /// <summary>玩家阵亡闷哼音效剪辑。</summary>
        public AudioClip DeathClip => _deathClip;

        /// <summary>受伤音效当前是否正在播放（暂停期间返回 false）。</summary>
        public bool IsHurtAudioPlaying => _activeVoiceKind == VoiceAudioKind.Hurt && !_voicePausedByTimeScale && _voiceAudioSource != null && _voiceAudioSource.isPlaying;

        /// <summary>死亡音效当前是否正在播放。</summary>
        public bool IsDeathAudioPlaying => _activeVoiceKind == VoiceAudioKind.Death && _voiceAudioSource != null && _voiceAudioSource.isPlaying;

        /// <summary>玩家人声音效当前是否因 Time.timeScale 暂停。</summary>
        public bool IsVoiceAudioPaused => _voicePausedByTimeScale;

        /// <summary>设置当前临时伤害减免比例（0~0.8，供铁壁反击等觉醒词条调用）。</summary>
        public void SetDamageReduction(float ratio)
        {
            _damageReductionRatio = Mathf.Clamp(ratio, 0f, 0.8f);
        }

        /// <summary>设置常驻基础减伤比例（0~0.6，供反应装甲等词条调用）。</summary>
        public void SetBaseDamageReduction(float ratio)
        {
            _baseDamageReductionRatio = Mathf.Clamp(ratio, 0f, 0.6f);
        }

        /// <summary>设置受击易伤/乘区倍率（如亡命装填换弹期间 +25% 受伤）。</summary>
        public void SetIncomingDamageMultiplier(float multiplier)
        {
            _incomingDamageMultiplier = Mathf.Clamp(multiplier, 0.2f, 3f);
        }

        /// <summary>消耗生命值（不触发无敌帧、受击动画与致死，供血之契约调用）。</summary>
        public float ConsumeHealthNonLethal(float amount, float minKeepRatio = 0.2f)
        {
            EnsureInitialized();
            if (!_isAlive || amount <= 0f)
            {
                return 0f;
            }

            float minFloor = Mathf.Max(1f, _maxHealth * Mathf.Clamp01(minKeepRatio));
            if (_currentHealth <= minFloor)
            {
                return 0f;
            }

            float previous = _currentHealth;
            _currentHealth = Mathf.Max(minFloor, _currentHealth - amount);
            float actualDelta = _currentHealth - previous;
            if (actualDelta < -0.0001f)
            {
                OnHealthChanged?.Invoke(_currentHealth, _maxHealth, actualDelta);
            }
            return -actualDelta;
        }

        /// <summary>赋予一段临时无敌时间（供战术滑步等觉醒词条调用）。</summary>
        public void GrantTemporaryInvulnerability(float duration)
        {
            if (duration <= 0f)
            {
                return;
            }

            float targetUntil = Time.time + duration;
            if (targetUntil > _tempInvulnerableUntilTime)
            {
                _tempInvulnerableUntilTime = targetUntil;
            }
        }

        /// <summary>当前生命值。</summary>
        public float CurrentHealth
        {
            get
            {
                EnsureInitialized();
                return _currentHealth;
            }
        }

        /// <summary>最大生命值。</summary>
        public float MaxHealth => Mathf.Max(1f, _maxHealth);

        /// <summary>当前临时护盾值。</summary>
        public float CurrentShield
        {
            get
            {
                EnsureInitialized();
                return _currentShield;
            }
        }

        /// <summary>临时护盾上限（默认最大生命值的 50%）。</summary>
        public float MaxShield => Mathf.Max(1f, MaxHealth * 0.5f);

        /// <summary>增加临时护盾（仅存活状态下生效，夹紧至 MaxShield）。</summary>
        public float AddShield(float amount)
        {
            EnsureInitialized();
            if (!_isAlive || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            {
                return 0f;
            }

            float maxShield = MaxShield;
            float previous = _currentShield;
            _currentShield = Mathf.Min(maxShield, _currentShield + amount);
            float actualDelta = _currentShield - previous;
            if (actualDelta > 0.0001f)
            {
                OnShieldChanged?.Invoke(_currentShield, maxShield, actualDelta);
            }

            return actualDelta;
        }

        /// <summary>当前生命值归一化比例（0~1）。</summary>
        public float NormalizedHealth
        {
            get
            {
                EnsureInitialized();
                return MaxHealth > 0f ? Mathf.Clamp01(_currentHealth / MaxHealth) : 0f;
            }
        }

        /// <inheritdoc />
        public bool IsAlive
        {
            get
            {
                EnsureInitialized();
                return _isAlive && _currentHealth > 0f;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            if (_activeVoiceKind == VoiceAudioKind.None)
            {
                return;
            }

            if (_activeVoiceKind == VoiceAudioKind.Hurt)
            {
                if (Time.timeScale <= 0.0001f)
                {
                    if (!_voicePausedByTimeScale && _voiceAudioSource != null && _voiceAudioSource.isPlaying)
                    {
                        _voiceAudioSource.Pause();
                        _voicePausedByTimeScale = true;
                    }

                    return;
                }

                if (_voicePausedByTimeScale)
                {
                    _voicePausedByTimeScale = false;
                    if (_voiceAudioSource != null)
                    {
                        _voiceAudioSource.UnPause();
                    }
                }

                if (_voiceAudioSource == null || !_voiceAudioSource.isPlaying)
                {
                    _activeVoiceKind = VoiceAudioKind.None;
                }

                return;
            }

            if (_activeVoiceKind == VoiceAudioKind.Death)
            {
                if (_voicePausedByTimeScale)
                {
                    _voicePausedByTimeScale = false;
                    if (_voiceAudioSource != null)
                    {
                        _voiceAudioSource.UnPause();
                    }
                }

                if (_voiceAudioSource == null || !_voiceAudioSource.isPlaying)
                {
                    _activeVoiceKind = VoiceAudioKind.None;
                }
            }
        }

        private void OnDisable()
        {
            StopVoiceAudio();
        }

        private void OnDestroy()
        {
            StopVoiceAudio();

            if (_runtimeVoiceAudioChild != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_runtimeVoiceAudioChild.gameObject);
                }
                else
                {
                    DestroyImmediate(_runtimeVoiceAudioChild.gameObject);
                }

                _runtimeVoiceAudioChild = null;
            }
        }

        /// <summary>
        /// 幂等初始化组件引用与初始满血状态（防止外部在 Awake 前访问或修改）。
        /// </summary>
        public void EnsureInitialized()
        {
            if (_playerController == null)
            {
                _playerController = GetComponent<PlayerController>();
            }

            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;
            _maxHealth = Mathf.Max(1f, _maxHealth);
            _currentHealth = _maxHealth;
            _isAlive = true;
            _lastDamageTime = -999f;
        }

        /// <inheritdoc />
        public bool TakeDamage(in DamageInfo damageInfo)
        {
            EnsureInitialized();

            float amount = damageInfo.Amount;
            if (!_isAlive || _currentHealth <= 0f || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            {
                return false;
            }

            if (Time.time < _tempInvulnerableUntilTime)
            {
                return false;
            }

            if (_invulnerabilityDuration > 0f && Time.time - _lastDamageTime < _invulnerabilityDuration)
            {
                return false;
            }

            if (_baseDamageReductionRatio > 0.0001f)
            {
                amount *= (1f - _baseDamageReductionRatio);
            }

            if (_damageReductionRatio > 0.0001f)
            {
                amount *= (1f - _damageReductionRatio);
            }

            if (Mathf.Abs(_incomingDamageMultiplier - 1f) > 0.0001f)
            {
                amount *= _incomingDamageMultiplier;
            }

            _lastDamageTime = Time.time;

            if (_currentShield > 0.0001f)
            {
                float absorbed = Mathf.Min(_currentShield, amount);
                _currentShield -= absorbed;
                if (_currentShield < 0.0001f)
                {
                    _currentShield = 0f;
                }

                amount -= absorbed;
                OnShieldChanged?.Invoke(_currentShield, MaxShield, -absorbed);
            }

            if (amount <= 0.0001f)
            {
                if (_playerController != null && !_playerController.IsDead)
                {
                    _playerController.NotifyDamagedEscapeGrace(_invulnerabilityDuration);
                }

                return true;
            }

            float previous = _currentHealth;
            _currentHealth = Mathf.Max(0f, _currentHealth - amount);
            float actualDelta = _currentHealth - previous;

            OnHealthChanged?.Invoke(_currentHealth, _maxHealth, actualDelta);

            if (_currentHealth <= 0f)
            {
                _isAlive = false;
                PlayDeathSfx();

                if (_playerController != null && !_playerController.IsDead)
                {
                    _playerController.SetDead(true);
                }

                OnDied?.Invoke(this);
            }
            else
            {
                PlayHurtSfx();

                if (_playerController != null && !_playerController.IsDead)
                {
                    _playerController.NotifyDamagedEscapeGrace(_invulnerabilityDuration);
                }

                if (_triggerPlayerHitOnDamage && _playerController != null && !_playerController.IsDead)
                {
                    _playerController.TriggerHit();
                }
            }

            return true;
        }

        /// <summary>
        /// 便捷扣血重载。
        /// </summary>
        public bool TakeDamage(float amount)
        {
            var info = new DamageInfo(amount, transform.position + Vector3.up * 1f, -transform.forward, transform.forward, null);
            return TakeDamage(in info);
        }

        /// <summary>
        /// 回复生命值（仅存活状态下生效，夹紧到最大生命值）。
        /// </summary>
        public float Heal(float amount)
        {
            EnsureInitialized();

            if (!_isAlive || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
            {
                return 0f;
            }

            float previous = _currentHealth;
            _currentHealth = Mathf.Min(_maxHealth, _currentHealth + amount);
            float actualDelta = _currentHealth - previous;

            if (Mathf.Abs(actualDelta) > 0.0001f)
            {
                OnHealthChanged?.Invoke(_currentHealth, _maxHealth, actualDelta);
            }

            return actualDelta;
        }

        /// <summary>
        /// 设置最大生命值（供后续肉鸽升级词条增加血上限）。
        /// </summary>
        /// <param name="newMaxHealth">新的最大生命值（至少为 1）。</param>
        /// <param name="adjustCurrentHealth">若为 true 且存活，上限提高时同步增加等量当前血量。</param>
        public void SetMaxHealth(float newMaxHealth, bool adjustCurrentHealth = true)
        {
            EnsureInitialized();

            float clampedMax = Mathf.Max(1f, newMaxHealth);
            float maxDelta = clampedMax - _maxHealth;
            float previousHealth = _currentHealth;

            _maxHealth = clampedMax;
            if (adjustCurrentHealth && _isAlive && maxDelta > 0f)
            {
                _currentHealth = Mathf.Min(_maxHealth, _currentHealth + maxDelta);
            }
            else
            {
                _currentHealth = Mathf.Min(_currentHealth, _maxHealth);
            }

            float healthDelta = _currentHealth - previousHealth;
            if (Mathf.Abs(maxDelta) > 0.0001f || Mathf.Abs(healthDelta) > 0.0001f)
            {
                OnHealthChanged?.Invoke(_currentHealth, _maxHealth, healthDelta);
            }

            float maxShield = MaxShield;
            if (_currentShield > maxShield)
            {
                float prevShield = _currentShield;
                _currentShield = maxShield;
                OnShieldChanged?.Invoke(_currentShield, maxShield, _currentShield - prevShield);
            }
        }

        /// <summary>
        /// 恢复满血与存活状态，并同步解除 PlayerController 死亡状态。
        /// </summary>
        public void ResetHealth()
        {
            EnsureInitialized();

            StopVoiceAudio();

            float previous = _currentHealth;
            _currentHealth = _maxHealth;
            _currentShield = 0f;
            _isAlive = true;
            _lastDamageTime = -999f;

            if (_playerController != null && _playerController.IsDead)
            {
                _playerController.SetDead(false);
            }

            OnHealthChanged?.Invoke(_currentHealth, _maxHealth, _currentHealth - previous);
            OnShieldChanged?.Invoke(0f, MaxShield, 0f);
        }

        /// <summary>
        /// 供自动化测试覆盖受击/死亡音效参数（可选剪辑传 null 时保留既有引用）。
        /// </summary>
        public void ConfigureAudioForTesting(
            AudioClip hurtClip = null,
            AudioClip deathClip = null,
            float? hurtClipStartOffset = null,
            float? deathClipStartOffset = null,
            float? hurtAudioCooldown = null)
        {
            EnsureInitialized();

            if (hurtClip != null)
            {
                _hurtClip = hurtClip;
            }

            if (deathClip != null)
            {
                _deathClip = deathClip;
            }

            if (hurtClipStartOffset.HasValue)
            {
                _hurtClipStartOffset = Mathf.Max(0f, hurtClipStartOffset.Value);
            }

            if (deathClipStartOffset.HasValue)
            {
                _deathClipStartOffset = Mathf.Max(0f, deathClipStartOffset.Value);
            }

            if (hurtAudioCooldown.HasValue)
            {
                _hurtAudioCooldown = Mathf.Max(0f, hurtAudioCooldown.Value);
            }
        }

        private AudioSource EnsureVoiceAudioSource()
        {
            if (_voiceAudioSource != null)
            {
                _voiceAudioSource.spatialBlend = 0f;
                _voiceAudioSource.loop = false;
                return _voiceAudioSource;
            }

            Transform existingChild = transform.Find("PlayerVoiceAudio");
            if (existingChild != null)
            {
                AudioSource existingSource = existingChild.GetComponent<AudioSource>();
                if (existingSource == null)
                {
                    existingSource = existingChild.gameObject.AddComponent<AudioSource>();
                    existingSource.volume = 1f;
                    existingSource.priority = 72;
                }

                existingSource.playOnAwake = false;
                existingSource.loop = false;
                existingSource.spatialBlend = 0f;
                _voiceAudioSource = existingSource;
                return _voiceAudioSource;
            }

            var childGo = new GameObject("PlayerVoiceAudio");
            childGo.transform.SetParent(transform, false);
            childGo.transform.localPosition = Vector3.zero;
            childGo.transform.localRotation = Quaternion.identity;
            childGo.transform.localScale = Vector3.one;
            _runtimeVoiceAudioChild = childGo.transform;

            AudioSource source = childGo.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.priority = 72;
            source.volume = 1f;
            _voiceAudioSource = source;
            return _voiceAudioSource;
        }

        private void PlayHurtSfx()
        {
            if (_hurtClip == null)
            {
                return;
            }

            if (Time.unscaledTime - _lastHurtAudioUnscaledTime < _hurtAudioCooldown)
            {
                return;
            }

            AudioSource source = EnsureVoiceAudioSource();
            if (source == null)
            {
                return;
            }

            source.Stop();

            if (_hurtClip.loadState == AudioDataLoadState.Unloaded)
            {
                _hurtClip.LoadAudioData();
            }

            float minPitch = Mathf.Min(_hurtPitchMin, _hurtPitchMax);
            float maxPitch = Mathf.Max(_hurtPitchMin, _hurtPitchMax);

            source.clip = _hurtClip;
            source.spatialBlend = 0f;
            source.loop = false;
            source.priority = 72;
            source.volume = _hurtVolume * GameAudioSettings.SfxVolume;
            source.pitch = UnityEngine.Random.Range(minPitch, maxPitch);
            source.time = (_hurtClipStartOffset > 0f && _hurtClip.length > _hurtClipStartOffset + 0.05f)
                ? _hurtClipStartOffset
                : 0f;
            source.Play();

            _activeVoiceKind = VoiceAudioKind.Hurt;
            _lastHurtAudioUnscaledTime = Time.unscaledTime;

            if (Time.timeScale <= 0.0001f)
            {
                source.Pause();
                _voicePausedByTimeScale = true;
            }
            else
            {
                _voicePausedByTimeScale = false;
            }
        }

        private void PlayDeathSfx()
        {
            if (_deathClip == null)
            {
                StopVoiceAudio();
                return;
            }

            AudioSource source = EnsureVoiceAudioSource();
            if (source == null)
            {
                return;
            }

            source.Stop();

            if (_deathClip.loadState == AudioDataLoadState.Unloaded)
            {
                _deathClip.LoadAudioData();
            }

            float minPitch = Mathf.Min(_deathPitchMin, _deathPitchMax);
            float maxPitch = Mathf.Max(_deathPitchMin, _deathPitchMax);

            source.clip = _deathClip;
            source.spatialBlend = 0f;
            source.loop = false;
            source.priority = 72;
            source.volume = _deathVolume * GameAudioSettings.SfxVolume;
            source.pitch = UnityEngine.Random.Range(minPitch, maxPitch);
            source.time = (_deathClipStartOffset > 0f && _deathClip.length > _deathClipStartOffset + 0.05f)
                ? _deathClipStartOffset
                : 0f;
            source.Play();

            _activeVoiceKind = VoiceAudioKind.Death;
            _voicePausedByTimeScale = false;
        }

        private void StopVoiceAudio()
        {
            if (_voiceAudioSource != null)
            {
                _voiceAudioSource.Stop();
            }

            _activeVoiceKind = VoiceAudioKind.None;
            _voicePausedByTimeScale = false;
            _lastHurtAudioUnscaledTime = -999f;
        }

        /// <summary>
        /// 供自动化测试干净覆写生命参数。
        /// </summary>
        public void ConfigureForTesting(
            float? maxHealth = null,
            float? invulnerabilityDuration = null,
            bool? triggerPlayerHitOnDamage = null)
        {
            EnsureInitialized();

            if (maxHealth.HasValue)
            {
                _maxHealth = Mathf.Max(1f, maxHealth.Value);
                _currentHealth = _maxHealth;
                _currentShield = 0f;
                _isAlive = true;
                _lastDamageTime = -999f;
            }

            if (invulnerabilityDuration.HasValue)
            {
                _invulnerabilityDuration = Mathf.Max(0f, invulnerabilityDuration.Value);
            }

            if (triggerPlayerHitOnDamage.HasValue)
            {
                _triggerPlayerHitOnDamage = triggerPlayerHitOnDamage.Value;
            }

            OnHealthChanged?.Invoke(_currentHealth, _maxHealth, 0f);
            OnShieldChanged?.Invoke(_currentShield, MaxShield, 0f);
        }
    }
}
