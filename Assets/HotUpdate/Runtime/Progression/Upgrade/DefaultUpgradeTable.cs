using System.Collections.Generic;

namespace Game.HotUpdate
{
    /// <summary>
    /// 默认 P0/P1 肉鸽升级词条静态配置表（与 DefaultWaveTable 风格保持一致）。
    /// </summary>
    public static class DefaultUpgradeTable
    {
        private static readonly List<UpgradeDefinition> s_definitions = new List<UpgradeDefinition>(10)
        {
            new UpgradeDefinition(
                id: UpgradeId.ExpandedMagazine,
                title: "扩容弹匣",
                description: "弹匣容量 <color=#4ADE80>+4</color>，并立即补齐新增子弹。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Common,
                maxStacks: 5,
                baseWeight: 100,
                requiredUpgradeId: 0,
                magnitudePerStack: 4f),

            new UpgradeDefinition(
                id: UpgradeId.TacticalVest,
                title: "战术背心",
                description: "最大生命值 <color=#4ADE80>+25</color>，并同步抬高当前生命值。",
                category: UpgradeCategory.Survival,
                rarity: UpgradeRarity.Common,
                maxStacks: 5,
                baseWeight: 95,
                requiredUpgradeId: 0,
                magnitudePerStack: 25f),

            new UpgradeDefinition(
                id: UpgradeId.FieldBandage,
                title: "应急绷带",
                description: "立即回复 <color=#4ADE80>35%</color> 最大生命值。",
                category: UpgradeCategory.Survival,
                rarity: UpgradeRarity.Common,
                maxStacks: 0,
                baseWeight: 70,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.35f),

            new UpgradeDefinition(
                id: UpgradeId.CombatAnalysis,
                title: "作战分析",
                description: "经验获取倍率 <color=#4ADE80>+20%</color>。",
                category: UpgradeCategory.Utility,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 60,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.20f),

            new UpgradeDefinition(
                id: UpgradeId.HighExplosiveAmmo,
                title: "高爆弹药",
                description: "基础子弹伤害 <color=#4ADE80>+20%</color>。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Common,
                maxStacks: 5,
                baseWeight: 105,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.20f),

            new UpgradeDefinition(
                id: UpgradeId.RapidTrigger,
                title: "快速扳机",
                description: "射击冷却缩短 <color=#4ADE80>12%</color>（最低 0.07s）。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Common,
                maxStacks: 5,
                baseWeight: 95,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.88f),

            new UpgradeDefinition(
                id: UpgradeId.QuickReload,
                title: "敏捷装填",
                description: "换弹时间缩短 <color=#4ADE80>15%</color>（最低 0.45s）。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Common,
                maxStacks: 4,
                baseWeight: 85,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.85f),

            new UpgradeDefinition(
                id: UpgradeId.LightFootwork,
                title: "轻装疾行",
                description: "移动速度提升 <color=#4ADE80>10%</color>。",
                category: UpgradeCategory.Utility,
                rarity: UpgradeRarity.Common,
                maxStacks: 4,
                baseWeight: 85,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.10f),

            new UpgradeDefinition(
                id: UpgradeId.PiercingRounds,
                title: "穿透弹头",
                description: "子弹可额外穿透 <color=#4ADE80>+1</color> 个敌人。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 55,
                requiredUpgradeId: 0,
                magnitudePerStack: 1f),

            new UpgradeDefinition(
                id: UpgradeId.FanMultishot,
                title: "扇形散射",
                description: "每次开火额外发射 <color=#4ADE80>+1</color> 发子弹，呈小角度扇形扩散。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Epic,
                maxStacks: 2,
                baseWeight: 32,
                requiredUpgradeId: 0,
                magnitudePerStack: 1f),

            new UpgradeDefinition(
                id: UpgradeId.SteadfastReload,
                title: "坚定装填",
                description: "换弹期间受击不再打断换弹流程。",
                category: UpgradeCategory.Utility,
                rarity: UpgradeRarity.Rare,
                maxStacks: 1,
                baseWeight: 55,
                requiredUpgradeId: 0,
                magnitudePerStack: 1f),

            new UpgradeDefinition(
                id: UpgradeId.EliteHunter,
                title: "猎杀精英",
                description: "对精英与 Boss 敌人造成的伤害 <color=#4ADE80>+30%</color>。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 60,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.30f),

            new UpgradeDefinition(
                id: UpgradeId.VampiricHarvest,
                title: "嗜血回收",
                description: "每击杀 <color=#4ADE80>6</color> 名敌人，回复 <color=#4ADE80>8</color> 点生命值（叠加提升回复量）。",
                category: UpgradeCategory.Survival,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 55,
                requiredUpgradeId: 0,
                magnitudePerStack: 8f),

            new UpgradeDefinition(
                id: UpgradeId.KillRefillAmmo,
                title: "击杀续弹",
                description: "每次击杀敌人立即为弹匣补回 <color=#4ADE80>+1</color> 发子弹。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Epic,
                maxStacks: 2,
                baseWeight: 35,
                requiredUpgradeId: 0,
                magnitudePerStack: 1f),

            // ── 传说觉醒 / 双词条质变 ──
            new UpgradeDefinition(
                id: UpgradeId.BulletStorm,
                title: "弹幕风暴",
                description: "<color=#FFD166>【觉醒：扇形散射 + 击杀续弹】</color>\n单次开火击杀敌人时返还 <color=#4ADE80>1</color> 发弹药，并使射速提升 <color=#4ADE80>30%</color>（持续 1.5s）。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 220,
                requiredUpgradeId: UpgradeId.FanMultishot,
                magnitudePerStack: 0.30f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.KillRefillAmmo,
                requiredMinStack2: 1),

            new UpgradeDefinition(
                id: UpgradeId.IronCounter,
                title: "铁壁反击",
                description: "<color=#FFD166>【觉醒：坚定装填 + 战术背心】</color>\n换弹期间减伤 <color=#4ADE80>40%</color>，换弹完成时向四周释放 <color=#4ADE80>4.5m</color> 冲击波击退并伤害敌人。",
                category: UpgradeCategory.Survival,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 220,
                requiredUpgradeId: UpgradeId.SteadfastReload,
                magnitudePerStack: 35f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.TacticalVest,
                requiredMinStack2: 2),

            new UpgradeDefinition(
                id: UpgradeId.TacticalSlide,
                title: "战术滑步",
                description: "<color=#FFD166>【觉醒：轻装疾行 + 敏捷装填】</color>\n开始换弹时爆发加速 <color=#4ADE80>45%</color>（持续 0.8s），并获得 <color=#4ADE80>0.4s</color> 无敌帧。",
                category: UpgradeCategory.Utility,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 220,
                requiredUpgradeId: UpgradeId.LightFootwork,
                magnitudePerStack: 0.45f,
                requiredMinStack: 2,
                requiredUpgradeId2: UpgradeId.QuickReload,
                requiredMinStack2: 2),

            new UpgradeDefinition(
                id: UpgradeId.BloodOverdrive,
                title: "血沸过载",
                description: "<color=#FFD166>【觉醒：嗜血回收 + 扩容弹匣】</color>\n满血溢出治疗会转化为弹药伤害加成（最高 <color=#4ADE80>+50%</color>），持续至下次换弹完成。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 220,
                requiredUpgradeId: UpgradeId.VampiricHarvest,
                magnitudePerStack: 0.50f,
                requiredMinStack: 2,
                requiredUpgradeId2: UpgradeId.ExpandedMagazine,
                requiredMinStack2: 2)
        };

        /// <summary>获取只读默认词条列表。</summary>
        public static IReadOnlyList<UpgradeDefinition> All => s_definitions;

        /// <summary>根据 ID 查找词条定义，未找到返回 null。</summary>
        public static UpgradeDefinition FindById(int id)
        {
            for (int i = 0; i < s_definitions.Count; i++)
            {
                if (s_definitions[i].Id == id)
                {
                    return s_definitions[i];
                }
            }

            return null;
        }

        /// <summary>获取分类中文名。</summary>
        public static string GetCategoryName(int category)
        {
            switch (category)
            {
                case UpgradeCategory.Weapon:
                    return "火力";
                case UpgradeCategory.Survival:
                    return "生存";
                case UpgradeCategory.Utility:
                    return "机动";
                case UpgradeCategory.Special:
                    return "机制";
                default:
                    return "通用";
            }
        }

        /// <summary>获取稀有度中文名。</summary>
        public static string GetRarityName(int rarity)
        {
            switch (rarity)
            {
                case UpgradeRarity.Rare:
                    return "稀有";
                case UpgradeRarity.Epic:
                    return "史诗";
                case UpgradeRarity.Legendary:
                    return "传说";
                default:
                    return "普通";
            }
        }
    }
}
