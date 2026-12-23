using System.Collections.Generic;

namespace Game.HotUpdate
{
    /// <summary>
    /// 默认肉鸽升级词条静态配置表（含基础、DoT 元素、风险收益与 8 套双前置传说觉醒）。
    /// </summary>
    public static class DefaultUpgradeTable
    {
        private static readonly List<UpgradeDefinition> s_definitions = new List<UpgradeDefinition>(32)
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

            // ── 元素 DoT 与进阶加成词条 ──
            new UpgradeDefinition(
                id: UpgradeId.IncendiaryRounds,
                title: "燃烧弹头",
                description: "命中附加<color=#FB923C>灼烧</color>：每秒造成 <color=#4ADE80>12</color> 点火焰伤害（持续 3s，最多 5 层）。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 68,
                requiredUpgradeId: 0,
                magnitudePerStack: 12f),

            new UpgradeDefinition(
                id: UpgradeId.VenomRounds,
                title: "剧毒弹头",
                description: "命中附加<color=#4ADE80>中毒</color>：每秒造成 <color=#4ADE80>9</color> 点剧毒伤害（持续 4s，最多 8 层）。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 68,
                requiredUpgradeId: 0,
                magnitudePerStack: 9f),

            new UpgradeDefinition(
                id: UpgradeId.Executioner,
                title: "处决指令",
                description: "对生命值低于 <color=#4ADE80>35%</color> 的敌人造成的伤害 <color=#4ADE80>+35%</color>。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 58,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.35f),

            new UpgradeDefinition(
                id: UpgradeId.ExtendedRange,
                title: "高压膛线",
                description: "子弹飞行速度与最大射程 <color=#4ADE80>+20%</color>。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Common,
                maxStacks: 3,
                baseWeight: 72,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.20f),

            new UpgradeDefinition(
                id: UpgradeId.ReactiveArmor,
                title: "反应装甲",
                description: "常驻降低受到的所有伤害 <color=#4ADE80>10%</color>（最多叠加 30%）。",
                category: UpgradeCategory.Survival,
                rarity: UpgradeRarity.Common,
                maxStacks: 3,
                baseWeight: 75,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.10f),

            new UpgradeDefinition(
                id: UpgradeId.QuickSteps,
                title: "肾上腺素",
                description: "击杀敌人后移动速度 <color=#4ADE80>+15%</color>，持续 2.0s。",
                category: UpgradeCategory.Utility,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 58,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.15f),

            // ── 风险收益词条（有增有减）──
            new UpgradeDefinition(
                id: UpgradeId.GlassCannon,
                title: "玻璃大炮",
                description: "子弹伤害 <color=#4ADE80>+40%</color>，但最大生命值 <color=#F87171>-15%</color>。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Epic,
                maxStacks: 2,
                baseWeight: 42,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.40f),

            new UpgradeDefinition(
                id: UpgradeId.HeavyBarrel,
                title: "重型枪管",
                description: "子弹伤害 <color=#4ADE80>+35%</color>、穿透 <color=#4ADE80>+1</color>，但射击冷却 <color=#F87171>+15%</color>。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Rare,
                maxStacks: 2,
                baseWeight: 50,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.35f),

            new UpgradeDefinition(
                id: UpgradeId.RecklessLoader,
                title: "亡命装填",
                description: "换弹时间缩短 <color=#4ADE80>30%</color>，但换弹期间受伤 <color=#F87171>+25%</color>。",
                category: UpgradeCategory.Utility,
                rarity: UpgradeRarity.Rare,
                maxStacks: 2,
                baseWeight: 48,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.30f),

            new UpgradeDefinition(
                id: UpgradeId.BloodPact,
                title: "血之契约",
                description: "伤害 <color=#4ADE80>+55%</color>、射速 <color=#4ADE80>+50%</color>，但每次开火消耗 <color=#F87171>6%</color> 当前生命（低于 10% 停止扣血）。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Epic,
                maxStacks: 1,
                baseWeight: 38,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.55f),

            new UpgradeDefinition(
                id: UpgradeId.HollowPointRounds,
                title: "空尖弹头",
                description: "命中附加<color=#38BDF8>减速</color>：降低目标 <color=#4ADE80>25%</color> 移速（最多叠加至 60%，持续 2.5s）。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Rare,
                maxStacks: 3,
                baseWeight: 68,
                requiredUpgradeId: 0,
                magnitudePerStack: 0.25f),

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
                requiredMinStack2: 2),

            new UpgradeDefinition(
                id: UpgradeId.ThermalDetonation,
                title: "烈焰剧爆",
                description: "<color=#FFD166>【觉醒：燃烧弹头 + 高爆弹药】</color>\n击杀灼烧中的敌人时触发 <color=#4ADE80>4.0m</color> 火焰爆炸，造成 <color=#4ADE80>45</color> 点范围伤害并引燃周围敌人。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 220,
                requiredUpgradeId: UpgradeId.IncendiaryRounds,
                magnitudePerStack: 45f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.HighExplosiveAmmo,
                requiredMinStack2: 2),

            new UpgradeDefinition(
                id: UpgradeId.ToxicPlague,
                title: "瘟疫蔓延",
                description: "<color=#FFD166>【觉醒：剧毒弹头 + 穿透弹头】</color>\n中毒敌人死亡时向周围 <color=#4ADE80>4.5m</color> 传染剧毒，且对中毒目标子弹伤害 <color=#4ADE80>+25%</color>。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 220,
                requiredUpgradeId: UpgradeId.VenomRounds,
                magnitudePerStack: 0.25f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.PiercingRounds,
                requiredMinStack2: 1),

            new UpgradeDefinition(
                id: UpgradeId.ElementalFusion,
                title: "炼狱毒火",
                description: "<color=#FFD166>【觉醒：燃烧弹头 + 剧毒弹头】</color>\n同时灼烧与中毒的目标 DoT 伤害 <color=#4ADE80>翻倍</color>，且受击时额外触发 <color=#4ADE80>18</color> 点毒火爆燃伤害。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 240,
                requiredUpgradeId: UpgradeId.IncendiaryRounds,
                magnitudePerStack: 18f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.VenomRounds,
                requiredMinStack2: 1),

            new UpgradeDefinition(
                id: UpgradeId.BerserkerFury,
                title: "狂战沸血",
                description: "<color=#FFD166>【觉醒：玻璃大炮 + 血之契约】</color>\n生命值越低伤害越高（最高 <color=#4ADE80>+60%</color>），且每次击杀回复 <color=#4ADE80>6</color> 点生命。",
                category: UpgradeCategory.Weapon,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 240,
                requiredUpgradeId: UpgradeId.GlassCannon,
                magnitudePerStack: 0.60f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.BloodPact,
                requiredMinStack2: 1),

            new UpgradeDefinition(
                id: UpgradeId.BoneShatter,
                title: "碎骨处决",
                description: "<color=#FFD166>【觉醒：空尖弹头 + 处决指令】</color>\n对减速目标伤害 <color=#4ADE80>+30%</color>，处决阈值提升至 <color=#4ADE80>50%</color>；击杀减速敌人会向 <color=#4ADE80>3.5m</color> 扩散减速。",
                category: UpgradeCategory.Special,
                rarity: UpgradeRarity.Legendary,
                maxStacks: 1,
                baseWeight: 230,
                requiredUpgradeId: UpgradeId.HollowPointRounds,
                magnitudePerStack: 0.30f,
                requiredMinStack: 1,
                requiredUpgradeId2: UpgradeId.Executioner,
                requiredMinStack2: 1)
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
