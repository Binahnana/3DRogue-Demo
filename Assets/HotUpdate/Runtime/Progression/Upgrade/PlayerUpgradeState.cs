using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家局内肉鸽升级状态组件：缓存基础属性快照、维护词条叠加层数、驱动 4 套双词条觉醒效果并重算写回组件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerUpgradeState : MonoBehaviour
    {
        private const float MinFireInterval = 0.07f;
        private const float MinReloadDuration = 0.45f;
        private const float MaxMoveSpeed = 8.5f;
        private const float MultishotSpreadPerExtraBullet = 8f;

        private const int VampiricKillsThreshold = 6;
        private const float VampiricHealPerStack = 8f;

        // 觉醒词条参数
        private const float BulletStormDuration = 1.5f;
        private const float BulletStormFireRateMultiplier = 1.30f;
        private const float IronCounterDamageReduction = 0.40f;
        private const float IronCounterRadius = 4.5f;
        private const float IronCounterDamage = 35f;
        private const float TacticalSlideDuration = 0.80f;
        private const float TacticalSlideSpeedMultiplier = 1.45f;
        private const float TacticalSlideInvulnDuration = 0.40f;
        private const float BloodOverdriveMaxBonus = 0.50f;
        private const float BloodOverdrivePerOverflowHp = 0.02f;

        [Header("关联组件（留空时自动获取）")]
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private PlayerExperience _playerExperience;
        [SerializeField] private PistolWeapon _pistolWeapon;
        [SerializeField] private EnemySpawner _enemySpawner;

        // 仅使用 int 键，避免热更枚举作为泛型参数触发 HybridCLR AOT 补充问题。
        private readonly Dictionary<int, int> _stackCounts = new Dictionary<int, int>(24);
        private readonly Collider[] _shockwaveBuffer = new Collider[32];

        private int _killsSinceLastHeal;
        private bool _enemySpawnerSubscribed;
        private bool _weaponSubscribed;

        // 觉醒运行时状态
        private bool _bulletStormRefundedThisShot;
        private float _bulletStormTimer;
        private float _tacticalSlideTimer;
        private float _bloodOverdriveBonus;

        private bool _snapshotCaptured;
        private int _baseMagazineSize = 12;
        private float _baseDamage = 34f;
        private float _baseFireInterval = 0.22f;
        private float _baseReloadDuration = 1.467f;
        private int _basePierceCount;
        private int _baseMultishotCount = 1;
        private float _baseMultishotSpread;
        private float _baseMoveSpeed = 5.5f;
        private float _baseMaxHealth = 100f;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_bulletStormTimer > 0f)
            {
                _bulletStormTimer -= dt;
                if (_bulletStormTimer <= 0f)
                {
                    _bulletStormTimer = 0f;
                    _pistolWeapon?.SetBonusFireRateMultiplier(1f);
                }
            }

            if (_tacticalSlideTimer > 0f)
            {
                _tacticalSlideTimer -= dt;
                if (_tacticalSlideTimer <= 0f)
                {
                    _tacticalSlideTimer = 0f;
                    ApplyMoveSpeedStat();
                }
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEnemySpawner();
            UnsubscribeWeaponEvents();
        }

        /// <summary>
        /// 幂等绑定组件并捕获基础属性快照。
        /// </summary>
        public void EnsureInitialized(
            PlayerController playerController = null,
            PlayerHealth playerHealth = null,
            PlayerExperience playerExperience = null,
            PistolWeapon pistolWeapon = null)
        {
            if (playerController != null) _playerController = playerController;
            if (playerHealth != null) _playerHealth = playerHealth;
            if (playerExperience != null) _playerExperience = playerExperience;
            if (pistolWeapon != null && _pistolWeapon != pistolWeapon)
            {
                UnsubscribeWeaponEvents();
                _pistolWeapon = pistolWeapon;
            }

            if (_playerController == null) _playerController = GetComponent<PlayerController>();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth>();
            if (_playerExperience == null) _playerExperience = GetComponent<PlayerExperience>();
            if (_pistolWeapon == null) _pistolWeapon = GetComponent<PistolWeapon>();

            SubscribeWeaponEvents();

            if (_snapshotCaptured)
            {
                return;
            }

            _snapshotCaptured = true;

            if (_pistolWeapon != null)
            {
                _baseMagazineSize = _pistolWeapon.MagazineSize;
                _baseDamage = _pistolWeapon.Damage;
                _baseFireInterval = _pistolWeapon.FireInterval;
                _baseReloadDuration = _pistolWeapon.ReloadDuration;
                _basePierceCount = _pistolWeapon.BulletPierceCount;
                _baseMultishotCount = _pistolWeapon.MultishotCount;
                _baseMultishotSpread = _pistolWeapon.MultishotSpreadAngle;
            }

            if (_playerController != null)
            {
                _baseMoveSpeed = _playerController.CurrentMoveSpeed;
            }

            if (_playerHealth != null)
            {
                _playerHealth.EnsureInitialized();
                _baseMaxHealth = _playerHealth.MaxHealth;
            }
        }

        /// <summary>获取指定词条当前已叠加层数。</summary>
        public int GetStackCount(int upgradeId)
        {
            return _stackCounts.TryGetValue(upgradeId, out int count) ? count : 0;
        }

        /// <summary>
        /// 应用一次指定词条升级并立即刷新受影响属性。
        /// </summary>
        public bool ApplyUpgrade(int upgradeId)
        {
            EnsureInitialized();

            UpgradeDefinition def = DefaultUpgradeTable.FindById(upgradeId);
            if (def == null)
            {
                Debug.LogWarning($"[PlayerUpgradeState] 未找到词条定义 Id={upgradeId}");
                return false;
            }

            int currentStack = GetStackCount(upgradeId);
            if (def.MaxStacks > 0 && currentStack >= def.MaxStacks)
            {
                return false;
            }

            int newStack = currentStack + 1;
            _stackCounts[upgradeId] = newStack;

            switch (upgradeId)
            {
                case UpgradeId.FieldBandage:
                    if (_playerHealth != null)
                    {
                        float requested = _playerHealth.MaxHealth * def.MagnitudePerStack;
                        float healed = _playerHealth.Heal(requested);
                        TryAccumulateBloodOverdrive(requested - healed);
                    }
                    break;

                case UpgradeId.CombatAnalysis:
                    if (_playerExperience != null)
                    {
                        _playerExperience.AddExpGainBonus(def.MagnitudePerStack);
                    }
                    break;

                case UpgradeId.ExpandedMagazine:
                    ApplyMagazineStat(refillDelta: true);
                    break;

                case UpgradeId.TacticalVest:
                    ApplyMaxHealthStat(adjustCurrentHealth: true);
                    break;

                case UpgradeId.HighExplosiveAmmo:
                case UpgradeId.RapidTrigger:
                case UpgradeId.QuickReload:
                case UpgradeId.PiercingRounds:
                case UpgradeId.FanMultishot:
                case UpgradeId.EliteHunter:
                    ApplyWeaponDerivedStats();
                    break;

                case UpgradeId.LightFootwork:
                    ApplyMoveSpeedStat();
                    break;

                case UpgradeId.SteadfastReload:
                    ApplyPlayerDerivedStats();
                    break;

                case UpgradeId.VampiricHarvest:
                case UpgradeId.KillRefillAmmo:
                case UpgradeId.BulletStorm:
                    EnsureEnemySpawnerSubscribed();
                    break;

                case UpgradeId.IronCounter:
                case UpgradeId.TacticalSlide:
                case UpgradeId.BloodOverdrive:
                    SubscribeWeaponEvents();
                    break;
            }

            return true;
        }

        /// <summary>
        /// 绑定敌人刷怪器以监听击杀事件（供嗜血回收、击杀续弹与弹幕风暴使用）。
        /// </summary>
        public void BindEnemySpawner(EnemySpawner spawner)
        {
            if (_enemySpawner == spawner && _enemySpawnerSubscribed)
            {
                return;
            }

            UnsubscribeEnemySpawner();
            _enemySpawner = spawner;
            EnsureEnemySpawnerSubscribed();
        }

        /// <summary>
        /// 清空所有局内词条并按基础快照还原属性。
        /// </summary>
        public void ResetUpgrades()
        {
            EnsureInitialized();
            _stackCounts.Clear();
            _killsSinceLastHeal = 0;
            _bulletStormRefundedThisShot = false;
            _bulletStormTimer = 0f;
            _tacticalSlideTimer = 0f;
            _bloodOverdriveBonus = 0f;

            if (_pistolWeapon != null)
            {
                _pistolWeapon.SetBonusDamageMultiplier(1f);
                _pistolWeapon.SetBonusFireRateMultiplier(1f);
            }

            if (_playerHealth != null)
            {
                _playerHealth.SetDamageReduction(0f);
            }

            ApplyMagazineStat(refillDelta: false);
            ApplyMaxHealthStat(adjustCurrentHealth: false);
            ApplyWeaponDerivedStats();
            ApplyMoveSpeedStat();
            ApplyPlayerDerivedStats();
        }

        private void EnsureEnemySpawnerSubscribed()
        {
            if (_enemySpawner == null)
            {
                _enemySpawner = FindFirstObjectByType<EnemySpawner>();
            }

            if (_enemySpawner != null && !_enemySpawnerSubscribed)
            {
                _enemySpawner.OnEnemyKilled -= HandleEnemyKilled;
                _enemySpawner.OnEnemyKilled += HandleEnemyKilled;
                _enemySpawnerSubscribed = true;
            }
        }

        private void UnsubscribeEnemySpawner()
        {
            if (_enemySpawner != null && _enemySpawnerSubscribed)
            {
                _enemySpawner.OnEnemyKilled -= HandleEnemyKilled;
            }

            _enemySpawnerSubscribed = false;
        }

        private void SubscribeWeaponEvents()
        {
            if (_pistolWeapon == null || _weaponSubscribed)
            {
                return;
            }

            _pistolWeapon.OnFired += HandleWeaponFired;
            _pistolWeapon.OnReloadStarted += HandleReloadStarted;
            _pistolWeapon.OnReloadCompleted += HandleReloadCompleted;
            _pistolWeapon.OnReloadCanceled += HandleReloadCanceled;
            _weaponSubscribed = true;
        }

        private void UnsubscribeWeaponEvents()
        {
            if (_pistolWeapon != null && _weaponSubscribed)
            {
                _pistolWeapon.OnFired -= HandleWeaponFired;
                _pistolWeapon.OnReloadStarted -= HandleReloadStarted;
                _pistolWeapon.OnReloadCompleted -= HandleReloadCompleted;
                _pistolWeapon.OnReloadCanceled -= HandleReloadCanceled;
            }

            _weaponSubscribed = false;
        }

        private void HandleWeaponFired()
        {
            _bulletStormRefundedThisShot = false;
        }

        private void HandleReloadStarted()
        {
            if (GetStackCount(UpgradeId.IronCounter) > 0 && _playerHealth != null)
            {
                _playerHealth.SetDamageReduction(IronCounterDamageReduction);
            }

            if (GetStackCount(UpgradeId.TacticalSlide) > 0)
            {
                _tacticalSlideTimer = TacticalSlideDuration;
                ApplyMoveSpeedStat();
                _playerHealth?.GrantTemporaryInvulnerability(TacticalSlideInvulnDuration);
            }
        }

        private void HandleReloadCompleted()
        {
            if (GetStackCount(UpgradeId.IronCounter) > 0)
            {
                _playerHealth?.SetDamageReduction(0f);
                TriggerIronCounterShockwave();
            }

            if (_bloodOverdriveBonus > 0f)
            {
                _bloodOverdriveBonus = 0f;
                _pistolWeapon?.SetBonusDamageMultiplier(1f);
            }
        }

        private void HandleReloadCanceled()
        {
            if (GetStackCount(UpgradeId.IronCounter) > 0)
            {
                _playerHealth?.SetDamageReduction(0f);
            }
        }

        private void HandleEnemyKilled(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition)
        {
            int refillStacks = GetStackCount(UpgradeId.KillRefillAmmo);
            if (refillStacks > 0 && _pistolWeapon != null)
            {
                _pistolWeapon.RefillAmmo(refillStacks);
            }

            if (GetStackCount(UpgradeId.BulletStorm) > 0 && _pistolWeapon != null)
            {
                if (!_bulletStormRefundedThisShot)
                {
                    _bulletStormRefundedThisShot = true;
                    _pistolWeapon.RefillAmmo(1);
                }

                _bulletStormTimer = BulletStormDuration;
                _pistolWeapon.SetBonusFireRateMultiplier(BulletStormFireRateMultiplier);
            }

            int vampiricStacks = GetStackCount(UpgradeId.VampiricHarvest);
            if (vampiricStacks > 0 && _playerHealth != null && _playerHealth.IsAlive)
            {
                _killsSinceLastHeal++;
                if (_killsSinceLastHeal >= VampiricKillsThreshold)
                {
                    _killsSinceLastHeal -= VampiricKillsThreshold;
                    float requested = VampiricHealPerStack * vampiricStacks;
                    float healed = _playerHealth.Heal(requested);
                    TryAccumulateBloodOverdrive(requested - healed);
                }
            }
        }

        private void TryAccumulateBloodOverdrive(float overflowHeal)
        {
            if (overflowHeal <= 0.01f || GetStackCount(UpgradeId.BloodOverdrive) <= 0 || _pistolWeapon == null)
            {
                return;
            }

            _bloodOverdriveBonus = Mathf.Min(BloodOverdriveMaxBonus, _bloodOverdriveBonus + overflowHeal * BloodOverdrivePerOverflowHp);
            _pistolWeapon.SetBonusDamageMultiplier(1f + _bloodOverdriveBonus);
        }

        private void TriggerIronCounterShockwave()
        {
            Vector3 center = transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(center, IronCounterRadius, _shockwaveBuffer, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _shockwaveBuffer[i];
                _shockwaveBuffer[i] = null;
                if (col == null || (selfRoot != null && col.transform.IsChildOf(selfRoot)))
                {
                    continue;
                }

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || !damageable.IsAlive)
                {
                    continue;
                }

                Vector3 hitPoint = col.ClosestPoint(center);
                Vector3 dir = hitPoint - center;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;

                var info = new DamageInfo(
                    IronCounterDamage,
                    hitPoint,
                    dir,
                    -dir,
                    selfRoot != null ? selfRoot.gameObject : gameObject);
                damageable.TakeDamage(in info);
            }
        }

        private void ApplyPlayerDerivedStats()
        {
            if (_playerController == null)
            {
                return;
            }

            bool immune = GetStackCount(UpgradeId.SteadfastReload) > 0;
            _playerController.SetReloadInterruptImmune(immune);
        }

        private void ApplyMagazineStat(bool refillDelta)
        {
            if (_pistolWeapon == null)
            {
                return;
            }

            int stacks = GetStackCount(UpgradeId.ExpandedMagazine);
            int targetSize = _baseMagazineSize + stacks * 4;
            _pistolWeapon.SetMagazineSize(targetSize, refillDelta);
        }

        private void ApplyMaxHealthStat(bool adjustCurrentHealth)
        {
            if (_playerHealth == null)
            {
                return;
            }

            int stacks = GetStackCount(UpgradeId.TacticalVest);
            float targetMax = _baseMaxHealth + stacks * 25f;
            _playerHealth.SetMaxHealth(targetMax, adjustCurrentHealth);
        }

        private void ApplyWeaponDerivedStats()
        {
            if (_pistolWeapon == null)
            {
                return;
            }

            int dmgStacks = GetStackCount(UpgradeId.HighExplosiveAmmo);
            float damage = _baseDamage * (1f + dmgStacks * 0.20f);
            _pistolWeapon.SetDamage(damage);

            int fireRateStacks = GetStackCount(UpgradeId.RapidTrigger);
            float fireInterval = Mathf.Max(MinFireInterval, _baseFireInterval * Mathf.Pow(0.88f, fireRateStacks));
            _pistolWeapon.SetFireInterval(fireInterval);

            int reloadStacks = GetStackCount(UpgradeId.QuickReload);
            float reloadDuration = Mathf.Max(MinReloadDuration, _baseReloadDuration * Mathf.Pow(0.85f, reloadStacks));
            _pistolWeapon.SetReloadDuration(reloadDuration);

            int pierceStacks = GetStackCount(UpgradeId.PiercingRounds);
            _pistolWeapon.SetBulletPierce(_basePierceCount + pierceStacks);

            int multiStacks = GetStackCount(UpgradeId.FanMultishot);
            int totalProjectiles = _baseMultishotCount + multiStacks;
            float spreadAngle = totalProjectiles > 1
                ? Mathf.Max(_baseMultishotSpread, (totalProjectiles - 1) * MultishotSpreadPerExtraBullet)
                : 0f;
            _pistolWeapon.SetMultishot(totalProjectiles, spreadAngle);

            int eliteStacks = GetStackCount(UpgradeId.EliteHunter);
            _pistolWeapon.SetEliteDamageMultiplier(1f + eliteStacks * 0.30f);
        }

        private void ApplyMoveSpeedStat()
        {
            if (_playerController == null)
            {
                return;
            }

            int speedStacks = GetStackCount(UpgradeId.LightFootwork);
            float baseTarget = Mathf.Min(MaxMoveSpeed, _baseMoveSpeed * (1f + speedStacks * 0.10f));
            float targetSpeed = _tacticalSlideTimer > 0f ? baseTarget * TacticalSlideSpeedMultiplier : baseTarget;
            _playerController.SetMoveSpeed(targetSpeed);
        }
    }
}
