using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// 第一期体验改造回归测试：覆盖结算数据保真、顶部波次/Boss 血条与胜利闭环、
    /// 准星显隐切换、构筑/觉醒图鉴滚动与排序、护盾溢出/前期保底/刷新、以及新增 UI 字体覆盖率。
    /// </summary>
    public sealed class Phase1ExperiencePlayModeTests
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
            "LevelUpPanel"
        };

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<Texture2D> _createdTextures = new List<Texture2D>();

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.Destroy(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            for (int i = 0; i < FactoryObjectNames.Length; i++)
            {
                DestroyByName(FactoryObjectNames[i]);
            }

            // 兜底清理工厂创建的控制器宿主与临时 Canvas / EventSystem
            DestroyComponentOwners<WaveHudController>();
            DestroyComponentOwners<HudUtilityMenuController>();
            DestroyComponentOwners<DeathMenuController>();
            DestroyComponentOwners<LevelUpPanelController>();
            DestroyComponentOwners<EventSystem>();
            DestroyComponentOwners<Canvas>();

            for (int i = _createdTextures.Count - 1; i >= 0; i--)
            {
                if (_createdTextures[i] != null)
                {
                    Object.Destroy(_createdTextures[i]);
                }
            }
            _createdTextures.Clear();
        }

        private GameObject Track(GameObject go)
        {
            if (go != null)
            {
                _createdObjects.Add(go);
            }

            return go;
        }

        private Texture2D Track(Texture2D tex)
        {
            if (tex != null)
            {
                _createdTextures.Add(tex);
            }

            return tex;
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
            PistolWeapon weapon,
            PlayerUpgradeState upgradeState) CreatePlayerRig(Vector3 position)
        {
            GameObject playerGo = Track(new GameObject("TestPhase1Player"));
            playerGo.transform.position = position;

            var playerCtrl = playerGo.AddComponent<PlayerController>();
            var health = playerGo.AddComponent<PlayerHealth>();
            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(playerGo.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 1.2f, 0.5f);
            var weapon = playerGo.AddComponent<PistolWeapon>();

            var upgradeState = playerGo.AddComponent<PlayerUpgradeState>();
            upgradeState.EnsureInitialized(playerCtrl, health, exp, weapon);
            Physics.SyncTransforms();

            return (playerGo, playerCtrl, health, exp, weapon, upgradeState);
        }

        private (EnemySpawner enemySpawner, WaveSpawner waveSpawner) CreateSpawnerRig(
            GameObject playerGo,
            PlayerController playerCtrl,
            PlayerExperience exp,
            bool includeEliteAndBoss)
        {
            GameObject spawnerGo = Track(new GameObject("TestPhase1SpawnerRig"));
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
                new EnemySpawnEntry("Zombie", LoadPrefab(ZombiePrefabPath), "Zombie", 1f, 10, 0f, 4)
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

        private PlayerHudController CreateLightweightHudRig(out TMP_Text healthText)
        {
            var canvasGo = Track(new GameObject("TestHudCanvas", typeof(RectTransform), typeof(Canvas)));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var hudGo = new GameObject("GameplayHUD", typeof(RectTransform));
            hudGo.transform.SetParent(canvasGo.transform, false);
            var controller = hudGo.AddComponent<PlayerHudController>();

            var healthTextGo = new GameObject("HealthText", typeof(RectTransform), typeof(TextMeshProUGUI));
            healthTextGo.transform.SetParent(hudGo.transform, false);
            healthText = healthTextGo.GetComponent<TextMeshProUGUI>();
            healthText.enableAutoSizing = false;

            var healthFillGo = new GameObject("HealthFill", typeof(RectTransform), typeof(Image));
            healthFillGo.transform.SetParent(hudGo.transform, false);
            var healthFill = healthFillGo.GetComponent<Image>();
            healthFill.type = Image.Type.Filled;

            controller.ConfigureForTesting(
                healthFillImage: healthFill,
                healthValueText: healthText);

            return controller;
        }

        [UnityTest]
        public IEnumerator DeathMenu_RepeatedEnemySpawnsAndRebinds_PreservesSurvivalTimeAndKills_AndOpensOnDeath()
        {
            var (playerGo, playerCtrl, health, exp, _, upgradeState) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: false);
            DeathMenuController deathMenu = DeathMenuFactory.CreateOrFind();
            deathMenu.Bind(health, exp, null, waveSpawner, enemySpawner, null, upgradeState);
            yield return null;

            EnemySpawnTracker z1 = enemySpawner.SpawnById("Zombie", 10f);
            EnemySpawnTracker z2 = enemySpawner.SpawnById("Zombie", 11f);
            EnemySpawnTracker z3 = enemySpawner.SpawnById("Zombie", 12f);
            Assert.IsNotNull(z1);
            Assert.IsNotNull(z2);
            Assert.IsNotNull(z3);

            waveSpawner.SetElapsedTimeForTesting(45f, resetTrackTimers: true);
            z1.NotifyKilled();
            z2.NotifyKilled();

            EnemySpawnTracker z4 = enemySpawner.SpawnById("Zombie", 13f);
            Assert.IsNotNull(z4);

            // 模拟高频刷怪与重复绑定：统计值必须保持不清零
            deathMenu.Bind(health, exp, null, waveSpawner, enemySpawner, null, upgradeState);

            Assert.AreEqual(2, deathMenu.AccurateKillCount, "重复刷怪和重绑不应清零已累计击杀数。");
            Assert.GreaterOrEqual(deathMenu.SurvivalSeconds, 45f, "重复刷怪和重绑不应清零存活时间。");

            health.ConfigureForTesting(invulnerabilityDuration: 0f);
            Assert.IsTrue(health.TakeDamage(999f));

            yield return new WaitForSecondsRealtime(1.05f);
            yield return null;

            Assert.IsTrue(deathMenu.IsOpen, "玩家死亡延迟结束后结算面板应打开。");
            Assert.IsFalse(deathMenu.IsVictory, "玩家阵亡结算应为失败态（IsVictory == false）。");
            Assert.AreEqual(2, deathMenu.AccurateKillCount, "死亡结算时击杀数应保留为 2。");
            Assert.GreaterOrEqual(deathMenu.SurvivalSeconds, 45f, "死亡结算时存活时间应保留 >= 45s。");
        }

        [UnityTest]
        public IEnumerator WaveHud_AndBossVictoryLoop_UpdatesWaveBossBar_SuppressesWorldBar_AndTriggersVictory()
        {
            var (playerGo, playerCtrl, health, exp, weapon, upgradeState) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: true);

            WaveHudController waveHud = WaveHudFactory.CreateOrFind();
            waveHud.Bind(waveSpawner, enemySpawner, playerGo.transform, playerCtrl, weapon);

            DeathMenuController deathMenu = DeathMenuFactory.CreateOrFind();
            deathMenu.Bind(health, exp, null, waveSpawner, enemySpawner, null, upgradeState);

            GameObject flowGo = Track(new GameObject("TestLevelUpFlow"));
            var levelUpFlow = flowGo.AddComponent<LevelUpFlowController>();
            levelUpFlow.Bind(exp, health, upgradeState, null, waveSpawner, enemySpawner, null, null);
            yield return null;

            Assert.IsTrue(waveHud.IsOnboardingHintVisible, "开局应显示键位指引条。");
            Assert.IsNull(waveHud.GetComponent<GraphicRaycaster>(), "WaveHudOverlay 不应挂载 GraphicRaycaster 以防阻挡点击。");

            // 推进至第 2 波
            WaveConfig wave2 = waveSpawner.Waves[1];
            waveSpawner.SetElapsedTimeForTesting(wave2.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            yield return null;

            StringAssert.Contains("第 2 波", waveHud.CurrentWaveDisplayText, "切入第 2 波后顶部标题应更新为第 2 波。");
            Assert.IsTrue(waveHud.IsWaveBannerVisible, "切波后应弹出切波横幅。");

            // 刷出至少 1 只普通小怪并推进至第 7 波刷出正式 Boss
            EnemySpawnTracker normalZombie = enemySpawner.SpawnById("Zombie", 10f);
            Assert.IsNotNull(normalZombie);

            int bossDefeatedEvents = 0;
            waveSpawner.OnBossDefeated += (_, __) => bossDefeatedEvents++;

            WaveConfig wave7 = waveSpawner.Waves[waveSpawner.Waves.Count - 1];
            waveSpawner.SetElapsedTimeForTesting(wave7.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            yield return null;

            Assert.IsTrue(waveSpawner.BossSpawned, "第 7 波应刷出正式 Boss。");
            EnemySpawnTracker bossTracker = waveSpawner.ActiveBossTracker;
            Assert.IsNotNull(bossTracker);
            var bossZombie = bossTracker.GetComponent<ZombieController>();
            Assert.IsNotNull(bossZombie);
            var bossWorldBar = bossTracker.GetComponentInChildren<EnemyWorldHealthBar>(true);
            Assert.IsNotNull(bossWorldBar, "Boss 预制体应包含世界空间头顶血条。");

            Assert.IsTrue(waveHud.IsBossBarVisible, "Boss 出场后顶部专属血条应可见。");
            Assert.AreEqual("阶段 I", waveHud.BossPhaseDisplayText);
            Assert.IsTrue(bossWorldBar.IsSuppressedByHud, "Boss 出场后其世界空间血条应被顶部 HUD 抑制。");
            Assert.IsFalse(bossWorldBar.IsVisible, "Boss 世界空间血条被抑制后 IsVisible 应为 false。");

            // 对 Boss 造成超过 55% 血量伤害，校验二阶段切换
            Assert.IsTrue(bossZombie.TakeDamage(bossZombie.MaxHealth * 0.56f, Vector3.back));
            yield return null;
            Assert.AreEqual("狂暴阶段 II", waveHud.BossPhaseDisplayText, "Boss 血量低于 50% 后应切换为狂暴阶段 II。");

            // 击杀 Boss 验证清场、胜利事件单次触发与屏蔽升级三选一抢屏
            bossZombie.Kill();
            yield return null;

            Assert.IsTrue(waveSpawner.IsBossDefeated, "Boss 击杀后 IsBossDefeated 应为 true。");
            Assert.AreEqual(1, bossDefeatedEvents, "OnBossDefeated 应严格仅触发 1 次。");
            Assert.IsFalse(waveHud.IsBossBarVisible, "Boss 击败后顶部血条应隐藏。");
            Assert.IsFalse(normalZombie.gameObject.activeInHierarchy, "Boss 击败后场上剩余普通小怪应被回收清场。");

            // 即使 Boss 击败后再次获得升级经验，也不得弹出三选一面板抢占胜利界面
            exp.AddExperience(exp.ExpToNextLevel * 2);
            yield return null;
            Assert.IsFalse(levelUpFlow.IsSelectionActive, "击败 Boss 后不得弹出升级三选一抢占胜利画面。");

            yield return new WaitForSecondsRealtime(1.3f);
            yield return null;

            Assert.IsTrue(deathMenu.IsOpen, "击败 Boss 延迟结束后应弹出胜利结算面板。");
            Assert.IsTrue(deathMenu.IsVictory, "击败 Boss 结算应标记 IsVictory == true。");
            Assert.GreaterOrEqual(deathMenu.AccurateKillCount, 1, "胜利结算应计入 Boss 击杀数。");
        }

        private static void InvokePrivateMethod(object target, string methodName, params object[] args)
        {
            var method = target.GetType().GetMethod(methodName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"未找到方法 {target.GetType().Name}.{methodName}");
            method.Invoke(target, args);
        }

        private CrosshairCursorController CreateTestCrosshairRig(out RawImage rawImage)
        {
            var canvasGo = Track(new GameObject("TestCrosshairCanvas", typeof(RectTransform), typeof(Canvas)));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var crosshairGo = new GameObject("CrosshairCursor", typeof(RectTransform), typeof(RawImage));
            crosshairGo.transform.SetParent(canvasGo.transform, false);
            rawImage = crosshairGo.GetComponent<RawImage>();

            Texture2D tex = Track(new Texture2D(4, 4, TextureFormat.RGBA32, false));
            tex.Apply(false, false);

            var ctrl = crosshairGo.AddComponent<CrosshairCursorController>();
            ctrl.SetCrosshair(tex);
            return ctrl;
        }

        [UnityTest]
        public IEnumerator CrosshairCursor_DisablingController_HidesRawImage_AndReenablingRestoresIt()
        {
            var ctrl = CreateTestCrosshairRig(out var rawImage);
            yield return null;

            Assert.IsTrue(ctrl.IsCrosshairVisible, "启用且绑定贴图时准星应可见。");
            Assert.IsTrue(rawImage.enabled, "启用且绑定贴图时 RawImage 应启用。");

            ctrl.enabled = false;
            Assert.IsFalse(ctrl.IsCrosshairVisible, "禁用准星控制器后 IsCrosshairVisible 应为 false。");
            Assert.IsFalse(rawImage.enabled, "禁用准星控制器后 RawImage 应隐藏。");

            ctrl.enabled = true;
            Assert.IsTrue(ctrl.IsCrosshairVisible, "重新启用准星控制器后 IsCrosshairVisible 应恢复为 true。");
            Assert.IsTrue(rawImage.enabled, "重新启用准星控制器后 RawImage 应恢复启用。");
        }

        [UnityTest]
        public IEnumerator CrosshairCursor_FocusLossAndRegain_ThenDisable_RestoresVisibleSystemCursor()
        {
            var ctrl = CreateTestCrosshairRig(out _);
            yield return null;

            InvokePrivateMethod(ctrl, "OnApplicationFocus", false);
            Assert.IsTrue(Cursor.visible, "失焦后系统鼠标应恢复可见。");
            Assert.IsFalse(ctrl.IsSystemCursorHidden, "失焦后 IsSystemCursorHidden 应为 false。");

            InvokePrivateMethod(ctrl, "OnApplicationFocus", true);
            Assert.IsTrue(ctrl.IsSystemCursorHidden, "重新获焦后准星应再次隐藏系统鼠标。");
            Assert.IsFalse(Cursor.visible, "重新获焦后 Cursor.visible 应为 false。");

            ctrl.enabled = false;
            Assert.IsTrue(Cursor.visible, "失焦并重获焦后禁用准星，系统鼠标仍应恢复可见。");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState, "禁用准星后光标锁定状态应为 None。");
            Assert.IsFalse(ctrl.IsSystemCursorHidden, "禁用准星后 IsSystemCursorHidden 应为 false。");
            Assert.IsFalse(ctrl.IsCrosshairVisible, "禁用准星后 IsCrosshairVisible 应为 false。");
        }

        [UnityTest]
        public IEnumerator CrosshairCursor_EnabledWhileCursorHidden_StillRestoresVisibleOnDisable()
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.None;

            var ctrl = CreateTestCrosshairRig(out _);
            yield return null;

            Assert.IsTrue(ctrl.IsSystemCursorHidden, "准星启用后应接管并隐藏系统鼠标。");

            ctrl.enabled = false;
            Assert.IsTrue(Cursor.visible, "即使启用前系统鼠标恰好为隐藏态，禁用准星后也必须恢复可见。");
            Assert.IsFalse(ctrl.IsSystemCursorHidden, "禁用准星后 IsSystemCursorHidden 应为 false。");
        }

        [UnityTest]
        public IEnumerator UtilityMenu_OpenAndClose_ShowsSystemCursorEvenAfterFocusCycle_AndRestoresCrosshair()
        {
            var (_, _, _, _, _, upgradeState) = CreatePlayerRig(Vector3.zero);
            var crosshair = CreateTestCrosshairRig(out _);
            yield return null;

            // 模拟切屏失焦再切回游戏
            InvokePrivateMethod(crosshair, "OnApplicationFocus", false);
            InvokePrivateMethod(crosshair, "OnApplicationFocus", true);
            Assert.IsTrue(crosshair.IsSystemCursorHidden);
            Assert.IsFalse(Cursor.visible);

            HudUtilityMenuController utilityMenu = HudUtilityMenuFactory.CreateOrFind();
            // 故意传 null 验证兜底查找场景中的 CrosshairCursorController
            utilityMenu.Bind(upgradeState, null, null, null, null, null);
            yield return null;

            utilityMenu.OpenMenu(HudUtilityMenuController.TabSettings);
            yield return null;

            Assert.IsFalse(crosshair.enabled, "打开设置菜单后准星控制器应被禁用。");
            Assert.IsFalse(crosshair.IsCrosshairVisible, "打开设置菜单后准星贴图应隐藏。");
            Assert.IsFalse(crosshair.IsSystemCursorHidden, "打开设置菜单后系统鼠标隐藏标记应清除。");
            Assert.IsTrue(Cursor.visible, "打开设置菜单后系统鼠标应可见。");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState, "打开设置菜单后系统鼠标应未锁定。");

            utilityMenu.SwitchTab(HudUtilityMenuController.TabBuild);
            yield return null;

            Assert.IsFalse(crosshair.enabled, "切到构筑页签后准星仍应保持禁用。");
            Assert.IsTrue(Cursor.visible, "切到构筑页签后系统鼠标仍应可见。");

            utilityMenu.CloseMenu();
            yield return null;

            Assert.IsTrue(crosshair.enabled, "关闭菜单后准星控制器应重新启用。");
            Assert.IsTrue(crosshair.IsCrosshairVisible, "关闭菜单后准星贴图应恢复可见。");
            Assert.IsTrue(crosshair.IsSystemCursorHidden, "关闭菜单后应恢复隐藏系统鼠标。");
        }

        [UnityTest]
        public IEnumerator LevelUpAndDeathMenu_WhenOpened_ShowSystemCursorAndDisableCrosshair()
        {
            var (playerGo, playerCtrl, health, exp, _, upgradeState) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: false);
            var crosshair = CreateTestCrosshairRig(out _);
            yield return null;

            // 先制造一次失焦/获焦循环
            InvokePrivateMethod(crosshair, "OnApplicationFocus", false);
            InvokePrivateMethod(crosshair, "OnApplicationFocus", true);
            Assert.IsTrue(crosshair.IsSystemCursorHidden);

            // 1. 升级三选一面板打开时隐藏准星并显示系统鼠标，选完恢复准星
            GameObject flowGo = Track(new GameObject("TestCursorLevelUpFlow"));
            var levelUpFlow = flowGo.AddComponent<LevelUpFlowController>();
            levelUpFlow.Bind(exp, health, upgradeState, null, waveSpawner, enemySpawner, null, null);

            exp.AddExperience(exp.ExpToNextLevel);
            yield return null;

            Assert.IsTrue(levelUpFlow.IsSelectionActive, "升级后应打开选卡面板。");
            Assert.IsFalse(crosshair.enabled, "升级面板打开时准星控制器应禁用。");
            Assert.IsFalse(crosshair.IsCrosshairVisible, "升级面板打开时准星贴图应隐藏。");
            Assert.IsFalse(crosshair.IsSystemCursorHidden, "升级面板打开时系统鼠标隐藏标记应清除。");
            Assert.IsTrue(Cursor.visible, "升级面板打开时系统鼠标应可见。");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState, "升级面板打开时鼠标应未锁定。");

            InvokePrivateMethod(levelUpFlow, "HandleCardSelected", 0);
            yield return null;

            Assert.IsFalse(levelUpFlow.IsSelectionActive, "选完升级卡后选卡流程应结束。");
            Assert.IsTrue(crosshair.enabled, "选完升级卡后准星控制器应恢复启用。");
            Assert.IsTrue(crosshair.IsSystemCursorHidden, "选完升级卡后应恢复隐藏系统鼠标。");

            // 2. 死亡结算面板打开时禁用准星并显示系统鼠标
            DeathMenuController deathMenu = DeathMenuFactory.CreateOrFind();
            deathMenu.Bind(health, exp, null, waveSpawner, enemySpawner, null, upgradeState);
            InvokePrivateMethod(deathMenu, "OpenDeathMenu");
            yield return null;

            Assert.IsTrue(deathMenu.IsOpen, "死亡结算面板应处于打开状态。");
            Assert.IsFalse(crosshair.enabled, "死亡结算打开时准星控制器应禁用。");
            Assert.IsFalse(crosshair.IsCrosshairVisible, "死亡结算打开时准星贴图应隐藏。");
            Assert.IsFalse(crosshair.IsSystemCursorHidden, "死亡结算打开时系统鼠标隐藏标记应清除。");
            Assert.IsTrue(Cursor.visible, "死亡结算打开时系统鼠标应可见。");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState, "死亡结算打开时鼠标应未锁定。");
        }

        [UnityTest]
        public IEnumerator UtilityMenu_BuildTabShowsOwnedUpgrades_AndSynergyTabHasScrollbarAndPrioritySort()
        {
            var (_, _, _, _, _, upgradeState) = CreatePlayerRig(Vector3.zero);
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.VenomRounds));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.PiercingRounds));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.IncendiaryRounds));

            HudUtilityMenuController utilityMenu = HudUtilityMenuFactory.CreateOrFind();
            utilityMenu.Bind(upgradeState, null, null, null, null, null);
            yield return null;

            // 打开「当前构筑」页签
            utilityMenu.OpenMenu(HudUtilityMenuController.TabBuild);
            yield return null;

            GameObject buildTabRoot = GameObject.Find("BuildTabRoot");
            Assert.IsNotNull(buildTabRoot, "应存在 BuildTabRoot 节点。");
            Assert.IsTrue(buildTabRoot.activeSelf, "打开 TabBuild 后 BuildTabRoot 应处于激活态。");

            TMP_Text[] buildTexts = buildTabRoot.GetComponentsInChildren<TMP_Text>(false);
            bool hasNonEmptyStatsOrSummary = false;
            bool hasOwnedRow = false;
            for (int i = 0; i < buildTexts.Length; i++)
            {
                if (buildTexts[i] != null && !string.IsNullOrEmpty(buildTexts[i].text) && buildTexts[i].text.Contains("剧毒弹头"))
                {
                    hasOwnedRow = true;
                }
                if (buildTexts[i] != null && buildTexts[i].text.Contains("生命值"))
                {
                    hasNonEmptyStatsOrSummary = true;
                }
            }

            Assert.IsTrue(hasNonEmptyStatsOrSummary, "构筑页签属性卡内容应非空。");
            Assert.IsTrue(hasOwnedRow, "构筑页签已获取词条列表应展示已拥有的词条。");

            ScrollRect buildScrollRect = buildTabRoot.GetComponentInChildren<ScrollRect>(true);
            Assert.IsNotNull(buildScrollRect, "构筑页签应包含 ScrollRect。");
            Assert.IsNotNull(buildScrollRect.verticalScrollbar, "构筑页签应绑定垂直 Scrollbar。");

            // 切到「合成说明」页签
            utilityMenu.SwitchTab(HudUtilityMenuController.TabSynergy);
            yield return null;

            GameObject synergyTabRoot = GameObject.Find("SynergyTabRoot");
            Assert.IsNotNull(synergyTabRoot, "应存在 SynergyTabRoot 节点。");
            Assert.IsTrue(synergyTabRoot.activeSelf, "切到 TabSynergy 后 SynergyTabRoot 应处于激活态。");

            Transform viewportTr = synergyTabRoot.transform.Find("SynergyScrollViewport");
            Assert.IsNotNull(viewportTr, "应存在 SynergyScrollViewport 节点。");
            var synergyScrollRect = viewportTr.GetComponent<ScrollRect>();
            Assert.IsNotNull(synergyScrollRect, "SynergyScrollViewport 应挂载 ScrollRect。");
            Assert.IsNotNull(synergyScrollRect.verticalScrollbar, "SynergyScrollViewport 的 ScrollRect 应绑定垂直 Scrollbar。");

            RectTransform row106 = FindDescendantRect(viewportTr, $"SynergyRow_{UpgradeId.ToxicPlague}");
            RectTransform row107 = FindDescendantRect(viewportTr, $"SynergyRow_{UpgradeId.ElementalFusion}");
            Assert.IsNotNull(row106, "应存在 SynergyRow_106（瘟疫蔓延）。");
            Assert.IsNotNull(row107, "应存在 SynergyRow_107（炼狱毒火）。");

            bool unlockedOnTop = Mathf.Approximately(row106.anchoredPosition.y, 0f) || Mathf.Approximately(row107.anchoredPosition.y, 0f);
            Assert.IsTrue(unlockedOnTop, $"已解锁觉醒 SynergyRow_106/107 应排在最顶部 (y=0)，实际 y106={row106.anchoredPosition.y}, y107={row107.anchoredPosition.y}");

            RectTransform lockedRow = FindDescendantRect(viewportTr, $"SynergyRow_{UpgradeId.BulletStorm}");
            Assert.IsNotNull(lockedRow);
            Assert.Less(lockedRow.anchoredPosition.y, Mathf.Min(row106.anchoredPosition.y, row107.anchoredPosition.y), "未解锁觉醒应排在已解锁觉醒之下。");

            utilityMenu.CloseMenu();
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "关闭菜单后 Time.timeScale 应恢复为 1。");
        }

        private static RectTransform FindDescendantRect(Transform root, string targetName)
        {
            if (root == null)
            {
                return null;
            }

            RectTransform[] rects = root.GetComponentsInChildren<RectTransform>(true);
            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i] != null && rects[i].name == targetName)
                {
                    return rects[i];
                }
            }

            return null;
        }

        [UnityTest]
        public IEnumerator UpgradeSystem_BandageThresholdAndShieldOverflow_EarlyPity_AndRerollWorkCorrectly()
        {
            var (playerGo, playerCtrl, health, exp, weapon, upgradeState) = CreatePlayerRig(Vector3.zero);
            var (enemySpawner, waveSpawner) = CreateSpawnerRig(playerGo, playerCtrl, exp, includeEliteAndBoss: false);
            PlayerHudController hud = CreateLightweightHudRig(out _);
            hud.BindPlayer(playerCtrl, health, exp, weapon);
            health.ConfigureForTesting(maxHealth: 100f, invulnerabilityDuration: 0f);

            GameObject flowGo = Track(new GameObject("TestUpgradeFlow"));
            var levelUpFlow = flowGo.AddComponent<LevelUpFlowController>();
            levelUpFlow.Bind(exp, health, upgradeState, null, waveSpawner, enemySpawner, null, null);
            yield return null;

            // 1. 绷带阈值：85/100 血时连续 40 次抽卡绝不出现 FieldBandage
            Assert.IsTrue(health.TakeDamage(15f));
            Assert.AreEqual(85f, health.CurrentHealth, 0.001f);

            var buffer = new UpgradeDefinition[3];
            for (int i = 0; i < 40; i++)
            {
                int rolled = UpgradeRoller.RollChoices(DefaultUpgradeTable.All, upgradeState, health, 5, buffer, 3);
                for (int j = 0; j < rolled; j++)
                {
                    Assert.AreNotEqual(UpgradeId.FieldBandage, buffer[j].Id, $"85% 血量时第 {i + 1} 次抽卡不应出现应急绷带。");
                }
            }

            // 2. 溢出治疗转临时护盾 + 护盾优先吸收 + HUD 同步展示
            Assert.IsTrue(health.TakeDamage(25f));
            Assert.AreEqual(60f, health.CurrentHealth, 0.001f);

            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.FieldBandage));
            Assert.AreEqual(95f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(0f, health.CurrentShield, 0.001f, "未溢出治疗不应生成护盾。");

            Assert.IsTrue(health.TakeDamage(5f));
            Assert.AreEqual(90f, health.CurrentHealth, 0.001f);

            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.FieldBandage));
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(25f, health.CurrentShield, 0.001f, "90/100 血应用 35 点绷带应溢出 25 点转为护盾。");
            StringAssert.Contains("+25", hud.DisplayedHealthText, "有护盾时 HUD 血量文本应显示 +25 护盾。");

            Assert.IsTrue(health.TakeDamage(15f));
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f, "护盾应优先吸收伤害不扣血量。");
            Assert.AreEqual(10f, health.CurrentShield, 0.001f);

            Assert.IsTrue(health.TakeDamage(20f));
            Assert.AreEqual(0f, health.CurrentShield, 0.001f);
            Assert.AreEqual(90f, health.CurrentHealth, 0.001f);
            Assert.AreEqual("90 / 100", hud.DisplayedHealthText, "护盾归零后 HUD 应恢复纯血量文本。");

            // 3. 前期保底：Lv.2 至少 1 张稀有+；Lv.5 至少 1 张纯史诗（不硬塞传说卡）
            upgradeState.ResetUpgrades();
            for (int i = 0; i < 15; i++)
            {
                int count = UpgradeRoller.RollChoices(DefaultUpgradeTable.All, upgradeState, health, currentLevel: 2, buffer, 3);
                bool hasRareOrBetter = false;
                for (int j = 0; j < count; j++)
                {
                    if (buffer[j] != null && buffer[j].Rarity >= UpgradeRarity.Rare)
                    {
                        hasRareOrBetter = true;
                        break;
                    }
                }
                Assert.IsTrue(hasRareOrBetter, $"Lv.2 第 {i + 1} 次抽卡应至少保底 1 张稀有及以上词条。");
            }

            for (int i = 0; i < 15; i++)
            {
                int count = UpgradeRoller.RollChoices(DefaultUpgradeTable.All, upgradeState, health, currentLevel: 5, buffer, 3);
                bool hasEpic = false;
                bool hasLegendary = false;
                for (int j = 0; j < count; j++)
                {
                    if (buffer[j] != null)
                    {
                        if (buffer[j].Rarity == UpgradeRarity.Epic)
                        {
                            hasEpic = true;
                        }
                        if (buffer[j].Rarity == UpgradeRarity.Legendary)
                        {
                            hasLegendary = true;
                        }
                    }
                }
                Assert.IsTrue(hasEpic, $"Lv.5 第 {i + 1} 次抽卡应至少保底 1 张纯史诗词条。");
                Assert.IsFalse(hasLegendary, $"Lv.5 第 {i + 1} 次保底不应出现传说词条。");
            }

            // 4. 觉醒线索文案（无缺字特殊符号）
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.VenomRounds));
            string cue = DefaultUpgradeTable.BuildEvolutionCueText(UpgradeId.PiercingRounds, upgradeState);
            StringAssert.Contains("瘟疫蔓延", cue);
            Assert.IsFalse(cue.Contains("✦"), "觉醒线索文案不应包含缺失字符 '✦'。");
            Assert.IsFalse(cue.Contains("⚠"), "觉醒线索文案不应包含缺失字符 '⚠'。");

            // 5. 免费刷新与切波奖励
            Assert.AreEqual(3, levelUpFlow.RerollCharges, "初始免费刷新次数应为 3。");

            exp.AddExperience(exp.ExpToNextLevel);
            yield return null;

            Assert.IsTrue(levelUpFlow.IsSelectionActive, "升级后应打开选卡流程。");
            Assert.IsTrue(levelUpFlow.TryRerollCurrentChoices(), "有刷新次数时应允许重抽候选卡。");
            Assert.AreEqual(2, levelUpFlow.RerollCharges, "重抽一次后剩余次数应减至 2。");

            // 推进到第 2 波，校验切波 +1 刷新次数
            waveSpawner.SetPaused(false);
            enemySpawner.SetSpawningPaused(false);
            WaveConfig wave2 = waveSpawner.Waves[1];
            waveSpawner.SetElapsedTimeForTesting(wave2.startTime, resetTrackTimers: true);
            waveSpawner.StepForTesting(0.1f);
            Assert.AreEqual(3, levelUpFlow.RerollCharges, "推进至第 2 波后免费刷新次数应 +1 回到 3。");
        }

        [UnityTest]
        public IEnumerator LevelUpPanel_HasStagedReveal_AndBlocksMisclicksUntilTimerAndMouseRelease()
        {
            LevelUpPanelController panel = LevelUpPanelFactory.CreateOrFind();
            Assert.IsNotNull(panel, "应成功创建 LevelUpPanelController。");
            CanvasGroup canvasGroup = panel.GetComponent<CanvasGroup>();
            Assert.IsNotNull(canvasGroup, "LevelUpPanel 应包含 CanvasGroup。");

            var choices = new UpgradeDefinition[3];
            for (int i = 0; i < 3; i++)
            {
                choices[i] = DefaultUpgradeTable.All[i];
            }
            var stacks = new[] { 0, 0, 0 };

            int selectedIndex = -1;
            int rerollCount = 0;
            panel.OnCardSelected += idx => selectedIndex = idx;
            panel.OnRerollRequested += () => rerollCount++;

            try
            {
                panel.Show(choices, 3, currentLevel: 2, pendingIndex: 1, pendingTotal: 1, currentStacks: stacks, rerollCharges: 2);

                Assert.IsTrue(panel.IsOpen, "Show 后面板应处于打开状态。");
                Assert.IsFalse(panel.IsInteractionReady, "刚打开面板时不应立即允许交互。");
                Assert.IsFalse(canvasGroup.interactable, "入场期间 CanvasGroup.interactable 应为 false。");
                Assert.IsTrue(canvasGroup.blocksRaycasts, "入场期间 CanvasGroup.blocksRaycasts 应为 true 以吞掉误触点击。");

                panel.SelectCard(0);
                panel.RequestReroll();
                Assert.AreEqual(-1, selectedIndex, "入场锁定期间 SelectCard(0) 不应触发选中。");
                Assert.AreEqual(0, rerollCount, "入场锁定期间 RequestReroll 不应触发刷新。");

                // 模拟开枪按住左键
                panel.SetMouseHeldOverrideForTesting(true);
                yield return new WaitForSecondsRealtime(panel.ActiveInputLockDuration + 0.08f);
                yield return null;

                Assert.IsFalse(panel.IsInteractionReady, "按住鼠标左键时即使锁定时长已过也不应解锁交互。");
                Assert.IsTrue(panel.IsWaitingMouseRelease, "此时 IsWaitingMouseRelease 应为 true。");

                panel.SelectCard(0);
                panel.RequestReroll();
                Assert.AreEqual(-1, selectedIndex, "等待松开左键期间 SelectCard(0) 仍应被拦截。");
                Assert.AreEqual(0, rerollCount, "等待松开左键期间 RequestReroll 仍应被拦截。");

                // 模拟松开左键
                panel.SetMouseHeldOverrideForTesting(false);
                yield return null;

                Assert.IsTrue(panel.IsInteractionReady, "松开左键后下一帧应解锁交互。");
                Assert.IsTrue(canvasGroup.interactable, "解锁后 CanvasGroup.interactable 应为 true。");

                // 验证刷新选项会重新进入短暂防误触锁
                panel.RefreshChoices(choices, 3, currentLevel: 2, pendingIndex: 1, pendingTotal: 1, currentStacks: stacks, rerollCharges: 1);
                Assert.IsFalse(panel.IsInteractionReady, "RefreshChoices 后应重新进入防误触锁。");
                Assert.IsFalse(canvasGroup.interactable, "RefreshChoices 锁定期 CanvasGroup.interactable 应为 false。");

                panel.SelectCard(0);
                Assert.AreEqual(-1, selectedIndex, "RefreshChoices 锁定期 SelectCard(0) 不应生效。");

                yield return new WaitForSecondsRealtime(panel.ActiveInputLockDuration + 0.08f);
                yield return null;
                Assert.IsTrue(panel.IsInteractionReady, "刷新锁结束且鼠标未按住时应恢复可交互。");

                panel.SelectCard(1);
                float waited = 0f;
                while (selectedIndex == -1 && waited < 1f)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }

                Assert.AreEqual(1, selectedIndex, "选中反馈结束后 OnCardSelected 应收到索引 1。");
            }
            finally
            {
                panel.SetMouseHeldOverrideForTesting(null);
            }
        }

        [Test]
        public void NewUiCopy_AllCharactersExistInTmpFontFallback()
        {
#if UNITY_EDITOR
            var libFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationFontPath);
            Assert.IsNotNull(libFont, $"未找到主字体: {LiberationFontPath}");

            const string requiredChars = "作战胜利终焉战将博尔欣狂暴阶段高危预警构筑觉醒当前战斗属性刷新选项已用尽护盾抵御尸潮换弹暂停联动路线前置齐备开放剩余入池满升级展开中，请稍候松开鼠标左键后即可选择";
            for (int i = 0; i < requiredChars.Length; i++)
            {
                char c = requiredChars[i];
                Assert.IsTrue(libFont.HasCharacter(c, true, true), $"TMP 主字体及回退链缺少字符: '{c}' (U+{(int)c:X4})");
            }
#else
            Assert.Inconclusive("TMP 字体字形校验仅在 Unity Editor PlayMode 下执行。");
#endif
        }
    }
}
