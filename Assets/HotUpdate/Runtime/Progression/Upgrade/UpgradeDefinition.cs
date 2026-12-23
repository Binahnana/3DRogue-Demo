namespace Game.HotUpdate
{
    /// <summary>
    /// 单条肉鸽升级词条的静态定义数据（支持双前置觉醒/羁绊条件）。
    /// </summary>
    public sealed class UpgradeDefinition
    {
        /// <summary>词条唯一 ID（对应 <see cref="UpgradeId"/>）。</summary>
        public int Id { get; }

        /// <summary>词条显示标题。</summary>
        public string Title { get; }

        /// <summary>词条效果描述文案。</summary>
        public string Description { get; }

        /// <summary>词条分类（对应 <see cref="UpgradeCategory"/>）。</summary>
        public int Category { get; }

        /// <summary>词条稀有度（对应 <see cref="UpgradeRarity"/>）。</summary>
        public int Rarity { get; }

        /// <summary>最大可叠加层数（0 表示无上限，如即时回复类）。</summary>
        public int MaxStacks { get; }

        /// <summary>抽取基础权重。</summary>
        public int BaseWeight { get; }

        /// <summary>前置依赖词条 1 ID（0 表示无前置）。</summary>
        public int RequiredUpgradeId { get; }

        /// <summary>前置依赖词条 1 最低层数。</summary>
        public int RequiredMinStack { get; }

        /// <summary>前置依赖词条 2 ID（0 表示无第二前置）。</summary>
        public int RequiredUpgradeId2 { get; }

        /// <summary>前置依赖词条 2 最低层数。</summary>
        public int RequiredMinStack2 { get; }

        /// <summary>单层数值幅度（供显示与逻辑共用）。</summary>
        public float MagnitudePerStack { get; }

        public UpgradeDefinition(
            int id,
            string title,
            string description,
            int category,
            int rarity,
            int maxStacks,
            int baseWeight,
            int requiredUpgradeId = 0,
            float magnitudePerStack = 0f,
            int requiredMinStack = 1,
            int requiredUpgradeId2 = 0,
            int requiredMinStack2 = 1)
        {
            Id = id;
            Title = title;
            Description = description;
            Category = category;
            Rarity = rarity;
            MaxStacks = maxStacks;
            BaseWeight = baseWeight;
            RequiredUpgradeId = requiredUpgradeId;
            RequiredMinStack = requiredMinStack < 1 ? 1 : requiredMinStack;
            RequiredUpgradeId2 = requiredUpgradeId2;
            RequiredMinStack2 = requiredMinStack2 < 1 ? 1 : requiredMinStack2;
            MagnitudePerStack = magnitudePerStack;
        }

        /// <summary>是否属于火力或机制输出类词条。</summary>
        public bool IsOffensive => Category == UpgradeCategory.Weapon || Category == UpgradeCategory.Special;

        /// <summary>是否为双前置解锁的觉醒/质变词条。</summary>
        public bool IsEvolution => RequiredUpgradeId != 0 && RequiredUpgradeId2 != 0;
    }
}
