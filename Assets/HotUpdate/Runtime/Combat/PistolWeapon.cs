using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Game.HotUpdate
{
    /// <summary>
    /// 手枪武器系统：管理弹药状态、开火冷却、子弹对象池与音画表现；换弹计时与自动换弹策略由玩家动作状态机驱动。
    /// </summary>
    public sealed class PistolWeapon : MonoBehaviour
    {
        [Header("基础引用")]
        [SerializeField] private Transform _muzzlePoint;

        [Header("弹药与射速")]
        [SerializeField] private int _magazineSize = 12;
        [SerializeField] private int _startingReserveAmmo = 72;
        [SerializeField] private bool _infiniteReserveAmmo = true;
        [SerializeField] private float _fireInterval = 0.22f;
        [SerializeField] private float _reloadDuration = 1.467f;
        [SerializeField] private float _autoReloadDelay = 0.12f;

        [Header("弹道与伤害")]
        [SerializeField] private float _bulletSpeed = 55f;
        [SerializeField] private float _maxRange = 45f;
        [SerializeField] private float _damage = 34f;
        [SerializeField] private LayerMask _hitLayerMask = ~0;
        [SerializeField] private BulletProjectile _bulletPrefab;
        [SerializeField, Min(0f)] private float _bulletHitRadius = BulletProjectile.DefaultHitRadius;
        [SerializeField, Min(0.25f)] private float _bulletVisualScaleMultiplier = 1f;

        [Header("枪口闪光与扩展挂载点")]
        [SerializeField] private ParticleSystem _muzzleFlashPrefab;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _fireClip;
        [SerializeField] private AudioClip _reloadClip;
        [SerializeField] private AudioClip _emptyClip;
        [SerializeField] private float _muzzleLightIntensity = 3.5f;
        [SerializeField] private float _muzzleLightRange = 4.5f;
        [SerializeField] private float _muzzleLightDuration = 0.045f;

        [Header("枪械音效参数")]
        [SerializeField, Range(0f, 1f)] private float _fireVolume = 0.52f;
        [SerializeField, Range(0f, 1f)] private float _reloadVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float _emptyVolume = 0.65f;
        [SerializeField, Range(0.5f, 1.5f)] private float _firePitchMin = 0.96f;
        [SerializeField, Range(0.5f, 1.5f)] private float _firePitchMax = 1.04f;
        [SerializeField, Range(0.5f, 1.5f)] private float _reloadPitchMin = 0.98f;
        [SerializeField, Range(0.5f, 1.5f)] private float _reloadPitchMax = 1.02f;
        [SerializeField, Min(0f)] private float _fireClipStartOffset = 0.032f;
        [SerializeField, Min(0f)] private float _reloadClipStartOffset = 0.035f;
        [SerializeField, Min(0f)] private float _fireMaxPlaybackDuration = 1.6f;
        [SerializeField, Min(0f)] private float _fireTailFadeOutDuration = 0.15f;
        [SerializeField, Range(1, 16)] private int _fireAudioPoolSize = 6;

        private readonly Stack<BulletProjectile> _bulletPool = new Stack<BulletProjectile>(16);
        private Transform _poolContainer;
        private Light _muzzleFlashLight;
        private ParticleSystem _muzzleFlashInstance;
        private MuzzleFlashVisual _proceduralMuzzleFlash;
        private float _muzzleLightTimer;
        private float _muzzleLightActiveDuration;
        private float _muzzleLightPeakIntensity;

        private Transform _fireAudioPoolRoot;
        private AudioSource[] _fireAudioSources;
        private float[] _fireVoiceElapsed;
        private float[] _fireVoiceStartVolume;
        private bool[] _fireVoiceActive;
        private int _nextFireVoiceIndex;
        private bool _isPlayingReloadAudio;
        private bool _audioPausedByTimeScale;

        private int _currentAmmo;
        private int _reserveAmmo;
        private bool _combatEnabled = true;
        private bool _isReloading;
        private float _nextFireTime;
        private float _nextEmptyClickTime;
        private int _bulletPierceCount;
        private int _multishotCount = 1;
        private float _multishotSpreadAngle;
        private float _eliteDamageMultiplier = 1f;
        private float _bonusDamageMultiplier = 1f;
        private float _bonusFireRateMultiplier = 1f;
        private float _projectileSpeedMultiplier = 1f;
        private float _projectileRangeMultiplier = 1f;
        private PlayerUpgradeState _upgradeState;

        private Action<BulletProjectile> _releaseBulletAction;
        private Action<RaycastHit, float> _bulletHitAction;

        /// <summary>当前弹匣剩余子弹数。</summary>
        public int CurrentAmmo => _currentAmmo;

        /// <summary>弹匣容量。</summary>
        public int MagazineSize => _magazineSize;

        /// <summary>当前备弹数量。</summary>
        public int ReserveAmmo => _reserveAmmo;

        /// <summary>是否为无限备弹模式。</summary>
        public bool InfiniteReserveAmmo => _infiniteReserveAmmo;

        /// <summary>武器战斗能力是否已启用。</summary>
        public bool CombatEnabled => _combatEnabled;

        /// <summary>弹匣内是否仍有子弹。</summary>
        public bool HasAmmo => _currentAmmo > 0;

        /// <summary>是否正在换弹。</summary>
        public bool IsReloading => _isReloading;

        /// <summary>开火冷却是否已就绪。</summary>
        public bool IsFireCooldownReady => Time.time >= _nextFireTime;

        /// <summary>当前时刻是否允许发射。</summary>
        public bool CanFire => _combatEnabled && !_isReloading && IsFireCooldownReady && _currentAmmo > 0;

        /// <summary>当前是否满足开始换弹的条件。</summary>
        public bool CanStartReload => _combatEnabled && !_isReloading && _currentAmmo < _magazineSize && (_infiniteReserveAmmo || _reserveAmmo > 0);

        /// <summary>当前是否满足自动换弹的条件。</summary>
        public bool CanAutoReload => _combatEnabled && !_isReloading && _currentAmmo <= 0 && (_infiniteReserveAmmo || _reserveAmmo > 0);

        /// <summary>开火间隔（秒）。</summary>
        public float FireInterval => _fireInterval;

        /// <summary>换弹持续时长（秒）。</summary>
        public float ReloadDuration => _reloadDuration;

        /// <summary>空弹匣自动换弹延迟（秒）。</summary>
        public float AutoReloadDelay => _autoReloadDelay;

        /// <summary>当前子弹伤害。</summary>
        public float Damage => _damage;

        /// <summary>当前子弹额外穿透数量。</summary>
        public int BulletPierceCount => _bulletPierceCount;

        /// <summary>每次开火发射的子弹数量。</summary>
        public int MultishotCount => _multishotCount;

        /// <summary>多发散射总角度（度）。</summary>
        public float MultishotSpreadAngle => _multishotSpreadAngle;

        /// <summary>子弹判敌体积半径（米）。</summary>
        public float BulletHitRadius => _bulletHitRadius;

        /// <summary>子弹视觉缩放倍率。</summary>
        public float BulletVisualScaleMultiplier => _bulletVisualScaleMultiplier;

        /// <summary>枪口世界高度（用于鼠标瞄准平面计算）。</summary>
        public float MuzzleHeight => _muzzlePoint != null ? _muzzlePoint.position.y : transform.position.y + 1.35f;

        /// <summary>枪口变换引用。</summary>
        public Transform MuzzlePoint => _muzzlePoint;

        /// <summary>枪口闪光点光源引用。</summary>
        public Light MuzzleFlashLight => _muzzleFlashLight;

        /// <summary>程序化 HDR 枪口焰视觉实例引用。</summary>
        public MuzzleFlashVisual ProceduralMuzzleFlash => _proceduralMuzzleFlash;

        /// <summary>开火音效剪辑。</summary>
        public AudioClip FireClip => _fireClip;

        /// <summary>换弹音效剪辑。</summary>
        public AudioClip ReloadClip => _reloadClip;

        /// <summary>空枪音效剪辑。</summary>
        public AudioClip EmptyClip => _emptyClip;

        /// <summary>换弹音效当前是否正在播放（暂停期间返回 false）。</summary>
        public bool IsReloadAudioPlaying => _isPlayingReloadAudio && _audioSource != null && _audioSource.isPlaying;

        /// <summary>武器音效当前是否因 Time.timeScale 暂停。</summary>
        public bool IsWeaponAudioPaused => _audioPausedByTimeScale;

        /// <summary>开火音效池当前处于活跃追踪状态的声道数量。</summary>
        public int ActiveFireAudioVoiceCount
        {
            get
            {
                if (_fireVoiceActive == null)
                {
                    return 0;
                }

                int count = 0;
                for (int i = 0; i < _fireVoiceActive.Length; i++)
                {
                    if (_fireVoiceActive[i])
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>开火音效池大小。</summary>
        public int FireAudioPoolSize => _fireAudioPoolSize;

        public event Action OnFired;
        public event Action OnReloadStarted;
        public event Action OnReloadCompleted;
        public event Action OnReloadCanceled;
        public event Action<int, int> OnAmmoChanged;
        public event Action<RaycastHit, float> OnBulletHit;

        private void Awake()
        {
            _releaseBulletAction = ReturnBulletToPool;
            _bulletHitAction = HandleBulletHit;

            ResolveMuzzlePointFallback();
            EnsureMuzzleFlashSetup();
            EnsurePoolContainer();

            _currentAmmo = Mathf.Max(0, _magazineSize);
            _reserveAmmo = Mathf.Max(0, _startingReserveAmmo);
        }

        private void Start()
        {
            OnAmmoChanged?.Invoke(_currentAmmo, _reserveAmmo);
        }

        private void Update()
        {
            if (_muzzleLightTimer > 0f)
            {
                _muzzleLightTimer -= Time.deltaTime;
                if (_muzzleLightTimer <= 0f)
                {
                    _muzzleLightTimer = 0f;
                    if (_muzzleFlashLight != null)
                    {
                        _muzzleFlashLight.intensity = 0f;
                        _muzzleFlashLight.enabled = false;
                    }
                }
                else if (_muzzleFlashLight != null && _muzzleLightActiveDuration > 0f)
                {
                    _muzzleFlashLight.intensity = _muzzleLightPeakIntensity * Mathf.Clamp01(_muzzleLightTimer / _muzzleLightActiveDuration);
                }
            }

            UpdateWeaponAudio();
        }

        private void OnDisable()
        {
            if (_proceduralMuzzleFlash != null)
            {
                _proceduralMuzzleFlash.StopImmediate();
            }

            _muzzleLightTimer = 0f;
            if (_muzzleFlashLight != null)
            {
                _muzzleFlashLight.intensity = 0f;
                _muzzleFlashLight.enabled = false;
            }

            StopAllWeaponAudio();
            _audioPausedByTimeScale = false;
        }

        private void OnDestroy()
        {
            StopAllWeaponAudio();
            DestroyFireAudioPool();

            if (_proceduralMuzzleFlash != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_proceduralMuzzleFlash.gameObject);
                }
                else
                {
                    DestroyImmediate(_proceduralMuzzleFlash.gameObject);
                }

                _proceduralMuzzleFlash = null;
            }

            if (_poolContainer != null)
            {
                Destroy(_poolContainer.gameObject);
                _poolContainer = null;
            }

            _bulletPool.Clear();
        }

        /// <summary>当前子弹伤害倍率（针对精英与 Boss）。</summary>
        public float EliteDamageMultiplier => _eliteDamageMultiplier;

        /// <summary>动态设置对精英与 Boss 的伤害倍率（供肉鸽升级系统调用）。</summary>
        public void SetEliteDamageMultiplier(float multiplier)
        {
            _eliteDamageMultiplier = Mathf.Max(1f, multiplier);
        }

        /// <summary>动态设置临时额外伤害倍率（供血沸过载等觉醒词条调用）。</summary>
        public void SetBonusDamageMultiplier(float multiplier)
        {
            _bonusDamageMultiplier = Mathf.Max(1f, multiplier);
        }

        /// <summary>动态设置临时射速倍率（供弹幕风暴等觉醒词条调用）。</summary>
        public void SetBonusFireRateMultiplier(float multiplier)
        {
            _bonusFireRateMultiplier = Mathf.Max(0.1f, multiplier);
        }

        /// <summary>动态设置弹速与射程倍率（供高压膛线等词条调用）。</summary>
        public void SetProjectileBallistics(float speedMultiplier, float rangeMultiplier)
        {
            _projectileSpeedMultiplier = Mathf.Clamp(speedMultiplier, 0.25f, 4f);
            _projectileRangeMultiplier = Mathf.Clamp(rangeMultiplier, 0.25f, 4f);
        }

        /// <summary>绑定玩家升级状态组件以驱动命中 DoT 与条件增伤。</summary>
        public void SetUpgradeState(PlayerUpgradeState upgradeState)
        {
            _upgradeState = upgradeState;
        }

        /// <summary>
        /// 立即向当前弹匣补回指定数量子弹（不超过弹匣上限，供击杀续弹等词条调用）。
        /// </summary>
        public int RefillAmmo(int amount)
        {
            if (amount <= 0 || _currentAmmo >= _magazineSize)
            {
                return 0;
            }

            int previous = _currentAmmo;
            _currentAmmo = Mathf.Min(_magazineSize, _currentAmmo + amount);
            int added = _currentAmmo - previous;
            if (added > 0)
            {
                OnAmmoChanged?.Invoke(_currentAmmo, _reserveAmmo);
            }

            return added;
        }

        /// <summary>
        /// 启用或禁用武器战斗能力（禁用时自动取消当前换弹状态）。
        /// </summary>
        public void SetCombatEnabled(bool enabled)
        {
            _combatEnabled = enabled;
            if (!enabled)
            {
                CancelReload();
            }
        }

        /// <summary>
        /// 尝试朝目标世界坐标水平开火。
        /// </summary>
        public bool TryFire(Vector3 aimWorldPoint)
        {
            if (!_combatEnabled || _isReloading || Time.time < _nextFireTime)
            {
                return false;
            }

            if (_currentAmmo <= 0)
            {
                TryPlayEmptyClick();
                return false;
            }

            ResolveMuzzlePointFallback();
            Vector3 muzzlePos = _muzzlePoint != null ? _muzzlePoint.position : transform.position + Vector3.up * 1.35f;
            Vector3 flatTarget = new Vector3(aimWorldPoint.x, muzzlePos.y, aimWorldPoint.z);
            Vector3 fireDirection = flatTarget - muzzlePos;
            if (fireDirection.sqrMagnitude < 0.35f * 0.35f)
            {
                fireDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                if (fireDirection.sqrMagnitude < 0.0001f)
                {
                    fireDirection = Vector3.forward;
                }
            }

            fireDirection.Normalize();

            float shotDamageMul = 1f;
            int shotBonusPierce = 0;
            if (_upgradeState != null)
            {
                _upgradeState.TryGetFinalRoundBonus(_currentAmmo, out shotDamageMul, out shotBonusPierce);
            }

            SpawnAndLaunchBullet(muzzlePos, fireDirection, shotDamageMul, shotBonusPierce);

            _currentAmmo--;
            float effectiveInterval = _fireInterval / Mathf.Max(0.1f, _bonusFireRateMultiplier);
            _nextFireTime = Time.time + effectiveInterval;

            TriggerMuzzleFlash(fireDirection);
            PlayFireSfx();

            OnFired?.Invoke();
            OnAmmoChanged?.Invoke(_currentAmmo, _reserveAmmo);
            return true;
        }

        /// <summary>
        /// 在空弹匣且音效冷却就绪时播放空枪音效。
        /// </summary>
        public bool TryPlayEmptyClick()
        {
            if (!_combatEnabled || _isReloading || _currentAmmo > 0 || Time.time < _nextEmptyClickTime)
            {
                return false;
            }

            _nextEmptyClickTime = Time.time + _fireInterval;
            PlayEmptySfx();
            return true;
        }

        /// <summary>
        /// 开始换弹流程（仅置状态、播音效并派发事件，倒计时由外部状态机驱动）。
        /// </summary>
        public bool BeginReload()
        {
            if (!CanStartReload)
            {
                return false;
            }

            _isReloading = true;
            PlayReloadSfx();
            OnReloadStarted?.Invoke();
            return true;
        }

        /// <summary>
        /// 尝试开始换弹（兼容旧签名，转发至 <see cref="BeginReload"/>）。
        /// </summary>
        public bool TryStartReload()
        {
            return BeginReload();
        }

        /// <summary>
        /// 完成当前换弹并补满弹匣。
        /// </summary>
        public void CompleteReload()
        {
            if (!_isReloading)
            {
                return;
            }

            _isReloading = false;

            int needed = _magazineSize - _currentAmmo;
            if (needed > 0)
            {
                if (_infiniteReserveAmmo)
                {
                    _currentAmmo = _magazineSize;
                }
                else
                {
                    int loadCount = Mathf.Min(needed, _reserveAmmo);
                    _currentAmmo += loadCount;
                    _reserveAmmo -= loadCount;
                }
            }

            OnReloadCompleted?.Invoke();
            OnAmmoChanged?.Invoke(_currentAmmo, _reserveAmmo);
        }

        /// <summary>
        /// 取消当前换弹状态并派发取消事件。
        /// </summary>
        public void CancelReload()
        {
            if (!_isReloading)
            {
                return;
            }

            _isReloading = false;
            StopReloadSfx();
            OnReloadCanceled?.Invoke();
        }

        /// <summary>
        /// 动态调整弹匣容量（供后续肉鸽升级增加弹匣容量）。
        /// </summary>
        /// <param name="newMagazineSize">新的弹匣容量（至少为 1）。</param>
        /// <param name="refillDelta">若为 true 且容量提升，同时为当前弹匣补齐新增容量。</param>
        public void SetMagazineSize(int newMagazineSize, bool refillDelta = true)
        {
            int clamped = Mathf.Max(1, newMagazineSize);
            int delta = clamped - _magazineSize;
            _magazineSize = clamped;

            if (refillDelta && delta > 0)
            {
                _currentAmmo = Mathf.Min(_magazineSize, _currentAmmo + delta);
            }
            else
            {
                _currentAmmo = Mathf.Min(_currentAmmo, _magazineSize);
            }

            OnAmmoChanged?.Invoke(_currentAmmo, _reserveAmmo);
        }

        /// <summary>动态设置单发子弹伤害（供肉鸽升级系统调用）。</summary>
        public void SetDamage(float newDamage)
        {
            _damage = Mathf.Max(0.1f, newDamage);
        }

        /// <summary>动态设置开火冷却间隔（供肉鸽升级系统调用）。</summary>
        public void SetFireInterval(float newInterval)
        {
            _fireInterval = Mathf.Max(0.03f, newInterval);
        }

        /// <summary>动态设置换弹持续时长（供肉鸽升级系统调用）。</summary>
        public void SetReloadDuration(float newDuration)
        {
            _reloadDuration = Mathf.Max(0.1f, newDuration);
        }

        /// <summary>动态设置子弹穿透数量（供肉鸽升级系统调用）。</summary>
        public void SetBulletPierce(int pierceCount)
        {
            _bulletPierceCount = Mathf.Max(0, pierceCount);
        }

        /// <summary>动态设置每次开火的子弹数与扇形总散射角（供肉鸽升级系统调用）。</summary>
        public void SetMultishot(int projectileCount, float totalSpreadAngleDegrees)
        {
            _multishotCount = Mathf.Max(1, projectileCount);
            _multishotSpreadAngle = Mathf.Max(0f, totalSpreadAngleDegrees);
        }

        private void SpawnAndLaunchBullet(Vector3 origin, Vector3 direction, float shotDamageMultiplier = 1f, int shotBonusPierce = 0)
        {
            EnsurePoolContainer();

            int count = Mathf.Max(1, _multishotCount);
            if (count == 1 || _multishotSpreadAngle <= 0.01f)
            {
                LaunchSingleBullet(origin, direction, shotDamageMultiplier, shotBonusPierce);
                return;
            }

            float halfSpread = _multishotSpreadAngle * 0.5f;
            float step = _multishotSpreadAngle / (count - 1);
            for (int i = 0; i < count; i++)
            {
                float yawOffset = -halfSpread + step * i;
                Vector3 spreadDir = Quaternion.AngleAxis(yawOffset, Vector3.up) * direction;
                LaunchSingleBullet(origin, spreadDir.normalized, shotDamageMultiplier, shotBonusPierce);
            }
        }

        private void LaunchSingleBullet(Vector3 origin, Vector3 direction, float shotDamageMultiplier = 1f, int shotBonusPierce = 0)
        {
            BulletProjectile bullet = _bulletPool.Count > 0 ? _bulletPool.Pop() : CreateBulletInstance();
            bullet.SetIgnoredRoot(transform.root);
            bullet.Launch(
                origin,
                direction,
                _bulletSpeed * _projectileSpeedMultiplier,
                _maxRange * _projectileRangeMultiplier,
                _damage * _bonusDamageMultiplier * shotDamageMultiplier,
                _hitLayerMask,
                _releaseBulletAction,
                _bulletHitAction,
                _bulletPierceCount + shotBonusPierce,
                _bulletHitRadius,
                _bulletVisualScaleMultiplier);
        }

        private BulletProjectile CreateBulletInstance()
        {
            if (_bulletPrefab != null)
            {
                var instance = Instantiate(_bulletPrefab, _poolContainer);
                instance.gameObject.SetActive(false);
                return instance;
            }

            return BulletProjectile.CreateDefaultBullet(_poolContainer);
        }

        private void ReturnBulletToPool(BulletProjectile bullet)
        {
            if (bullet == null)
            {
                return;
            }

            if (_poolContainer != null)
            {
                bullet.transform.SetParent(_poolContainer, false);
            }

            _bulletPool.Push(bullet);
        }

        private void HandleBulletHit(RaycastHit hit, float damage)
        {
            if (hit.collider != null)
            {
                IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
                if (damageable != null && damageable.IsAlive)
                {
                    Vector3 origin = _muzzlePoint != null ? _muzzlePoint.position : transform.position;
                    Vector3 hitDirection = hit.point - origin;
                    hitDirection.y = 0f;
                    if (hitDirection.sqrMagnitude < 0.0001f)
                    {
                        hitDirection = -hit.normal;
                        hitDirection.y = 0f;
                    }

                    float finalDamage = damage;
                    if (_eliteDamageMultiplier > 1.0001f)
                    {
                        EnemySpawnTracker tracker = hit.collider.GetComponentInParent<EnemySpawnTracker>();
                        if (tracker != null && (tracker.IsElite || tracker.IsBoss))
                        {
                            finalDamage *= _eliteDamageMultiplier;
                        }
                    }

                    if (_upgradeState != null)
                    {
                        _upgradeState.ApplyBulletHitEffects(damageable, hit.collider.gameObject, hit.point, ref finalDamage);
                    }

                    hitDirection = hitDirection.sqrMagnitude > 0.0001f ? hitDirection.normalized : transform.forward;
                    var damageInfo = new DamageInfo(
                        finalDamage,
                        hit.point,
                        hitDirection,
                        hit.normal,
                        transform.root != null ? transform.root.gameObject : gameObject);
                    damageable.TakeDamage(in damageInfo);
                }
            }

            OnBulletHit?.Invoke(hit, damage);
        }

        private void EnsurePoolContainer()
        {
            if (_poolContainer != null)
            {
                return;
            }

            var poolGo = new GameObject($"BulletPool_{name}");
            _poolContainer = poolGo.transform;
        }

        private void ResolveMuzzlePointFallback()
        {
            if (_muzzlePoint != null)
            {
                return;
            }

            var children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "MuzzlePoint")
                {
                    _muzzlePoint = children[i];
                    return;
                }
            }

            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name == "ScifiPistolMNL21MasterPrefab" &&
                    children[i].parent != null &&
                    children[i].parent.name == "Firearm_SocketPistol_R")
                {
                    _muzzlePoint = children[i];
                    return;
                }
            }
        }

        private void EnsureMuzzleFlashSetup()
        {
            if (_muzzlePoint == null)
            {
                return;
            }

            if (_muzzleFlashLight == null)
            {
                var lightGo = new GameObject("MuzzleFlashLight");
                lightGo.transform.SetParent(_muzzlePoint, false);
                lightGo.transform.localPosition = Vector3.zero;
                _muzzleFlashLight = lightGo.AddComponent<Light>();
                _muzzleFlashLight.type = LightType.Point;
                _muzzleFlashLight.color = new Color(1f, 0.72f, 0.28f, 1f);
                _muzzleFlashLight.intensity = _muzzleLightIntensity;
                _muzzleFlashLight.range = _muzzleLightRange;
                _muzzleFlashLight.shadows = LightShadows.None;
                _muzzleFlashLight.enabled = false;
            }

            if (_muzzleFlashLight != null)
            {
                _muzzleFlashLight.renderMode = LightRenderMode.ForcePixel;
                UniversalAdditionalLightData additionalLightData = _muzzleFlashLight.GetComponent<UniversalAdditionalLightData>();
                if (additionalLightData == null)
                {
                    additionalLightData = _muzzleFlashLight.gameObject.AddComponent<UniversalAdditionalLightData>();
                }

                additionalLightData.renderingLayers = (RenderingLayerMask)3u;
            }

            if (_muzzleFlashPrefab != null && _muzzleFlashInstance == null)
            {
                _muzzleFlashInstance = Instantiate(_muzzleFlashPrefab, _muzzlePoint);
                _muzzleFlashInstance.transform.localPosition = Vector3.zero;
                _muzzleFlashInstance.transform.localRotation = Quaternion.identity;
            }

            if (_muzzleFlashPrefab == null && _proceduralMuzzleFlash == null)
            {
                _proceduralMuzzleFlash = MuzzleFlashVisual.Create(_muzzlePoint);
            }
        }

        private void TriggerMuzzleFlash()
        {
            TriggerMuzzleFlash(transform.forward);
        }

        private void TriggerMuzzleFlash(Vector3 fireDirection)
        {
            if (_muzzlePoint == null)
            {
                ResolveMuzzlePointFallback();
            }

            if (_muzzleFlashLight == null || (_muzzleFlashPrefab == null && _proceduralMuzzleFlash == null))
            {
                EnsureMuzzleFlashSetup();
            }

            if (_muzzleFlashLight != null)
            {
                _muzzleLightPeakIntensity = Mathf.Max(_muzzleLightIntensity, 8.0f);
                _muzzleLightActiveDuration = Mathf.Max(_muzzleLightDuration, 0.06f);
                _muzzleFlashLight.intensity = _muzzleLightPeakIntensity;
                _muzzleFlashLight.range = Mathf.Max(_muzzleLightRange, 5.2f);
                _muzzleFlashLight.enabled = true;
                _muzzleLightTimer = _muzzleLightActiveDuration;
            }

            if (_muzzleFlashInstance != null)
            {
                _muzzleFlashInstance.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _muzzleFlashInstance.Play(true);
            }

            if (_proceduralMuzzleFlash != null)
            {
                _proceduralMuzzleFlash.Play(_muzzlePoint, fireDirection, Mathf.Max(_muzzleLightDuration, 0.065f));
            }
        }

        /// <summary>
        /// 供自动化测试覆盖音频参数与剪辑引用（可选参数传 null 时保留既有引用/值）。
        /// </summary>
        public void ConfigureAudioForTesting(
            AudioClip fireClip,
            AudioClip reloadClip = null,
            AudioClip emptyClip = null,
            float? fireMaxPlaybackDuration = null,
            int? fireAudioPoolSize = null,
            float? fireClipStartOffset = null,
            float? reloadClipStartOffset = null)
        {
            _fireClip = fireClip;
            if (reloadClip != null)
            {
                _reloadClip = reloadClip;
            }

            if (emptyClip != null)
            {
                _emptyClip = emptyClip;
            }

            if (fireMaxPlaybackDuration.HasValue)
            {
                _fireMaxPlaybackDuration = Mathf.Max(0f, fireMaxPlaybackDuration.Value);
            }

            if (fireAudioPoolSize.HasValue)
            {
                int newSize = Mathf.Clamp(fireAudioPoolSize.Value, 1, 16);
                if (newSize != _fireAudioPoolSize || (_fireAudioSources != null && _fireAudioSources.Length != newSize))
                {
                    _fireAudioPoolSize = newSize;
                    if (_fireAudioPoolRoot != null)
                    {
                        DestroyFireAudioPool();
                    }
                }
            }

            if (fireClipStartOffset.HasValue)
            {
                _fireClipStartOffset = Mathf.Max(0f, fireClipStartOffset.Value);
            }

            if (reloadClipStartOffset.HasValue)
            {
                _reloadClipStartOffset = Mathf.Max(0f, reloadClipStartOffset.Value);
            }
        }

        private void EnsureFireAudioPool()
        {
            int targetSize = Mathf.Clamp(_fireAudioPoolSize, 1, 16);
            if (_fireAudioPoolRoot != null &&
                _fireAudioSources != null &&
                _fireAudioSources.Length == targetSize)
            {
                return;
            }

            DestroyFireAudioPool();

            var poolGo = new GameObject("WeaponAudioPool");
            poolGo.transform.SetParent(transform, false);
            poolGo.transform.localPosition = Vector3.zero;
            poolGo.transform.localRotation = Quaternion.identity;
            _fireAudioPoolRoot = poolGo.transform;

            _fireAudioSources = new AudioSource[targetSize];
            _fireVoiceElapsed = new float[targetSize];
            _fireVoiceStartVolume = new float[targetSize];
            _fireVoiceActive = new bool[targetSize];
            _nextFireVoiceIndex = 0;

            for (int i = 0; i < targetSize; i++)
            {
                AudioSource source = poolGo.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.priority = 96;
                source.volume = _fireVolume;
                _fireAudioSources[i] = source;
            }
        }

        private void DestroyFireAudioPool()
        {
            if (_fireAudioSources != null)
            {
                for (int i = 0; i < _fireAudioSources.Length; i++)
                {
                    if (_fireAudioSources[i] != null)
                    {
                        _fireAudioSources[i].Stop();
                    }
                }
            }

            if (_fireAudioPoolRoot != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_fireAudioPoolRoot.gameObject);
                }
                else
                {
                    DestroyImmediate(_fireAudioPoolRoot.gameObject);
                }

                _fireAudioPoolRoot = null;
            }

            _fireAudioSources = null;
            _fireVoiceElapsed = null;
            _fireVoiceStartVolume = null;
            _fireVoiceActive = null;
            _nextFireVoiceIndex = 0;
        }

        private AudioSource EnsureReloadAudioSource()
        {
            if (_audioSource == null)
            {
                _audioSource = GetComponent<AudioSource>();
            }

            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.loop = false;
                _audioSource.spatialBlend = 0f;
                _audioSource.priority = 80;
            }

            return _audioSource;
        }

        private void PlayFireSfx()
        {
            if (_fireClip == null)
            {
                return;
            }

            EnsureFireAudioPool();
            if (_fireAudioSources == null || _fireAudioSources.Length == 0)
            {
                return;
            }

            int poolLength = _fireAudioSources.Length;
            int voiceIndex = SelectFireVoiceIndex(poolLength);
            AudioSource source = _fireAudioSources[voiceIndex];
            if (source == null)
            {
                return;
            }

            source.Stop();

            if (_fireClip.loadState == AudioDataLoadState.Unloaded)
            {
                _fireClip.LoadAudioData();
            }

            float minPitch = Mathf.Min(_firePitchMin, _firePitchMax);
            float maxPitch = Mathf.Max(_firePitchMin, _firePitchMax);

            float fireVol = _fireVolume * GameAudioSettings.SfxVolume;
            source.clip = _fireClip;
            source.loop = false;
            source.spatialBlend = 0f;
            source.priority = 96;
            source.volume = fireVol;
            source.pitch = UnityEngine.Random.Range(minPitch, maxPitch);
            source.time = (_fireClipStartOffset > 0f && _fireClip.length > _fireClipStartOffset + 0.05f)
                ? _fireClipStartOffset
                : 0f;
            source.Play();

            if (_audioPausedByTimeScale || Time.timeScale <= 0.0001f)
            {
                source.Pause();
                _audioPausedByTimeScale = true;
            }

            _fireVoiceActive[voiceIndex] = true;
            _fireVoiceElapsed[voiceIndex] = 0f;
            _fireVoiceStartVolume[voiceIndex] = fireVol;
            _nextFireVoiceIndex = (voiceIndex + 1) % poolLength;
        }

        private int SelectFireVoiceIndex(int poolLength)
        {
            for (int offset = 0; offset < poolLength; offset++)
            {
                int idx = (_nextFireVoiceIndex + offset) % poolLength;
                if (!_fireVoiceActive[idx] || (_fireAudioSources[idx] != null && !_fireAudioSources[idx].isPlaying && !_audioPausedByTimeScale))
                {
                    return idx;
                }
            }

            int oldestIdx = _nextFireVoiceIndex;
            float oldestElapsed = _fireVoiceElapsed[oldestIdx];
            for (int offset = 1; offset < poolLength; offset++)
            {
                int idx = (_nextFireVoiceIndex + offset) % poolLength;
                if (_fireVoiceElapsed[idx] > oldestElapsed)
                {
                    oldestElapsed = _fireVoiceElapsed[idx];
                    oldestIdx = idx;
                }
            }

            return oldestIdx;
        }

        private void PlayReloadSfx()
        {
            if (_reloadClip == null)
            {
                return;
            }

            AudioSource source = EnsureReloadAudioSource();
            if (source == null)
            {
                return;
            }

            source.Stop();

            if (_reloadClip.loadState == AudioDataLoadState.Unloaded)
            {
                _reloadClip.LoadAudioData();
            }

            float minPitch = Mathf.Min(_reloadPitchMin, _reloadPitchMax);
            float maxPitch = Mathf.Max(_reloadPitchMin, _reloadPitchMax);

            source.clip = _reloadClip;
            source.loop = false;
            source.spatialBlend = 0f;
            source.priority = 80;
            source.volume = _reloadVolume * GameAudioSettings.SfxVolume;
            source.pitch = UnityEngine.Random.Range(minPitch, maxPitch);
            source.time = (_reloadClipStartOffset > 0f && _reloadClip.length > _reloadClipStartOffset + 0.05f)
                ? _reloadClipStartOffset
                : 0f;
            source.Play();

            _isPlayingReloadAudio = true;

            if (_audioPausedByTimeScale || Time.timeScale <= 0.0001f)
            {
                source.Pause();
                _audioPausedByTimeScale = true;
            }
        }

        private void StopReloadSfx()
        {
            _isPlayingReloadAudio = false;
            if (_audioSource != null)
            {
                _audioSource.Stop();
                if (_audioSource.clip == _reloadClip)
                {
                    _audioSource.clip = null;
                }
            }
        }

        private void PlayEmptySfx()
        {
            if (_emptyClip == null)
            {
                return;
            }

            AudioSource source = EnsureReloadAudioSource();
            if (source == null)
            {
                return;
            }

            if (_emptyClip.loadState == AudioDataLoadState.Unloaded)
            {
                _emptyClip.LoadAudioData();
            }

            source.spatialBlend = 0f;
            source.volume = 1f;
            source.pitch = 1f;
            source.PlayOneShot(_emptyClip, _emptyVolume * GameAudioSettings.SfxVolume);
        }

        private void UpdateWeaponAudio()
        {
            bool shouldPause = Time.timeScale <= 0.0001f;
            if (shouldPause)
            {
                if (!_audioPausedByTimeScale)
                {
                    _audioPausedByTimeScale = true;
                    PauseAllWeaponAudio();
                }

                return;
            }

            if (_audioPausedByTimeScale)
            {
                _audioPausedByTimeScale = false;
                UnPauseAllWeaponAudio();
            }

            if (_isPlayingReloadAudio)
            {
                if (_audioSource == null || !_audioSource.isPlaying)
                {
                    _isPlayingReloadAudio = false;
                }
            }

            if (_fireAudioSources == null || _fireVoiceActive == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            float maxDuration = _fireMaxPlaybackDuration;
            float fadeDuration = maxDuration > 0f ? Mathf.Clamp(_fireTailFadeOutDuration, 0f, maxDuration) : 0f;
            float fadeStart = maxDuration - fadeDuration;

            for (int i = 0; i < _fireAudioSources.Length; i++)
            {
                if (!_fireVoiceActive[i])
                {
                    continue;
                }

                AudioSource source = _fireAudioSources[i];
                if (source == null || !source.isPlaying)
                {
                    if (source != null)
                    {
                        source.Stop();
                        source.volume = _fireVolume;
                    }

                    _fireVoiceActive[i] = false;
                    _fireVoiceElapsed[i] = 0f;
                    continue;
                }

                float elapsed = _fireVoiceElapsed[i] + dt;
                _fireVoiceElapsed[i] = elapsed;

                if (maxDuration > 0f)
                {
                    if (elapsed >= maxDuration)
                    {
                        source.Stop();
                        source.volume = _fireVolume;
                        _fireVoiceActive[i] = false;
                        _fireVoiceElapsed[i] = 0f;
                        continue;
                    }

                    if (fadeDuration > 0f && elapsed > fadeStart)
                    {
                        float t = Mathf.Clamp01((elapsed - fadeStart) / fadeDuration);
                        source.volume = _fireVoiceStartVolume[i] * (1f - t);
                    }
                }
            }
        }

        private void PauseAllWeaponAudio()
        {
            if (_isPlayingReloadAudio && _audioSource != null && _audioSource.isPlaying)
            {
                _audioSource.Pause();
            }

            if (_fireAudioSources == null || _fireVoiceActive == null)
            {
                return;
            }

            for (int i = 0; i < _fireAudioSources.Length; i++)
            {
                if (_fireVoiceActive[i] && _fireAudioSources[i] != null && _fireAudioSources[i].isPlaying)
                {
                    _fireAudioSources[i].Pause();
                }
            }
        }

        private void UnPauseAllWeaponAudio()
        {
            if (_isPlayingReloadAudio && _audioSource != null)
            {
                _audioSource.UnPause();
            }

            if (_fireAudioSources == null || _fireVoiceActive == null)
            {
                return;
            }

            for (int i = 0; i < _fireAudioSources.Length; i++)
            {
                if (_fireVoiceActive[i] && _fireAudioSources[i] != null)
                {
                    _fireAudioSources[i].UnPause();
                }
            }
        }

        private void StopAllWeaponAudio()
        {
            StopReloadSfx();

            if (_fireAudioSources == null || _fireVoiceActive == null)
            {
                return;
            }

            for (int i = 0; i < _fireAudioSources.Length; i++)
            {
                _fireVoiceActive[i] = false;
                if (_fireVoiceElapsed != null)
                {
                    _fireVoiceElapsed[i] = 0f;
                }

                if (_fireAudioSources[i] != null)
                {
                    _fireAudioSources[i].Stop();
                    _fireAudioSources[i].volume = _fireVolume;
                }
            }
        }
    }
}
