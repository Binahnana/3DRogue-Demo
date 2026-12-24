using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    public sealed class WaveSpawnerPlayModeTests
    {
        private const string ZombiePrefabPath = "Assets/Resource/Prefab/Zombie.prefab";
        private const string ZombiePlusPrefabPath = "Assets/Resource/Prefab/ZombiePlus.prefab";
        private const string BossPrefabPath = "Assets/Resource/Prefab/Boss.prefab";
        private const string SampleScenePath = "Assets/Scenes/Run.unity";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.Destroy(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        private GameObject Track(GameObject go)
        {
            if (go != null)
            {
                _createdObjects.Add(go);
            }

            return go;
        }

        private static GameObject LoadPrefab(string path)
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, $"未找到预制体: {path}");
            return prefab;
#else
            Assert.Fail("此测试需要在 Unity Editor PlayMode 下加载预制体资产。");
            return null;
#endif
        }

        private (GameObject playerGo, PlayerExperience exp, EnemySpawner enemySpawner, WaveSpawner waveSpawner) CreateWaveRig(
            Vector3 playerPosition,
            int normalPrewarm = 4,
            int elitePrewarm = 2,
            bool includeDedicatedBoss = false,
            int bossPrewarm = 1,
            bool includeZombie2 = false)
        {
            var playerGo = Track(new GameObject("TestWavePlayer"));
            playerGo.transform.position = playerPosition;
            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var spawnerGo = Track(new GameObject("TestWaveSpawnerRig"));
            spawnerGo.SetActive(false);

            var enemySpawner = spawnerGo.AddComponent<EnemySpawner>();
            var waveSpawner = spawnerGo.AddComponent<WaveSpawner>();

            // 先关闭自动启动以便测试使用 StepForTesting 精确步进
            SetBoolField(enemySpawner, "_autoStartOnStart", false);
            SetBoolField(waveSpawner, "_autoStartOnStart", false);
            SetBoolField(enemySpawner, "_useNavMeshProjection", false);
            SetBoolField(enemySpawner, "_clampToArenaBounds", true);
            SetVector2Field(enemySpawner, "_arenaBoundsMin", new Vector2(-20f, -20f));
            SetVector2Field(enemySpawner, "_arenaBoundsMax", new Vector2(20f, 20f));
            SetFloatField(enemySpawner, "_minDistanceFromPlayer", 7f);
            SetFloatField(enemySpawner, "_clearanceRadius", 0.35f);

            var entries = new List<EnemySpawnEntry>
            {
                new EnemySpawnEntry("Zombie", LoadPrefab(ZombiePrefabPath), "Zombie", 1f, 10, 0f, normalPrewarm),
                new EnemySpawnEntry("ZombiePlus", LoadPrefab(ZombiePlusPrefabPath), "ZombiePlus", 0f, 45, 0f, elitePrewarm)
            };

            if (includeZombie2)
            {
                entries.Add(new EnemySpawnEntry("Zombie2", LoadPrefab("Assets/Resource/Prefab/Zombie2.prefab"), "Zombie2", 1f, 10, 0f, normalPrewarm));
            }

            if (includeDedicatedBoss)
            {
                entries.Add(new EnemySpawnEntry("Boss", LoadPrefab(BossPrefabPath), "Boss", 0f, 500, 0f, bossPrewarm));
            }

            enemySpawner.SetSpawnEntries(entries);
            enemySpawner.SetExternalDriveOnly(true);
            spawnerGo.SetActive(true);

            waveSpawner.SetWaves(DefaultWaveTable.CreateWaves());
            waveSpawner.BindTarget(playerGo.transform, null, exp);
            waveSpawner.StartWaves();

            return (playerGo, exp, enemySpawner, waveSpawner);
        }

        private static int ComputeScaledExp(int baseExp, float hpMultiplier)
        {
            float expHpScale = hpMultiplier > 1f ? Mathf.Sqrt(hpMultiplier) : 1f;
            return baseExp > 0 ? Mathf.Max(baseExp, Mathf.RoundToInt(baseExp * expHpScale)) : 0;
        }

        private static void SetBoolField(object target, string fieldName, bool value)
        {
            var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"未找到字段 {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static void SetFloatField(object target, string fieldName, float value)
        {
            var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"未找到字段 {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        private static void SetVector2Field(object target, string fieldName, Vector2 value)
        {
            var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"未找到字段 {target.GetType().Name}.{fieldName}");
            field.SetValue(target, value);
        }

        [Test]
        public void DefaultWaveTable_CoversTenMinutesWithProgressiveDifficultyAndBossWave()
        {
            List<WaveConfig> waves = DefaultWaveTable.CreateWaves();
            Assert.IsNotNull(waves);
            Assert.AreEqual(7, waves.Count, "默认波次表应包含 7 波。");

            Assert.AreEqual(0f, waves[0].startTime, 0.001f, "第 1 波应从 0s 开始。");
            Assert.IsFalse(waves[0].hasElite, "第 1 波应为热身波（无精英）。");
            Assert.IsFalse(waves[0].isBossWave, "第 1 波不应为 Boss 波。");

            for (int i = 0; i < waves.Count; i++)
            {
                WaveConfig w = waves[i];
                Assert.AreEqual(i + 1, w.waveIndex, $"第 {i + 1} 项 waveIndex 应为 {i + 1}。");
                Assert.IsNotEmpty(w.waveName);
                Assert.Greater(w.endTime, w.startTime, $"Wave {w.waveIndex} endTime 应大于 startTime。");
                Assert.Greater(w.spawnInterval, 0f);
                Assert.Greater(w.spawnCountPerTick, 0);
                Assert.Greater(w.maxActiveEnemies, 0);
                Assert.Greater(w.normalExpReward, 0);

                if (i > 0)
                {
                    WaveConfig prev = waves[i - 1];
                    Assert.AreEqual(prev.endTime, w.startTime, 0.001f, $"Wave {w.waveIndex} 应与上一波时间无缝衔接。");
                    Assert.Greater(w.hpMultiplier, prev.hpMultiplier, $"Wave {w.waveIndex} hpMultiplier 应严格递增。");
                    Assert.Greater(w.speedMultiplier, prev.speedMultiplier, $"Wave {w.waveIndex} speedMultiplier 应严格递增。");
                    Assert.IsTrue(w.hasElite, $"Wave {w.waveIndex}（第 2 波起）应启用精英轨道。");
                }
            }

            WaveConfig bossWave = waves[waves.Count - 1];
            Assert.GreaterOrEqual(bossWave.startTime, 600f, "终焉 Boss 波应在 10 分钟（600s）时开始。");
            Assert.Greater(bossWave.endTime, 600f);
            Assert.IsTrue(bossWave.isBossWave, "第 7 波应标记为 Boss 波。");
            Assert.Greater(bossWave.bossExpReward, 0);
        }

        [UnityTest]
        public IEnumerator WaveSpawner_SpawnsNormalEnemiesUpToCap_AppliesMultipliers_AndRecoversOnKill()
        {
            var (_, exp, enemySpawner, waveSpawner) = CreateWaveRig(Vector3.zero);
            yield return null;

            Assert.IsTrue(waveSpawner.IsRunning);
            Assert.IsTrue(enemySpawner.IsReady);
            Assert.IsTrue(enemySpawner.ExternalDriveOnly);
            Assert.AreEqual(1, waveSpawner.CurrentWaveIndex);

            // 切换到第 2 波验证 hp/speed 倍率与数量上限
            WaveConfig wave2 = waveSpawner.Waves[1];
            waveSpawner.SetElapsedTimeForTesting(wave2.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            Assert.AreEqual(2, waveSpawner.CurrentWaveIndex);

            // 单次推进到足以触发普通怪刷出
            waveSpawner.StepForTesting(wave2.spawnInterval);
            Assert.AreEqual(wave2.spawnCountPerTick, waveSpawner.ActiveEnemyCount, "应按 Wave 2 的 spawnCountPerTick 刷出普通怪。");

            EnemySpawnTracker sampleTracker = enemySpawner.ActiveEnemies[0];
            var sampleZombie = sampleTracker.GetComponent<ZombieController>();
            Assert.IsNotNull(sampleZombie);
            Assert.IsFalse(sampleZombie.IsEliteInstance);
            Assert.IsFalse(sampleZombie.IsBossInstance);
            Assert.AreEqual(sampleZombie.BaseMaxHealth * wave2.hpMultiplier, sampleZombie.MaxHealth, 0.01f, "普通怪应应用波次生命倍率。");
            Assert.AreEqual(sampleZombie.ConfiguredMoveSpeed * wave2.speedMultiplier, sampleZombie.CurrentMoveSpeed, 0.001f, "普通怪应应用波次移速倍率。");

            // 持续推到上限，不应超过 maxActiveEnemies（注意避免跨到 35s 触发精英轨道）
            for (int i = 0; i < 12; i++)
            {
                waveSpawner.StepForTesting(wave2.spawnInterval);
            }

            Assert.AreEqual(wave2.maxActiveEnemies, waveSpawner.ActiveEnemyCount, "普通怪存活数不应超过波次 maxActiveEnemies。");

            // 击杀一只回池并校验恢复补刷
            int expBefore = exp.TotalExp;
            enemySpawner.ActiveEnemies[0].NotifyKilled();
            Assert.AreEqual(wave2.maxActiveEnemies - 1, waveSpawner.ActiveEnemyCount, "击杀回池后存活数应减 1。");
            Assert.AreEqual(expBefore + ComputeScaledExp(wave2.normalExpReward, wave2.hpMultiplier), exp.TotalExp, "击杀普通怪应结算波次缩放后的 normalExpReward。");

            waveSpawner.StepForTesting(wave2.spawnInterval);
            Assert.AreEqual(wave2.maxActiveEnemies, waveSpawner.ActiveEnemyCount, "有空位后下一次 tick 应恢复补刷至上限。");
        }

        [UnityTest]
        public IEnumerator WaveSpawner_SpawnsEliteZombiePlusInEliteWave_AndRespectsBothPauseFlags()
        {
            var (_, exp, enemySpawner, waveSpawner) = CreateWaveRig(Vector3.zero);
            yield return null;

            int changedWaveIndex = 0;
            WaveConfig changedWave = null;
            waveSpawner.OnWaveChanged += (idx, wave) =>
            {
                changedWaveIndex = idx;
                changedWave = wave;
            };

            WaveConfig wave2 = waveSpawner.Waves[1];
            waveSpawner.SetElapsedTimeForTesting(wave2.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);

            Assert.AreEqual(2, changedWaveIndex, "切入第 2 波时应触发 OnWaveChanged。");
            Assert.AreSame(wave2, changedWave);

            // 验证两处暂停开关均有效
            int spawnedBeforePause = enemySpawner.TotalSpawnedCount;
            waveSpawner.SetPaused(true);
            waveSpawner.StepForTesting(wave2.spawnInterval + 1f);
            Assert.AreEqual(spawnedBeforePause, enemySpawner.TotalSpawnedCount, "WaveSpawner.SetPaused(true) 时不应刷怪。");

            waveSpawner.SetPaused(false);
            enemySpawner.SetSpawningPaused(true);
            waveSpawner.StepForTesting(wave2.spawnInterval + 1f);
            Assert.AreEqual(spawnedBeforePause, enemySpawner.TotalSpawnedCount, "EnemySpawner.SetSpawningPaused(true) 时不应刷怪。");
            enemySpawner.SetSpawningPaused(false);

            // 推进至达到精英间隔，验证刷出 ZombiePlus
            waveSpawner.StepForTesting(wave2.eliteInterval);

            EnemySpawnTracker eliteTracker = null;
            for (int i = 0; i < enemySpawner.ActiveEnemies.Count; i++)
            {
                EnemySpawnTracker t = enemySpawner.ActiveEnemies[i];
                if (t != null && string.Equals(t.EnemyId, "ZombiePlus", System.StringComparison.OrdinalIgnoreCase))
                {
                    eliteTracker = t;
                    break;
                }
            }

            Assert.IsNotNull(eliteTracker, "第 2 波到达 eliteInterval 后应刷出 ZombiePlus 精英怪。");
            var eliteZombie = eliteTracker.GetComponent<ZombieController>();
            var healthBar = eliteTracker.GetComponentInChildren<EnemyWorldHealthBar>(true);
            Assert.IsNotNull(eliteZombie);
            Assert.IsTrue(eliteZombie.IsEliteInstance, "精英僵尸应标记 IsEliteInstance == true。");
            Assert.IsFalse(eliteZombie.IsBossInstance, "精英僵尸不应标记 IsBossInstance。");
            Assert.IsNotNull(healthBar, "精英僵尸应带有 EnemyWorldHealthBar。");

            int expBefore = exp.TotalExp;
            eliteTracker.NotifyKilled();
            Assert.AreEqual(expBefore + ComputeScaledExp(wave2.eliteExpReward, wave2.hpMultiplier), exp.TotalExp, "击杀精英怪应结算波次缩放后的 eliteExpReward。");
        }

        [UnityTest]
        public IEnumerator WaveSpawner_SpawnsPlaceholderBossOnceAtTenMinutes_AndRestoresScaleOnPoolReuse()
        {
            var (_, exp, enemySpawner, waveSpawner) = CreateWaveRig(Vector3.zero, normalPrewarm: 2, elitePrewarm: 1);
            yield return null;

            int bossEventCount = 0;
            EnemySpawnTracker bossTracker = null;
            waveSpawner.OnBossSpawned += (tracker, wave) =>
            {
                bossEventCount++;
                bossTracker = tracker;
            };

            WaveConfig wave7 = waveSpawner.Waves[waveSpawner.Waves.Count - 1];
            Assert.IsTrue(wave7.isBossWave);

            waveSpawner.SetElapsedTimeForTesting(wave7.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);

            Assert.AreEqual(7, waveSpawner.CurrentWaveIndex);
            Assert.IsTrue(waveSpawner.BossSpawned, "进入第 7 波后 BossSpawned 应为 true。");
            Assert.AreEqual(1, bossEventCount, "OnBossSpawned 应仅触发 1 次。");
            Assert.IsNotNull(bossTracker);

            GameObject bossGo = bossTracker.gameObject;
            var bossZombie = bossTracker.GetComponent<ZombieController>();
            Assert.IsNotNull(bossZombie);
            Assert.IsTrue(bossZombie.IsBossInstance, "占位 Boss 应标记 IsBossInstance == true。");
            Assert.IsTrue(bossZombie.IsEliteInstance, "占位 Boss 应同时标记 IsEliteInstance == true。");
            Assert.AreEqual(260f * wave7.hpMultiplier * 4.0f, bossZombie.MaxHealth, 0.5f, "占位 Boss 血量应按 260 * hpMul * 4 放大。");
            Assert.AreEqual(1.25f * 1.35f, bossGo.transform.localScale.x, 0.01f, "占位 Boss 体型应按 1.25 * 1.35 放大。");
            Assert.AreEqual(1.25f * 1.35f, bossGo.transform.localScale.y, 0.01f);
            Assert.AreEqual(1.25f * 1.35f, bossGo.transform.localScale.z, 0.01f);

            // 后续继续推进时间，确认不会刷出第二只 Boss
            for (int i = 0; i < 5; i++)
            {
                waveSpawner.StepForTesting(5f);
            }

            Assert.AreEqual(1, bossEventCount, "后续推进时间不应重复生成第二只 Boss。");

            // 击杀 Boss 并验证 bossExpReward
            int expBefore = exp.TotalExp;
            bossTracker.NotifyKilled();
            Assert.AreEqual(expBefore + ComputeScaledExp(wave7.bossExpReward, wave7.hpMultiplier * 4.0f), exp.TotalExp, "击杀关底占位 Boss 应结算波次缩放后的 bossExpReward。");

            // 作为普通精英再次从对象池取出同一实例，验证缩放、标记、移速全部精确还原
            EnemySpawnTracker reusedElite = enemySpawner.SpawnById(
                "ZombiePlus",
                preferredRadius: 12f,
                hpMultiplier: 1.0f,
                speedMultiplier: 1.0f,
                experienceRewardOverride: 45,
                isElite: true,
                isBoss: false,
                scaleMultiplier: 1.0f,
                elapsedSurvivalTimeOverride: 620f);

            Assert.IsNotNull(reusedElite);
            Assert.AreSame(bossGo, reusedElite.gameObject, "应复用刚才回收的同一 ZombiePlus 实例。");
            Assert.AreEqual(1.25f, reusedElite.transform.localScale.x, 0.001f, "复用后 X 缩放应精确还原为 1.25。");
            Assert.AreEqual(1.25f, reusedElite.transform.localScale.y, 0.001f, "复用后 Y 缩放应精确还原为 1.25。");
            Assert.AreEqual(1.25f, reusedElite.transform.localScale.z, 0.001f, "复用后 Z 缩放应精确还原为 1.25。");
            Assert.IsFalse(bossZombie.IsBossInstance, "复用为普通精英后 IsBossInstance 应还原为 false。");
            Assert.IsTrue(bossZombie.IsEliteInstance);
            Assert.AreEqual(bossZombie.ConfiguredMoveSpeed, bossZombie.CurrentMoveSpeed, 0.001f, "复用为普通精英后移速应还原正常。");
        }

        [UnityTest]
        public IEnumerator WaveSpawner_SpawnsDedicatedBossOnceAtTenMinutes_WithBossStatsAndNoPlaceholderScale()
        {
            var (_, exp, enemySpawner, waveSpawner) = CreateWaveRig(
                Vector3.zero,
                normalPrewarm: 2,
                elitePrewarm: 1,
                includeDedicatedBoss: true,
                bossPrewarm: 1);
            yield return null;

            int bossEventCount = 0;
            EnemySpawnTracker bossTracker = null;
            waveSpawner.OnBossSpawned += (tracker, wave) =>
            {
                bossEventCount++;
                bossTracker = tracker;
            };

            WaveConfig wave7 = waveSpawner.Waves[waveSpawner.Waves.Count - 1];
            Assert.IsTrue(wave7.isBossWave);

            waveSpawner.SetElapsedTimeForTesting(wave7.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);

            Assert.AreEqual(7, waveSpawner.CurrentWaveIndex);
            Assert.IsTrue(waveSpawner.BossSpawned, "进入第 7 波后 BossSpawned 应为 true。");
            Assert.AreEqual(1, bossEventCount, "OnBossSpawned 应仅触发 1 次。");
            Assert.IsNotNull(bossTracker);
            Assert.AreEqual("Boss", bossTracker.EnemyId, "配置正式 Boss 条目后应刷出 Boss，而不是 ZombiePlus。");

            GameObject bossGo = bossTracker.gameObject;
            var bossZombie = bossTracker.GetComponent<ZombieController>();
            Assert.IsNotNull(bossZombie);
            Assert.IsTrue(bossZombie.IsBossInstance, "正式 Boss 应标记 IsBossInstance == true。");
            Assert.IsTrue(bossZombie.ImmuneToHitStagger, "正式 Boss 应具备全程受击霸体。");
            Assert.AreEqual(bossZombie.BaseMaxHealth * wave7.hpMultiplier, bossZombie.MaxHealth, 0.5f, "正式 Boss 血量不应再乘以占位 4x。");
            Assert.AreEqual(2.2f, bossGo.transform.localScale.x, 0.01f, "正式 Boss 缩放应保持 (2.2, 2.2, 2.2)，不再乘以占位 1.35x。");
            Assert.AreEqual(2.2f, bossGo.transform.localScale.y, 0.01f);
            Assert.AreEqual(2.2f, bossGo.transform.localScale.z, 0.01f);
            Assert.AreEqual(
                bossZombie.ConfiguredMoveSpeed * wave7.speedMultiplier * waveSpawner.BossSpeedFactor,
                bossZombie.CurrentMoveSpeed,
                0.005f,
                "正式 Boss 移速应按波次移速倍率与 BossSpeedFactor 计算。");

            for (int i = 0; i < 5; i++)
            {
                waveSpawner.StepForTesting(5f);
            }

            Assert.AreEqual(1, bossEventCount, "后续推进时间不应重复刷出第二只 Boss。");

            int expBefore = exp.TotalExp;
            bossTracker.NotifyKilled();
            Assert.AreEqual(expBefore + ComputeScaledExp(wave7.bossExpReward, wave7.hpMultiplier), exp.TotalExp, "击杀正式 Boss 应结算波次缩放后的 bossExpReward。");
        }

        [UnityTest]
        public IEnumerator WaveSpawner_RingSpawnClampsWithinArenaBounds_AndSampleSceneSetupIsValid()
        {
            // 1. 角落边缘安全环形选点校验
            var (_, _, enemySpawner, waveSpawner) = CreateWaveRig(new Vector3(18f, 0f, 18f), normalPrewarm: 8, elitePrewarm: 1);
            yield return null;

            for (int i = 0; i < 8; i++)
            {
                EnemySpawnTracker spawned = enemySpawner.SpawnById("Zombie", preferredRadius: 18f);
                Assert.IsNotNull(spawned, $"角落边缘第 {i + 1} 次环形刷怪应成功返回安全落点。");
                Vector3 pos = spawned.transform.position;
                Assert.GreaterOrEqual(pos.x, -20.001f);
                Assert.LessOrEqual(pos.x, 20.001f);
                Assert.GreaterOrEqual(pos.z, -20.001f);
                Assert.LessOrEqual(pos.z, 20.001f);
            }

            // 清理临时对象后再加载 SampleScene 校验
            waveSpawner.StopWaves(despawnAllActive: true);
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.Destroy(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();
            yield return null;

            // 2. 以 Additive 模式加载 SampleScene 校验 /EnemySpawner 装配，并在断言前卸载以避免污染后续测试
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                SampleScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            Assert.IsNotNull(loadOp);
            while (!loadOp.isDone)
            {
                yield return null;
            }
            yield return null;

            Scene sampleScene = SceneManager.GetSceneByPath(SampleScenePath);
            bool sceneLoaded = sampleScene.IsValid() && sampleScene.isLoaded;
            bool hasSpawnerObj = false;
            bool hasEnemySpawner = false;
            bool hasWaveSpawner = false;
            bool externalDriveOnly = false;
            bool hasZombieEntry = false;
            bool hasZombiePlusEntry = false;
            bool hasBossEntry = false;
            bool enemySpawnerRefMatches = false;
            int waveCount = 0;

            if (sceneLoaded)
            {
                GameObject spawnerObj = null;
                GameObject[] roots = sampleScene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    if (roots[i].name == "EnemySpawner")
                    {
                        spawnerObj = roots[i];
                        break;
                    }
                }

                hasSpawnerObj = spawnerObj != null;
                if (spawnerObj != null)
                {
                    var sceneEnemySpawner = spawnerObj.GetComponent<EnemySpawner>();
                    var sceneWaveSpawner = spawnerObj.GetComponent<WaveSpawner>();
                    hasEnemySpawner = sceneEnemySpawner != null;
                    hasWaveSpawner = sceneWaveSpawner != null;
                    if (sceneEnemySpawner != null)
                    {
                        externalDriveOnly = sceneEnemySpawner.ExternalDriveOnly;
                        hasZombieEntry = sceneEnemySpawner.HasEntry("Zombie");
                        hasZombiePlusEntry = sceneEnemySpawner.HasEntry("ZombiePlus");
                        hasBossEntry = sceneEnemySpawner.HasEntry("Boss");
                    }

                    if (sceneWaveSpawner != null)
                    {
                        enemySpawnerRefMatches = sceneWaveSpawner.EnemySpawner == sceneEnemySpawner;
                        waveCount = sceneWaveSpawner.Waves != null ? sceneWaveSpawner.Waves.Count : 0;
                    }
                }

                AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(sampleScene);
                while (unloadOp != null && !unloadOp.isDone)
                {
                    yield return null;
                }
            }

            Assert.IsTrue(sceneLoaded, "应成功以 Additive 模式加载 SampleScene。");
            Assert.IsTrue(hasSpawnerObj, "SampleScene 中应存在 /EnemySpawner 节点。");
            Assert.IsTrue(hasEnemySpawner, "/EnemySpawner 应挂载 EnemySpawner 组件。");
            Assert.IsTrue(hasWaveSpawner, "/EnemySpawner 应挂载 WaveSpawner 组件。");
            Assert.IsTrue(externalDriveOnly, "SampleScene 中 EnemySpawner 应启用 ExternalDriveOnly。");
            Assert.IsTrue(hasZombieEntry, "EnemySpawner 应配置 Zombie 条目。");
            Assert.IsTrue(hasZombiePlusEntry, "EnemySpawner 应配置 ZombiePlus 条目。");
            Assert.IsTrue(hasBossEntry, "EnemySpawner 应配置 Boss 条目。");
            Assert.IsTrue(enemySpawnerRefMatches, "WaveSpawner 应绑定同对象的 EnemySpawner。");
            Assert.AreEqual(7, waveCount, "SampleScene 中 WaveSpawner 应包含 7 波默认配置。");
#else
            Assert.Inconclusive("SampleScene 加载校验仅在 Unity Editor PlayMode 下执行。");
#endif
        }

        [UnityTest]
        public IEnumerator WaveSpawner_SpawnsBothNormalVariants_WhenConfigured_AndFallsBackWhenEmpty()
        {
            var (_, _, enemySpawner, waveSpawner) = CreateWaveRig(Vector3.zero, normalPrewarm: 4, elitePrewarm: 1, includeZombie2: true);
            yield return null;

            var variantField = typeof(WaveSpawner).GetField("_normalEnemyVariantIds", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(variantField);

            // 1. 未配置变体列表时保持只刷默认 "Zombie"（向后兼容）
            variantField.SetValue(waveSpawner, null);
            WaveConfig wave1 = waveSpawner.Waves[0];
            waveSpawner.SetElapsedTimeForTesting(0.1f, resetTrackTimers: true);
            for (int i = 0; i < 6; i++)
            {
                waveSpawner.StepForTesting(wave1.spawnInterval);
            }

            Assert.Greater(enemySpawner.ActiveEnemies.Count, 0);
            for (int i = 0; i < enemySpawner.ActiveEnemies.Count; i++)
            {
                Assert.AreEqual("Zombie", enemySpawner.ActiveEnemies[i].EnemyId, "未配置变体时应只刷默认 Zombie。");
            }

            // 2. 配置双变体 ["Zombie", "Zombie2"] 后应同时刷出两种普通僵尸
            waveSpawner.ResetWaves(despawnAllActive: true);
            variantField.SetValue(waveSpawner, new[] { "Zombie", "Zombie2" });

            int seenZombie1 = 0;
            int seenZombie2 = 0;
            var waveList = new List<WaveConfig>
            {
                new WaveConfig
                {
                    waveIndex = 1,
                    waveName = "VariantTest",
                    startTime = 0f,
                    endTime = 60f,
                    spawnInterval = 0.2f,
                    spawnCountPerTick = 4,
                    maxActiveEnemies = 30,
                    hpMultiplier = 1f,
                    speedMultiplier = 1f,
                    normalExpReward = 10,
                    hasElite = false,
                    isBossWave = false
                }
            };
            waveSpawner.SetWaves(waveList);
            waveSpawner.SetElapsedTimeForTesting(0f, resetTrackTimers: true);

            for (int i = 0; i < 10; i++)
            {
                waveSpawner.StepForTesting(0.2f);
            }

            for (int i = 0; i < enemySpawner.ActiveEnemies.Count; i++)
            {
                string id = enemySpawner.ActiveEnemies[i].EnemyId;
                if (id == "Zombie") seenZombie1++;
                else if (id == "Zombie2") seenZombie2++;
            }

            Assert.Greater(seenZombie1, 0, $"配置双变体后应刷出 Zombie（实际 Zombie={seenZombie1}, Zombie2={seenZombie2}）。");
            Assert.Greater(seenZombie2, 0, $"配置双变体后应刷出 Zombie2（实际 Zombie={seenZombie1}, Zombie2={seenZombie2}）。");
        }
    }
}
