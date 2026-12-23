using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 对象池敌人生成上下文：向敌人组件传递归属刷怪器、目标玩家、经验奖励与当前难度倍率。
    /// </summary>
    public readonly struct EnemySpawnContext
    {
        /// <summary>生成此敌人的刷怪控制器。</summary>
        public EnemySpawner Spawner { get; }

        /// <summary>挂载在该敌人实例上的追踪组件。</summary>
        public EnemySpawnTracker Tracker { get; }

        /// <summary>目标玩家 Transform。</summary>
        public Transform TargetPlayer { get; }

        /// <summary>目标玩家控制器。</summary>
        public PlayerController PlayerController { get; }

        /// <summary>敌人逻辑标识。</summary>
        public string EnemyId { get; }

        /// <summary>击杀此敌人提供的经验奖励。</summary>
        public int ExperienceReward { get; }

        /// <summary>生成时刻的难度倍率。</summary>
        public float DifficultyMultiplier { get; }

        /// <summary>生成时刻的累计生存时长（秒）。</summary>
        public float ElapsedSurvivalTime { get; }

        /// <summary>本次生成的生命值倍率（旧构造下等同 DifficultyMultiplier）。</summary>
        public float HealthMultiplier { get; }

        /// <summary>本次生成的移动速度倍率（旧构造下默认 1）。</summary>
        public float SpeedMultiplier { get; }

        /// <summary>本次生成是否为精英单位（旧构造下默认 false）。</summary>
        public bool IsElite { get; }

        /// <summary>本次生成是否为 Boss 单位（旧构造下默认 false）。</summary>
        public bool IsBoss { get; }

        /// <summary>本次生成的体型缩放倍率（旧构造下默认 1）。</summary>
        public float ScaleMultiplier { get; }

        /// <summary>
        /// 初始化敌人生成上下文（兼容旧版 8 参数签名）。
        /// </summary>
        public EnemySpawnContext(
            EnemySpawner spawner,
            EnemySpawnTracker tracker,
            Transform targetPlayer,
            PlayerController playerController,
            string enemyId,
            int experienceReward,
            float difficultyMultiplier,
            float elapsedSurvivalTime)
            : this(
                spawner,
                tracker,
                targetPlayer,
                playerController,
                enemyId,
                experienceReward,
                difficultyMultiplier,
                elapsedSurvivalTime,
                difficultyMultiplier,
                1f,
                false,
                false,
                1f)
        {
        }

        /// <summary>
        /// 初始化包含生命/移速/精英/Boss/缩放扩展字段的敌人生成上下文。
        /// </summary>
        public EnemySpawnContext(
            EnemySpawner spawner,
            EnemySpawnTracker tracker,
            Transform targetPlayer,
            PlayerController playerController,
            string enemyId,
            int experienceReward,
            float difficultyMultiplier,
            float elapsedSurvivalTime,
            float healthMultiplier,
            float speedMultiplier,
            bool isElite,
            bool isBoss,
            float scaleMultiplier)
        {
            Spawner = spawner;
            Tracker = tracker;
            TargetPlayer = targetPlayer;
            PlayerController = playerController;
            EnemyId = enemyId;
            ExperienceReward = experienceReward;
            DifficultyMultiplier = difficultyMultiplier;
            ElapsedSurvivalTime = elapsedSurvivalTime;
            HealthMultiplier = healthMultiplier;
            SpeedMultiplier = speedMultiplier;
            IsElite = isElite;
            IsBoss = isBoss;
            ScaleMultiplier = scaleMultiplier;
        }
    }

    /// <summary>
    /// 可由 EnemySpawner 对象池管理的敌人生命周期接收接口。
    /// </summary>
    public interface ISpawnedEnemy
    {
        /// <summary>
        /// 从对象池取出并激活到场景时调用。
        /// </summary>
        /// <param name="spawnContext">本次生成的上下文信息。</param>
        void OnSpawnedFromPool(EnemySpawnContext spawnContext);

        /// <summary>
        /// 被回收回对象池之前调用（此时 GameObject 仍处于激活状态）。
        /// </summary>
        void OnDespawnedToPool();
    }
}
