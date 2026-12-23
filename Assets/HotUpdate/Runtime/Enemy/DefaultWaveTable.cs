using System.Collections.Generic;

namespace Game.HotUpdate
{
    /// <summary>
    /// 默认 10 分钟（600 秒）7 波肉鸽递增节奏表。
    /// </summary>
    public static class DefaultWaveTable
    {
        /// <summary>
        /// 创建一份全新的默认 7 波配置列表。
        /// </summary>
        public static List<WaveConfig> CreateWaves()
        {
            return new List<WaveConfig>(7)
            {
                new WaveConfig(
                    waveIndex: 1,
                    waveName: "初潮热身",
                    startTime: 0f,
                    endTime: 60f,
                    spawnInterval: 2.6f,
                    spawnCountPerTick: 1,
                    maxActiveEnemies: 10,
                    hpMultiplier: 1.0f,
                    speedMultiplier: 1.00f,
                    normalExpReward: 10,
                    hasElite: false,
                    eliteInterval: 40f,
                    eliteSpawnCount: 1,
                    eliteExpReward: 45,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 2,
                    waveName: "感染扩散",
                    startTime: 60f,
                    endTime: 150f,
                    spawnInterval: 2.2f,
                    spawnCountPerTick: 2,
                    maxActiveEnemies: 16,
                    hpMultiplier: 1.15f,
                    speedMultiplier: 1.04f,
                    normalExpReward: 12,
                    hasElite: true,
                    eliteInterval: 35f,
                    eliteSpawnCount: 1,
                    eliteExpReward: 45,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 3,
                    waveName: "尸潮初现",
                    startTime: 150f,
                    endTime: 240f,
                    spawnInterval: 1.8f,
                    spawnCountPerTick: 2,
                    maxActiveEnemies: 22,
                    hpMultiplier: 1.35f,
                    speedMultiplier: 1.08f,
                    normalExpReward: 14,
                    hasElite: true,
                    eliteInterval: 35f,
                    eliteSpawnCount: 1,
                    eliteExpReward: 55,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 4,
                    waveName: "精英压迫",
                    startTime: 240f,
                    endTime: 360f,
                    spawnInterval: 1.5f,
                    spawnCountPerTick: 3,
                    maxActiveEnemies: 28,
                    hpMultiplier: 1.65f,
                    speedMultiplier: 1.12f,
                    normalExpReward: 16,
                    hasElite: true,
                    eliteInterval: 32f,
                    eliteSpawnCount: 2,
                    eliteExpReward: 65,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 5,
                    waveName: "高压尸潮",
                    startTime: 360f,
                    endTime: 480f,
                    spawnInterval: 1.25f,
                    spawnCountPerTick: 3,
                    maxActiveEnemies: 34,
                    hpMultiplier: 2.00f,
                    speedMultiplier: 1.16f,
                    normalExpReward: 18,
                    hasElite: true,
                    eliteInterval: 30f,
                    eliteSpawnCount: 2,
                    eliteExpReward: 80,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 6,
                    waveName: "决战前夜",
                    startTime: 480f,
                    endTime: 600f,
                    spawnInterval: 1.05f,
                    spawnCountPerTick: 4,
                    maxActiveEnemies: 40,
                    hpMultiplier: 2.40f,
                    speedMultiplier: 1.20f,
                    normalExpReward: 20,
                    hasElite: true,
                    eliteInterval: 28f,
                    eliteSpawnCount: 3,
                    eliteExpReward: 95,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 7,
                    waveName: "终焉降临",
                    startTime: 600f,
                    endTime: 99999f,
                    spawnInterval: 1.40f,
                    spawnCountPerTick: 3,
                    maxActiveEnemies: 36,
                    hpMultiplier: 2.80f,
                    speedMultiplier: 1.22f,
                    normalExpReward: 22,
                    hasElite: true,
                    eliteInterval: 40f,
                    eliteSpawnCount: 2,
                    eliteExpReward: 110,
                    isBossWave: true,
                    bossExpReward: 500)
            };
        }
    }
}
