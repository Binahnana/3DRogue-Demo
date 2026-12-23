using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    public sealed class BossPlayModeTests
    {
        private const string BossPrefabPath = "Assets/Resource/Prefab/Boss.prefab";
        private const string BossBodyMaterialPath = "Assets/Resource/Materials/Enemies/Mat_Boss_Body.mat";

        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        private sealed class DummyDamageable : MonoBehaviour, IDamageable
        {
            public bool Alive = true;
            public int HitCount;
            public float TotalDamageReceived;
            public DamageInfo LastDamageInfo;

            public bool IsAlive => Alive;

            public bool TakeDamage(in DamageInfo damageInfo)
            {
                if (!Alive)
                {
                    return false;
                }

                HitCount++;
                TotalDamageReceived += damageInfo.Amount;
                LastDamageInfo = damageInfo;
                return true;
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
        }

        private GameObject Track(GameObject go)
        {
            if (go != null)
            {
                _createdObjects.Add(go);
            }

            return go;
        }

        private GameObject LoadBossPrefab()
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
            Assert.IsNotNull(prefab, $"未找到 Boss 预制体: {BossPrefabPath}");
            return prefab;
#else
            Assert.Fail("此测试需要在 Unity Editor PlayMode 下加载 Boss.prefab。");
            return null;
#endif
        }

        private ZombieController InstantiateBoss(Vector3 position)
        {
            var go = Track(Object.Instantiate(LoadBossPrefab(), position, Quaternion.identity));
            return go.GetComponent<ZombieController>();
        }

        private EnemySpawner CreateSpawnerWithBoss(GameObject target, int experienceReward = 500, int prewarmCount = 0)
        {
            var spawnerGo = Track(new GameObject("TestBossSpawner"));
            var spawner = spawnerGo.AddComponent<EnemySpawner>();

            var entry = new EnemySpawnEntry(
                enemyId: "Boss",
                prefab: LoadBossPrefab(),
                yooAssetLocation: "Boss",
                weight: 0f,
                experienceReward: experienceReward,
                unlockElapsedTime: 0f,
                prewarmCount: prewarmCount);

            spawner.SetSpawnEntries(new List<EnemySpawnEntry> { entry });
            spawner.BindTarget(target.transform, target.GetComponent<PlayerController>(), target.GetComponent<PlayerExperience>());
            return spawner;
        }

        private static IEnumerator WaitUntil(System.Func<bool> predicate, float timeoutSeconds, string failMessage)
        {
            float elapsed = 0f;
            while (!predicate())
            {
                if (elapsed >= timeoutSeconds)
                {
                    Assert.Fail($"{failMessage}（等待超时 {timeoutSeconds:F2}s）");
                }

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PrefabSetup_HasCompleteBossComponentsHumanoidRigMaterialsAndHealthBar()
        {
            GameObject prefab = LoadBossPrefab();
            Assert.IsNotNull(prefab);

            // 根缩放
            Assert.AreEqual(2.2f, prefab.transform.localScale.x, 0.001f);
            Assert.AreEqual(2.2f, prefab.transform.localScale.y, 0.001f);
            Assert.AreEqual(2.2f, prefab.transform.localScale.z, 0.001f);

            // Animator 与 Humanoid Avatar
            var animator = prefab.GetComponent<Animator>();
            Assert.IsNotNull(animator, "应挂载 Animator。");
            Assert.IsNotNull(animator.runtimeAnimatorController, "Animator 应绑定 Controller。");
            Assert.AreEqual("ZombieAnimator", animator.runtimeAnimatorController.name);
            Assert.IsNotNull(animator.avatar, "Animator Avatar 不应为空。");
            Assert.IsTrue(animator.avatar.isValid, "Animator Avatar 应有效。");
            Assert.IsTrue(animator.avatar.isHuman, "Animator Avatar 应为 Humanoid。");
            Assert.IsFalse(animator.applyRootMotion, "应关闭 applyRootMotion。");
            Assert.AreEqual(AnimatorCullingMode.AlwaysAnimate, animator.cullingMode, "应设置为 AlwaysAnimate。");

            // 物理 / 导航 / 音频
            var capsule = prefab.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(capsule, "应挂载 CapsuleCollider。");
            Assert.IsFalse(capsule.isTrigger);

            var agent = prefab.GetComponent<NavMeshAgent>();
            Assert.IsNotNull(agent, "应挂载 NavMeshAgent。");
            Assert.AreEqual(0, agent.agentTypeID, "NavMeshAgent agentTypeID 应为 Humanoid (0)。");
            Assert.LessOrEqual(agent.avoidancePriority, 25, "Boss 避障优先级数值应 <= 25（高于杂兵）。");

            var audioSource = prefab.GetComponent<AudioSource>();
            Assert.IsNotNull(audioSource, "应挂载 AudioSource。");
            Assert.IsFalse(audioSource.playOnAwake);

            // Boss 控制器与常驻霸体数值
            var zombie = prefab.GetComponent<ZombieController>();
            Assert.IsNotNull(zombie, "应挂载 ZombieController。");
            Assert.GreaterOrEqual(zombie.BaseMaxHealth, 1000f, "Boss 基础生命值应 >= 1000。");
            Assert.GreaterOrEqual(zombie.AttackDamage, 40f, "Boss 基础攻击力应 >= 40。");
            Assert.IsFalse(zombie.CanInterruptAttackOnHit, "Boss 不应允许受击打断攻击。");
            Assert.IsTrue(zombie.ImmuneToHitStagger, "Boss 应全程免疫受击硬直。");
            Assert.LessOrEqual(zombie.HitKnockbackSpeed, 0.1f, "Boss 击退初速度应 <= 0.1。");

            // 视觉与血液反馈
            Assert.IsNotNull(prefab.GetComponent<ZombieBloodFeedback>(), "应挂载 ZombieBloodFeedback。");
            Assert.IsNotNull(prefab.GetComponent<ZombieEliteVisualFeedback>(), "应挂载 ZombieEliteVisualFeedback。");

            // 全部 Renderer 材质检查（必须为 URP Lit，无 Built-in/Materials 引用，BODY 使用 Mat_Boss_Body 且启用 _EMISSION）
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Assert.AreEqual(13, renderers.Length, "Boss 预制体应包含 13 个 Renderer。");

            bool foundBody = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                Material[] mats = r.sharedMaterials;
                Assert.Greater(mats.Length, 0, $"Renderer {r.name} 应至少绑定 1 个材质。");
                for (int j = 0; j < mats.Length; j++)
                {
                    Material mat = mats[j];
                    Assert.IsNotNull(mat, $"Renderer {r.name} 的第 {j} 个材质不应为空。");
                    Assert.AreEqual("Universal Render Pipeline/Lit", mat.shader.name, $"材质 {mat.name} 应使用 URP Lit Shader。");

#if UNITY_EDITOR
                    string matPath = UnityEditor.AssetDatabase.GetAssetPath(mat);
                    Assert.IsFalse(matPath.Contains("Built-in/Materials"), $"Renderer {r.name} 不应继续引用 Built-in 材质: {matPath}");
#endif
                }

                if (r.name == "BODY")
                {
                    foundBody = true;
                    Assert.AreEqual("Mat_Boss_Body", r.sharedMaterial.name, "BODY 应绑定 Mat_Boss_Body。");
                    Assert.IsTrue(r.sharedMaterial.IsKeywordEnabled("_EMISSION"), "Mat_Boss_Body 必须开启 _EMISSION 关键词。");
#if UNITY_EDITOR
                    var expectedBodyMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(BossBodyMaterialPath);
                    Assert.IsNotNull(expectedBodyMat, $"未找到材质资产: {BossBodyMaterialPath}");
                    Assert.AreSame(expectedBodyMat, r.sharedMaterial, "BODY 应直接引用 Mat_Boss_Body.mat。");
#endif
                }
            }

            Assert.IsTrue(foundBody, "未找到 BODY SkinnedMeshRenderer。");

            // 头顶世界空间血条检查
            var healthBar = prefab.GetComponentInChildren<EnemyWorldHealthBar>(true);
            Assert.IsNotNull(healthBar, "应包含 EnemyWorldHealthBar。");
            var canvas = healthBar.GetComponent<Canvas>();
            Assert.IsNotNull(canvas, "头顶血条应挂载 Canvas。");
            Assert.AreEqual(RenderMode.WorldSpace, canvas.renderMode, "血条 Canvas 应为 WorldSpace。");
            Assert.IsNull(healthBar.GetComponent<GraphicRaycaster>(), "头顶血条不应包含 GraphicRaycaster。");

            Graphic[] graphics = healthBar.GetComponentsInChildren<Graphic>(true);
            Assert.GreaterOrEqual(graphics.Length, 4, "血条应至少包含底框、暗金橙竖标、底轨、残影与主血条。");
            for (int i = 0; i < graphics.Length; i++)
            {
                Assert.IsFalse(graphics[i].raycastTarget, $"血条 UI 节点 {graphics[i].name} 必须关闭 raycastTarget。");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator FullSuperArmor_NeverEntersHitStaggerOnDamage_AndDealsHeavyDamage()
        {
            var boss = InstantiateBoss(Vector3.zero);
            var visual = boss.GetComponent<ZombieEliteVisualFeedback>();
            Assert.IsNotNull(visual);

            boss.ConfigureTimingsForTesting(
                detectionRange: 20f,
                attackRange: 2.2f,
                attackHitRange: 3.2f,
                attackHitTime: 0.25f,
                attackDuration: 0.6f,
                attackCooldown: 0.8f,
                hitDuration: 0.14f,
                baseMaxHealth: 1200f,
                canInterruptAttackOnHit: false,
                immuneToHitStagger: true);

            // 1. Chase 状态下受击：血量扣减 + 闪红生效，但不进入 Hit
            var targetGo = Track(new GameObject("TestBossTarget"));
            targetGo.transform.position = new Vector3(0f, 0f, 10f);
            var dummy = targetGo.AddComponent<DummyDamageable>();
            boss.SetTarget(targetGo.transform);

            yield return WaitUntil(() => boss.CurrentState == ZombieStateId.Chase, 1.0f, "目标在追击范围内时 Boss 应进入 Chase");

            Assert.IsTrue(boss.TakeDamage(50f, Vector3.back));
            Assert.AreEqual(1150f, boss.CurrentHealth, 0.001f);
            Assert.AreEqual(ZombieStateId.Chase, boss.CurrentState, "常驻霸体 Boss 在 Chase 状态受非致命伤害不应进入 Hit 硬直。");
            Assert.Greater(visual.HitFlashNormalized, 0.5f, "Chase 受击时仍应触发明显受击闪红。");

            // 2. Attack 状态下受击：不打断 Attack，且完成 >= 40 点高额近战命中
            targetGo.transform.position = boss.transform.position + boss.transform.forward * 1.5f;
            yield return WaitUntil(() => boss.CurrentState == ZombieStateId.Attack, 1.5f, "目标靠近后 Boss 应进入 Attack");

            Assert.IsTrue(boss.TakeDamage(60f, Vector3.back));
            Assert.AreEqual(1090f, boss.CurrentHealth, 0.001f);
            Assert.AreEqual(ZombieStateId.Attack, boss.CurrentState, "常驻霸体 Boss 在 Attack 状态受非致命伤害不应进入 Hit 硬直。");
            Assert.Greater(visual.HitFlashNormalized, 0.5f, "Attack 受击时仍应触发明显受击闪红。");

            yield return WaitUntil(() => dummy.HitCount > 0, 1.2f, "霸体抗住受击后 Boss 仍应完成近战命中");
            Assert.AreEqual(boss.AttackDamage, dummy.TotalDamageReceived, 0.001f, "Boss 近战伤害应与配置一致。");
            Assert.GreaterOrEqual(dummy.TotalDamageReceived, 40f, "Boss 近战伤害应 >= 40。");
        }

        [UnityTest]
        public IEnumerator BossVisualHealthBarAndPoolReuse_WorkEndToEnd()
        {
            var playerGo = Track(new GameObject("TestPlayerBossPoolTarget"));
            playerGo.transform.position = new Vector3(0f, 0f, 25f);
            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var spawner = CreateSpawnerWithBoss(playerGo, experienceReward: 500, prewarmCount: 0);
            EnemySpawnTracker first = spawner.SpawnById(
                "Boss",
                preferredRadius: 12f,
                hpMultiplier: 1.0f,
                speedMultiplier: 1.0f,
                experienceRewardOverride: 500,
                isElite: true,
                isBoss: true,
                scaleMultiplier: 1.0f,
                elapsedSurvivalTimeOverride: 600f);
            Assert.IsNotNull(first, "SpawnById(Boss) 应成功生成 Boss。");

            GameObject firstGo = first.gameObject;
            var boss = first.GetComponent<ZombieController>();
            var visual = first.GetComponent<ZombieEliteVisualFeedback>();
            var healthBar = first.GetComponentInChildren<EnemyWorldHealthBar>(true);
            var col = first.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(boss);
            Assert.IsNotNull(visual);
            Assert.IsNotNull(healthBar);
            Assert.IsNotNull(col);

            boss.ConfigureTimingsForTesting(baseMaxHealth: 1200f, deathDespawnDelay: 0.2f);
            yield return null;

            Assert.IsTrue(healthBar.IsVisible, "Boss 头顶血条满血时应常驻可见。");
            Assert.AreEqual(1.0f, healthBar.TargetFillAmount, 0.001f);
            Assert.AreEqual(2.2f, firstGo.transform.localScale.x, 0.001f);
            Assert.IsFalse(visual.IsLowHealthVisualActive, "满血时不应激活低血狂暴泛红。");

            // 扣血至 < 50%（1200 -> 480，比例 0.4）
            Assert.IsTrue(boss.TakeDamage(720f, Vector3.back));
            Assert.IsTrue(visual.IsLowHealthVisualActive, "血量低于 50% 后应激活低血狂暴泛红。");
            Assert.Greater(visual.HitFlashNormalized, 0.5f, "受击后应激活瞬时猩红闪光。");
            Assert.AreEqual(0.4f, healthBar.TargetFillAmount, 0.01f);

            float elapsed = 0f;
            while (elapsed < 0.1f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.Less(healthBar.DisplayedFillAmount, 0.9f, "主血条应平滑下降。");
            Assert.Greater(healthBar.TrailFillAmount, healthBar.DisplayedFillAmount + 0.05f, "残影条应滞后于主血条。");

            // 致命伤害 -> 死亡、禁碰撞体、隐血条、回池结算 500 经验
            Assert.IsTrue(boss.TakeDamage(1000f, Vector3.back));
            Assert.AreEqual(ZombieStateId.Dead, boss.CurrentState);
            Assert.IsFalse(col.enabled, "死亡后应立即禁用碰撞体。");
            Assert.IsFalse(healthBar.IsVisible, "死亡后头顶血条应立即隐藏。");

            yield return WaitUntil(() => spawner.AliveCount == 0 && spawner.TotalKilledCount == 1, 1.5f, "死亡延迟后应回池并计入击杀");
            Assert.AreEqual(500, exp.TotalExp, "击杀 Boss 应结算 500 经验。");

            // 对象池复用
            EnemySpawnTracker second = spawner.SpawnById(
                "Boss",
                preferredRadius: 12f,
                hpMultiplier: 1.0f,
                speedMultiplier: 1.0f,
                experienceRewardOverride: 500,
                isElite: true,
                isBoss: true,
                scaleMultiplier: 1.0f,
                elapsedSurvivalTimeOverride: 610f);
            Assert.IsNotNull(second);
            Assert.AreSame(firstGo, second.gameObject, "二次生成应复用同一 Boss 实例。");
            yield return null;

            Assert.IsTrue(boss.IsAlive);
            Assert.AreEqual(boss.MaxHealth, boss.CurrentHealth, 0.001f);
            Assert.AreEqual(2.2f, second.transform.localScale.x, 0.001f);
            Assert.AreEqual(2.2f, second.transform.localScale.y, 0.001f);
            Assert.AreEqual(2.2f, second.transform.localScale.z, 0.001f);
            Assert.IsTrue(col.enabled);
            Assert.IsTrue(healthBar.IsVisible, "复用后血条应重新可见。");
            Assert.AreEqual(1.0f, healthBar.TargetFillAmount, 0.001f);
            Assert.AreEqual(1.0f, healthBar.DisplayedFillAmount, 0.001f);
            Assert.AreEqual(1.0f, healthBar.TrailFillAmount, 0.001f);
            Assert.IsFalse(visual.IsLowHealthVisualActive, "复用后低血泛红应复位。");
            Assert.AreEqual(0f, visual.HitFlashNormalized, 0.001f, "复用后受击闪红应清零。");
        }

        [UnityTest]
        public IEnumerator PistolWeapon_CanDamageAndKillBossPrefab()
        {
            var boss = InstantiateBoss(new Vector3(0f, 0f, 6f));
            var healthBar = boss.GetComponentInChildren<EnemyWorldHealthBar>(true);
            Assert.IsNotNull(healthBar);

            boss.ConfigureTimingsForTesting(baseMaxHealth: 100f, deathDespawnDelay: 1.0f);
            yield return null;
            boss.SetTarget(null);
            float initialHealth = boss.CurrentHealth;

            var shooterGo = Track(new GameObject("TestBossShooter"));
            shooterGo.transform.position = Vector3.zero;
            var muzzleGo = new GameObject("MuzzlePoint");
            muzzleGo.transform.SetParent(shooterGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 1.0f, 0.5f);
            var weapon = shooterGo.AddComponent<PistolWeapon>();

            Assert.IsTrue(weapon.TryFire(new Vector3(0f, 1.0f, 6f)), "手枪应成功开火。");
            yield return WaitUntil(() => boss.CurrentHealth < initialHealth, 1.0f, "标准枪口高度 (y=1.0m) 子弹应命中 Boss 并扣血");
            Assert.Less(healthBar.TargetFillAmount, 1.0f, "受击后 Boss 头顶血条目标值应下降。");

            float timeout = 5.0f;
            float elapsed = 0f;
            while (boss.IsAlive && elapsed < timeout)
            {
                if (weapon.CanFire)
                {
                    Vector3 targetPos = boss.transform.position;
                    weapon.TryFire(new Vector3(targetPos.x, 1.0f, targetPos.z));
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(boss.IsAlive, "连续射击后 Boss 应死亡。");
            Assert.AreEqual(ZombieStateId.Dead, boss.CurrentState);
            Assert.IsFalse(healthBar.IsVisible, "击杀后 Boss 头顶血条应隐藏。");
        }
    }
}
