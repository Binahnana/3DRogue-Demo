using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家经验值与肉鸽成长组件：负责经验累积、升级判定、待消费升级次数与经验获取倍率加成。
    /// </summary>
    public sealed class PlayerExperience : MonoBehaviour
    {
        /// <summary>
        /// 经验值变化回调委托（避免使用热更泛型 System.Action 触发 HybridCLR AOT 补充问题）。
        /// </summary>
        /// <param name="currentExp">当前等级已有经验。</param>
        /// <param name="expToNextLevel">升至下一级所需经验。</param>
        /// <param name="currentLevel">当前等级。</param>
        /// <param name="gainedExp">本次实际获得的经验。</param>
        public delegate void ExperienceChangedHandler(int currentExp, int expToNextLevel, int currentLevel, int gainedExp);

        /// <summary>
        /// 玩家升级回调委托。
        /// </summary>
        /// <param name="newLevel">升级后的新等级。</param>
        /// <param name="pendingLevelUpCount">当前累计待消费的升级次数。</param>
        public delegate void LevelUpHandler(int newLevel, int pendingLevelUpCount);

        /// <summary>经验值变化事件。</summary>
        public event ExperienceChangedHandler OnExperienceChanged;

        /// <summary>玩家升级事件（连升多级时每升一级触发一次）。</summary>
        public event LevelUpHandler OnLevelUp;

        [Header("升级曲线（肉鸽成长）")]
        [SerializeField, Min(1)] private int _startingLevel = 1;
        [SerializeField, Min(1)] private int _baseExpToLevelUp = 50;
        [SerializeField, Min(1f)] private float _expGrowthMultiplier = 1.25f;
        [SerializeField, Min(0)] private int _flatExpGrowthPerLevel = 15;
        [SerializeField, Min(0.01f)] private float _expGainMultiplier = 1f;
        [SerializeField, Min(0)] private int _maxLevel = 0;

        private bool _isInitialized;
        private bool _hasCapturedInitialMultiplier;
        private float _initialExpGainMultiplier = 1f;

        /// <summary>当前等级。</summary>
        public int CurrentLevel { get; private set; }

        /// <summary>当前等级已累积的经验值。</summary>
        public int CurrentExp { get; private set; }

        /// <summary>当前等级升至下一级所需的经验值。</summary>
        public int ExpToNextLevel { get; private set; }

        /// <summary>本局累计获得的经验总量。</summary>
        public int TotalExp { get; private set; }

        /// <summary>待消费的升级次数（供后续肉鸽三选一升级面板逐次消耗）。</summary>
        public int PendingLevelUpCount { get; private set; }

        /// <summary>当前经验获取倍率。</summary>
        public float ExpGainMultiplier => _expGainMultiplier;

        /// <summary>是否已达到等级上限（当最大等级配置为 0 时表示无上限）。</summary>
        public bool IsMaxLevel => _maxLevel > 0 && CurrentLevel >= _maxLevel;

        /// <summary>当前等级经验进度（0~1）。</summary>
        public float NormalizedExp => IsMaxLevel
            ? 1f
            : (ExpToNextLevel > 0 ? Mathf.Clamp01((float)CurrentExp / ExpToNextLevel) : 1f);

        private void Awake()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// 确保升级曲线状态已完成初始化（防止外部在 Awake 之前访问导致 ExpToNextLevel 为 0）。
        /// </summary>
        public void EnsureInitialized()
        {
            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;
            _startingLevel = Mathf.Max(1, _startingLevel);
            _expGainMultiplier = Mathf.Max(0.01f, _expGainMultiplier);

            if (!_hasCapturedInitialMultiplier)
            {
                _initialExpGainMultiplier = _expGainMultiplier;
                _hasCapturedInitialMultiplier = true;
            }

            CurrentLevel = _maxLevel > 0 ? Mathf.Min(_startingLevel, _maxLevel) : _startingLevel;
            CurrentExp = 0;
            TotalExp = 0;
            PendingLevelUpCount = 0;
            ExpToNextLevel = CalculateExpRequiredForLevel(CurrentLevel);
        }

        /// <summary>
        /// 增加原始经验值，自动按当前倍率结算并处理单次或连续升级。
        /// </summary>
        /// <param name="rawAmount">原始经验值（大于 0 才生效）。</param>
        /// <returns>应用倍率后实际获得的经验值。</returns>
        public int AddExperience(int rawAmount)
        {
            EnsureInitialized();

            if (rawAmount <= 0)
            {
                return 0;
            }

            int gained = Mathf.Max(1, Mathf.RoundToInt(rawAmount * Mathf.Max(0.01f, _expGainMultiplier)));
            TotalExp += gained;

            if (IsMaxLevel)
            {
                OnExperienceChanged?.Invoke(CurrentExp, ExpToNextLevel, CurrentLevel, gained);
                return gained;
            }

            CurrentExp += gained;

            while (!IsMaxLevel && ExpToNextLevel > 0 && CurrentExp >= ExpToNextLevel)
            {
                CurrentExp -= ExpToNextLevel;
                CurrentLevel++;
                PendingLevelUpCount++;
                ExpToNextLevel = CalculateExpRequiredForLevel(CurrentLevel);

                if (IsMaxLevel)
                {
                    CurrentExp = 0;
                }

                OnLevelUp?.Invoke(CurrentLevel, PendingLevelUpCount);
            }

            OnExperienceChanged?.Invoke(CurrentExp, ExpToNextLevel, CurrentLevel, gained);
            return gained;
        }

        /// <summary>
        /// 消费一次待处理的升级次数（供后续肉鸽三选一升级面板调用）。
        /// </summary>
        /// <returns>成功消费返回 true；无待处理升级则返回 false。</returns>
        public bool ConsumePendingLevelUp()
        {
            if (PendingLevelUpCount <= 0)
            {
                return false;
            }

            PendingLevelUpCount--;
            return true;
        }

        /// <summary>
        /// 直接设置经验获取倍率（下限 0.01）。
        /// </summary>
        /// <param name="multiplier">新的经验倍率。</param>
        public void SetExpGainMultiplier(float multiplier)
        {
            _expGainMultiplier = Mathf.Max(0.01f, multiplier);
        }

        /// <summary>
        /// 在当前经验获取倍率基础上叠加加成值（下限 0.01）。
        /// </summary>
        /// <param name="additiveBonus">加成增量（例如 +0.2 表示额外 20% 经验）。</param>
        public void AddExpGainBonus(float additiveBonus)
        {
            _expGainMultiplier = Mathf.Max(0.01f, _expGainMultiplier + additiveBonus);
        }

        /// <summary>
        /// 重置等级与经验进度到初始状态，并广播经验变更事件。
        /// </summary>
        /// <param name="resetExpGainMultiplier">是否同时将局内词条叠加的经验倍率恢复到初始值。</param>
        public void ResetProgression(bool resetExpGainMultiplier = true)
        {
            if (resetExpGainMultiplier && _hasCapturedInitialMultiplier)
            {
                _expGainMultiplier = _initialExpGainMultiplier;
            }

            _isInitialized = false;
            EnsureInitialized();
            OnExperienceChanged?.Invoke(0, ExpToNextLevel, CurrentLevel, 0);
        }

        /// <summary>
        /// 计算指定等级升至下一级所需的经验值。
        /// </summary>
        /// <param name="level">目标等级（从 1 开始）。</param>
        /// <returns>所需经验值（至少为 1）。</returns>
        public int CalculateExpRequiredForLevel(int level)
        {
            const double maxExp = 1_000_000_000d;
            int clampedLevel = Mathf.Max(1, level);
            int offset = clampedLevel - 1;
            double scaled = System.Math.Max(1, _baseExpToLevelUp) * System.Math.Pow(System.Math.Max(1d, _expGrowthMultiplier), offset);
            double flat = (double)System.Math.Max(0, _flatExpGrowthPerLevel) * offset;
            double total = scaled + flat;
            if (double.IsNaN(total) || double.IsInfinity(total) || total >= maxExp)
            {
                return 1_000_000_000;
            }

            return Mathf.Max(1, (int)System.Math.Round(total));
        }
    }
}
