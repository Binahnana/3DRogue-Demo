using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// 第二期改造回归测试：覆盖顶部下一波刷新倒计时与字形覆盖率、定向扇区包抄与贴墙回退、
    /// Boss 毁灭冲锋预警/单次伤害/撞墙刹停、以及 Boss 裂地冲击波/狂暴二阶段/8 向弹幕清场/对象池复用复位。
    /// </summary>
    public sealed class Phase2PressureAndBossSkillsPlayModeTests
    {
        private const string ZombiePrefabPath = "Assets/Resource/Prefab/Zombie.prefab";
        private const string ZombiePlusPrefabPath = "Assets/Resource/Prefab/ZombiePlus.prefab";
        private const string BossPrefabPath = "Assets/Resource/Prefab/Boss.prefab";
        private const string LiberationFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private static readonly string[] FactoryObjectNames =
        {
            "WaveHudOverlay",
            "HudUtilityBar",
            "HudUtilityMenuOverlay",
            "DeathMenuOverlay",
            "LevelUpPanel",
            "BossProjectilePool"
        };

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            BossTelegraphVisual.DespawnAllOrbs();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.Destroy(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            DestroyComponentOwners<BossTelegraphVisual>();
            DestroyComponentOwners<WaveHudController>();
            DestroyComponentOwners<EventSystem>();
            DestroyComponentOwners<Canvas>();

            for (int i = 0; i < FactoryObjectNames.Length; i++)
            {
                DestroyByName(FactoryObjectNames[i]);
            }
        }

        private GameObject Track(GameObject go)
        {
            if (go != null)
            {
                _createdObjects.Add(go);
            }

            return go;
        }

        private static void DestroyByName(string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            while (go != null)
            {
                go.SetActive(false);
                Object.DestroyImmediate(go);
                go = GameObject.Find(objectName);
            }
        }

        private static void DestroyComponentOwners<T>() where T : Component
        {
            T[] found = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && found[i].gameObject != null)
                {
                    Object.Destroy(found[i].gameObject);
                }
            }
        }

        private static GameObject LoadPrefab(string path)
        {
#if UNITY_EDITOR
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, $"未找到预制体: {path}");
            return prefab;
#else
            Assert.Fail("此测试需要在 Unity Editor PlayMode 下加载预制体资产。");
            return null;
#endif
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

        private (
            GameObject playerGo,
            PlayerController playerCtrl,
            PlayerHealth health,
            PlayerExperience exp,
            PistolWeapon weapon) CreatePlayerRig(Vector3 position, float maxHealth = 200f, float invulnerabilityDuration = 0f)
        {
            GameObject playerGo = Track(new GameObject("TestPhase2Player"));
            playerGo.transform.position = position;

            var playerCtrl = playerGo.AddComponent<PlayerController>();
            var health = playerGo.AddComponent<PlayerHealth>();
            health.ConfigureForTesting(maxHealth: maxHealth, invulnerabilityDuration: invulnerabilityDuration);

            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(playerGo.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 1.2f, 0.5f);
            var weapon = playerGo.AddComponent<PistolWeapon>();

            Physics.SyncTransforms();
            return (playerGo, playerCtrl, health, exp, weapon);
        }

        private (EnemySpawner enemySpawner, WaveSpawner waveSpawner) CreateSpawnerRig(
            GameObject playerGo,
            PlayerController playerCtrl,
            PlayerExperience exp,
            bool includeEliteAndBoss)
        {
            GameObject spawnerGo = Track(new GameObject("TestPhase2SpawnerRig"));
            spawnerGo.SetActive(false);

            var enemySpawner = spawnerGo.AddComponent<EnemySpawner>();
            var waveSpawner = spawnerGo.AddComponent<WaveSpawner>();

            enemySpawner.SetAutoBootstrapGameUi(false);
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
                new EnemySpawnEntry("Zombie", LoadPrefab(ZombiePrefabPath), "Zombie", 1f, 10, 0f, 2)
            };

            if (includeEliteAndBoss)
            {
                entries.Add(new EnemySpawnEntry("ZombiePlus", LoadPrefab(ZombiePlusPrefabPath), "ZombiePlus", 0f, 45, 0f, 1));
                entries.Add(new EnemySpawnEntry("Boss", LoadPrefab(BossPrefabPath), "Boss", 0f, 500, 0f, 1));
            }

            enemySpawner.SetSpawnEntries(entries);
            enemySpawner.SetExternalDriveOnly(true);
            spawnerGo.SetActive(true);

            waveSpawner.SetWaves(DefaultWaveTable.CreateWaves());
            waveSpawner.BindTarget(playerGo.transform, playerCtrl, exp);
            waveSpawner.StartWaves();

            return (enemySpawner, waveSpawner);
        }

        private static void RepositionEntity(GameObject go, Vector3 position, Quaternion rotation)
        {
            var agent = go.GetComponent<NavMeshAgent>();
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.Warp(position);
            }

            go.transform.SetPositionAndRotation(position, rotation);
        }

        [UnityTest]
        public IEnumerator WaveHud_ShowsNextWaveCountdown_UrgentThreshold_BossCountdown_Victory_AndFontGlyphs()
        {
            var (playerGo, playerCtrl, _, exp, weapon) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: true);

            WaveHudController waveHud = WaveHudFactory.CreateOrFind();
            waveHud.Bind(waveSpawner, enemySpawner, playerGo.transform, playerCtrl, weapon);
            yield return null;

            // Wave 1 (t = 10s)
            waveSpawner.SetElapsedTimeForTesting(10f, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.05f);
            yield return null;
            StringAssert.Contains("下一波怪物刷新倒计时", waveHud.NextWaveCountdownDisplayText);
            StringAssert.Contains("00:50", waveHud.NextWaveCountdownDisplayText);

            // Wave 1 临近切换 (t = 54s)
            waveSpawner.SetElapsedTimeForTesting(54f, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.05f);
            yield return null;
            StringAssert.Contains("下一波怪物刷新倒计时", waveHud.NextWaveCountdownDisplayText);
            StringAssert.Contains("00:06", waveHud.NextWaveCountdownDisplayText);

            // Wave 6 (t = 550s)
            waveSpawner.SetElapsedTimeForTesting(550f, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.05f);
            yield return null;
            StringAssert.Contains("关底 Boss 降临倒计时", waveHud.NextWaveCountdownDisplayText);
            StringAssert.Contains("00:50", waveHud.NextWaveCountdownDisplayText);

            // Wave 7 (t = 600s) 刷出 Boss
            waveSpawner.SetElapsedTimeForTesting(600f, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            yield return null;
            Assert.IsTrue(waveSpawner.BossSpawned, "t=600s 时第 7 波应刷出关底 Boss。");
            StringAssert.Contains("终焉决战", waveHud.NextWaveCountdownDisplayText);

            // 击杀 Boss 后显示作战胜利
            var bossZombie = waveSpawner.ActiveBossTracker.GetComponent<ZombieController>();
            Assert.IsNotNull(bossZombie, "关底 Boss 实例应挂载 ZombieController。");
            bossZombie.Kill();
            yield return null;
            StringAssert.Contains("作战胜利", waveHud.NextWaveCountdownDisplayText);

#if UNITY_EDITOR
            var libFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationFontPath);
            Assert.IsNotNull(libFont, $"未找到主字体: {LiberationFontPath}");

            const string requiredChars = "下一波怪物刷新倒计时关底降临存活防线守卫成功大幅提升冲锋裂地弹幕强化终焉决战";
            for (int i = 0; i < requiredChars.Length; i++)
            {
                char c = requiredChars[i];
                Assert.IsTrue(libFont.HasCharacter(c, true, true), $"TMP 主字体及回退链缺少字符: '{c}' (U+{(int)c:X4})");
            }
#endif
        }

        [UnityTest]
        public IEnumerator FlankingSpawn_DirectionalRingBias_WallFallback_AndWaveSpawnerMovementTracking()
        {
            var (playerGo, playerCtrl, _, exp, _) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: false);
            yield return null;

            // 1. 定向扇区偏向校验
            playerGo.transform.position = Vector3.zero;
            Physics.SyncTransforms();

            for (int i = 0; i < 12; i++)
            {
                bool found = enemySpawner.TryFindDirectionalRingSpawnPosition(14f, Vector3.forward, 45f, out Vector3 pos);
                Assert.IsTrue(found, $"第 {i + 1} 次定向扇区采样应成功返回可用点。");
                Assert.GreaterOrEqual(pos.x, -20f);
                Assert.LessOrEqual(pos.x, 20f);
                Assert.GreaterOrEqual(pos.z, -20f);
                Assert.LessOrEqual(pos.z, 20f);

                Vector3 dir = pos - playerGo.transform.position;
                dir.y = 0f;
                Assert.Greater(dir.sqrMagnitude, 0.01f);
                float dot = Vector3.Dot(dir.normalized, Vector3.forward);
                Assert.Greater(dot, 0.60f, $"第 {i + 1} 次定向采样方向偏离过大: dot={dot:F3}, pos={pos}");
            }

            // 2. 靠墙角落回退校验
            playerGo.transform.position = new Vector3(19f, 0f, 19f);
            Physics.SyncTransforms();

            for (int i = 0; i < 6; i++)
            {
                bool found = enemySpawner.TryFindDirectionalRingSpawnPosition(
                    16f,
                    new Vector3(1f, 0f, 1f),
                    35f,
                    out Vector3 cornerPos);
                Assert.IsTrue(found, $"靠墙角落第 {i + 1} 次采样应通过回退机制返回有效点。");
                Assert.GreaterOrEqual(cornerPos.x, -20f);
                Assert.LessOrEqual(cornerPos.x, 20f);
                Assert.GreaterOrEqual(cornerPos.z, -20f);
                Assert.LessOrEqual(cornerPos.z, 20f);
            }

            // 3. 波次追击包抄方向追踪联动
            playerGo.transform.position = Vector3.zero;
            Physics.SyncTransforms();
            waveSpawner.SetElapsedTimeForTesting(waveSpawner.Waves[1].startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);

            for (int i = 0; i < 8; i++)
            {
                playerGo.transform.position += Vector3.right * 0.55f;
                Physics.SyncTransforms();
                waveSpawner.StepForTesting(0.1f);
            }

            Assert.IsTrue(waveSpawner.HasActiveFlankDirection, "玩家持续沿 +X 移动后应激活包抄追踪方向。");
            float flankDot = Vector3.Dot(waveSpawner.CurrentFlankDirection.normalized, Vector3.right);
            Assert.Greater(flankDot, 0.7f, $"包抄方向应指向玩家前进方向 +X，实际 dot={flankDot:F3}, dir={waveSpawner.CurrentFlankDirection}");
        }

        [UnityTest]
        public IEnumerator BossSkill_ChargeTelegraphDashDamagesTargetOnce_AndStopsOnWall()
        {
            GameObject bossPrefab = LoadPrefab(BossPrefabPath);

#if UNITY_EDITOR
            Assert.IsNotNull(bossPrefab.GetComponent<BossSkillController>(), "Boss.prefab 根节点必须预挂 BossSkillController。");
            Renderer[] prefabRenderers = bossPrefab.GetComponentsInChildren<Renderer>(true);
            Assert.AreEqual(13, prefabRenderers.Length, "Boss.prefab 子级 Renderer 总数必须保持为 13（预警可视化不得污染预制体层级）。");
#endif

            var (playerGo, _, health, _, _) = CreatePlayerRig(new Vector3(0f, 0f, 8f), maxHealth: 200f, invulnerabilityDuration: 0f);
            GameObject bossGo = Track(Object.Instantiate(bossPrefab, Vector3.zero, Quaternion.identity));
            var bossZombie = bossGo.GetComponent<ZombieController>();
            var bossSkill = bossGo.GetComponent<BossSkillController>();
            Assert.IsNotNull(bossZombie);
            Assert.IsNotNull(bossSkill);

            yield return null;

            RepositionEntity(bossGo, Vector3.zero, Quaternion.identity);
            bossZombie.SetTarget(playerGo.transform);
            bossSkill.ConfigureForTesting(initialSkillDelay: 10f, chargeWindup: 0.12f, recoverDuration: 0.08f);
            Physics.SyncTransforms();

            float startHp = health.CurrentHealth;
            bossSkill.ForceTriggerChargeForTesting();

            Assert.IsTrue(bossSkill.IsExecutingSkill, "触发冲锋后 IsExecutingSkill 应立即为 true。");
            Assert.AreEqual(BossSkillController.SkillCharge, bossSkill.ActiveSkillType, "触发冲锋后 ActiveSkillType 应为 SkillCharge。");
            Assert.IsTrue(bossZombie.ExternalActionLocked, "冲锋期间应锁定普通僵尸状态机。");

            float elapsed = 0f;
            while (bossSkill.IsExecutingSkill && elapsed < 2.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.IsFalse(bossSkill.IsExecutingSkill, "冲锋技能应在 2.5s 内正常结束。");
            Assert.Greater(bossGo.transform.position.z, 5.0f, $"冲锋结束后 Boss Z 坐标应前进超过 5.0m，实际 z={bossGo.transform.position.z:F2}");
            Assert.AreEqual(42f, startHp - health.CurrentHealth, 0.5f, "单次冲锋应严格仅命中目标一次并造成 42 点伤害。");
            Assert.IsFalse(bossZombie.ExternalActionLocked, "冲锋结束后应解除 ExternalActionLocked。");

            // 撞墙刹停校验
            RepositionEntity(bossGo, Vector3.zero, Quaternion.identity);
            playerGo.transform.position = new Vector3(0f, 0f, 10f);

            GameObject wallGo = Track(new GameObject("TestBossChargeWall"));
            wallGo.transform.position = new Vector3(0f, 1.5f, 3.5f);
            var wallCollider = wallGo.AddComponent<BoxCollider>();
            wallCollider.size = new Vector3(6f, 3f, 1f);
            wallCollider.isTrigger = false;
            Physics.SyncTransforms();

            bossSkill.ForceTriggerChargeForTesting();

            elapsed = 0f;
            while (bossSkill.IsExecutingSkill && elapsed < 2.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.IsFalse(bossSkill.IsExecutingSkill, "撞墙冲锋应在 2.5s 内结束。");
            Assert.Less(bossGo.transform.position.z, 3.2f, $"冲锋应被实体墙刹停，不得穿墙，实际 z={bossGo.transform.position.z:F2}");
            Assert.IsFalse(bossZombie.ExternalActionLocked, "撞墙刹停结束后应解除 ExternalActionLocked。");
        }

        [UnityTest]
        public IEnumerator BossSkill_GroundSlamEnragePhaseTwo_SpawnsRadialOrbs_CleansOnDeath_AndResetsOnPoolReuse()
        {
            var (playerGo, playerCtrl, health, exp, weapon) = CreatePlayerRig(Vector3.zero, maxHealth: 500f, invulnerabilityDuration: 0f);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: true);

            WaveHudController waveHud = WaveHudFactory.CreateOrFind();
            waveHud.Bind(waveSpawner, enemySpawner, playerGo.transform, playerCtrl, weapon);
            yield return null;

            WaveConfig wave7 = waveSpawner.Waves[waveSpawner.Waves.Count - 1];
            waveSpawner.SetElapsedTimeForTesting(wave7.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            yield return null;

            Assert.IsTrue(waveSpawner.BossSpawned, "第 7 波应刷出正式 Boss。");
            EnemySpawnTracker bossTracker = waveSpawner.ActiveBossTracker;
            Assert.IsNotNull(bossTracker);
            GameObject originalBossGo = bossTracker.gameObject;

            var bossZombie = bossTracker.GetComponent<ZombieController>();
            var bossSkill = bossTracker.GetComponent<BossSkillController>();
            Assert.IsNotNull(bossZombie);
            Assert.IsNotNull(bossSkill);

            // 将玩家放置在距 Boss 3.5m 处，便于检验震地伤害
            Vector3 bossPos = bossTracker.transform.position;
            playerGo.transform.position = bossPos + Vector3.forward * 3.5f;
            Physics.SyncTransforms();

            bossSkill.ConfigureForTesting(initialSkillDelay: 10f, slamWindup: 0.12f, recoverDuration: 0.06f);
            bossZombie.ConfigureTimingsForTesting(deathDespawnDelay: 0.12f);

            // 1. 一阶段裂地冲击波：伤害 38，不生成能量弹
            float hpBeforeSlam1 = health.CurrentHealth;
            bossSkill.ForceTriggerSlamForTesting();

            float elapsed = 0f;
            while (bossSkill.IsExecutingSkill && elapsed < 2.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.IsFalse(bossSkill.IsExecutingSkill, "一阶段裂地冲击波应在 2.0s 内完成。");
            Assert.AreEqual(38f, hpBeforeSlam1 - health.CurrentHealth, 0.5f, "一阶段裂地冲击波应造成 38 点伤害。");
            Assert.AreEqual(0, BossTelegraphVisual.ActiveOrbCount, "一阶段裂地冲击波不应发射狂暴能量弹。");

            // 2. 50% 血狂暴二阶段与移速正交性
            float baseSpeed = bossZombie.CurrentMoveSpeed;
            int receivedPhase = -1;
            bossSkill.OnPhaseChanged += (_, phase) => receivedPhase = phase;

            Assert.IsTrue(bossZombie.TakeDamage(bossZombie.MaxHealth * 0.55f, Vector3.back));
            yield return null;

            Assert.IsTrue(bossSkill.IsEnraged, "血量跌破 50% 后应进入狂暴态。");
            Assert.AreEqual(2, bossSkill.CurrentPhase, "狂暴后 CurrentPhase 应为 2。");
            Assert.AreEqual(2, receivedPhase, "OnPhaseChanged 事件应收到阶段 2。");
            Assert.AreEqual(baseSpeed * 1.22f, bossZombie.CurrentMoveSpeed, 0.05f, "狂暴后移速应乘以 1.22 倍。");

            bossZombie.SetExternalSpeedMultiplier(0.75f);
            Assert.AreEqual(baseSpeed * 1.22f * 0.75f, bossZombie.CurrentMoveSpeed, 0.05f, "狂暴倍率与外部减速倍率应正交叠加，互不覆盖。");
            Assert.IsTrue(waveHud.IsWaveBannerVisible, "Boss 进入狂暴二阶段后应弹出狂暴预警横幅。");

            // 3. 二阶段裂地 + 8 向能量弹 + 死亡瞬时清场
            bossSkill.ForceTriggerSlamForTesting();

            elapsed = 0f;
            while (BossTelegraphVisual.ActiveOrbCount == 0 && elapsed < 1.5f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.AreEqual(8, BossTelegraphVisual.ActiveOrbCount, "二阶段裂地冲击波释放时应同时生成 8 枚能量弹。");

            bossZombie.Kill();
            Assert.IsFalse(bossSkill.IsExecutingSkill, "Boss 死亡瞬间应终止正在执行的技能。");
            Assert.IsFalse(bossZombie.ExternalActionLocked, "Boss 死亡瞬间应解除行动锁。");
            Assert.AreEqual(0, BossTelegraphVisual.ActiveOrbCount, "Boss 死亡瞬间应清空场上全部残留能量弹。");

            // 4. 对象池回收与复用彻底复位
            elapsed = 0f;
            while (originalBossGo.activeInHierarchy && elapsed < 2.0f)
            {
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.IsFalse(originalBossGo.activeInHierarchy, "Boss 死亡延迟结束后应回收到对象池。");

            EnemySpawnTracker reusedTracker = enemySpawner.SpawnById(
                "Boss",
                14f,
                hpMultiplier: wave7.hpMultiplier,
                speedMultiplier: wave7.speedMultiplier,
                isElite: true,
                isBoss: true);
            Assert.IsNotNull(reusedTracker, "应能从对象池再次复用生成 Boss。");
            Assert.AreSame(originalBossGo, reusedTracker.gameObject, "重新刷出的 Boss 应复用刚才回池的同一实例。");

            var reusedZombie = reusedTracker.GetComponent<ZombieController>();
            var reusedSkill = reusedTracker.GetComponent<BossSkillController>();
            Assert.IsNotNull(reusedZombie);
            Assert.IsNotNull(reusedSkill);

            Assert.IsFalse(reusedSkill.IsEnraged, "对象池复用后狂暴标记应复位为 false。");
            Assert.AreEqual(1, reusedSkill.CurrentPhase, "对象池复用后阶段应复位为 1。");
            Assert.IsFalse(reusedZombie.ExternalActionLocked, "对象池复用后行动锁应复位为 false。");
            Assert.AreEqual(baseSpeed, reusedZombie.CurrentMoveSpeed, 0.05f, "对象池复用后移速应恢复为常态（无狂暴或减速残余）。");
        }
    }
}
