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

        // ── 双词条觉醒/质变词条 ──
        /// <summary>弹幕风暴（扇形散射 + 击杀续弹）。</summary>
        public const int BulletStorm = 101;

        /// <summary>铁壁反击（坚定装填 + 战术背心）。</summary>
        public const int IronCounter = 102;

        /// <summary>战术滑步（轻装疾行 + 敏捷装填）。</summary>
        public const int TacticalSlide = 103;

        /// <summary>血沸过载（嗜血回收 + 扩容弹匣）。</summary>
        public const int BloodOverdrive = 104;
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
    }
}
