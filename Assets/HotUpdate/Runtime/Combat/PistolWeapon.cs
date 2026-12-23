using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 手枪武器系统：管理开火冷却、弹匣/备弹、自动与手动换弹、内建枪口闪光与子弹对象池。
    /// </summary>
    public sealed class PistolWeapon : MonoBehaviour
    {
        private static readonly int ShootHash = Animator.StringToHash("Shoot");
        private static readonly int ReloadHash = Animator.StringToHash("Reload");

        [Header("基础引用")]
        [SerializeField] private Transform _muzzlePoint;
        [SerializeField] private Animator _animator;

        [Header("弹药与射速")]
        [SerializeField] private int _magazineSize = 12;
        [SerializeField] private int _startingReserveAmmo = 72;
        [SerializeField] private bool _infiniteReserveAmmo = true;
        [SerializeField] private float _fireInterval = 0.22f;
        [SerializeField] private float _reloadDuration = 1.667f;
        [SerializeField] private float _autoReloadDelay = 0.12f;

        [Header("弹道与伤害")]
        [SerializeField] private float _bulletSpeed = 55f;
        [SerializeField] private float _maxRange = 45f;
        [SerializeField] private float _damage = 25f;
        [SerializeField] private LayerMask _hitLayerMask = ~0;
        [SerializeField] private BulletProjectile _bulletPrefab;

        [Header("枪口闪光与扩展挂载点")]
        [SerializeField] private ParticleSystem _muzzleFlashPrefab;
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip _fireClip;
        [SerializeField] private AudioClip _reloadClip;
        [SerializeField] private AudioClip _emptyClip;
        [SerializeField] private float _muzzleLightIntensity = 3.5f;
        [SerializeField] private float _muzzleLightRange = 4.5f;
        [SerializeField] private float _muzzleLightDuration = 0.045f;

        private readonly Stack<BulletProjectile> _bulletPool = new Stack<BulletProjectile>(16);
        private Transform _poolContainer;
        private Light _muzzleFlashLight;
        private ParticleSystem _muzzleFlashInstance;
        private float _muzzleLightTimer;

        private int _currentAmmo;
        private int _reserveAmmo;
        private bool _combatEnabled = true;
        private bool _isReloading;
        private float _nextFireTime;
        private float _reloadTimer;
        private bool _autoReloadPending;
        private float _autoReloadTimer;
        private float _nextEmptyClickTime;

        private Action<BulletProjectile> _releaseBulletAction;
        private Action<RaycastHit, float> _bulletHitAction;

        /// <summary>当前弹匣剩余子弹数。</summary>
        public int CurrentAmmo => _currentAmmo;

        /// <summary>弹匣容量。</summary>
        public int MagazineSize => _magazineSize;

        /// <summary>当前备弹数量。</summary>
        public int ReserveAmmo => _reserveAmmo;

        /// <summary>是否正在换弹。</summary>
        public bool IsReloading => _isReloading;

        /// <summary>当前时刻是否允许发射。</summary>
        public bool CanFire => _combatEnabled && !_isReloading && Time.time >= _nextFireTime && _currentAmmo > 0;

        /// <summary>枪口世界高度（用于鼠标瞄准平面计算）。</summary>
        public float MuzzleHeight => _muzzlePoint != null ? _muzzlePoint.position.y : transform.position.y + 1.35f;

        /// <summary>枪口变换引用。</summary>
        public Transform MuzzlePoint => _muzzlePoint;

        public event Action OnFired;
        public event Action OnReloadStarted;
        public event Action OnReloadCompleted;
        public event Action<int, int> OnAmmoChanged;
        public event Action<RaycastHit, float> OnBulletHit;

        private void Awake()
        {
            _releaseBulletAction = ReturnBulletToPool;
            _bulletHitAction = HandleBulletHit;

            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
                if (_animator == null)
                {
                    _animator = GetComponentInChildren<Animator>();
                }
            }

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
            float dt = Time.deltaTime;

            if (_muzzleLightTimer > 0f)
            {
                _muzzleLightTimer -= dt;
                if (_muzzleLightTimer <= 0f && _muzzleFlashLight != null)
                {
                    _muzzleFlashLight.enabled = false;
                }
            }

            if (!_combatEnabled)
            {
                return;
            }

            if (_isReloading)
            {
                _reloadTimer -= dt;
                if (_reloadTimer <= 0f)
                {
                    CompleteReload();
                }

                return;
            }

            if (_autoReloadPending)
            {
                _autoReloadTimer -= dt;
                if (_autoReloadTimer <= 0f)
                {
                    _autoReloadPending = false;
                    TryStartReload();
                }
            }
        }

        private void OnDestroy()
        {
            if (_poolContainer != null)
            {
                Destroy(_poolContainer.gameObject);
                _poolContainer = null;
            }

            _bulletPool.Clear();
        }

        /// <summary>
        /// 启用或禁用武器战斗能力（禁用时自动取消换弹与自动换弹）。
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
                if (Time.time >= _nextEmptyClickTime)
                {
                    _nextEmptyClickTime = Time.time + _fireInterval;
                    PlayClip(_emptyClip);
                }

                if (!_autoReloadPending && CanStartReload())
                {
                    _autoReloadPending = true;
                    _autoReloadTimer = _autoReloadDelay;
                }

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

            SpawnAndLaunchBullet(muzzlePos, fireDirection);

            _currentAmmo--;
            _nextFireTime = Time.time + _fireInterval;

            TriggerMuzzleFlash();
            PlayClip(_fireClip);

            if (_animator != null)
            {
                _animator.ResetTrigger(ShootHash);
                _animator.SetTrigger(ShootHash);
            }

            OnFired?.Invoke();
            OnAmmoChanged?.Invoke(_currentAmmo, _reserveAmmo);

            if (_currentAmmo <= 0 && CanStartReload())
            {
                _autoReloadPending = true;
                _autoReloadTimer = _autoReloadDelay;
            }

            return true;
        }

        /// <summary>
        /// 尝试开始换弹。
        /// </summary>
        public bool TryStartReload()
        {
            if (!CanStartReload())
            {
                return false;
            }

            _autoReloadPending = false;
            _isReloading = true;
            _reloadTimer = Mathf.Max(0.05f, _reloadDuration);

            if (_animator != null)
            {
                _animator.ResetTrigger(ReloadHash);
                _animator.SetTrigger(ReloadHash);
            }

            PlayClip(_reloadClip);
            OnReloadStarted?.Invoke();
            return true;
        }

        /// <summary>
        /// 取消当前换弹与待执行的自动换弹。
        /// </summary>
        public void CancelReload()
        {
            _autoReloadPending = false;
            _autoReloadTimer = 0f;
            if (!_isReloading)
            {
                return;
            }

            _isReloading = false;
            _reloadTimer = 0f;
            if (_animator != null)
            {
                _animator.ResetTrigger(ReloadHash);
            }
        }

        private bool CanStartReload()
        {
            if (!_combatEnabled || _isReloading || _currentAmmo >= _magazineSize)
            {
                return false;
            }

            return _infiniteReserveAmmo || _reserveAmmo > 0;
        }

        private void CompleteReload()
        {
            _isReloading = false;
            _reloadTimer = 0f;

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

        private void SpawnAndLaunchBullet(Vector3 origin, Vector3 direction)
        {
            EnsurePoolContainer();

            BulletProjectile bullet = _bulletPool.Count > 0 ? _bulletPool.Pop() : CreateBulletInstance();
            bullet.SetIgnoredRoot(transform.root);
            bullet.Launch(
                origin,
                direction,
                _bulletSpeed,
                _maxRange,
                _damage,
                _hitLayerMask,
                _releaseBulletAction,
                _bulletHitAction);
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

            if (_muzzleFlashPrefab != null && _muzzleFlashInstance == null)
            {
                _muzzleFlashInstance = Instantiate(_muzzleFlashPrefab, _muzzlePoint);
                _muzzleFlashInstance.transform.localPosition = Vector3.zero;
                _muzzleFlashInstance.transform.localRotation = Quaternion.identity;
            }
        }

        private void TriggerMuzzleFlash()
        {
            if (_muzzleFlashLight != null)
            {
                _muzzleFlashLight.intensity = _muzzleLightIntensity;
                _muzzleFlashLight.range = _muzzleLightRange;
                _muzzleFlashLight.enabled = true;
                _muzzleLightTimer = _muzzleLightDuration;
            }

            if (_muzzleFlashInstance != null)
            {
                _muzzleFlashInstance.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _muzzleFlashInstance.Play(true);
            }
        }

        private void PlayClip(AudioClip clip)
        {
            if (_audioSource != null && clip != null)
            {
                _audioSource.PlayOneShot(clip);
            }
        }
    }
}
