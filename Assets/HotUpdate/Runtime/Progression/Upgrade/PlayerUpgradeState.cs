using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家局内肉鸽升级状态组件：缓存基础属性快照、维护词条叠加层数、
    /// 驱动 DoT（灼烧/剧毒）、风险收益词条与 9 套双词条觉醒效果并重算写回组件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerUpgradeState : MonoBehaviour
    {
        private const float MinFireInterval = 0.07f;
        private const float MinReloadDuration = 0.45f;
        private const float MaxMoveSpeed = 9.0f;
        private const float MinMaxHealth = 40f;
        private const float MultishotSpreadPerExtraBullet = 8f;

        private const int VampiricKillsThreshold = 6;
        private const float VampiricHealPerStack = 8f;

        // 元素 DoT 与进阶参数
        private const float BurnDpsPerStack = 12f;
        private const float BurnDuration = 3.0f;
        private const float PoisonDpsPerStack = 9f;
        private const float PoisonDuration = 4.0f;
        private const float ExecutionerHealthThreshold = 0.35f;
        private const float ExecutionerBonusPerStack = 0.35f;
        private const float QuickStepsDuration = 2.0f;
        private const float QuickStepsBonusPerStack = 0.15f;

        // 风险收益参数
        private const float GlassCannonDamageBonusPerStack = 0.40f;
        private const float GlassCannonMaxHealthPenaltyPerStack = 0.15f;
        private const float HeavyBarrelDamageBonusPerStack = 0.35f;
        private const float HeavyBarrelFireIntervalPenaltyPerStack = 0.15f;
        private const float RecklessLoaderReloadFactor = 0.70f;
        private const float RecklessLoaderDamageTakenPerStack = 0.25f;
        private const float BloodPactDamageBonus = 0.55f;
        private const float BloodPactFireIntervalFactor = 0.67f;
        private const float BloodPactHealthCostRatio = 0.06f;
        private const float BloodPactMinKeepRatio = 0.10f;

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
        private const float ThermalDetonationRadius = 4.0f;
        private const float ThermalDetonationDamage = 45f;
        private const float ToxicPlagueRadius = 4.5f;
        private const float ToxicPlagueDamageBonus = 0.25f;
        private const float ElementalFusionBurstDamage = 18f;
        private const float BerserkerMaxDamageBonus = 0.60f;
        private const float BerserkerKillHeal = 6f;
        private const float HollowPointSlowPerStack = 0.25f;
        private const float HollowPointSlowDuration = 2.5f;
        private const float BoneShatterSlowBonusDamage = 0.30f;
        private const float BoneShatterExecThreshold = 0.50f;
        private const float BoneShatterSpreadRadius = 3.5f;

        // 金色传说词条参数
        private const float ApexDamageBonus = 0.45f;
        private const int ApexPierceBonus = 2;
        private const int ApexMagazineBonus = 6;
        private const float ApexFireIntervalFactor = 0.80f;
        private const float SupernovaRadius = 3.8f;
        private const float SupernovaDamage = 55f;
        private const float ReaperKillHeal = 5f;
        private const int ReaperKillRefill = 2;
        private const float ReaperDamageReduction = 0.15f;
        private const float AegisShieldRatio = 0.30f;
        private const float AegisInvulnDuration = 0.60f;
        private const float AegisReloadFactor = 0.80f;
        private const float JudgementExecuteThreshold = 0.20f;
        private const float JudgementEliteBonus = 0.40f;
        private const float JudgementExecuteDamage = 9999f;

        // 新增史诗词条参数
        private const int ChainLightningHitInterval = 3;
        private const float ChainLightningRadius = 4.5f;
        private const float ChainLightningBaseDamageRatio = 0.65f;
        private const float ChainLightningExtraDamageRatioPerStack = 0.20f;
        private const float FinalRoundDamageMulLv1 = 1.70f;
        private const float FinalRoundDamageMulLv2 = 2.20f;
        private const float PhantomDashCooldownFactor = 0.78f;
        private const float PhantomDashMinCooldown = 0.8f;
        private const float PhantomDashBuffDuration = 2.0f;
        private const float PhantomDashBonusDamageLv1 = 0.25f;
        private const float PhantomDashBonusDamageLv2 = 0.45f;
        private const int KineticBarrierKillsThreshold = 5;
        private const float KineticBarrierShieldRatioLv1 = 0.10f;
        private const float KineticBarrierShieldRatioLv2 = 0.16f;
        private const float KineticBarrierMoveSpeedMulLv1 = 1.12f;
        private const float KineticBarrierMoveSpeedMulLv2 = 1.18f;
        private const float KineticBarrierBonusDamageLv1 = 0.15f;
        private const float KineticBarrierBonusDamageLv2 = 0.25f;
        private const float CritChancePerStack = 0.18f;
        private const float CritEliteBonusChance = 0.10f;
        private const float CritMultiplierBase = 1.75f;
        private const float CritMultiplierMaxStack = 1.95f;

        [Header("关联组件（留空时自动获取）")]
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private PlayerExperience _playerExperience;
        [SerializeField] private PistolWeapon _pistolWeapon;
        [SerializeField] private EnemySpawner _enemySpawner;

        // 仅使用 int 键，避免热更枚举作为泛型参数触发 HybridCLR AOT 补充问题。
        private readonly Dictionary<int, int> _stackCounts = new Dictionary<int, int>(40);
        private readonly Collider[] _aoeBuffer = new Collider[36];
        private readonly IDamageable[] _chainVisited = new IDamageable[8];

        private int _killsSinceLastHeal;
        private int _killsSinceLastBarrier;
        private int _chainHitCounter;
        private bool _enemySpawnerSubscribed;
        private bool _weaponSubscribed;
        private bool _playerSubscribed;
        private bool _healthSubscribed;

        // 觉醒与动态状态
        private bool _bulletStormRefundedThisShot;
        private float _bulletStormTimer;
        private float _tacticalSlideTimer;
        private float _quickStepsTimer;
        private float _phantomDashBuffTimer;
        private float _bloodOverdriveBonus;
        private float? _critRollOverrideForTesting;

        private bool _snapshotCaptured;
        private int _baseMagazineSize = 12;
        private float _baseDamage = 34f;
        private float _baseFireInterval = 0.22f;
        private float _baseReloadDuration = 1.467f;
        private int _basePierceCount;
        private int _baseMultishotCount = 1;
        private float _baseMultishotSpread;
        private float _baseMoveSpeed = 5.5f;
        private float _baseDashCooldown = 3.2f;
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

            bool needSpeedRefresh = false;
            if (_tacticalSlideTimer > 0f)
            {
                _tacticalSlideTimer -= dt;
                if (_tacticalSlideTimer <= 0f)
                {
                    _tacticalSlideTimer = 0f;
                    needSpeedRefresh = true;
                }
            }

            if (_quickStepsTimer > 0f)
            {
                _quickStepsTimer -= dt;
                if (_quickStepsTimer <= 0f)
                {
                    _quickStepsTimer = 0f;
                    needSpeedRefresh = true;
                }
            }

            if (_phantomDashBuffTimer > 0f)
            {
                _phantomDashBuffTimer -= dt;
                if (_phantomDashBuffTimer <= 0f)
                {
                    _phantomDashBuffTimer = 0f;
                    RefreshBonusDamageMultiplier();
                }
            }

            if (needSpeedRefresh)
            {
                ApplyMoveSpeedStat();
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEnemySpawner();
            UnsubscribeWeaponEvents();
            UnsubscribePlayerEvents();
            UnsubscribeHealthEvents();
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
            if (playerController != null && _playerController != playerController)
            {
                UnsubscribePlayerEvents();
                _playerController = playerController;
            }

            if (playerHealth != null && _playerHealth != playerHealth)
            {
                UnsubscribeHealthEvents();
                _playerHealth = playerHealth;
            }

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

            if (_pistolWeapon != null)
            {
                _pistolWeapon.SetUpgradeState(this);
            }

            SubscribeWeaponEvents();
            SubscribePlayerEvents();
            SubscribeHealthEvents();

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
                _baseDashCooldown = _playerController.DashCooldownDuration;
            }

            if (_playerHealth != null)
            {
                _playerHealth.EnsureInitialized();
                _baseMaxHealth = _playerHealth.MaxHealth;
            }
        }

        /// <summary>当前绑定的玩家控制器。</summary>
        public PlayerController BoundPlayerController => _playerController;

        /// <summary>当前绑定的玩家生命组件。</summary>
        public PlayerHealth BoundPlayerHealth => _playerHealth;

        /// <summary>当前绑定的玩家经验组件。</summary>
        public PlayerExperience BoundPlayerExperience => _playerExperience;

        /// <summary>当前绑定的手枪武器组件。</summary>
        public PistolWeapon BoundPistolWeapon => _pistolWeapon;

        /// <summary>当前反应装甲与死神收割提供的常驻减伤比例（0~0.6）。</summary>
        public float CurrentDamageReductionRatio => Mathf.Clamp(
            GetStackCount(UpgradeId.ReactiveArmor) * 0.10f + (GetStackCount(UpgradeId.ReaperHarvest) > 0 ? ReaperDamageReduction : 0f),
            0f,
            0.6f);

        /// <summary>当前基础暴击率（弱点校准提供，0~1）。</summary>
        public float CurrentCritChance => Mathf.Clamp01(GetStackCount(UpgradeId.CriticalCaliber) * CritChancePerStack);

        /// <summary>当前暴击伤害倍率（弱点校准 1~2 层 1.75x，3 层 1.95x）。</summary>
        public float CurrentCritMultiplier => GetStackCount(UpgradeId.CriticalCaliber) >= 3 ? CritMultiplierMaxStack : CritMultiplierBase;

        /// <summary>幻影突袭冲刺后增伤是否处于激活状态。</summary>
        public bool IsPhantomDashBuffActive => _phantomDashBuffTimer > 0f && GetStackCount(UpgradeId.PhantomDash) > 0;

        /// <summary>动能护盾持有护盾强化是否处于激活状态。</summary>
        public bool IsKineticBarrierActive => GetStackCount(UpgradeId.KineticBarrier) > 0 && _playerHealth != null && _playerHealth.CurrentShield > 0.0001f;

        /// <summary>测试专用：覆盖暴击随机掷骰值（null 恢复真实随机）。</summary>
        public void SetCritRollOverrideForTesting(float? fixedRoll)
        {
            _critRollOverrideForTesting = fixedRoll;
        }

        /// <summary>
        /// 查询当前这一发子弹是否触发终弹强击加成。
        /// </summary>
        public bool TryGetFinalRoundBonus(int currentAmmoBeforeShot, out float damageMultiplier, out int bonusPierce)
        {
            int stacks = GetStackCount(UpgradeId.FinalRoundOverload);
            int threshold = stacks >= 2 ? 3 : 2;
            if (stacks > 0 && currentAmmoBeforeShot >= 1 && currentAmmoBeforeShot <= threshold)
            {
                damageMultiplier = stacks >= 2 ? FinalRoundDamageMulLv2 : FinalRoundDamageMulLv1;
                bonusPierce = 1;
                return true;
            }

            damageMultiplier = 1f;
            bonusPierce = 0;
            return false;
        }

        /// <summary>获取指定词条当前已叠加层数。</summary>
        public int GetStackCount(int upgradeId)
        {
            return _stackCounts.TryGetValue(upgradeId, out int count) ? count : 0;
        }

        /// <summary>获取所有已获取词条的累计总层数。</summary>
        public int GetTotalUpgradeStackCount()
        {
            int total = 0;
            foreach (KeyValuePair<int, int> pair in _stackCounts)
            {
                if (pair.Value > 0)
                {
                    total += pair.Value;
                }
            }

            return total;
        }

        /// <summary>获取已获取词条的种数（层数大于 0）。</summary>
        public int GetOwnedUpgradeKindCount()
        {
            int count = 0;
            foreach (KeyValuePair<int, int> pair in _stackCounts)
            {
                if (pair.Value > 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>获取已激活的神话觉醒数量（层数大于 0）。</summary>
        public int GetOwnedEvolutionCount()
        {
            int count = 0;
            IReadOnlyList<UpgradeDefinition> all = DefaultUpgradeTable.All;
            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition def = all[i];
                if (def != null && def.IsEvolution && GetStackCount(def.Id) > 0)
                {
                    count++;
                }
            }

            return count;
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
                        float overflow = Mathf.Max(0f, requested - healed);
                        if (overflow > 0.01f)
                        {
                            _playerHealth.AddShield(overflow);
                            TryAccumulateBloodOverdrive(overflow);
                        }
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

                case UpgradeId.GlassCannon:
                    ApplyMaxHealthStat(adjustCurrentHealth: false);
                    ApplyWeaponDerivedStats();
                    break;

                case UpgradeId.HighExplosiveAmmo:
                case UpgradeId.RapidTrigger:
                case UpgradeId.QuickReload:
                case UpgradeId.PiercingRounds:
                case UpgradeId.FanMultishot:
                case UpgradeId.EliteHunter:
                case UpgradeId.ExtendedRange:
                case UpgradeId.HeavyBarrel:
                case UpgradeId.RecklessLoader:
                case UpgradeId.BloodPact:
                    ApplyWeaponDerivedStats();
                    break;

                case UpgradeId.LightFootwork:
                    ApplyMoveSpeedStat();
                    break;

                case UpgradeId.SteadfastReload:
                case UpgradeId.ReactiveArmor:
                    ApplyPlayerDerivedStats();
                    break;

                case UpgradeId.VampiricHarvest:
                case UpgradeId.KillRefillAmmo:
                case UpgradeId.BulletStorm:
                case UpgradeId.QuickSteps:
                case UpgradeId.ThermalDetonation:
                case UpgradeId.ToxicPlague:
                case UpgradeId.BerserkerFury:
                case UpgradeId.BoneShatter:
                case UpgradeId.SupernovaBlast:
                    EnsureEnemySpawnerSubscribed();
                    break;

                case UpgradeId.ReaperHarvest:
                    EnsureEnemySpawnerSubscribed();
                    ApplyPlayerDerivedStats();
                    break;

                case UpgradeId.ApexArsenal:
                    ApplyMagazineStat(refillDelta: true);
                    ApplyWeaponDerivedStats();
                    break;

                case UpgradeId.AegisReload:
                    ApplyWeaponDerivedStats();
                    SubscribeWeaponEvents();
                    break;

                case UpgradeId.IronCounter:
                case UpgradeId.TacticalSlide:
                case UpgradeId.BloodOverdrive:
                    SubscribeWeaponEvents();
                    break;

                case UpgradeId.PhantomDash:
                    SubscribePlayerEvents();
                    ApplyPlayerDerivedStats();
                    break;

                case UpgradeId.KineticBarrier:
                    EnsureEnemySpawnerSubscribed();
                    SubscribeHealthEvents();
                    ApplyMoveSpeedStat();
                    RefreshBonusDamageMultiplier();
                    break;
            }

            return true;
        }

        /// <summary>
        /// 由 PistolWeapon 在子弹命中敌人前调用：附加灼烧/剧毒/减速状态并计算条件增伤（处决、瘟疫、毒火爆燃、狂战沸血、碎骨处决）。
        /// </summary>
        public void ApplyBulletHitEffects(IDamageable target, GameObject hitObject, Vector3 hitPoint, ref float finalDamage)
        {
            if (target == null || !target.IsAlive || hitObject == null)
            {
                return;
            }

            GameObject attacker = transform.root != null ? transform.root.gameObject : gameObject;

            int burnStacks = GetStackCount(UpgradeId.IncendiaryRounds);
            if (burnStacks > 0)
            {
                EnemyStatusEffect.ApplyBurn(hitObject, BurnDpsPerStack * burnStacks, BurnDuration, attacker, this);
            }

            int poisonStacks = GetStackCount(UpgradeId.VenomRounds);
            if (poisonStacks > 0)
            {
                EnemyStatusEffect.ApplyPoison(hitObject, PoisonDpsPerStack * poisonStacks, PoisonDuration, attacker, this);
            }

            int slowStacks = GetStackCount(UpgradeId.HollowPointRounds);
            if (slowStacks > 0)
            {
                float slowRatio = Mathf.Min(0.60f, slowStacks * HollowPointSlowPerStack);
                EnemyStatusEffect.ApplySlow(hitObject, slowRatio, HollowPointSlowDuration, attacker, this);
            }

            EnemyStatusEffect status = hitObject.GetComponentInParent<EnemyStatusEffect>();
            bool hasBoneShatter = GetStackCount(UpgradeId.BoneShatter) > 0;
            bool isSlowed = status != null && status.IsSlowed;

            int execStacks = GetStackCount(UpgradeId.Executioner);
            if (execStacks > 0)
            {
                ZombieController zombie = hitObject.GetComponentInParent<ZombieController>();
                float threshold = (hasBoneShatter && isSlowed) ? BoneShatterExecThreshold : ExecutionerHealthThreshold;
                if (zombie != null && zombie.NormalizedHealth <= threshold)
                {
                    finalDamage *= (1f + execStacks * ExecutionerBonusPerStack);
                }
            }

            if (status != null)
            {
                if (isSlowed && hasBoneShatter)
                {
                    finalDamage *= (1f + BoneShatterSlowBonusDamage);
                }

                if (status.IsPoisoned && GetStackCount(UpgradeId.ToxicPlague) > 0)
                {
                    finalDamage *= (1f + ToxicPlagueDamageBonus);
                }

                if (status.HasDualDot && GetStackCount(UpgradeId.ElementalFusion) > 0)
                {
                    finalDamage += ElementalFusionBurstDamage;
                }
            }

            if (GetStackCount(UpgradeId.BerserkerFury) > 0 && _playerHealth != null)
            {
                float missingRatio = Mathf.Clamp01(1f - _playerHealth.NormalizedHealth);
                finalDamage *= (1f + missingRatio * BerserkerMaxDamageBonus);
            }

            int critStacks = GetStackCount(UpgradeId.CriticalCaliber);
            bool hasJudgement = GetStackCount(UpgradeId.JudgementRounds) > 0;
            EnemySpawnTracker tracker = null;
            if (critStacks > 0 || hasJudgement)
            {
                tracker = hitObject.GetComponentInParent<EnemySpawnTracker>();
            }

            if (critStacks > 0)
            {
                float critChance = CurrentCritChance;
                if (tracker != null && (tracker.IsElite || tracker.IsBoss))
                {
                    critChance = Mathf.Min(1f, critChance + CritEliteBonusChance);
                }

                float roll = _critRollOverrideForTesting.HasValue ? _critRollOverrideForTesting.Value : Random.value;
                if (roll < critChance)
                {
                    finalDamage *= CurrentCritMultiplier;
                }
            }

            // 保存正常伤害供连锁电弧传导，严禁把处刑弹 9999 斩杀伤害泄漏至连锁电弧。
            float chainSourceDamage = finalDamage;

            if (hasJudgement)
            {
                if (tracker != null && (tracker.IsElite || tracker.IsBoss))
                {
                    finalDamage *= (1f + JudgementEliteBonus);
                    chainSourceDamage = finalDamage;
                }
                else
                {
                    ZombieController zombie = hitObject.GetComponentInParent<ZombieController>();
                    if (zombie != null && zombie.NormalizedHealth <= JudgementExecuteThreshold)
                    {
                        finalDamage = Mathf.Max(finalDamage, JudgementExecuteDamage);
                    }
                }
            }

            int chainStacks = GetStackCount(UpgradeId.ChainLightning);
            if (chainStacks > 0)
            {
                _chainHitCounter++;
                if (_chainHitCounter >= ChainLightningHitInterval)
                {
                    _chainHitCounter = 0;
                    TriggerChainLightning(target, hitPoint, chainSourceDamage, chainStacks);
                }
            }
        }

        /// <summary>
        /// 绑定敌人刷怪器以监听击杀事件。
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
            _killsSinceLastBarrier = 0;
            _chainHitCounter = 0;
            _bulletStormRefundedThisShot = false;
            _bulletStormTimer = 0f;
            _tacticalSlideTimer = 0f;
            _quickStepsTimer = 0f;
            _phantomDashBuffTimer = 0f;
            _bloodOverdriveBonus = 0f;
            _critRollOverrideForTesting = null;

            if (_pistolWeapon != null)
            {
                _pistolWeapon.SetBonusFireRateMultiplier(1f);
                _pistolWeapon.SetProjectileBallistics(1f, 1f);
            }

            if (_playerHealth != null)
            {
                _playerHealth.SetDamageReduction(0f);
                _playerHealth.SetBaseDamageReduction(0f);
                _playerHealth.SetIncomingDamageMultiplier(1f);
            }

            ApplyMagazineStat(refillDelta: false);
            ApplyMaxHealthStat(adjustCurrentHealth: false);
            ApplyWeaponDerivedStats();
            RefreshBonusDamageMultiplier();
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

        private void SubscribePlayerEvents()
        {
            if (_playerController == null || _playerSubscribed)
            {
                return;
            }

            _playerController.OnDashed += HandlePlayerDashed;
            _playerSubscribed = true;
        }

        private void UnsubscribePlayerEvents()
        {
            if (_playerController != null && _playerSubscribed)
            {
                _playerController.OnDashed -= HandlePlayerDashed;
            }

            _playerSubscribed = false;
        }

        private void SubscribeHealthEvents()
        {
            if (_playerHealth == null || _healthSubscribed)
            {
                return;
            }

            _playerHealth.OnShieldChanged += HandleShieldChanged;
            _healthSubscribed = true;
        }

        private void UnsubscribeHealthEvents()
        {
            if (_playerHealth != null && _healthSubscribed)
            {
                _playerHealth.OnShieldChanged -= HandleShieldChanged;
            }

            _healthSubscribed = false;
        }

        private void HandlePlayerDashed(Vector3 dashDirection)
        {
            int dashStacks = GetStackCount(UpgradeId.PhantomDash);
            if (dashStacks <= 0)
            {
                return;
            }

            if (_pistolWeapon != null)
            {
                int refill = dashStacks >= 2
                    ? _pistolWeapon.MagazineSize
                    : Mathf.CeilToInt(_pistolWeapon.MagazineSize * 0.5f);
                _pistolWeapon.RefillAmmo(refill);
            }

            _phantomDashBuffTimer = PhantomDashBuffDuration;
            RefreshBonusDamageMultiplier();
        }

        private void HandleShieldChanged(float currentShield, float maxShield, float delta)
        {
            if (GetStackCount(UpgradeId.KineticBarrier) > 0)
            {
                ApplyMoveSpeedStat();
                RefreshBonusDamageMultiplier();
            }
        }

        private void RefreshBonusDamageMultiplier()
        {
            if (_pistolWeapon == null)
            {
                return;
            }

            float totalBonus = _bloodOverdriveBonus;

            if (IsPhantomDashBuffActive)
            {
                int dashStacks = GetStackCount(UpgradeId.PhantomDash);
                totalBonus += dashStacks >= 2 ? PhantomDashBonusDamageLv2 : PhantomDashBonusDamageLv1;
            }

            if (IsKineticBarrierActive)
            {
                int barrierStacks = GetStackCount(UpgradeId.KineticBarrier);
                totalBonus += barrierStacks >= 2 ? KineticBarrierBonusDamageLv2 : KineticBarrierBonusDamageLv1;
            }

            _pistolWeapon.SetBonusDamageMultiplier(1f + totalBonus);
        }

        private void HandleWeaponFired()
        {
            _bulletStormRefundedThisShot = false;

            if (GetStackCount(UpgradeId.BloodPact) > 0 && _playerHealth != null && _playerHealth.IsAlive)
            {
                float cost = _playerHealth.CurrentHealth * BloodPactHealthCostRatio;
                _playerHealth.ConsumeHealthNonLethal(cost, BloodPactMinKeepRatio);
            }
        }

        private void HandleReloadStarted()
        {
            if (_playerHealth != null)
            {
                if (GetStackCount(UpgradeId.IronCounter) > 0)
                {
                    _playerHealth.SetDamageReduction(IronCounterDamageReduction);
                }

                int recklessStacks = GetStackCount(UpgradeId.RecklessLoader);
                if (recklessStacks > 0)
                {
                    _playerHealth.SetIncomingDamageMultiplier(1f + recklessStacks * RecklessLoaderDamageTakenPerStack);
                }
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
            if (_playerHealth != null)
            {
                if (GetStackCount(UpgradeId.IronCounter) > 0)
                {
                    _playerHealth.SetDamageReduction(0f);
                    TriggerIronCounterShockwave();
                }

                if (GetStackCount(UpgradeId.RecklessLoader) > 0)
                {
                    _playerHealth.SetIncomingDamageMultiplier(1f);
                }
            }

            if (GetStackCount(UpgradeId.AegisReload) > 0 && _playerHealth != null && _playerHealth.IsAlive)
            {
                float shieldAmount = _playerHealth.MaxHealth * AegisShieldRatio;
                _playerHealth.AddShield(shieldAmount);
                _playerHealth.GrantTemporaryInvulnerability(AegisInvulnDuration);
            }

            if (_bloodOverdriveBonus > 0f)
            {
                _bloodOverdriveBonus = 0f;
                RefreshBonusDamageMultiplier();
            }
        }

        private void HandleReloadCanceled()
        {
            if (_playerHealth != null)
            {
                if (GetStackCount(UpgradeId.IronCounter) > 0)
                {
                    _playerHealth.SetDamageReduction(0f);
                }

                if (GetStackCount(UpgradeId.RecklessLoader) > 0)
                {
                    _playerHealth.SetIncomingDamageMultiplier(1f);
                }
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

            if (GetStackCount(UpgradeId.QuickSteps) > 0)
            {
                _quickStepsTimer = QuickStepsDuration;
                ApplyMoveSpeedStat();
            }

            if (GetStackCount(UpgradeId.BerserkerFury) > 0 && _playerHealth != null && _playerHealth.IsAlive)
            {
                float healed = _playerHealth.Heal(BerserkerKillHeal);
                TryAccumulateBloodOverdrive(BerserkerKillHeal - healed);
            }

            if (GetStackCount(UpgradeId.ReaperHarvest) > 0)
            {
                if (_playerHealth != null && _playerHealth.IsAlive)
                {
                    float healed = _playerHealth.Heal(ReaperKillHeal);
                    TryAccumulateBloodOverdrive(ReaperKillHeal - healed);
                }

                if (_pistolWeapon != null)
                {
                    _pistolWeapon.RefillAmmo(ReaperKillRefill);
                }
            }

            if (GetStackCount(UpgradeId.SupernovaBlast) > 0)
            {
                TriggerSupernovaBlast(deathPosition);
            }

            if (enemy != null)
            {
                EnemyStatusEffect status = enemy.GetComponent<EnemyStatusEffect>();
                if (status != null)
                {
                    if (status.IsBurning && GetStackCount(UpgradeId.ThermalDetonation) > 0)
                    {
                        TriggerThermalDetonation(deathPosition);
                    }

                    if (status.IsPoisoned && GetStackCount(UpgradeId.ToxicPlague) > 0)
                    {
                        TriggerToxicPlagueSpread(deathPosition);
                    }

                    if (status.IsSlowed && GetStackCount(UpgradeId.BoneShatter) > 0)
                    {
                        TriggerBoneShatterSlowSpread(deathPosition);
                    }
                }
            }

            int barrierStacks = GetStackCount(UpgradeId.KineticBarrier);
            if (barrierStacks > 0 && _playerHealth != null && _playerHealth.IsAlive)
            {
                _killsSinceLastBarrier++;
                if (_killsSinceLastBarrier >= KineticBarrierKillsThreshold)
                {
                    _killsSinceLastBarrier = 0;
                    float ratio = barrierStacks >= 2 ? KineticBarrierShieldRatioLv2 : KineticBarrierShieldRatioLv1;
                    _playerHealth.AddShield(_playerHealth.MaxHealth * ratio);
                }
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
            RefreshBonusDamageMultiplier();
        }

        private void TriggerChainLightning(IDamageable primaryTarget, Vector3 hitPoint, float baseShotDamage, int chainStacks)
        {
            int maxJumps = 2 + (chainStacks - 1);
            float arcDamage = baseShotDamage * (ChainLightningBaseDamageRatio + (chainStacks - 1) * ChainLightningExtraDamageRatioPerStack);
            Transform selfRoot = transform.root;
            GameObject attacker = selfRoot != null ? selfRoot.gameObject : gameObject;

            int visitedCount = 0;
            if (visitedCount < _chainVisited.Length)
            {
                _chainVisited[visitedCount++] = primaryTarget;
            }

            Vector3 anchorPos = primaryTarget is Component primaryComp
                ? primaryComp.transform.position
                : hitPoint;

            for (int jump = 0; jump < maxJumps; jump++)
            {
                int hitCount = Physics.OverlapSphereNonAlloc(anchorPos, ChainLightningRadius, _aoeBuffer, ~0, QueryTriggerInteraction.Ignore);

                IDamageable bestTarget = null;
                Vector3 bestPos = Vector3.zero;
                float bestDistSqr = float.MaxValue;

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = _aoeBuffer[i];
                    _aoeBuffer[i] = null;
                    if (col == null || (selfRoot != null && col.transform.IsChildOf(selfRoot)))
                    {
                        continue;
                    }

                    IDamageable candidate = col.GetComponentInParent<IDamageable>();
                    if (candidate == null || !candidate.IsAlive)
                    {
                        continue;
                    }

                    bool alreadyVisited = false;
                    for (int v = 0; v < visitedCount; v++)
                    {
                        if (ReferenceEquals(_chainVisited[v], candidate))
                        {
                            alreadyVisited = true;
                            break;
                        }
                    }

                    if (alreadyVisited)
                    {
                        continue;
                    }

                    Vector3 candidatePos = candidate is Component candComp
                        ? candComp.transform.position
                        : col.bounds.center;
                    float distSqr = (candidatePos - anchorPos).sqrMagnitude;
                    if (distSqr < bestDistSqr)
                    {
                        bestDistSqr = distSqr;
                        bestTarget = candidate;
                        bestPos = candidatePos;
                    }
                }

                if (bestTarget == null)
                {
                    break;
                }

                if (visitedCount < _chainVisited.Length)
                {
                    _chainVisited[visitedCount++] = bestTarget;
                }

                Vector3 dir = bestPos - anchorPos;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;

                var info = new DamageInfo(
                    arcDamage,
                    bestPos + Vector3.up * 0.95f,
                    dir,
                    -dir,
                    attacker);
                bestTarget.TakeDamage(in info);

                ChainLightningVisual.SpawnArc(anchorPos + Vector3.up * 0.95f, bestPos + Vector3.up * 0.95f);
                anchorPos = bestPos;
            }

            for (int v = 0; v < visitedCount; v++)
            {
                _chainVisited[v] = null;
            }
        }

        private void TriggerIronCounterShockwave()
        {
            Vector3 center = transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(center, IronCounterRadius, _aoeBuffer, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _aoeBuffer[i];
                _aoeBuffer[i] = null;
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

        private void TriggerThermalDetonation(Vector3 center)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(center, ThermalDetonationRadius, _aoeBuffer, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;
            GameObject attacker = selfRoot != null ? selfRoot.gameObject : gameObject;
            int burnStacks = Mathf.Max(1, GetStackCount(UpgradeId.IncendiaryRounds));

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _aoeBuffer[i];
                _aoeBuffer[i] = null;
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
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;

                var info = new DamageInfo(ThermalDetonationDamage, hitPoint, dir, -dir, attacker);
                damageable.TakeDamage(in info);

                if (damageable.IsAlive)
                {
                    EnemyStatusEffect.ApplyBurn(col.gameObject, BurnDpsPerStack * burnStacks, BurnDuration, attacker, this);
                }
            }
        }

        private void TriggerToxicPlagueSpread(Vector3 center)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(center, ToxicPlagueRadius, _aoeBuffer, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;
            GameObject attacker = selfRoot != null ? selfRoot.gameObject : gameObject;
            int poisonStacks = Mathf.Max(1, GetStackCount(UpgradeId.VenomRounds));

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _aoeBuffer[i];
                _aoeBuffer[i] = null;
                if (col == null || (selfRoot != null && col.transform.IsChildOf(selfRoot)))
                {
                    continue;
                }

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || !damageable.IsAlive)
                {
                    continue;
                }

                EnemyStatusEffect.ApplyPoison(col.gameObject, PoisonDpsPerStack * poisonStacks, PoisonDuration, attacker, this);
            }
        }

        private void TriggerBoneShatterSlowSpread(Vector3 center)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(center, BoneShatterSpreadRadius, _aoeBuffer, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;
            GameObject attacker = selfRoot != null ? selfRoot.gameObject : gameObject;
            int slowStacks = Mathf.Max(1, GetStackCount(UpgradeId.HollowPointRounds));
            float slowRatio = Mathf.Min(0.60f, slowStacks * HollowPointSlowPerStack);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _aoeBuffer[i];
                _aoeBuffer[i] = null;
                if (col == null || (selfRoot != null && col.transform.IsChildOf(selfRoot)))
                {
                    continue;
                }

                IDamageable damageable = col.GetComponentInParent<IDamageable>();
                if (damageable == null || !damageable.IsAlive)
                {
                    continue;
                }

                EnemyStatusEffect.ApplySlow(col.gameObject, slowRatio, HollowPointSlowDuration, attacker, this);
            }
        }

        private void TriggerSupernovaBlast(Vector3 center)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(center, SupernovaRadius, _aoeBuffer, ~0, QueryTriggerInteraction.Ignore);
            Transform selfRoot = transform.root;
            GameObject attacker = selfRoot != null ? selfRoot.gameObject : gameObject;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _aoeBuffer[i];
                _aoeBuffer[i] = null;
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
                dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;

                var info = new DamageInfo(SupernovaDamage, hitPoint, dir, -dir, attacker);
                damageable.TakeDamage(in info);
            }
        }

        private void ApplyPlayerDerivedStats()
        {
            if (_playerController != null)
            {
                bool immune = GetStackCount(UpgradeId.SteadfastReload) > 0;
                _playerController.SetReloadInterruptImmune(immune);

                int dashStacks = GetStackCount(UpgradeId.PhantomDash);
                float targetDashCd = dashStacks > 0
                    ? Mathf.Max(PhantomDashMinCooldown, _baseDashCooldown * Mathf.Pow(PhantomDashCooldownFactor, dashStacks))
                    : _baseDashCooldown;
                _playerController.SetDashCooldown(targetDashCd);
            }

            if (_playerHealth != null)
            {
                int armorStacks = GetStackCount(UpgradeId.ReactiveArmor);
                float reaperDr = GetStackCount(UpgradeId.ReaperHarvest) > 0 ? ReaperDamageReduction : 0f;
                _playerHealth.SetBaseDamageReduction(Mathf.Clamp(armorStacks * 0.10f + reaperDr, 0f, 0.6f));
            }
        }

        private void ApplyMagazineStat(bool refillDelta)
        {
            if (_pistolWeapon == null)
            {
                return;
            }

            int stacks = GetStackCount(UpgradeId.ExpandedMagazine);
            int apexBonus = GetStackCount(UpgradeId.ApexArsenal) > 0 ? ApexMagazineBonus : 0;
            int targetSize = _baseMagazineSize + stacks * 4 + apexBonus;
            _pistolWeapon.SetMagazineSize(targetSize, refillDelta);
        }

        private void ApplyMaxHealthStat(bool adjustCurrentHealth)
        {
            if (_playerHealth == null)
            {
                return;
            }

            int vestStacks = GetStackCount(UpgradeId.TacticalVest);
            int glassStacks = GetStackCount(UpgradeId.GlassCannon);
            float basePlusVest = _baseMaxHealth + vestStacks * 25f;
            float glassFactor = Mathf.Max(0.4f, 1f - glassStacks * GlassCannonMaxHealthPenaltyPerStack);
            float targetMax = Mathf.Max(MinMaxHealth, basePlusVest * glassFactor);
            _playerHealth.SetMaxHealth(targetMax, adjustCurrentHealth);
        }

        private void ApplyWeaponDerivedStats()
        {
            if (_pistolWeapon == null)
            {
                return;
            }

            int dmgStacks = GetStackCount(UpgradeId.HighExplosiveAmmo);
            int glassStacks = GetStackCount(UpgradeId.GlassCannon);
            int heavyStacks = GetStackCount(UpgradeId.HeavyBarrel);
            int pactStacks = GetStackCount(UpgradeId.BloodPact);
            bool hasApex = GetStackCount(UpgradeId.ApexArsenal) > 0;

            float damageMul = 1f
                + dmgStacks * 0.20f
                + glassStacks * GlassCannonDamageBonusPerStack
                + heavyStacks * HeavyBarrelDamageBonusPerStack
                + pactStacks * BloodPactDamageBonus
                + (hasApex ? ApexDamageBonus : 0f);
            _pistolWeapon.SetDamage(_baseDamage * damageMul);

            int fireRateStacks = GetStackCount(UpgradeId.RapidTrigger);
            float intervalMul = Mathf.Pow(0.88f, fireRateStacks)
                * (1f + heavyStacks * HeavyBarrelFireIntervalPenaltyPerStack)
                * (pactStacks > 0 ? BloodPactFireIntervalFactor : 1f)
                * (hasApex ? ApexFireIntervalFactor : 1f);
            float fireInterval = Mathf.Max(MinFireInterval, _baseFireInterval * intervalMul);
            _pistolWeapon.SetFireInterval(fireInterval);

            int reloadStacks = GetStackCount(UpgradeId.QuickReload);
            int recklessStacks = GetStackCount(UpgradeId.RecklessLoader);
            bool hasAegis = GetStackCount(UpgradeId.AegisReload) > 0;
            float reloadMul = Mathf.Pow(0.85f, reloadStacks)
                * Mathf.Pow(RecklessLoaderReloadFactor, recklessStacks)
                * (hasAegis ? AegisReloadFactor : 1f);
            float reloadDuration = Mathf.Max(MinReloadDuration, _baseReloadDuration * reloadMul);
            _pistolWeapon.SetReloadDuration(reloadDuration);

            int pierceStacks = GetStackCount(UpgradeId.PiercingRounds);
            _pistolWeapon.SetBulletPierce(_basePierceCount + pierceStacks + heavyStacks + (hasApex ? ApexPierceBonus : 0));

            int multiStacks = GetStackCount(UpgradeId.FanMultishot);
            int totalProjectiles = _baseMultishotCount + multiStacks;
            float spreadAngle = totalProjectiles > 1
                ? Mathf.Max(_baseMultishotSpread, (totalProjectiles - 1) * MultishotSpreadPerExtraBullet)
                : 0f;
            _pistolWeapon.SetMultishot(totalProjectiles, spreadAngle);

            int eliteStacks = GetStackCount(UpgradeId.EliteHunter);
            _pistolWeapon.SetEliteDamageMultiplier(1f + eliteStacks * 0.30f);

            int rangeStacks = GetStackCount(UpgradeId.ExtendedRange);
            float ballisticsMul = 1f + rangeStacks * 0.20f;
            _pistolWeapon.SetProjectileBallistics(ballisticsMul, ballisticsMul);
        }

        private void ApplyMoveSpeedStat()
        {
            if (_playerController == null)
            {
                return;
            }

            int speedStacks = GetStackCount(UpgradeId.LightFootwork);
            int quickStepStacks = GetStackCount(UpgradeId.QuickSteps);
            int barrierStacks = GetStackCount(UpgradeId.KineticBarrier);
            float baseTarget = _baseMoveSpeed * (1f + speedStacks * 0.10f);
            if (_quickStepsTimer > 0f && quickStepStacks > 0)
            {
                baseTarget *= (1f + quickStepStacks * QuickStepsBonusPerStack);
            }

            if (IsKineticBarrierActive)
            {
                baseTarget *= (barrierStacks >= 2 ? KineticBarrierMoveSpeedMulLv2 : KineticBarrierMoveSpeedMulLv1);
            }

            baseTarget = Mathf.Min(MaxMoveSpeed, baseTarget);
            float targetSpeed = _tacticalSlideTimer > 0f ? baseTarget * TacticalSlideSpeedMultiplier : baseTarget;
            _playerController.SetMoveSpeed(targetSpeed);
        }
    }
}
