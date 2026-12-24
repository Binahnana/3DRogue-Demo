using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// 进度驱动高阶词条渐进权重算法 + 新增 5 个史诗词条完整战斗机制回归测试。
    /// </summary>
    public sealed class UpgradeProgressionAndEpicPlayModeTests
    {
        private const string LiberationFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        private sealed class DummyDamageable : MonoBehaviour, IDamageable
        {
            public float MaxHealth = 10000f;
            public float CurrentHealth = 10000f;
            public float LastDamage;
            public float TotalDamage;
            public int HitCount;

            public bool IsAlive => CurrentHealth > 0f;

            public bool TakeDamage(in DamageInfo damageInfo)
            {
                if (!IsAlive)
                {
                    return false;
                }

                LastDamage = damageInfo.Amount;
                TotalDamage += damageInfo.Amount;
                HitCount++;
                CurrentHealth = Mathf.Max(0f, CurrentHealth - damageInfo.Amount);
                return true;
            }

            public void ResetMetrics()
            {
                LastDamage = 0f;
                TotalDamage = 0f;
                HitCount = 0;
                CurrentHealth = MaxHealth;
            }
        }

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

            var arcs = Object.FindObjectsByType<ChainLightningVisual>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < arcs.Length; i++)
            {
                if (arcs[i] != null)
                {
                    Object.Destroy(arcs[i].gameObject);
                }
            }

            var menus = Object.FindObjectsByType<HudUtilityMenuController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < menus.Length; i++)
            {
                if (menus[i] != null)
                {
                    Object.Destroy(menus[i].gameObject);
                }
            }

            GameObject overlay = GameObject.Find("HudUtilityMenuOverlay");
            if (overlay != null) Object.Destroy(overlay);

            var eventSystems = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < eventSystems.Length; i++)
            {
                if (eventSystems[i] != null)
                {
                    Object.Destroy(eventSystems[i].gameObject);
                }
            }

            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < canvases.Length; i++)
            {
                if (canvases[i] != null && canvases[i].isRootCanvas)
                {
                    Object.Destroy(canvases[i].gameObject);
                }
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

        private DummyDamageable CreateDummyTarget(string name, Vector3 position)
        {
            GameObject go = Track(new GameObject(name));
            go.transform.position = position;
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.9f, 0f);
            col.height = 1.8f;
            col.radius = 0.45f;
            var dummy = go.AddComponent<DummyDamageable>();
            return dummy;
        }

        private static bool HasRarity(UpgradeDefinition[] results, int count, int targetRarity)
        {
            for (int i = 0; i < count; i++)
            {
                if (results[i] != null && results[i].Rarity == targetRarity)
                {
                    return true;
                }
            }

            return false;
        }

        private static int CountRarity(UpgradeDefinition[] results, int count, int targetRarity)
        {
            int c = 0;
            for (int i = 0; i < count; i++)
            {
                if (results[i] != null && results[i].Rarity == targetRarity)
                {
                    c++;
                }
            }

            return c;
        }

        private static bool HasRarityAtLeast(UpgradeDefinition[] results, int count, int minRarity)
        {
            for (int i = 0; i < count; i++)
            {
                if (results[i] != null && results[i].Rarity >= minRarity)
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void RarityScalingAlgorithm_MonotonicAndCapped_SuppressesEarlyLegendaries()
        {
            // 1. 进度归一化与时间/波次融合单调性
            float pEarly = UpgradeRoller.ComputeProgress(currentLevel: 3, currentWaveIndex: 1, elapsedSeconds: 10f);
            float pLate = UpgradeRoller.ComputeProgress(currentLevel: 3, currentWaveIndex: 7, elapsedSeconds: 540f);
            Assert.Greater(pLate, pEarly, "同等级下后期波次/时间的融合进度必须高于前期。");
            Assert.AreEqual(0f, UpgradeRoller.ComputeProgress(1), 0.0001f);
            Assert.AreEqual(0.5f, UpgradeRoller.ComputeProgress(8), 0.0001f);
            Assert.AreEqual(1f, UpgradeRoller.ComputeProgress(15), 0.0001f);
            Assert.AreEqual(1f, UpgradeRoller.ComputeProgress(25), 0.0001f);

            // 2. 倍率曲线单调性与边界封顶
            for (int lvl = 1; lvl < UpgradeRoller.LegendaryUnlockLevel; lvl++)
            {
                float pLvl = UpgradeRoller.ComputeProgress(lvl);
                Assert.AreEqual(0f, UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Legendary, pLvl, lvl), 0.0001f, $"Lv.{lvl} 传说倍率必须为 0。");
            }
            Assert.AreEqual(0f, UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Legendary, 0f, 1), 0.0001f);
            Assert.AreEqual(0f, UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Legendary, 0.30f, 5), 0.0001f);
            Assert.LessOrEqual(UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Legendary, 1f, 15), 0.90f);
            Assert.LessOrEqual(UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Epic, 1f, 15), 1.0f);

            float prevLeg = -1f;
            float prevEpic = -1f;
            float prevCommon = 10f;
            for (int i = 0; i <= 20; i++)
            {
                float p = i / 20f;
                int lvl = 1 + Mathf.RoundToInt(p * 14f);
                float leg = UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Legendary, p, lvl);
                float epic = UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Epic, p, lvl);
                float common = UpgradeRoller.ComputeRarityWeightMultiplier(UpgradeRarity.Common, p, lvl);

                Assert.GreaterOrEqual(leg, prevLeg - 0.0001f, $"传说倍率在 p={p:F2} 处不应下降。");
                Assert.GreaterOrEqual(epic, prevEpic - 0.0001f, $"史诗倍率在 p={p:F2} 处不应下降。");
                Assert.LessOrEqual(common, prevCommon + 0.0001f, $"普通倍率在 p={p:F2} 处不应上升。");

                prevLeg = leg;
                prevEpic = epic;
                prevCommon = common;
            }

            // 3. 蒙特卡洛统计检验
            GameObject playerGo = Track(new GameObject("MonteCarloPlayer"));
            var health = playerGo.AddComponent<PlayerHealth>();
            health.EnsureInitialized();
            var upgradeState = playerGo.AddComponent<PlayerUpgradeState>();
            upgradeState.EnsureInitialized(null, health, null, null);

            var buffer = new UpgradeDefinition[3];
            const int samplesPerLevel = 600;
            Random.State savedState = Random.state;

            try
            {
                Random.InitState(20261224);

                int[] testLevels = { 1, 2, 3, 5, 6, 8, 9, 12, 14, 15 };
                var legRates = new Dictionary<int, float>();
                var epicOrBetterRates = new Dictionary<int, float>();
                int maxLegendariesInSingleHand = 0;

                for (int li = 0; li < testLevels.Length; li++)
                {
                    int lvl = testLevels[li];
                    int legHits = 0;
                    int epicOrBetterHits = 0;

                    for (int s = 0; s < samplesPerLevel; s++)
                    {
                        int count = UpgradeRoller.RollChoices(
                            DefaultUpgradeTable.All,
                            upgradeState,
                            health,
                            lvl,
                            buffer,
                            3);

                        int legInHand = CountRarity(buffer, count, UpgradeRarity.Legendary);
                        if (legInHand > maxLegendariesInSingleHand)
                        {
                            maxLegendariesInSingleHand = legInHand;
                        }

                        if (legInHand > 0)
                        {
                            legHits++;
                        }

                        if (HasRarityAtLeast(buffer, count, UpgradeRarity.Epic))
                        {
                            epicOrBetterHits++;
                        }
                    }

                    float legRate = (float)legHits / samplesPerLevel;
                    float epicRate = (float)epicOrBetterHits / samplesPerLevel;
                    legRates[lvl] = legRate;
                    epicOrBetterRates[lvl] = epicRate;
                    Debug.Log($"[UpgradeMonteCarlo] Lv.{lvl} 出金率={legRate * 100f:F2}% ({legHits}/{samplesPerLevel}), 史诗+率={epicRate * 100f:F2}%");

                    if (lvl <= 5)
                    {
                        Assert.AreEqual(0, legHits, $"前期 Lv.{lvl} 必须严格锁金（出金率 0%），实际 {legRate * 100f:F2}%");
                    }

                    if (lvl <= 3)
                    {
                        Assert.Less(epicRate, 0.25f, $"前期 Lv.{lvl} 史诗+ 单手出率应严格低于 25%，实际 {epicRate * 100f:F2}%");
                    }

                    if (lvl == 5)
                    {
                        Assert.AreEqual(samplesPerLevel, epicOrBetterHits, "Lv.5 保底应 100% 给出纯史诗词条。");
                        Assert.AreEqual(0, legHits, "Lv.5 保底应 0% 出现传说词条。");
                    }
                }

                Assert.Greater(legRates[9], legRates[6], "Lv.9 出金率应严格高于 Lv.6。");
                Assert.Greater(legRates[12], legRates[9], "Lv.12 出金率应严格高于 Lv.9。");
                Assert.Greater(legRates[14], legRates[12], "Lv.14 出金率应严格高于 Lv.12。");
                Assert.Less(legRates[14], 0.30f, $"常规档后期 Lv.14 出金率应封顶低于 30%，实际 {legRates[14] * 100f:F2}%");
                Assert.Less(legRates[15], 0.40f, $"里程碑保底档 Lv.15 出金率应封顶低于 40%，实际 {legRates[15] * 100f:F2}%");
                Assert.LessOrEqual(maxLegendariesInSingleHand, 1, "单次三选一最多只能出现 1 张金色传说。");
            }
            finally
            {
                Random.state = savedState;
            }
        }

        [UnityTest]
        public IEnumerator MythicAndLegendaryTimeGates_EnforceFiveMinuteMythicAndThreeMinuteLegendaryUnlock()
        {
            // 1. 辅助方法边界断言
            Assert.IsFalse(UpgradeRoller.IsMythicUnlocked(0f));
            Assert.IsFalse(UpgradeRoller.IsMythicUnlocked(299.9f));
            Assert.IsTrue(UpgradeRoller.IsMythicUnlocked(300f));
            Assert.IsTrue(UpgradeRoller.IsMythicUnlocked(420f));
            Assert.IsFalse(UpgradeRoller.IsMythicUnlocked(-1f, currentWaveIndex: 4));
            Assert.IsTrue(UpgradeRoller.IsMythicUnlocked(-1f, currentWaveIndex: 5));

            Assert.IsFalse(UpgradeRoller.IsLegendaryUnlocked(5, 300f));
            Assert.IsFalse(UpgradeRoller.IsLegendaryUnlocked(6, 179.9f));
            Assert.IsFalse(UpgradeRoller.IsLegendaryUnlocked(8, 179f));
            Assert.IsTrue(UpgradeRoller.IsLegendaryUnlocked(6, 180f));
            Assert.IsTrue(UpgradeRoller.IsLegendaryUnlocked(6, -1f));

            // 2. 构建玩家与 WaveSpawner 测试环境
            GameObject playerGo = Track(new GameObject("TimeGatePlayer"));
            var health = playerGo.AddComponent<PlayerHealth>();
            health.EnsureInitialized();
            var upgradeState = playerGo.AddComponent<PlayerUpgradeState>();
            upgradeState.EnsureInitialized(null, health, null, null);

            GameObject waveGo = Track(new GameObject("TimeGateWaveSpawner"));
            waveGo.SetActive(false);
            var waveSpawner = waveGo.AddComponent<WaveSpawner>();
            var autoStartField = typeof(WaveSpawner).GetField("_autoStartOnStart", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(autoStartField);
            autoStartField.SetValue(waveSpawner, false);
            waveGo.SetActive(true);
            waveSpawner.SetWaves(DefaultWaveTable.CreateWaves());

            // 仅先给单前置，验证 BuildEvolutionCueText 的 05:00 时间门控文案
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.HollowPointRounds));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.VenomRounds));

            string cueLocked = DefaultUpgradeTable.BuildEvolutionCueText(UpgradeId.PiercingRounds, upgradeState, elapsedSeconds: 120f);
            StringAssert.Contains("05:00", cueLocked, "5 分钟前前置齐备的觉醒线索应提示 05:00 解锁。");
            StringAssert.Contains("前置齐备", cueLocked);

            string cueUnlocked = DefaultUpgradeTable.BuildEvolutionCueText(UpgradeId.PiercingRounds, upgradeState, elapsedSeconds: 300f);
            StringAssert.Contains("选后即解锁觉醒", cueUnlocked, "满 5 分钟后前置齐备的觉醒线索应提示选后即解锁觉醒。");

            // 补齐另一前置：碎骨处决（HollowPointRounds + Executioner）与瘟疫蔓延（VenomRounds + PiercingRounds）
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.Executioner));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.PiercingRounds));

            var buffer = new UpgradeDefinition[3];
            Random.State savedState = Random.state;
            try
            {
                Random.InitState(20260501);

                // 3. 5 分钟前（0s / 120s / 299.9s）各抽 100 次：严禁出现任何 Mythic
                float[] lockedTimes = { 0f, 120f, 299.9f };
                for (int ti = 0; ti < lockedTimes.Length; ti++)
                {
                    float t = lockedTimes[ti];
                    for (int s = 0; s < 100; s++)
                    {
                        int count = UpgradeRoller.RollChoices(
                            DefaultUpgradeTable.All,
                            upgradeState,
                            health,
                            currentLevel: 10,
                            buffer,
                            requestedCount: 3,
                            elapsedSeconds: t);
                        Assert.IsFalse(HasRarity(buffer, count, UpgradeRarity.Mythic), $"elapsed={t:F1}s 时绝不应出现神话词条。");
                    }
                }

                // 4. 满 5 分钟（300s / 305s）：槽位 0 立即弹出已解锁 Mythic
                float[] unlockedTimes = { 300f, 305f };
                for (int ti = 0; ti < unlockedTimes.Length; ti++)
                {
                    float t = unlockedTimes[ti];
                    int count = UpgradeRoller.RollChoices(
                        DefaultUpgradeTable.All,
                        upgradeState,
                        health,
                        currentLevel: 10,
                        buffer,
                        requestedCount: 3,
                        elapsedSeconds: t);
                    Assert.Greater(count, 0);
                    Assert.AreEqual(UpgradeRarity.Mythic, buffer[0].Rarity, $"elapsed={t:F1}s 且前置齐备时槽位 0 应立即弹出神话觉醒卡。");
                }

                // 5. 传说 3 分钟时间门控：Lv.8 但 179s 时 0 次出金；180s+ 后可正常出金
                int legBeforeThreeMin = 0;
                for (int s = 0; s < 150; s++)
                {
                    int count = UpgradeRoller.RollChoices(
                        DefaultUpgradeTable.All,
                        upgradeState,
                        health,
                        currentLevel: 8,
                        buffer,
                        requestedCount: 3,
                        elapsedSeconds: 179f);
                    if (HasRarity(buffer, count, UpgradeRarity.Legendary))
                    {
                        legBeforeThreeMin++;
                    }
                }
                Assert.AreEqual(0, legBeforeThreeMin, "Lv.8 但 elapsed=179s 时传说词条必须严格锁定。");

                int legAfterThreeMin = 0;
                for (int s = 0; s < 300; s++)
                {
                    int count = UpgradeRoller.RollChoices(
                        DefaultUpgradeTable.All,
                        upgradeState,
                        health,
                        currentLevel: 8,
                        buffer,
                        requestedCount: 3,
                        elapsedSeconds: 180f);
                    if (HasRarity(buffer, count, UpgradeRarity.Legendary))
                    {
                        legAfterThreeMin++;
                    }
                }
                Assert.Greater(legAfterThreeMin, 0, "Lv.8 且 elapsed=180s 时传说词条应已解锁入池。");
            }
            finally
            {
                Random.state = savedState;
            }

            // 6. 验证「合成说明」UI 在 120s 与 300s 下的状态与提示文案切换
            HudUtilityMenuController utilityMenu = HudUtilityMenuFactory.CreateOrFind();
            utilityMenu.Bind(upgradeState, null, null, waveSpawner, null, null);
            yield return null;

            waveSpawner.SetElapsedTimeForTesting(120f, resetTrackTimers: true);
            utilityMenu.OpenMenu(HudUtilityMenuController.TabSynergy);
            yield return null;

            GameObject synergyTabRoot = GameObject.Find("SynergyTabRoot");
            Assert.IsNotNull(synergyTabRoot);
            TMP_Text tipText = synergyTabRoot.transform.Find("SynergyTip")?.GetComponent<TMP_Text>();
            Assert.IsNotNull(tipText);
            StringAssert.Contains("05:00", tipText.text, "120s 时合成说明顶部提示应包含 05:00。");
            StringAssert.Contains("03:00", tipText.text, "120s 时合成说明顶部提示应显示剩余 03:00。");

            TMP_Text status106 = FindDescendantText(synergyTabRoot.transform, $"SynergyRow_{UpgradeId.ToxicPlague}", "Status");
            Assert.IsNotNull(status106);
            StringAssert.Contains("前置齐备", status106.text, "120s 时前置齐备的觉醒行应显示前置齐备。");
            StringAssert.Contains("05:00", status106.text, "120s 时前置齐备的觉醒行应显示 05:00。");

            waveSpawner.SetElapsedTimeForTesting(300f, resetTrackTimers: true);
            utilityMenu.SwitchTab(HudUtilityMenuController.TabSynergy);
            yield return null;

            StringAssert.Contains("神话池已开放", tipText.text, "300s 时合成说明顶部提示应切换为神话池已开放。");
            StringAssert.Contains("升级池已解锁", status106.text, "300s 时前置齐备的觉醒行应切换为升级池已解锁。");

            utilityMenu.CloseMenu();

            // 7. 校验新增文案字符全部存在于 TMP 字体回退链
#if UNITY_EDITOR
            var libFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationFontPath);
            Assert.IsNotNull(libFont, $"未找到主字体: {LiberationFontPath}");
            const string addedChars = "前置齐备解锁升级池已开放满剩余入套觉醒选后即·05:00";
            for (int i = 0; i < addedChars.Length; i++)
            {
                char c = addedChars[i];
                Assert.IsTrue(libFont.HasCharacter(c, true, true), $"TMP 主字体及回退链缺少字符: '{c}' (U+{(int)c:X4})");
            }
#endif
        }

        private static TMP_Text FindDescendantText(Transform root, string rowName, string childName)
        {
            if (root == null)
            {
                return null;
            }

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null && transforms[i].name == rowName)
                {
                    Transform child = transforms[i].Find(childName);
                    if (child != null)
                    {
                        return child.GetComponent<TMP_Text>();
                    }
                }
            }

            return null;
        }

        [UnityTest]
        public IEnumerator EpicUpgrades_ChainLightning_FinalRound_PhantomDash_KineticBarrier_CriticalCaliber_WorkEndToEnd()
        {
            // 构建最小玩家测试体
            GameObject playerGo = Track(new GameObject("EpicTestPlayer"));
            playerGo.transform.position = Vector3.zero;
            var cc = playerGo.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.height = 1.8f;
            var weapon = playerGo.AddComponent<PistolWeapon>();
            var controller = playerGo.AddComponent<PlayerController>();
            var health = playerGo.AddComponent<PlayerHealth>();
            var exp = playerGo.AddComponent<PlayerExperience>();
            var upgradeState = playerGo.AddComponent<PlayerUpgradeState>();

            health.EnsureInitialized();
            upgradeState.EnsureInitialized(controller, health, exp, weapon);

            // 隔离刷怪器（关闭自动 UI）
            GameObject dummyEnemyPrefab = Track(new GameObject("DummyEnemyPrefab"));
            dummyEnemyPrefab.SetActive(false);
            var dummyCap = dummyEnemyPrefab.AddComponent<CapsuleCollider>();
            dummyCap.center = new Vector3(0f, 0.9f, 0f);
            dummyCap.height = 1.8f;
            dummyCap.radius = 0.4f;
            dummyEnemyPrefab.AddComponent<DummyDamageable>();

            GameObject spawnerGo = Track(new GameObject("TestEnemySpawner"));
            var enemySpawner = spawnerGo.AddComponent<EnemySpawner>();
            enemySpawner.SetAutoBootstrapGameUi(false);
            enemySpawner.SetExternalDriveOnly(true);
            enemySpawner.SetSpawnEntries(new List<EnemySpawnEntry>
            {
                new EnemySpawnEntry("Dummy", dummyEnemyPrefab, "", weight: 1f, experienceReward: 10, prewarmCount: 0)
            });
            upgradeState.BindEnemySpawner(enemySpawner);
            yield return null;

            float baseDamage = weapon.Damage;
            float baseDashCd = controller.DashCooldownDuration;
            float baseMoveSpeed = controller.CurrentMoveSpeed;

            // ── 1. 终弹强击（FinalRoundOverload）──
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.FinalRoundOverload));
            Assert.IsFalse(upgradeState.TryGetFinalRoundBonus(12, out float mul12, out int pierce12));
            Assert.AreEqual(1f, mul12, 0.001f);
            Assert.AreEqual(0, pierce12);

            Assert.IsTrue(upgradeState.TryGetFinalRoundBonus(2, out float mul2, out int pierce2));
            Assert.AreEqual(1.70f, mul2, 0.001f);
            Assert.AreEqual(1, pierce2);

            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.FinalRoundOverload));
            Assert.IsTrue(upgradeState.TryGetFinalRoundBonus(3, out float mul3, out int pierce3));
            Assert.AreEqual(2.20f, mul3, 0.001f);
            Assert.AreEqual(1, pierce3);

            upgradeState.ResetUpgrades();

            // ── 2. 幻影突袭（PhantomDash）──
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.PhantomDash));
            Assert.AreEqual(baseDashCd * 0.78f, controller.DashCooldownDuration, 0.01f, "1 层幻影突袭应缩短 22% 冲刺冷却。");

            // 先打 8 发将弹匣耗至 4/12
            DummyDamageable targetMain = CreateDummyTarget("TargetMain", new Vector3(0f, 0f, 3.0f));
            Physics.SyncTransforms();
            weapon.SetFireInterval(0.03f);
            for (int i = 0; i < 8; i++)
            {
                Assert.IsTrue(weapon.TryFire(targetMain.transform.position + Vector3.up * 1.35f));
                yield return new WaitForSeconds(0.04f);
            }
            Assert.AreEqual(4, weapon.CurrentAmmo);
            targetMain.ResetMetrics();

            Assert.IsTrue(controller.TryTriggerDash(Vector3.forward), "应能成功触发冲刺。");
            Assert.IsTrue(upgradeState.IsPhantomDashBuffActive, "冲刺后应激活幻影突袭增伤。");
            Assert.GreaterOrEqual(weapon.CurrentAmmo, 10, "1 层幻影突袭冲刺后应至少补回 50%（+6 发至 10/12）。");

            // 实射验证子弹伤害提升 +25%（目标相对当前位置摆放，避免冲刺位移导致越界）
            targetMain.transform.position = playerGo.transform.position + Vector3.forward * 6.0f;
            Physics.SyncTransforms();
            Assert.IsTrue(weapon.TryFire(targetMain.transform.position + Vector3.up * 1.35f));
            yield return new WaitForSeconds(0.18f);
            Assert.AreEqual(baseDamage * 1.25f, targetMain.LastDamage, 0.05f, "幻影突袭激活期间实射伤害应 +25%。");

            upgradeState.ResetUpgrades();
            Assert.AreEqual(baseDashCd, controller.DashCooldownDuration, 0.01f, "ResetUpgrades 后应还原冲刺冷却。");
            Assert.IsFalse(upgradeState.IsPhantomDashBuffActive);

            // ── 3. 动能护盾（KineticBarrier）──
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.KineticBarrier));
            Assert.IsFalse(upgradeState.IsKineticBarrierActive);

            for (int i = 0; i < 5; i++)
            {
                EnemySpawnTracker spawned = enemySpawner.SpawnById("Dummy", 8f);
                Assert.IsNotNull(spawned, "应成功生成测试敌人。");
                spawned.NotifyKilled();
            }

            Assert.AreEqual(health.MaxHealth * 0.10f, health.CurrentShield, 0.05f, "击杀 5 名敌人应获得 10% 最大生命护盾。");
            Assert.IsTrue(upgradeState.IsKineticBarrierActive, "持有护盾时动能护盾增益应激活。");
            Assert.AreEqual(baseMoveSpeed * 1.12f, controller.CurrentMoveSpeed, 0.05f, "持盾期间移速应 +12%。");

            targetMain.ResetMetrics();
            targetMain.transform.position = playerGo.transform.position + Vector3.forward * 4.0f;
            Physics.SyncTransforms();
            weapon.SetFireInterval(0.03f);
            Assert.IsTrue(weapon.TryFire(targetMain.transform.position + Vector3.up * 1.35f));
            yield return new WaitForSeconds(0.14f);
            Assert.AreEqual(baseDamage * 1.15f, targetMain.LastDamage, 0.05f, "持盾期间实射伤害应 +15%。");

            // 击破护盾后增益回落
            Assert.IsTrue(health.TakeDamage(health.CurrentShield));
            Assert.AreEqual(0f, health.CurrentShield, 0.001f);
            Assert.IsFalse(upgradeState.IsKineticBarrierActive);
            Assert.AreEqual(baseMoveSpeed, controller.CurrentMoveSpeed, 0.05f, "护盾清空后移速应回落。");

            targetMain.ResetMetrics();
            targetMain.transform.position = playerGo.transform.position + Vector3.forward * 4.0f;
            Physics.SyncTransforms();
            Assert.IsTrue(weapon.TryFire(targetMain.transform.position + Vector3.up * 1.35f));
            yield return new WaitForSeconds(0.14f);
            Assert.AreEqual(baseDamage, targetMain.LastDamage, 0.05f, "护盾清空后伤害应回落至基础值。");

            upgradeState.ResetUpgrades();

            // ── 4. 弱点校准（CriticalCaliber）──
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.CriticalCaliber));
            Assert.AreEqual(0.18f, upgradeState.CurrentCritChance, 0.001f);
            Assert.AreEqual(1.75f, upgradeState.CurrentCritMultiplier, 0.001f);
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.CriticalCaliber));
            Assert.AreEqual(0.36f, upgradeState.CurrentCritChance, 0.001f);
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.CriticalCaliber));
            Assert.AreEqual(0.54f, upgradeState.CurrentCritChance, 0.001f);
            Assert.AreEqual(1.95f, upgradeState.CurrentCritMultiplier, 0.001f);

            upgradeState.SetCritRollOverrideForTesting(0.0f);
            float critDmg = 100f;
            upgradeState.ApplyBulletHitEffects(targetMain, targetMain.gameObject, targetMain.transform.position, ref critDmg);
            Assert.AreEqual(195f, critDmg, 0.01f, "满 3 层强制暴击应造成 195% 伤害。");

            upgradeState.SetCritRollOverrideForTesting(0.99f);
            float nonCritDmg = 100f;
            upgradeState.ApplyBulletHitEffects(targetMain, targetMain.gameObject, targetMain.transform.position, ref nonCritDmg);
            Assert.AreEqual(100f, nonCritDmg, 0.01f, "未暴击应保持原伤害。");

            // 对精英额外 +10% 暴击率（0.54 + 0.10 = 0.64 -> roll=0.60 应对普通不暴击、对精英暴击）
            EnemySpawnTracker eliteTracker = enemySpawner.SpawnById("Dummy", 8f, isElite: true);
            Assert.IsNotNull(eliteTracker);
            var eliteDummy = eliteTracker.GetComponent<DummyDamageable>();
            upgradeState.SetCritRollOverrideForTesting(0.60f);

            float normalRollDmg = 100f;
            upgradeState.ApplyBulletHitEffects(targetMain, targetMain.gameObject, targetMain.transform.position, ref normalRollDmg);
            Assert.AreEqual(100f, normalRollDmg, 0.01f, "0.60 掷骰对普通目标（暴击率 0.54）不应暴击。");

            float eliteRollDmg = 100f;
            upgradeState.ApplyBulletHitEffects(eliteDummy, eliteDummy.gameObject, eliteDummy.transform.position, ref eliteRollDmg);
            Assert.AreEqual(195f, eliteRollDmg, 0.01f, "0.60 掷骰对精英目标（暴击率 0.64）应暴击。");
            eliteTracker.NotifyKilled();

            upgradeState.ResetUpgrades();

            // ── 5. 连锁电弧（ChainLightning）──
            targetMain.gameObject.SetActive(false);
            DummyDamageable chain0 = CreateDummyTarget("Chain0", new Vector3(10f, 0f, 0f));
            DummyDamageable chain1 = CreateDummyTarget("Chain1", new Vector3(12.5f, 0f, 0f));
            DummyDamageable chain2 = CreateDummyTarget("Chain2", new Vector3(15.0f, 0f, 0f));
            Physics.SyncTransforms();

            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.ChainLightning));

            float hitDmg = 100f;
            upgradeState.ApplyBulletHitEffects(chain0, chain0.gameObject, chain0.transform.position, ref hitDmg);
            Assert.AreEqual(0f, chain1.TotalDamage, 0.001f, "第 1 次命中不应触发连锁电弧。");
            Assert.AreEqual(0f, chain2.TotalDamage, 0.001f, "第 1 次命中不应触发连锁电弧。");

            hitDmg = 100f;
            upgradeState.ApplyBulletHitEffects(chain0, chain0.gameObject, chain0.transform.position, ref hitDmg);
            Assert.AreEqual(0f, chain1.TotalDamage, 0.001f, "第 2 次命中不应触发连锁电弧。");
            Assert.AreEqual(0f, chain2.TotalDamage, 0.001f, "第 2 次命中不应触发连锁电弧。");

            hitDmg = 100f;
            upgradeState.ApplyBulletHitEffects(chain0, chain0.gameObject, chain0.transform.position, ref hitDmg);
            Assert.AreEqual(0f, chain0.TotalDamage, 0.001f, "主目标不应被自身的连锁电弧重复伤害或递归。");
            Assert.AreEqual(65f, chain1.TotalDamage, 0.05f, "第 3 次命中应向第 1 邻近目标弹射 65% 伤害。");
            Assert.AreEqual(65f, chain2.TotalDamage, 0.05f, "第 3 次命中应向第 2 邻近目标弹射 65% 伤害。");

            Assert.AreEqual(2, Object.FindObjectsByType<ChainLightningVisual>(FindObjectsSortMode.None).Length, "应生成 2 条电弧特效。");
            yield return new WaitForSeconds(0.25f);
            Assert.AreEqual(0, Object.FindObjectsByType<ChainLightningVisual>(FindObjectsSortMode.None).Length, "电弧特效到期后应自动销毁无泄漏。");

            // 回归防泄漏：处刑弹（9999 斩杀伤害）+ 连锁电弧联动时，弹射伤害绝不应继承 9999 斩杀值
#if UNITY_EDITOR
            var zombiePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resource/Prefab/Zombie.prefab");
            Assert.IsNotNull(zombiePrefab, "未找到 Zombie.prefab。");
            GameObject lowHpZombieGo = Track(Object.Instantiate(zombiePrefab, new Vector3(30f, 0f, 0f), Quaternion.identity));
            var lowHpZombie = lowHpZombieGo.GetComponent<ZombieController>();
            Assert.IsNotNull(lowHpZombie, "Zombie.prefab 应包含 ZombieController。");
            var agent = lowHpZombieGo.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            yield return null;

            var prepDmg = new DamageInfo(lowHpZombie.MaxHealth * 0.85f, lowHpZombie.transform.position + Vector3.up, Vector3.forward, Vector3.back, playerGo);
            lowHpZombie.TakeDamage(in prepDmg);
            Assert.LessOrEqual(lowHpZombie.NormalizedHealth, 0.20f, "前置准备应将测试僵尸压至 20% 斩杀线以下。");

            DummyDamageable chainNeighbor = CreateDummyTarget("ChainExecNeighbor", new Vector3(32.5f, 0f, 0f));
            Physics.SyncTransforms();

            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.JudgementRounds));
            float execHitDmg = 100f;
            upgradeState.ApplyBulletHitEffects(lowHpZombie, lowHpZombieGo, lowHpZombie.transform.position, ref execHitDmg);
            upgradeState.ApplyBulletHitEffects(lowHpZombie, lowHpZombieGo, lowHpZombie.transform.position, ref execHitDmg);
            execHitDmg = 100f;
            upgradeState.ApplyBulletHitEffects(lowHpZombie, lowHpZombieGo, lowHpZombie.transform.position, ref execHitDmg);

            Assert.GreaterOrEqual(execHitDmg, 9999f, "第 3 发命中低血普通僵尸应触发处刑弹 9999 斩杀伤害。");
            Assert.AreEqual(65f, chainNeighbor.TotalDamage, 0.05f, "处刑弹斩杀不得污染连锁电弧伤害（应为 65）。");
            Assert.Less(chainNeighbor.TotalDamage, 500f, "连锁电弧伤害绝不应高于 500。");
            yield return new WaitForSeconds(0.25f);
#endif
        }

        [UnityTest]
        public IEnumerator MultiBuffOrthogonality_ReloadClearsBloodOverdrive_PreservesPhantomDashAndKineticBarrier()
        {
            GameObject playerGo = Track(new GameObject("OrthoTestPlayer"));
            playerGo.transform.position = Vector3.zero;
            var cc = playerGo.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.height = 1.8f;
            var weapon = playerGo.AddComponent<PistolWeapon>();
            var controller = playerGo.AddComponent<PlayerController>();
            var health = playerGo.AddComponent<PlayerHealth>();
            var exp = playerGo.AddComponent<PlayerExperience>();
            var upgradeState = playerGo.AddComponent<PlayerUpgradeState>();

            health.EnsureInitialized();
            upgradeState.EnsureInitialized(controller, health, exp, weapon);
            yield return null;

            float baseDamage = weapon.Damage;
            DummyDamageable target = CreateDummyTarget("OrthoTarget", new Vector3(0f, 0f, 6.0f));
            Physics.SyncTransforms();

            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.VampiricHarvest));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.VampiricHarvest));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.ExpandedMagazine));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.ExpandedMagazine));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.BloodOverdrive));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.PhantomDash));
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.KineticBarrier));

            // 满血使用应急绷带：溢出 35 血 -> 护盾 35（激活 KineticBarrier +0.15）且 BloodOverdrive 满 +0.50
            Assert.IsTrue(upgradeState.ApplyUpgrade(UpgradeId.FieldBandage));
            Assert.IsTrue(upgradeState.IsKineticBarrierActive);

            // 触发冲刺：激活 PhantomDash (+0.25)
            Assert.IsTrue(controller.TryTriggerDash(Vector3.forward), "独立玩家实例应能立即触发冲刺。");
            Assert.IsTrue(upgradeState.IsPhantomDashBuffActive);

            // 消耗 1 发以便允许换弹，再验证三 Buff 叠加 1.90x
            weapon.SetFireInterval(0.03f);
            target.ResetMetrics();
            target.transform.position = playerGo.transform.position + Vector3.forward * 6.0f;
            Physics.SyncTransforms();
            Assert.IsTrue(weapon.TryFire(target.transform.position + Vector3.up * 1.35f));
            yield return new WaitForSeconds(0.18f);
            Assert.AreEqual(baseDamage * 1.90f, target.LastDamage, 0.1f, "三 Buff 叠加应为 1.90x 伤害。");

            // 完成换弹：仅清空 BloodOverdrive (+0.50)，保留 PhantomDash (+0.25) + KineticBarrier (+0.15) = 1.40x
            Assert.IsTrue(weapon.BeginReload());
            weapon.CompleteReload();

            target.ResetMetrics();
            target.transform.position = playerGo.transform.position + Vector3.forward * 4.0f;
            Physics.SyncTransforms();
            Assert.IsTrue(weapon.TryFire(target.transform.position + Vector3.up * 1.35f));
            yield return new WaitForSeconds(0.14f);
            Assert.AreEqual(baseDamage * 1.40f, target.LastDamage, 0.1f, "换弹清除血沸过载后不应覆盖幻影突袭与动能护盾伤害加成。");
        }

        [Test]
        public void NewEpicUpgradeCopy_AllCharactersExistInTmpFontFallback()
        {
#if UNITY_EDITOR
            var libFont = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LiberationFontPath);
            Assert.IsNotNull(libFont, $"未找到主字体: {LiberationFontPath}");

            int[] newIds =
            {
                UpgradeId.ChainLightning,
                UpgradeId.FinalRoundOverload,
                UpgradeId.PhantomDash,
                UpgradeId.KineticBarrier,
                UpgradeId.CriticalCaliber
            };

            var tagRegex = new Regex("<[^>]+>");
            for (int i = 0; i < newIds.Length; i++)
            {
                UpgradeDefinition def = DefaultUpgradeTable.FindById(newIds[i]);
                Assert.IsNotNull(def, $"未找到新增词条定义 Id={newIds[i]}");

                string combined = tagRegex.Replace($"{def.Title}{def.Description}", string.Empty);
                Assert.IsFalse(combined.Contains("✦"), $"词条 {def.Title} 文案不应包含 '✦'。");
                Assert.IsFalse(combined.Contains("⚠"), $"词条 {def.Title} 文案不应包含 '⚠'。");

                for (int cIdx = 0; cIdx < combined.Length; cIdx++)
                {
                    char c = combined[cIdx];
                    if (char.IsWhiteSpace(c))
                    {
                        continue;
                    }

                    Assert.IsTrue(
                        libFont.HasCharacter(c, true, true),
                        $"词条 {def.Title} 缺少 TMP 字体字形: '{c}' (U+{(int)c:X4})");
                }
            }
#else
            Assert.Inconclusive("TMP 字体字形校验仅在 Unity Editor PlayMode 下执行。");
#endif
        }
    }
}
