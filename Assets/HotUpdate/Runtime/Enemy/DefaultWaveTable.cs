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
                    spawnInterval: 2.4f,
                    spawnCountPerTick: 1,
                    maxActiveEnemies: 11,
                    hpMultiplier: 1.0f,
                    speedMultiplier: 1.08f,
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
                    spawnInterval: 2.0f,
                    spawnCountPerTick: 2,
                    maxActiveEnemies: 18,
                    hpMultiplier: 1.15f,
                    speedMultiplier: 1.22f,
                    normalExpReward: 12,
                    hasElite: true,
                    eliteInterval: 32f,
                    eliteSpawnCount: 1,
                    eliteExpReward: 45,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 3,
                    waveName: "尸潮初现",
                    startTime: 150f,
                    endTime: 240f,
                    spawnInterval: 1.65f,
                    spawnCountPerTick: 2,
                    maxActiveEnemies: 24,
                    hpMultiplier: 1.35f,
                    speedMultiplier: 1.38f,
                    normalExpReward: 14,
                    hasElite: true,
                    eliteInterval: 30f,
                    eliteSpawnCount: 1,
                    eliteExpReward: 55,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 4,
                    waveName: "精英压迫",
                    startTime: 240f,
                    endTime: 360f,
                    spawnInterval: 1.40f,
                    spawnCountPerTick: 3,
                    maxActiveEnemies: 30,
                    hpMultiplier: 1.65f,
                    speedMultiplier: 1.54f,
                    normalExpReward: 16,
                    hasElite: true,
                    eliteInterval: 28f,
                    eliteSpawnCount: 2,
                    eliteExpReward: 65,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 5,
                    waveName: "高压尸潮",
                    startTime: 360f,
                    endTime: 480f,
                    spawnInterval: 1.18f,
                    spawnCountPerTick: 3,
                    maxActiveEnemies: 36,
                    hpMultiplier: 2.00f,
                    speedMultiplier: 1.68f,
                    normalExpReward: 18,
                    hasElite: true,
                    eliteInterval: 26f,
                    eliteSpawnCount: 2,
                    eliteExpReward: 80,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 6,
                    waveName: "决战前夜",
                    startTime: 480f,
                    endTime: 600f,
                    spawnInterval: 1.00f,
                    spawnCountPerTick: 4,
                    maxActiveEnemies: 42,
                    hpMultiplier: 2.40f,
                    speedMultiplier: 1.82f,
                    normalExpReward: 20,
                    hasElite: true,
                    eliteInterval: 25f,
                    eliteSpawnCount: 3,
                    eliteExpReward: 95,
                    isBossWave: false,
                    bossExpReward: 500),

                new WaveConfig(
                    waveIndex: 7,
                    waveName: "终焉降临",
                    startTime: 600f,
                    endTime: 99999f,
                    spawnInterval: 2.6f,
                    spawnCountPerTick: 2,
                    maxActiveEnemies: 14,
                    hpMultiplier: 2.80f,
                    speedMultiplier: 1.88f,
                    normalExpReward: 22,
                    hasElite: true,
                    eliteInterval: 45f,
                    eliteSpawnCount: 1,
                    eliteExpReward: 110,
                    isBossWave: true,
                    bossExpReward: 500)
            };
        }
    }
}
