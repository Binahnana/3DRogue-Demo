namespace Game.HotUpdate
{
    /// <summary>
    /// 肉鸽升级词条唯一 ID 常量（使用 int 而非热更枚举作字典键，避免 HybridCLR AOT 泛型补充问题）。
    /// </summary>
    public static class UpgradeId
    {
        /// <summary>扩容弹匣：弹匣上限 +4 并补齐新增子弹。</summary>
        public const int ExpandedMagazine = 1;

        /// <summary>战术背心：最大生命 +25 并同步抬高当前生命。</summary>
        public const int TacticalVest = 2;

        /// <summary>应急绷带：立即回复 35% 最大生命。</summary>
        public const int FieldBandage = 3;

        /// <summary>作战分析：经验获取倍率 +20%。</summary>
        public const int CombatAnalysis = 4;

        /// <summary>高爆弹药：基础伤害 +20%。</summary>
        public const int HighExplosiveAmmo = 5;

        /// <summary>快速扳机：开火冷却乘以 0.88。</summary>
        public const int RapidTrigger = 6;

        /// <summary>敏捷装填：换弹时长乘以 0.85。</summary>
        public const int QuickReload = 7;

        /// <summary>轻装疾行：移动速度 +10%。</summary>
        public const int LightFootwork = 8;

        /// <summary>穿透弹头：子弹可额外穿透 +1 个敌人。</summary>
        public const int PiercingRounds = 9;

        /// <summary>扇形散射：每次开火额外发射 +1 发子弹。</summary>
        public const int FanMultishot = 10;

        /// <summary>坚定装填：换弹期间受击不再打断换弹。</summary>
        public const int SteadfastReload = 11;

        /// <summary>猎杀精英：对精英与 Boss 伤害 +30%。</summary>
        public const int EliteHunter = 12;

        /// <summary>嗜血回收：每击杀 6 名敌人回复 8 点生命。</summary>
        public const int VampiricHarvest = 13;

        /// <summary>击杀续弹：每次击杀立即为弹匣补回 +1 发子弹。</summary>
        public const int KillRefillAmmo = 14;

        // ── 元素 DoT 与进阶加成词条 ──
        /// <summary>燃烧弹头：命中附加灼烧（每秒 12 火焰伤害，持续 3s）。</summary>
        public const int IncendiaryRounds = 15;

        /// <summary>剧毒弹头：命中附加中毒（每秒 9 剧毒伤害，持续 4s，可叠 8 层）。</summary>
        public const int VenomRounds = 16;

        /// <summary>处决指令：对生命值低于 35% 的敌人伤害 +35%。</summary>
        public const int Executioner = 17;

        /// <summary>高压膛线：子弹飞行速度与射程 +20%。</summary>
        public const int ExtendedRange = 18;

        /// <summary>反应装甲：常驻受击减伤 +10%。</summary>
        public const int ReactiveArmor = 19;

        /// <summary>肾上腺素：击杀敌人后移速 +15%（持续 2.0s）。</summary>
        public const int QuickSteps = 20;

        // ── 风险收益词条（有增有减）──
        /// <summary>玻璃大炮：伤害 +40%，最大生命值 -15%。</summary>
        public const int GlassCannon = 21;

        /// <summary>重型枪管：伤害 +35%、穿透 +1，射击冷却 +15%。</summary>
        public const int HeavyBarrel = 22;

        /// <summary>亡命装填：换弹速度加快 30%，换弹期间易伤 +25%。</summary>
        public const int RecklessLoader = 23;

        /// <summary>血之契约：开火消耗 6% 当前生命（低于 10% 停扣），伤害 +55%、射速 +50%。</summary>
        public const int BloodPact = 24;

        /// <summary>空尖弹头：命中附加减速效果（移速降低 25%，叠加最高 60%，持续 2.5s）。</summary>
        public const int HollowPointRounds = 25;

        // ── 金色传说强力单卡词条 ──
        /// <summary>终焉弹幕：伤害 +45%、穿透 +2、弹匣 +6、射速 +25%。</summary>
        public const int ApexArsenal = 26;

        /// <summary>超新星：击杀敌人触发 3.8m 范围爆轰，造成 55 点伤害。</summary>
        public const int SupernovaBlast = 27;

        /// <summary>死神收割：击杀回复 5 生命并补回 +2 弹药，常驻减伤 +15%。</summary>
        public const int ReaperHarvest = 28;

        /// <summary>不朽圣盾：换弹完成获得 30% 最大生命护盾与 0.6s 无敌帧，换弹速度 +20%。</summary>
        public const int AegisReload = 29;

        /// <summary>处刑弹：直接斩杀生命低于 20% 的普通敌人，对精英与 Boss 伤害 +40%。</summary>
        public const int JudgementRounds = 30;

        // ── 新增史诗（Epic）词条 ──
        /// <summary>连锁电弧：每第 3 次命中向周围最多 2 名敌人弹射 65% 伤害电弧。</summary>
        public const int ChainLightning = 31;

        /// <summary>终弹强击：弹匣最后 2 发子弹伤害 +70% 且穿透 +1（2 层扩至最后 3 发、伤害 +120%）。</summary>
        public const int FinalRoundOverload = 32;

        /// <summary>幻影突袭：冲刺冷却缩短 22%，每次冲刺补回 50% 弹匣并获得 2.0s 增伤。</summary>
        public const int PhantomDash = 33;

        /// <summary>动能护盾：每击杀 5 名敌人获得 10% 最大生命护盾，持盾期间移速与伤害提升。</summary>
        public const int KineticBarrier = 34;

        /// <summary>弱点校准：获得 +18% 暴击率（暴伤 175%，满 3 层 195%），对精英/Boss 额外 +10% 暴击率。</summary>
        public const int CriticalCaliber = 35;

        // ── 双词条觉醒/质变词条 ──
        /// <summary>弹幕风暴（扇形散射 + 击杀续弹）。</summary>
        public const int BulletStorm = 101;

        /// <summary>铁壁反击（坚定装填 + 战术背心）。</summary>
        public const int IronCounter = 102;

        /// <summary>战术滑步（轻装疾行 + 敏捷装填）。</summary>
        public const int TacticalSlide = 103;

        /// <summary>血沸过载（嗜血回收 + 扩容弹匣）。</summary>
        public const int BloodOverdrive = 104;

        /// <summary>烈焰剧爆（燃烧弹头 + 高爆弹药）。</summary>
        public const int ThermalDetonation = 105;

        /// <summary>瘟疫蔓延（剧毒弹头 + 穿透弹头）。</summary>
        public const int ToxicPlague = 106;

        /// <summary>炼狱毒火（燃烧弹头 + 剧毒弹头）。</summary>
        public const int ElementalFusion = 107;

        /// <summary>狂战沸血（玻璃大炮 + 血之契约）。</summary>
        public const int BerserkerFury = 108;

        /// <summary>碎骨处决（空尖弹头 + 处决指令）。</summary>
        public const int BoneShatter = 109;
    }

    /// <summary>
    /// 升级词条分类常量。
    /// </summary>
    public static class UpgradeCategory
    {
        public const int Weapon = 0;
        public const int Survival = 1;
        public const int Utility = 2;
        public const int Special = 3;
    }

    /// <summary>
    /// 升级词条稀有度常量。
    /// </summary>
    public static class UpgradeRarity
    {
        public const int Common = 0;
        public const int Rare = 1;
        public const int Epic = 2;
        public const int Legendary = 3;
        public const int Mythic = 4;
    }
}
