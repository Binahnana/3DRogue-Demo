using System;

namespace Game.HotUpdate
{
    /// <summary>
    /// 单波次刷怪配置（引用类型，兼容 Unity Inspector 序列化与 HybridCLR 热更安全）。
    /// </summary>
    [Serializable]
    public sealed class WaveConfig
    {
        public int waveIndex = 1;
        public string waveName = "Wave 1";
        public float startTime = 0f;
        public float endTime = 60f;
        public float spawnInterval = 2.6f;
        public int spawnCountPerTick = 1;
        public int maxActiveEnemies = 10;
        public float hpMultiplier = 1f;
        public float speedMultiplier = 1f;
        public int normalExpReward = 10;
        public bool hasElite = false;
        public float eliteInterval = 40f;
        public int eliteSpawnCount = 1;
        public int eliteExpReward = 45;
        public bool isBossWave = false;
        public int bossExpReward = 500;

        /// <summary>
        /// 无参构造函数，供 Unity 序列化使用。
        /// </summary>
        public WaveConfig()
        {
        }

        /// <summary>
        /// 全参便捷构造函数。
        /// </summary>
        public WaveConfig(
            int waveIndex,
            string waveName,
            float startTime,
            float endTime,
            float spawnInterval,
            int spawnCountPerTick,
            int maxActiveEnemies,
            float hpMultiplier,
            float speedMultiplier,
            int normalExpReward,
            bool hasElite = false,
            float eliteInterval = 40f,
            int eliteSpawnCount = 1,
            int eliteExpReward = 45,
            bool isBossWave = false,
            int bossExpReward = 500)
        {
            this.waveIndex = waveIndex;
            this.waveName = waveName;
            this.startTime = startTime;
            this.endTime = endTime;
            this.spawnInterval = spawnInterval;
            this.spawnCountPerTick = spawnCountPerTick;
            this.maxActiveEnemies = maxActiveEnemies;
            this.hpMultiplier = hpMultiplier;
            this.speedMultiplier = speedMultiplier;
            this.normalExpReward = normalExpReward;
            this.hasElite = hasElite;
            this.eliteInterval = eliteInterval;
            this.eliteSpawnCount = eliteSpawnCount;
            this.eliteExpReward = eliteExpReward;
            this.isBossWave = isBossWave;
            this.bossExpReward = bossExpReward;
        }
    }
}
