using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家局内肉鸽升级状态组件：缓存基础属性快照、维护词条叠加层数并重算写回武器/角色/生命组件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerUpgradeState : MonoBehaviour
    {
        private const float MinFireInterval = 0.07f;
        private const float MinReloadDuration = 0.45f;
        private const float MaxMoveSpeed = 8.5f;
        private const float MultishotSpreadPerExtraBullet = 8f;

        [Header("关联组件（留空时自动获取）")]
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private PlayerExperience _playerExperience;
        [SerializeField] private PistolWeapon _pistolWeapon;

        // 仅使用 int 键，避免热更枚举作为泛型参数触发 HybridCLR AOT 补充问题。
        private readonly Dictionary<int, int> _stackCounts = new Dictionary<int, int>(16);

        private bool _snapshotCaptured;
        private int _baseMagazineSize = 12;
        private float _baseDamage = 25f;
        private float _baseFireInterval = 0.22f;
        private float _baseReloadDuration = 1.667f;
        private int _basePierceCount;
        private int _baseMultishotCount = 1;
        private float _baseMultishotSpread;
        private float _baseMoveSpeed = 5.5f;
        private float _baseMaxHealth = 100f;

        private void Awake()
        {
            EnsureInitialized();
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
            if (pistolWeapon != null) _pistolWeapon = pistolWeapon;

            if (_playerController == null) _playerController = GetComponent<PlayerController>();
            if (_playerHealth == null) _playerHealth = GetComponent<PlayerHealth>();
            if (_playerExperience == null) _playerExperience = GetComponent<PlayerExperience>();
            if (_pistolWeapon == null) _pistolWeapon = GetComponent<PistolWeapon>();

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
                        _playerHealth.Heal(_playerHealth.MaxHealth * def.MagnitudePerStack);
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
                    ApplyWeaponDerivedStats();
                    break;

                case UpgradeId.LightFootwork:
                    ApplyMoveSpeedStat();
                    break;
            }

            return true;
        }

        /// <summary>
        /// 清空所有局内词条并按基础快照还原属性。
        /// </summary>
        public void ResetUpgrades()
        {
            EnsureInitialized();
            _stackCounts.Clear();

            ApplyMagazineStat(refillDelta: false);
            ApplyMaxHealthStat(adjustCurrentHealth: false);
            ApplyWeaponDerivedStats();
            ApplyMoveSpeedStat();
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
        }

        private void ApplyMoveSpeedStat()
        {
            if (_playerController == null)
            {
                return;
            }

            int speedStacks = GetStackCount(UpgradeId.LightFootwork);
            float targetSpeed = Mathf.Min(MaxMoveSpeed, _baseMoveSpeed * (1f + speedStacks * 0.10f));
            _playerController.SetMoveSpeed(targetSpeed);
        }
    }
}
