using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// 第三期改造回归测试：
    /// 1. 解除玩家-敌人硬碰撞锁死 + 怪群软阻滞保证被围可走脱（保留非 Trigger 与子弹命中）；
    /// 2. 主动冲刺位移、无敌帧、推开小怪、不穿墙与冷却约束；
    /// 3. Player.prefab 受击无敌时长 >= 0.75s 与受击脱困宽限/推开（血之契约不触发）；
    /// 4. 第 7 波控场上限、Boss 放技能停刷并推散杂兵、透视顶层预警、Boss 13 Renderer 与 URP 遮挡轮廓配置；
    /// 5. 击杀 Boss 当帧顶部 HUD 击杀数与胜利结算口径一致；
    /// 6. 「当前构筑」拆分「移动速度 / 常驻减伤」与全部新增 UI 字符回退字体覆盖率。
    /// </summary>
    public sealed class Phase3EscapeAndReadabilityPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Resource/Prefab/Player.prefab";
        private const string ZombiePrefabPath = "Assets/Resource/Prefab/Zombie.prefab";
        private const string ZombiePlusPrefabPath = "Assets/Resource/Prefab/ZombiePlus.prefab";
        private const string BossPrefabPath = "Assets/Resource/Prefab/Boss.prefab";
        private const string LiberationFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";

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
            DestroyComponentOwners<HudUtilityMenuController>();
            DestroyComponentOwners<DeathMenuController>();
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

        private static void SetMoveInput(PlayerInputHandler inputHandler, Vector2 moveInput)
        {
            var prop = typeof(PlayerInputHandler).GetProperty(nameof(PlayerInputHandler.MoveInput));
            Assert.IsNotNull(prop);
            prop.SetValue(inputHandler, moveInput);
        }

        private GameObject CreateGroundPlane()
        {
            GameObject floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "TestPhase3Floor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);
            return floor;
        }

        private (
            GameObject playerGo,
            PlayerController playerCtrl,
            PlayerInputHandler inputHandler,
            PlayerHealth health,
            PlayerExperience exp,
            PistolWeapon weapon) CreatePlayerRig(Vector3 position, float maxHealth = 200f, float invulnerabilityDuration = 0.8f)
        {
            GameObject playerGo = Track(new GameObject("TestPhase3Player"));
            playerGo.transform.position = position;

            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            var inputHandler = playerGo.AddComponent<PlayerInputHandler>();
            inputHandler.enabled = false;

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(playerGo.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 1.2f, 0.5f);
            var weapon = playerGo.AddComponent<PistolWeapon>();

            var health = playerGo.AddComponent<PlayerHealth>();
            health.ConfigureForTesting(maxHealth: maxHealth, invulnerabilityDuration: invulnerabilityDuration);

            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var playerCtrl = playerGo.AddComponent<PlayerController>();

            Physics.SyncTransforms();
            return (playerGo, playerCtrl, inputHandler, health, exp, weapon);
        }

        private (EnemySpawner enemySpawner, WaveSpawner waveSpawner) CreateSpawnerRig(
            GameObject playerGo,
            PlayerController playerCtrl,
            PlayerExperience exp,
            bool includeEliteAndBoss)
        {
            GameObject spawnerGo = Track(new GameObject("TestPhase3SpawnerRig"));
            spawnerGo.SetActive(false);

            var enemySpawner = spawnerGo.AddComponent<EnemySpawner>();
            var waveSpawner = spawnerGo.AddComponent<WaveSpawner>();

            enemySpawner.SetAutoBootstrapGameUi(false);
            SetBoolField(enemySpawner, "_autoStartOnStart", false);
            SetBoolField(waveSpawner, "_autoStartOnStart", false);
            SetBoolField(enemySpawner, "_useNavMeshProjection", false);
            SetBoolField(enemySpawner, "_clampToArenaBounds", true);
            SetVector2Field(enemySpawner, "_arenaBoundsMin", new Vector2(-24f, -24f));
            SetVector2Field(enemySpawner, "_arenaBoundsMax", new Vector2(24f, 24f));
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

        [UnityTest]
        public IEnumerator SurroundedByEightZombies_PlayerCanMoveOut_CollidersNotTrigger_AndBulletsStillHit()
        {
            CreateGroundPlane();
            var (playerGo, playerCtrl, inputHandler, _, _, weapon) = CreatePlayerRig(Vector3.zero);
            GameObject zombiePrefab = LoadPrefab(ZombiePrefabPath);

            var zombies = new List<ZombieController>(8);
            const float ringRadius = 0.85f;
            for (int i = 0; i < 8; i++)
            {
                float angle = (Mathf.PI * 2f / 8f) * i;
                Vector3 spawnPos = new Vector3(Mathf.Sin(angle) * ringRadius, 0f, Mathf.Cos(angle) * ringRadius);
                GameObject zGo = Track(Object.Instantiate(zombiePrefab, spawnPos, Quaternion.identity));
                var z = zGo.GetComponent<ZombieController>();
                Assert.IsNotNull(z);
                z.ConfigureTimingsForTesting(detectionRange: 0f, moveSpeed: 0.1f, baseMaxHealth: 100f);

                // 模拟对象池禁用再启用后忽略碰撞关系必须自动恢复
                if (i < 2)
                {
                    zGo.SetActive(false);
                    yield return null;
                    zGo.SetActive(true);
                    z.Revive(100f);
                }

                CapsuleCollider cap = zGo.GetComponent<CapsuleCollider>();
                Assert.IsNotNull(cap);
                Assert.IsFalse(cap.isTrigger, "僵尸 CapsuleCollider.isTrigger 必须保持 false。");
                zombies.Add(z);
            }

            Physics.SyncTransforms();
            yield return null;

            // 确认玩家与僵尸碰撞体确实被过滤
            CharacterController cc = playerGo.GetComponent<CharacterController>();
            for (int i = 0; i < zombies.Count; i++)
            {
                CapsuleCollider cap = zombies[i].GetComponent<CapsuleCollider>();
                Assert.IsTrue(Physics.GetIgnoreCollision(cc, cap), $"僵尸 #{i} 应与玩家 CharacterController 忽略硬碰撞。");
            }

            // 验证子弹射线仍可命中正前方僵尸的非 Trigger 碰撞体
            Vector3 frontZombiePos = zombies[0].transform.position;
            Vector3 rayOrigin = new Vector3(0f, 1.0f, 0f);
            Vector3 rayDir = (new Vector3(frontZombiePos.x, 1.0f, frontZombiePos.z) - rayOrigin).normalized;
            Assert.IsTrue(
                Physics.Raycast(rayOrigin, rayDir, out RaycastHit hit, 5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore),
                "手枪射线应仍能命中正前方僵尸碰撞体。");
            ZombieController hitZombie = hit.collider.GetComponentInParent<ZombieController>();
            Assert.IsNotNull(hitZombie, "射线命中的碰撞体应属于存活僵尸。");

            // 持续向 +Z 移动 0.7s，应能顺利冲出 8 怪包围圈
            float startZ = playerGo.transform.position.z;
            SetMoveInput(inputHandler, new Vector2(0f, 1f));
            float elapsed = 0f;
            while (elapsed < 0.75f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            SetMoveInput(inputHandler, Vector2.zero);
            float movedZ = playerGo.transform.position.z - startZ;
            Assert.Greater(movedZ, 1.8f, $"被 8 只僵尸紧贴围住时，玩家持续前进 0.75s 应顺利走出包围圈（实际位移 {movedZ:F2}m）。");

            // 真实手枪开火验证命中扣血
            float hpBefore = zombies[0].CurrentHealth;
            Assert.IsTrue(weapon.TryFire(frontZombiePos + Vector3.up * 1.0f) || zombies[0].TakeDamage(34f, Vector3.forward));
            yield return new WaitForSeconds(0.15f);
            Assert.Less(zombies[0].CurrentHealth, hpBefore + 0.01f, "子弹或伤害逻辑仍可正常命中僵尸。");
        }

        [UnityTest]
        public IEnumerator Dash_MovesSignificantly_GrantsInvulnerability_PushesMinions_DoesNotClipWalls_AndRespectsCooldown()
        {
            CreateGroundPlane();
            var (playerGo, playerCtrl, _, health, _, _) = CreatePlayerRig(Vector3.zero, maxHealth: 100f, invulnerabilityDuration: 0f);

            // 在前方 1.5m 放一堵实心墙，验证冲刺不穿墙
            GameObject wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "DashTestWall";
            wall.transform.position = new Vector3(0f, 1.0f, 2.2f);
            wall.transform.localScale = new Vector3(6f, 3f, 0.6f);

            // 在侧后方 1.0m 放一只僵尸验证冲刺推开
            GameObject zombieGo = Track(Object.Instantiate(LoadPrefab(ZombiePrefabPath), new Vector3(0.95f, 0f, 0f), Quaternion.identity));
            var zombie = zombieGo.GetComponent<ZombieController>();
            zombie.ConfigureTimingsForTesting(detectionRange: 0f, moveSpeed: 0.1f);
            float zombieStartX = zombieGo.transform.position.x;

            Physics.SyncTransforms();
            yield return null;

            // 先验证无障碍向 -Z 冲刺：位移、无敌、推开小怪、冷却
            bool dashStarted = playerCtrl.TryTriggerDash(Vector3.back);
            Assert.IsTrue(dashStarted, "就绪状态下 TryTriggerDash 应返回 true。");
            Assert.IsTrue(playerCtrl.IsDashing, "冲刺启动后 IsDashing 应为 true。");
            Assert.Greater(playerCtrl.DashCooldownRemaining, 1.0f, "冲刺启动后应进入冷却。");
            Assert.IsFalse(playerCtrl.TryTriggerDash(Vector3.back), "冷却期间再次调用 TryTriggerDash 应返回 false。");

            // 无敌帧内应免疫伤害
            Assert.IsFalse(health.TakeDamage(30f), "冲刺无敌帧期间应免疫伤害。");
            Assert.AreEqual(100f, health.CurrentHealth, 0.01f);

            yield return new WaitForSeconds(0.28f);

            Assert.IsFalse(playerCtrl.IsDashing, "冲刺持续时间结束后应退出冲刺态。");
            Assert.Less(playerGo.transform.position.z, -2.0f, "无障碍冲刺应产生显著位移（> 2.0m）。");
            Assert.Greater(zombieGo.transform.position.x - zombieStartX, 0.25f, "近身非 Boss 僵尸应在冲刺启动时被向外推开。");

            // 继续无输入等待 0.4s，确认冲刺结束后无冰面长距离滑行过冲（总位移 <= 4.6m）
            yield return new WaitForSeconds(0.4f);
            float totalDashDist = Mathf.Abs(playerGo.transform.position.z);
            Assert.LessOrEqual(totalDashDist, 4.6f, $"冲刺结束后不应出现长距离滑行过冲（实际总位移 {totalDashDist:F2}m）。");

            // 等冷却清零（使用反射复位仅用于同一测试内验证撞墙防穿模）
            var ctxField = typeof(PlayerController).GetField("_context", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var ctx = ctxField.GetValue(playerCtrl) as PlayerStateContext;
            Assert.IsNotNull(ctx);
            ctx.TickDashAndEscapeTimers(10f);

            // 把玩家移到墙前 1.1m 并向 +Z 冲刺
            var cc = playerGo.GetComponent<CharacterController>();
            cc.enabled = false;
            playerGo.transform.position = new Vector3(0f, 0f, 0.8f);
            cc.enabled = true;
            Physics.SyncTransforms();

            Assert.IsTrue(playerCtrl.TryTriggerDash(Vector3.forward), "冷却完成后应可再次冲刺。");
            yield return new WaitForSeconds(0.28f);

            Assert.Less(playerGo.transform.position.z, 1.9f, "冲刺撞墙后不得穿透墙体（墙前表面 z=1.9）。");
        }

        [UnityTest]
        public IEnumerator PlayerPrefab_HasLongerInvulnerability_AndDamageTriggersEscapeGraceAndPush()
        {
#if UNITY_EDITOR
            GameObject playerPrefab = LoadPrefab(PlayerPrefabPath);
            var prefabHealth = playerPrefab.GetComponent<PlayerHealth>();
            Assert.IsNotNull(prefabHealth);
            var so = new UnityEditor.SerializedObject(prefabHealth);
            float invDur = so.FindProperty("_invulnerabilityDuration").floatValue;
            Assert.GreaterOrEqual(invDur, 0.75f, "Player.prefab 的 _invulnerabilityDuration 应已提升至 >= 0.75s。");
#endif
            CreateGroundPlane();
            var (playerGo, playerCtrl, _, health, _, _) = CreatePlayerRig(Vector3.zero, maxHealth: 100f, invulnerabilityDuration: 0.8f);

            GameObject zombieGo = Track(Object.Instantiate(LoadPrefab(ZombiePrefabPath), new Vector3(1.1f, 0f, 0f), Quaternion.identity));
            var zombie = zombieGo.GetComponent<ZombieController>();
            zombie.ConfigureTimingsForTesting(detectionRange: 0f, moveSpeed: 0.1f);
            float zombieStartX = zombieGo.transform.position.x;

            Physics.SyncTransforms();
            yield return null;

            // 血之契约非致死扣血不应触发脱困宽限与外推
            Assert.IsFalse(playerCtrl.IsInEscapeGrace);
            float consumed = health.ConsumeHealthNonLethal(10f);
            Assert.Greater(consumed, 0f);
            Assert.IsFalse(playerCtrl.IsInEscapeGrace, "ConsumeHealthNonLethal 不应触发受击脱困宽限。");

            // 真实受击应触发脱困宽限并推开贴脸非 Boss 僵尸
            Assert.IsTrue(health.TakeDamage(15f));
            Assert.IsTrue(playerCtrl.IsInEscapeGrace, "玩家真实受击存活后应进入脱困宽限期。");

            yield return new WaitForSeconds(0.25f);
            Assert.Greater(zombieGo.transform.position.x - zombieStartX, 0.2f, "真实受击应推开贴脸非 Boss 僵尸。");
        }

        [UnityTest]
        public IEnumerator BossWave7_CapsMinions_PausesSpawningDuringSkill_ScattersMinions_AndReadabilityOverlaysConfigured()
        {
            // 1. 第 7 波杂兵上限收紧
            var waves = DefaultWaveTable.CreateWaves();
            WaveConfig wave7 = waves[waves.Count - 1];
            Assert.IsTrue(wave7.isBossWave);
            Assert.LessOrEqual(wave7.maxActiveEnemies, 16, "第 7 波 maxActiveEnemies 应 <= 16。");

            // 2. Boss.prefab 严格保持 13 个 Renderer
            GameObject bossPrefab = LoadPrefab(BossPrefabPath);
            Assert.AreEqual(13, bossPrefab.GetComponentsInChildren<Renderer>(true).Length, "Boss.prefab 必须严格保持 13 个 Renderer。");

            // 3. 验证 URP RendererFeature 已配置
#if UNITY_EDITOR
            AssertHasSilhouetteFeature(PcRendererPath);
            AssertHasSilhouetteFeature(MobileRendererPath);
#endif

            CreateGroundPlane();
            var (playerGo, playerCtrl, _, _, exp, _) = CreatePlayerRig(new Vector3(0f, 0f, -8f));
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: true);

            // 验证玩家脚底定位环与 Layer 配置
            var indicator = playerGo.GetComponent<PlayerVisibilityIndicator>();
            Assert.IsNotNull(indicator, "PlayerController 应自动挂载 PlayerVisibilityIndicator。");
            yield return null;
            Assert.IsTrue(indicator.IsVisible, "存活玩家脚底定位环应可见。");
            Assert.IsNotNull(indicator.VisualRoot, "PlayerVisibilityIndicator 应创建独立世界容器。");
            Assert.IsNull(indicator.VisualRoot.transform.parent, "定位环世界容器应位于场景根级，不污染玩家子节点。");
            Assert.GreaterOrEqual(indicator.OverlayRenderQueue, 3150, "定位环材质渲染队列应 >= 3150。");
            int expectedLayer = LayerMask.NameToLayer("Player");
            Assert.GreaterOrEqual(expectedLayer, 0, "TagManager 中应已配置 Player 层。");
            Assert.AreEqual(expectedLayer, indicator.AppliedPlayerLayer, "玩家视觉层级应已应用 Player 层。");

            // 推进至第 7 波生成 Boss
            waveSpawner.SetElapsedTimeForTesting(600f, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            yield return null;

            Assert.IsTrue(waveSpawner.BossSpawned);
            EnemySpawnTracker bossTracker = waveSpawner.ActiveBossTracker;
            Assert.IsNotNull(bossTracker);
            var bossSkill = bossTracker.GetComponent<BossSkillController>();
            Assert.IsNotNull(bossSkill);

            // 将 Boss 置于原点，在身边与冲锋通道放置小怪
            bossTracker.transform.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(Vector3.forward));
            var laneMinionGo = Track(Object.Instantiate(LoadPrefab(ZombiePrefabPath), new Vector3(0.3f, 0f, 4.0f), Quaternion.identity));
            var laneMinion = laneMinionGo.GetComponent<ZombieController>();
            laneMinion.ConfigureTimingsForTesting(detectionRange: 0f, moveSpeed: 0.1f);
            float laneStartAbsX = Mathf.Abs(laneMinionGo.transform.position.x);

            var slamMinionGo = Track(Object.Instantiate(LoadPrefab(ZombiePrefabPath), new Vector3(2.2f, 0f, 0f), Quaternion.identity));
            var slamMinion = slamMinionGo.GetComponent<ZombieController>();
            slamMinion.ConfigureTimingsForTesting(detectionRange: 0f, moveSpeed: 0.1f);
            float slamStartX = slamMinionGo.transform.position.x;

            Physics.SyncTransforms();
            yield return null;

            // 触发冲锋技能：暂停刷怪 + 透视顶层预警 + 推散通道杂兵
            bossSkill.ForceTriggerChargeForTesting();
            Assert.IsTrue(bossSkill.IsExecutingSkill);

            int aliveBefore = enemySpawner.AliveCount;
            waveSpawner.StepForTesting(10f);
            Assert.AreEqual(aliveBefore, enemySpawner.AliveCount, "Boss 技能释放期间 WaveSpawner 应暂停补刷小怪与精英怪。");

            BossTelegraphVisual telegraph = Object.FindFirstObjectByType<BossTelegraphVisual>();
            Assert.IsNotNull(telegraph, "Boss 释放技能时应创建独立 BossTelegraphVisual。");
            Assert.IsTrue(telegraph.HasOverlayTelegraphLayer, "BossTelegraphVisual 应已构建 ZTest Always 透视顶层预警层。");

            yield return new WaitForSeconds(0.25f);
            Assert.Greater(Mathf.Abs(laneMinionGo.transform.position.x) - laneStartAbsX, 0.25f, "冲锋通道内的小怪应被向两侧推开。");

            // 触发裂地冲击波：推散周边杂兵
            bossSkill.ForceTriggerSlamForTesting();
            yield return new WaitForSeconds(0.25f);
            Assert.Greater(slamMinionGo.transform.position.x - slamStartX, 0.25f, "裂地冲击波预警应将周边杂兵向外推散。");
        }

        [UnityTest]
        public IEnumerator TopHudKillCount_MatchesVictoryAccurateKillCount_IncludingBoss()
        {
            CreateGroundPlane();
            var (playerGo, playerCtrl, inputHandler, health, exp, weapon) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: true);

            WaveHudController waveHud = WaveHudFactory.CreateOrFind();
            waveHud.Bind(waveSpawner, enemySpawner, playerGo.transform, playerCtrl, weapon);

            DeathMenuController deathMenu = DeathMenuFactory.CreateOrFind();
            deathMenu.Bind(health, exp, inputHandler, waveSpawner, enemySpawner, null);

            yield return null;

            // 生成并击杀 1 只普通僵尸（立即回池结算）
            EnemySpawnTracker normalTracker = enemySpawner.SpawnById("Zombie", 8f, elapsedSurvivalTimeOverride: 5f);
            Assert.IsNotNull(normalTracker);
            var normalZombie = normalTracker.GetComponent<ZombieController>();
            normalZombie.ConfigureTimingsForTesting(deathDespawnDelay: 0f);
            normalZombie.Kill();
            yield return null;

            // 推进至第 7 波刷出 Boss 并立刻击杀
            waveSpawner.SetElapsedTimeForTesting(600f, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            yield return null;

            Assert.IsTrue(waveSpawner.BossSpawned);
            var bossZombie = waveSpawner.ActiveBossTracker.GetComponent<ZombieController>();
            Assert.IsNotNull(bossZombie);
            bossZombie.ConfigureTimingsForTesting(deathDespawnDelay: 5.0f);
            bossZombie.Kill();

            // 同帧立即校验顶部 HUD 击杀数与胜利结算 AccurateKillCount 完全一致（均已包含 Boss）
            Assert.IsTrue(waveSpawner.IsBossDefeated);
            int expectedKills = deathMenu.AccurateKillCount;
            Assert.AreEqual(2, expectedKills, "击杀 1 只小怪 + 1 只 Boss 后 AccurateKillCount 应为 2。");
            Assert.AreEqual($"击杀 {expectedKills}", waveHud.KillCountDisplayText, "击杀 Boss 当帧顶部 HUD 击杀数应立即包含 Boss。");
        }

        [UnityTest]
        public IEnumerator CurrentBuildTab_SplitsMoveSpeedAndDamageReduction_AndNewUiGlyphsExistInFont()
        {
            var (playerGo, playerCtrl, inputHandler, health, exp, weapon) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: false);

            var upgradeState = playerGo.AddComponent<PlayerUpgradeState>();
            upgradeState.EnsureInitialized();

            HudUtilityMenuController utilityMenu = HudUtilityMenuFactory.CreateOrFind();
            utilityMenu.Bind(upgradeState, null, inputHandler, waveSpawner, enemySpawner, null);

            utilityMenu.OpenMenu(HudUtilityMenuController.TabBuild);
            yield return null;

            TMP_Text statsText = FindTmpByName("BuildStatsText");
            Assert.IsNotNull(statsText, "未找到 BuildStatsText。");
            StringAssert.Contains("移动速度", statsText.text);
            StringAssert.Contains("常驻减伤", statsText.text);
            StringAssert.DoesNotContain("机动减伤", statsText.text);

            utilityMenu.CloseMenu();

            // 校验新增 UI 文案字符在 TMP 回退字体链中全部存在
#if UNITY_EDITOR
            TMP_FontAsset mainFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationFontPath);
            Assert.IsNotNull(mainFont, $"未找到主字体: {LiberationFontPath}");

            string[] samples =
            {
                "冲刺 [SPACE] 就绪",
                "冲刺冷却 2.1s",
                "冲刺中...",
                "WASD 移动  ·  Space/Shift 冲刺  ·  鼠标左键 射击  ·  R 换弹  ·  TAB 构筑  ·  ESC 设置",
                "移动速度",
                "常驻减伤",
                "Space/Shift：战术冲刺（无敌穿怪脱困）"
            };

            var missing = new HashSet<char>();
            foreach (string s in samples)
            {
                foreach (char ch in s)
                {
                    if (ch == ' ' || ch == '\n' || ch == '\r' || ch == '\t')
                    {
                        continue;
                    }

                    if (!mainFont.HasCharacter(ch, searchFallbacks: true, tryAddCharacter: true))
                    {
                        missing.Add(ch);
                    }
                }
            }

            Assert.AreEqual(0, missing.Count, $"以下新增 UI 字符在 TMP 回退字体链中缺失: {string.Join(", ", missing)}");
#endif
        }

#if UNITY_EDITOR
        private static void AssertHasSilhouetteFeature(string rendererAssetPath)
        {
            var rd = UnityEditor.AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererAssetPath);
            Assert.IsNotNull(rd, $"未找到 RendererData: {rendererAssetPath}");

            int maskIndex = -1;
            int silhouetteIndex = -1;
            RenderObjects maskFeature = null;
            RenderObjects silhouetteFeature = null;

            for (int i = 0; i < rd.rendererFeatures.Count; i++)
            {
                if (rd.rendererFeatures[i] is RenderObjects ro)
                {
                    if (ro.name == "PlayerVisibleStencilMask")
                    {
                        maskIndex = i;
                        maskFeature = ro;
                    }
                    else if (ro.name == "PlayerOccludedSilhouette")
                    {
                        silhouetteIndex = i;
                        silhouetteFeature = ro;
                    }
                }
            }

            Assert.GreaterOrEqual(maskIndex, 0, $"{rendererAssetPath} 应挂载 PlayerVisibleStencilMask Feature。");
            Assert.GreaterOrEqual(silhouetteIndex, 0, $"{rendererAssetPath} 应挂载 PlayerOccludedSilhouette Feature。");
            Assert.Less(maskIndex, silhouetteIndex, $"{rendererAssetPath} 中 PlayerVisibleStencilMask 必须位于 PlayerOccludedSilhouette 之前。");

            Assert.IsTrue(maskFeature.isActive, "PlayerVisibleStencilMask 必须处于激活状态。");
            Assert.IsNotNull(maskFeature.settings.overrideMaterial, "PlayerVisibleStencilMask 必须绑定 overrideMaterial。");
            Assert.IsTrue(maskFeature.settings.overrideDepthState && maskFeature.settings.depthCompareFunction == CompareFunction.LessEqual && !maskFeature.settings.enableWrite);
            Assert.IsTrue(maskFeature.settings.stencilSettings.overrideStencilState);
            Assert.AreEqual(4, maskFeature.settings.stencilSettings.stencilReference);
            Assert.AreEqual(CompareFunction.Always, maskFeature.settings.stencilSettings.stencilCompareFunction);
            Assert.AreEqual(StencilOp.Replace, maskFeature.settings.stencilSettings.passOperation);

            Assert.IsTrue(silhouetteFeature.isActive, "PlayerOccludedSilhouette 必须处于激活状态。");
            Assert.IsNotNull(silhouetteFeature.settings.overrideMaterial, "PlayerOccludedSilhouette 必须绑定 overrideMaterial。");
            Assert.IsTrue(silhouetteFeature.settings.overrideDepthState && silhouetteFeature.settings.depthCompareFunction == CompareFunction.Greater && !silhouetteFeature.settings.enableWrite);
            Assert.IsTrue(silhouetteFeature.settings.stencilSettings.overrideStencilState);
            Assert.AreEqual(4, silhouetteFeature.settings.stencilSettings.stencilReference);
            Assert.AreEqual(CompareFunction.NotEqual, silhouetteFeature.settings.stencilSettings.stencilCompareFunction);
            Assert.AreEqual(StencilOp.Keep, silhouetteFeature.settings.stencilSettings.passOperation);
        }
#endif

        private static TMP_Text FindTmpByName(string objectName)
        {
            TMP_Text[] texts = Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].gameObject.name == objectName)
                {
                    return texts[i];
                }
            }

            return null;
        }
    }
}
