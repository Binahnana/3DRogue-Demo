using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    public sealed class PlayerHudPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Resource/Prefab/Player.prefab";
        private const string ZombiePrefabPath = "Assets/Resource/Prefab/Zombie.prefab";
        private const string RunScenePath = "Assets/Scenes/Run.unity";
        private const string LiberationFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string FallbackFontPath = "Assets/Resource/Fonts/HUD_CJK_Fallback_SDF.asset";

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

        private static IEnumerator WaitUntil(System.Func<bool> predicate, float timeoutSeconds, System.Func<string> failMessageFactory)
        {
            float elapsed = 0f;
            while (!predicate())
            {
                if (elapsed >= timeoutSeconds)
                {
                    Assert.Fail($"{failMessageFactory()}（等待超时 {timeoutSeconds:F2}s）");
                }

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private struct HudRig
        {
            public PlayerHudController Controller;
            public Image HealthFill;
            public Image HealthTrail;
            public TMP_Text HealthText;
            public Image ExpFill;
            public TMP_Text LevelText;
            public TMP_Text ExpText;
            public Image WeaponIcon;
            public TMP_Text AmmoText;
            public TMP_Text SubStatusText;
            public GameObject ReloadRoot;
            public Image ReloadFill;
        }

        private HudRig CreateHudRig()
        {
            var canvasGo = Track(new GameObject("TestHudCanvas", typeof(RectTransform), typeof(Canvas)));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var hudGo = new GameObject("GameplayHUD", typeof(RectTransform));
            hudGo.transform.SetParent(canvasGo.transform, false);
            var controller = hudGo.AddComponent<PlayerHudController>();

            Image CreateFilledBar(string name)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(hudGo.transform, false);
                var img = go.GetComponent<Image>();
                img.type = Image.Type.Filled;
                img.fillMethod = Image.FillMethod.Horizontal;
                img.fillOrigin = (int)Image.OriginHorizontal.Left;
                return img;
            }

            TMP_Text CreateText(string name)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
                go.transform.SetParent(hudGo.transform, false);
                var tmp = go.GetComponent<TextMeshProUGUI>();
                tmp.enableAutoSizing = false;
                return tmp;
            }

            var reloadRoot = new GameObject("ReloadBarTrack", typeof(RectTransform));
            reloadRoot.transform.SetParent(hudGo.transform, false);
            var reloadFill = new GameObject("ReloadFill", typeof(RectTransform), typeof(Image));
            reloadFill.transform.SetParent(reloadRoot.transform, false);
            var reloadFillImg = reloadFill.GetComponent<Image>();
            reloadFillImg.type = Image.Type.Filled;
            reloadFillImg.fillMethod = Image.FillMethod.Horizontal;
            reloadFillImg.fillOrigin = (int)Image.OriginHorizontal.Left;

            var rig = new HudRig
            {
                Controller = controller,
                HealthFill = CreateFilledBar("HealthFill"),
                HealthTrail = CreateFilledBar("HealthTrail"),
                HealthText = CreateText("HealthText"),
                ExpFill = CreateFilledBar("ExpFill"),
                LevelText = CreateText("LevelText"),
                ExpText = CreateText("ExpText"),
                WeaponIcon = CreateFilledBar("WeaponIcon"),
                AmmoText = CreateText("AmmoText"),
                SubStatusText = CreateText("SubStatusText"),
                ReloadRoot = reloadRoot,
                ReloadFill = reloadFillImg
            };

            controller.ConfigureForTesting(
                healthFillImage: rig.HealthFill,
                healthDamageTrailImage: rig.HealthTrail,
                healthValueText: rig.HealthText,
                expFillImage: rig.ExpFill,
                levelText: rig.LevelText,
                expValueText: rig.ExpText,
                weaponIconImage: rig.WeaponIcon,
                ammoText: rig.AmmoText,
                ammoSubStatusText: rig.SubStatusText,
                reloadBarRoot: rig.ReloadRoot,
                reloadFillImage: rig.ReloadFill,
                healthTrailDelay: 0.15f,
                healthFillLerpSpeed: 20f,
                healthTrailLerpSpeed: 10f);

            return rig;
        }

        private GameObject CreateTestPlayer(Vector3 position, out PlayerController controller, out PlayerHealth health, out PlayerExperience experience, out PistolWeapon weapon)
        {
            var go = Track(new GameObject("TestPlayer"));
            go.transform.position = position;
            controller = go.AddComponent<PlayerController>();
            health = go.AddComponent<PlayerHealth>();
            experience = go.AddComponent<PlayerExperience>();
            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(go.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 1.2f, 0.5f);
            weapon = go.AddComponent<PistolWeapon>();
            Physics.SyncTransforms();
            return go;
        }

        private GameObject CreateTestPlayer(out PlayerController controller, out PlayerHealth health, out PlayerExperience experience, out PistolWeapon weapon)
        {
            return CreateTestPlayer(Vector3.zero, out controller, out health, out experience, out weapon);
        }

        [UnityTest]
        public IEnumerator PlayerHealth_TakeDamage_Heal_MaxHealthUpgrade_AndDeath_SyncsWithPlayerController()
        {
            CreateTestPlayer(out var playerCtrl, out var health, out _, out _);
            yield return null;

            Assert.IsTrue(health.IsAlive);
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(100f, health.MaxHealth, 0.001f);

            int changedCount = 0;
            bool diedFired = false;
            health.OnHealthChanged += (cur, max, delta) => changedCount++;
            health.OnDied += _ => diedFired = true;

            health.ConfigureForTesting(invulnerabilityDuration: 0f);
            Assert.IsTrue(health.TakeDamage(30f));
            Assert.AreEqual(70f, health.CurrentHealth, 0.001f);
            Assert.AreEqual(PlayerActionStateId.Hit, playerCtrl.CurrentActionState, "受非致命伤害应触发玩家进入 Hit 状态。");

            Assert.AreEqual(20f, health.Heal(20f), 0.001f);
            Assert.AreEqual(90f, health.CurrentHealth, 0.001f);

            Assert.AreEqual(10f, health.Heal(50f), 0.001f, "治疗不应超过最大生命值。");
            Assert.AreEqual(100f, health.CurrentHealth, 0.001f);

            health.SetMaxHealth(130f, adjustCurrentHealth: true);
            Assert.AreEqual(130f, health.MaxHealth, 0.001f);
            Assert.AreEqual(130f, health.CurrentHealth, 0.001f);

            health.TakeDamage(20f);
            health.SetMaxHealth(150f, adjustCurrentHealth: true);
            Assert.AreEqual(150f, health.MaxHealth, 0.001f);
            Assert.AreEqual(130f, health.CurrentHealth, 0.001f, "上限提升 20 时当前血量应同步提升 20。");

            // 无敌帧校验
            health.ResetHealth();
            health.ConfigureForTesting(invulnerabilityDuration: 0.4f);
            Assert.IsTrue(health.TakeDamage(10f), "重置后无敌冷却已清空，首次受击应生效。");
            Assert.IsFalse(health.TakeDamage(10f), "无敌冷却期间再次受伤应返回 false。");
            health.ConfigureForTesting(invulnerabilityDuration: 0f);

            // 致命伤害
            Assert.IsTrue(health.TakeDamage(999f));
            Assert.AreEqual(0f, health.CurrentHealth, 0.001f);
            Assert.IsFalse(health.IsAlive);
            Assert.IsTrue(playerCtrl.IsDead, "血量归零后 PlayerController 应同步进入死亡状态。");
            Assert.IsTrue(diedFired, "血量归零应触发 OnDied 事件。");
            Assert.IsFalse(health.TakeDamage(10f), "死亡状态下再次受伤应返回 false。");
            Assert.GreaterOrEqual(changedCount, 5);

            // 复活重置
            health.ResetHealth();
            Assert.IsTrue(health.IsAlive);
            Assert.AreEqual(health.MaxHealth, health.CurrentHealth, 0.001f);
            Assert.IsFalse(playerCtrl.IsDead, "ResetHealth 应同步解除 PlayerController 死亡状态。");
        }

        [UnityTest]
        public IEnumerator ZombieMeleeAttack_DamagesPlayerHealth_WithoutDoubleHit()
        {
            var zombieGo = Track(new GameObject("TestZombieMelee"));
            zombieGo.transform.position = Vector3.zero;
            var cap = zombieGo.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 1f, 0f);
            cap.height = 2f;
            cap.radius = 0.4f;
            var zombie = zombieGo.AddComponent<ZombieController>();
            zombie.ConfigureTimingsForTesting(
                detectionRange: 10f,
                attackRange: 2.0f,
                attackHitRange: 2.6f,
                attackHitTime: 0.06f,
                attackDuration: 0.25f,
                attackCooldown: 1.5f);

            var ground = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ground.name = "TestMeleeGround";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(20f, 1f, 20f);

            var playerGo = CreateTestPlayer(new Vector3(0f, 1.0f, 1.4f), out var playerCtrl, out var health, out _, out _);

            int hitEnterCount = 0;
            int healthChangedCount = 0;
            playerCtrl.OnActionStateChanged += (prev, curr) =>
            {
                if (curr == PlayerActionStateId.Hit)
                {
                    hitEnterCount++;
                }
            };
            health.OnHealthChanged += (cur, max, delta) =>
            {
                if (delta < 0f)
                {
                    healthChangedCount++;
                }
            };

            int attackHitCount = 0;
            var zombieStates = new List<ZombieStateId>();
            zombie.OnStateChanged += (prev, curr) => zombieStates.Add(curr);
            zombie.OnAttackHit += (z, t, dmg) => attackHitCount++;

            yield return null;
            zombie.SetTarget(playerGo.transform, playerCtrl);

            yield return WaitUntil(
                () => healthChangedCount >= 1,
                1.2f,
                () =>
                {
                    Vector3 d = playerGo.transform.position - zombie.transform.position;
                    float xz = new Vector2(d.x, d.z).magnitude;
                    return $"僵尸近战攻击应扣减 PlayerHealth 生命值 (state={zombie.CurrentState}, states=[{string.Join(",", zombieStates)}], dmg={zombie.CurrentAttackDamage}, attackHits={attackHitCount}, hp={health.CurrentHealth}/{health.MaxHealth}, hitEnters={hitEnterCount}, xzDist={xz:F2}, yDiff={d.y:F2}, pDead={playerCtrl.IsDead}, zPos={zombie.transform.position}, pPos={playerGo.transform.position}, zTarget={(zombie.TargetTransform != null ? zombie.TargetTransform.name : "null")})";
                });
            yield return new WaitForSeconds(0.15f);

            Assert.Less(health.CurrentHealth, health.MaxHealth, "受到僵尸攻击后当前血量应低于满血。");
            Assert.AreEqual(1, healthChangedCount, "单次攻击应仅结算一次扣血。");
            Assert.AreEqual(1, hitEnterCount, "挂有 PlayerHealth 时僵尸近战命中不应双重触发 PlayerController.TriggerHit()。");
        }

        [UnityTest]
        public IEnumerator PlayerHud_DisplaysAndUpdatesAmmo_InfiniteFinite_ReloadCancel_AndMagazineUpgrade()
        {
            var rig = CreateHudRig();
            CreateTestPlayer(out var playerCtrl, out var health, out var exp, out var weapon);
            yield return null;

            rig.Controller.BindPlayer(playerCtrl, health, exp, weapon);
            Assert.AreEqual("12 / ∞", rig.Controller.DisplayedAmmoPlainText, "默认无限备弹应显示 12 / ∞。");
            Assert.AreEqual("弹匣上限 12", rig.Controller.DisplayedSubStatusText);
            Assert.IsFalse(rig.ReloadRoot.activeSelf, "常态下换弹进度条应隐藏。");

            // 开火扣减
            Assert.IsTrue(weapon.TryFire(Vector3.forward * 10f));
            Assert.AreEqual("11 / ∞", rig.Controller.DisplayedAmmoPlainText);

            // 开始换弹并推进进度
            Assert.IsTrue(weapon.BeginReload());
            Assert.IsTrue(rig.Controller.IsReloadingDisplayed);
            Assert.AreEqual("换弹中...", rig.Controller.DisplayedSubStatusText);
            Assert.IsTrue(rig.ReloadRoot.activeSelf);

            yield return new WaitForSeconds(0.12f);
            Assert.Greater(rig.Controller.ReloadFillAmount, 0f, "换弹进行中进度条应推进。");

            // 取消换弹（模拟被受击打断）
            weapon.CancelReload();
            Assert.IsFalse(rig.Controller.IsReloadingDisplayed, "取消换弹后 HUD 不应停留在换弹中。");
            Assert.AreEqual("弹匣上限 12", rig.Controller.DisplayedSubStatusText);
            Assert.IsFalse(rig.ReloadRoot.activeSelf);
            Assert.AreEqual(0f, rig.Controller.ReloadFillAmount, 0.001f);

            // 弹匣升级
            weapon.SetMagazineSize(18, refillDelta: true);
            Assert.AreEqual("17 / ∞", rig.Controller.DisplayedAmmoPlainText);
            Assert.AreEqual("弹匣上限 18", rig.Controller.DisplayedSubStatusText);

            // 有限备弹模式
#if UNITY_EDITOR
            var so = new UnityEditor.SerializedObject(weapon);
            so.Update();
            so.FindProperty("_infiniteReserveAmmo").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            // 触发重新绑定刷新显示
            rig.Controller.BindPlayer(null);
            rig.Controller.BindPlayer(playerCtrl, health, exp, weapon);
            Assert.AreEqual($"17 / {weapon.ReserveAmmo}", rig.Controller.DisplayedAmmoPlainText, "有限备弹模式应显示 current / reserve。");
#endif
            Assert.AreEqual("12 / 72", PlayerHudController.FormatAmmoPlainText(12, 72, false));
        }

        [UnityTest]
        public IEnumerator PlayerHud_DisplaysAndUpdatesHealthAndExperience_OnDamageAndZombieKill()
        {
            var rig = CreateHudRig();
            var playerGo = CreateTestPlayer(new Vector3(0f, 0f, 25f), out var playerCtrl, out var health, out var exp, out var weapon);
            yield return null;

            rig.Controller.BindPlayer(playerCtrl, health, exp, weapon);
            Assert.AreEqual("100 / 100", rig.Controller.DisplayedHealthText);
            Assert.AreEqual("等级 1", rig.Controller.DisplayedLevelText);
            Assert.AreEqual("0 / 50", rig.Controller.DisplayedExpText);

            // 扣血与残影条验证
            health.TakeDamage(35f);
            Assert.AreEqual("65 / 100", rig.Controller.DisplayedHealthText);
            yield return null;
            Assert.Greater(rig.Controller.HealthTrailFillAmount, rig.Controller.HealthFillAmount, "扣血停顿期内残影条应高于主血条。");

            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(0.65f, rig.Controller.HealthFillAmount, 0.03f, "主血条应平滑追至 0.65。");
            Assert.AreEqual(0.65f, rig.Controller.HealthTrailFillAmount, 0.05f, "残影条在延迟结束后应追至 0.65。");

#if UNITY_EDITOR
            var zombiePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
            Assert.IsNotNull(zombiePrefab, $"未找到僵尸预制体: {ZombiePrefabPath}");

            var spawnerGo = Track(new GameObject("TestHudSpawner"));
            var spawner = spawnerGo.AddComponent<EnemySpawner>();
            spawner.SetAutoBootstrapGameUi(false);
            var entry = new EnemySpawnEntry(
                enemyId: "Zombie",
                prefab: zombiePrefab,
                yooAssetLocation: "",
                weight: 1f,
                experienceReward: 55,
                unlockElapsedTime: 0f,
                prewarmCount: 0);
            spawner.SetSpawnEntries(new List<EnemySpawnEntry> { entry });
            spawner.BindTarget(playerGo.transform, playerCtrl, exp);

            EnemySpawnTracker tracker = spawner.SpawnOneNow();
            Assert.IsNotNull(tracker);
            var zombie = tracker.GetComponent<ZombieController>();
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 30f, deathDespawnDelay: 0.05f);

            zombie.TakeDamage(100f, Vector3.back);
            yield return WaitUntil(() => spawner.TotalKilledCount == 1, 1.5f, () => "击杀真实 Zombie.prefab 后应完成回池与经验结算");
            yield return null;

            Assert.AreEqual(2, exp.CurrentLevel, "获得 55 经验应从 1 级升至 2 级。");
            Assert.AreEqual("等级 2", rig.Controller.DisplayedLevelText);
            Assert.AreEqual($"{exp.CurrentExp} / {exp.ExpToNextLevel}", rig.Controller.DisplayedExpText);

            yield return new WaitForSeconds(0.25f);
            Assert.AreEqual(exp.NormalizedExp, rig.Controller.ExpFillAmount, 0.03f, "经验条填充应与当前等级进度一致。");
#endif
        }

        [UnityTest]
        public IEnumerator PlayerHud_ShieldDisplay_EnablesRichTextAndDoesNotShowRawColorTags()
        {
            var rig = CreateHudRig();
            CreateTestPlayer(out var playerCtrl, out var health, out var exp, out var weapon);
            yield return null;

            rig.HealthText.richText = false;
            rig.Controller.BindPlayer(playerCtrl, health, exp, weapon);
            Assert.IsFalse(rig.Controller.IsShieldOverlayVisible, "初始无护盾时蓝色护盾遮罩应隐藏。");

            health.AddShield(25f);
            rig.HealthText.ForceMeshUpdate();

            Assert.IsTrue(rig.HealthText.richText, "绑定玩家后，血量文本必须自动开启 richText。");
            Assert.AreEqual("125 / 100", rig.Controller.DisplayedHealthText, "有 25 点护盾时，血量文本应显示有效总血量 125 / 100。");
            string parsed = rig.HealthText.GetParsedText();
            Assert.IsTrue(parsed.Contains("125"), $"解析后的血量文本应显示 125: '{parsed}'");
            Assert.IsTrue(rig.HealthText.text.Contains("<color=#5BC0FF>125</color>"), $"血量总值 125 应使用蓝色富文本标签: '{rig.HealthText.text}'");
            Assert.IsFalse(parsed.Contains("<color"), $"解析后的血量文本不应显示原始 <color 标签: '{parsed}'");
            Assert.IsFalse(parsed.Contains("</color>"), $"解析后的血量文本不应显示原始 </color> 标签: '{parsed}'");

            Assert.AreEqual(0.5f, rig.Controller.TargetShieldFillAmount, 0.001f, "25/50 护盾目标遮罩比例应为 0.5。");
            Assert.IsTrue(rig.Controller.IsShieldOverlayVisible, "获得护盾后蓝色护盾遮罩应显示。");

            yield return new WaitForSeconds(0.15f);
            Assert.AreEqual(0.5f, rig.Controller.ShieldFillAmount, 0.03f, "护盾遮罩应平滑追随至 0.5。");

            health.TakeDamage(40f);
            yield return new WaitForSeconds(0.15f);
            Assert.AreEqual(0f, rig.Controller.TargetShieldFillAmount, 0.001f, "护盾消耗归零后目标比例应为 0。");
            Assert.IsFalse(rig.Controller.IsShieldOverlayVisible, "护盾归零后蓝色遮罩应隐藏。");
        }

        [UnityTest]
        public IEnumerator SampleScene_HudSetupAndCjkGlyphs_AreValid()
        {
#if UNITY_EDITOR
            var libFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationFontPath);
            Assert.IsNotNull(libFont, $"未找到主字体: {LiberationFontPath}");

            var fallbackFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FallbackFontPath);
            Assert.IsNotNull(fallbackFont, $"未找到 CJK Fallback 字体: {FallbackFontPath}");
            Assert.IsTrue(fallbackFont.isMultiAtlasTexturesEnabled, "CJK Fallback 应开启多图集。");
            Assert.AreEqual(1f, fallbackFont.faceInfo.scale, 0.001f, "CJK Fallback scale 应为 1。");

            var fbSo = new UnityEditor.SerializedObject(fallbackFont);
            var clearProp = fbSo.FindProperty("m_ClearDynamicDataOnBuild");
            Assert.IsNotNull(clearProp);
            Assert.IsTrue(clearProp.boolValue, "动态 CJK Fallback 必须开启 Clear Dynamic Data On Build。");

            const string requiredChars = "∞血量等级经验换弹中上限";
            foreach (char c in requiredChars)
            {
                Assert.IsTrue(libFont.HasCharacter(c, true, true), $"主字体+Fallback 缺少必要字符: '{c}' (U+{(int)c:X4})");
            }

            var playerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(playerPrefab, $"未找到玩家预制体: {PlayerPrefabPath}");
            Assert.IsNotNull(playerPrefab.GetComponent<PlayerHealth>(), "Player.prefab 应包含 PlayerHealth。");
            Assert.IsNotNull(playerPrefab.GetComponent<PlayerExperience>(), "Player.prefab 应包含 PlayerExperience。");

            var loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                RunScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;
            Scene runScene = SceneManager.GetSceneByPath(RunScenePath);
            Assert.IsTrue(runScene.IsValid() && runScene.isLoaded, "应成功加载 Run.unity。");

            PlayerHudController hud = null;
            TMP_Text healthValueText = null;
            Transform healthBarContainer = null;
            foreach (var root in runScene.GetRootGameObjects())
            {
                if (hud == null)
                {
                    hud = root.GetComponentInChildren<PlayerHudController>(true);
                }

                if (root.name == "Canvas")
                {
                    Transform t = root.transform.Find("GameplayHUD/TopLeftStatusPanel/HealthValueText");
                    if (t != null)
                    {
                        healthValueText = t.GetComponent<TMP_Text>();
                    }

                    healthBarContainer = root.transform.Find("GameplayHUD/TopLeftStatusPanel/HealthBarContainer");
                }
            }

            Assert.IsNotNull(hud, "Run.unity 的 Canvas 下应存在 GameplayHUD 与 PlayerHudController。");
            Assert.IsNotNull(healthValueText, "Run.unity 应存在 HealthValueText 节点。");
            Assert.IsTrue(healthValueText.richText, "Run.unity 中 HealthValueText 的 richText 必须为 true。");
            Assert.IsNotNull(healthBarContainer, "Run.unity 应存在 HealthBarContainer 节点。");

            Transform healthFillTf = healthBarContainer.Find("HealthFill");
            Transform shieldOverlayTf = healthBarContainer.Find("HealthShieldOverlay");
            Transform healthFrameTf = healthBarContainer.Find("HealthBarFrame");
            Assert.IsNotNull(healthFillTf, "HealthBarContainer 下应存在 HealthFill。");
            Assert.IsNotNull(shieldOverlayTf, "HealthBarContainer 下应存在 HealthShieldOverlay。");
            Assert.IsNotNull(healthFrameTf, "HealthBarContainer 下应存在 HealthBarFrame。");
            Assert.Greater(shieldOverlayTf.GetSiblingIndex(), healthFillTf.GetSiblingIndex(), "HealthShieldOverlay 应位于 HealthFill 之后。");
            Assert.Less(shieldOverlayTf.GetSiblingIndex(), healthFrameTf.GetSiblingIndex(), "HealthShieldOverlay 应位于 HealthBarFrame 之前。");

            var shieldImg = shieldOverlayTf.GetComponent<Image>();
            Assert.IsNotNull(shieldImg, "HealthShieldOverlay 应挂载 Image 组件。");
            Assert.AreEqual(Image.Type.Filled, shieldImg.type, "HealthShieldOverlay 应为 Filled 类型。");
            Assert.IsFalse(hud.IsShieldOverlayVisible, "Run.unity 初始无护盾时遮罩应隐藏。");

            Assert.IsNotNull(hud.BoundPlayer, "Run.unity 中 HUD 应已自动绑定玩家。");
            Assert.AreEqual("12 / ∞", hud.DisplayedAmmoPlainText, "Run.unity 初始子弹显示应为 12 / ∞。");
            Assert.AreEqual("100 / 100", hud.DisplayedHealthText, "Run.unity 初始血量显示应为 100 / 100。");
            Assert.AreEqual("等级 1", hud.DisplayedLevelText, "Run.unity 初始等级显示应为 等级 1。");

            var unloadOp = SceneManager.UnloadSceneAsync(runScene);
            while (unloadOp != null && !unloadOp.isDone)
            {
                yield return null;
            }
#else
            yield return null;
#endif
        }
    }
}
