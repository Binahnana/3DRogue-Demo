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
    public sealed class ZombiePlusPlayModeTests
    {
        private const string ZombiePlusPrefabPath = "Assets/Resource/Prefab/ZombiePlus.prefab";
        private const string EliteMaterialPath = "Assets/Resource/Materials/Enemies/Mat_ZombiePlus_Elite.mat";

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

        private GameObject LoadZombiePlusPrefab()
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePlusPrefabPath);
            Assert.IsNotNull(prefab, $"未找到精英僵尸预制体: {ZombiePlusPrefabPath}");
            return prefab;
#else
            Assert.Fail("此测试需要在 Unity Editor PlayMode 下加载 ZombiePlus.prefab。");
            return null;
#endif
        }

        private ZombieController InstantiateZombiePlus(Vector3 position)
        {
            var go = Track(Object.Instantiate(LoadZombiePlusPrefab(), position, Quaternion.identity));
            return go.GetComponent<ZombieController>();
        }

        private EnemySpawner CreateSpawnerWithZombiePlus(GameObject target, int experienceReward = 35, int prewarmCount = 0)
        {
            var spawnerGo = Track(new GameObject("TestZombiePlusSpawner"));
            var spawner = spawnerGo.AddComponent<EnemySpawner>();

            var entry = new EnemySpawnEntry(
                enemyId: "ZombiePlus",
                prefab: LoadZombiePlusPrefab(),
                yooAssetLocation: "",
                weight: 1f,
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
        public IEnumerator PrefabSetup_HasCompleteEliteComponentsMaterialAndHealthBar()
        {
            GameObject prefab = LoadZombiePlusPrefab();
            Assert.IsNotNull(prefab);

            // 根缩放
            Assert.AreEqual(1.25f, prefab.transform.localScale.x, 0.001f);
            Assert.AreEqual(1.25f, prefab.transform.localScale.y, 0.001f);
            Assert.AreEqual(1.25f, prefab.transform.localScale.z, 0.001f);

            // Animator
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
            Assert.AreEqual(0, agent.agentTypeID);

            var audioSource = prefab.GetComponent<AudioSource>();
            Assert.IsNotNull(audioSource, "应挂载 AudioSource。");
            Assert.IsFalse(audioSource.playOnAwake);

            // 精英控制器与数值
            var zombie = prefab.GetComponent<ZombieController>();
            Assert.IsNotNull(zombie, "应挂载 ZombieController。");
            Assert.GreaterOrEqual(zombie.BaseMaxHealth, 250f, "精英僵尸基础生命值应 >= 250。");
            Assert.GreaterOrEqual(zombie.AttackDamage, 25f, "精英僵尸基础攻击力应 >= 25。");
            Assert.IsFalse(zombie.CanInterruptAttackOnHit, "精英僵尸应开启攻击霸体。");
            Assert.Less(zombie.HitKnockbackSpeed, 1.0f, "精英僵尸应具有抗击退属性。");

            // 视觉与血液反馈
            Assert.IsNotNull(prefab.GetComponent<ZombieBloodFeedback>(), "应挂载 ZombieBloodFeedback。");
            Assert.IsNotNull(prefab.GetComponent<ZombieEliteVisualFeedback>(), "应挂载 ZombieEliteVisualFeedback。");

            // 专属材质与 _EMISSION
            var smr = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.IsNotNull(smr, "应包含 SkinnedMeshRenderer。");
            Assert.IsNotNull(smr.sharedMaterial, "SkinnedMeshRenderer 应绑定材质。");
            Assert.AreEqual("Mat_ZombiePlus_Elite", smr.sharedMaterial.name, "材质应为 Mat_ZombiePlus_Elite。");
            Assert.IsTrue(smr.sharedMaterial.IsKeywordEnabled("_EMISSION"), "精英材质应启用 _EMISSION 关键词。");

#if UNITY_EDITOR
            var eliteMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(EliteMaterialPath);
            Assert.IsNotNull(eliteMat, $"未找到精英材质资产: {EliteMaterialPath}");
            Assert.AreSame(eliteMat, smr.sharedMaterial, "应直接引用 Mat_ZombiePlus_Elite.mat 资产。");
#endif

            // 世界空间血条
            var healthBar = prefab.GetComponentInChildren<EnemyWorldHealthBar>(true);
            Assert.IsNotNull(healthBar, "应包含 EnemyWorldHealthBar。");
            var canvas = healthBar.GetComponent<Canvas>();
            Assert.IsNotNull(canvas, "头顶血条应挂载 Canvas。");
            Assert.AreEqual(RenderMode.WorldSpace, canvas.renderMode, "血条 Canvas 应为 WorldSpace。");
            Assert.IsNull(healthBar.GetComponent<GraphicRaycaster>(), "头顶血条不应包含 GraphicRaycaster。");

            Graphic[] graphics = healthBar.GetComponentsInChildren<Graphic>(true);
            Assert.GreaterOrEqual(graphics.Length, 4, "血条应至少包含底框、精英竖标、底轨、残影与前景条。");
            for (int i = 0; i < graphics.Length; i++)
            {
                Assert.IsFalse(graphics[i].raycastTarget, $"血条 UI 节点 {graphics[i].name} 必须关闭 raycastTarget。");
            }

            Image[] images = healthBar.GetComponentsInChildren<Image>(true);
            int filledCount = 0;
            for (int i = 0; i < images.Length; i++)
            {
                if (images[i].type == Image.Type.Filled)
                {
                    filledCount++;
                }
            }

            Assert.GreaterOrEqual(filledCount, 2, "血条应包含残影条和主血条两个 Filled Image。");
            yield return null;
        }

        [UnityTest]
        public IEnumerator AttackSuperArmor_DoesNotInterruptAttackOnHit_AndDealsHighDamage()
        {
            var zombie = InstantiateZombiePlus(Vector3.zero);
            var visual = zombie.GetComponent<ZombieEliteVisualFeedback>();
            Assert.IsNotNull(visual);

            zombie.ConfigureTimingsForTesting(
                detectionRange: 12f,
                attackRange: 2.0f,
                attackHitRange: 2.6f,
                attackHitTime: 0.25f,
                attackDuration: 0.5f,
                attackCooldown: 0.8f,
                hitDuration: 0.16f,
                baseMaxHealth: 260f);

            var targetGo = Track(new GameObject("TestSuperArmorTarget"));
            targetGo.transform.position = new Vector3(0f, 0f, 1.5f);
            var dummy = targetGo.AddComponent<DummyDamageable>();
            zombie.SetTarget(targetGo.transform);

            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Attack, 1.0f, "目标在攻击范围内时精英僵尸应进入 Attack");

            // 命中前施加非致命伤害，验证攻击霸体 + 受击闪红
            bool damaged = zombie.TakeDamage(30f, Vector3.back);
            Assert.IsTrue(damaged);
            Assert.AreEqual(230f, zombie.CurrentHealth, 0.001f);
            Assert.AreEqual(ZombieStateId.Attack, zombie.CurrentState, "攻击霸体状态下受非致命伤害不应打断 Attack。");
            Assert.Greater(visual.HitFlashNormalized, 0.5f, "攻击霸体受击时仍应触发明显受击闪红。");

            yield return WaitUntil(() => dummy.HitCount > 0, 1.0f, "霸体抗住受击后仍应完成高额近战命中");
            Assert.AreEqual(zombie.AttackDamage, dummy.TotalDamageReceived, 0.001f, "精英僵尸应结算配置的高额近战伤害。");
            Assert.GreaterOrEqual(dummy.TotalDamageReceived, 25f);

            // 等待退出攻击态，确保处于非攻击态后验证可正常切入短硬直 Hit
            yield return WaitUntil(() => zombie.CurrentState != ZombieStateId.Attack, 1.2f, "攻击动作结束后应切出 Attack");
            bool damagedOutsideAttack = zombie.TakeDamage(20f, Vector3.back);
            Assert.IsTrue(damagedOutsideAttack);
            Assert.AreEqual(ZombieStateId.Hit, zombie.CurrentState, "非攻击态受击应正常进入短硬直 Hit。");
        }

        [UnityTest]
        public IEnumerator EliteVisualAndHealthBar_RespondToDamageLowHealthDeathAndPoolReuse()
        {
            var playerGo = Track(new GameObject("TestPlayerElitePoolTarget"));
            playerGo.transform.position = new Vector3(0f, 0f, 25f);
            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var spawner = CreateSpawnerWithZombiePlus(playerGo, experienceReward: 35, prewarmCount: 0);
            EnemySpawnTracker first = spawner.SpawnOneNow();
            Assert.IsNotNull(first, "SpawnOneNow 应成功生成 ZombiePlus。");

            GameObject firstGo = first.gameObject;
            var zombie = first.GetComponent<ZombieController>();
            var visual = first.GetComponent<ZombieEliteVisualFeedback>();
            var healthBar = first.GetComponentInChildren<EnemyWorldHealthBar>(true);
            var col = first.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(zombie);
            Assert.IsNotNull(visual);
            Assert.IsNotNull(healthBar);
            Assert.IsNotNull(col);

            zombie.ConfigureTimingsForTesting(baseMaxHealth: 260f, deathDespawnDelay: 0.2f);
            yield return null;

            // 初始满血状态
            Assert.IsTrue(healthBar.IsVisible, "精英头顶血条满血时应默认常驻可见。");
            Assert.AreEqual(1.0f, healthBar.TargetFillAmount, 0.001f);
            Assert.AreEqual(1.0f, healthBar.DisplayedFillAmount, 0.001f);
            Assert.AreEqual(1.0f, healthBar.TrailFillAmount, 0.001f);
            Assert.IsFalse(visual.IsLowHealthVisualActive, "满血时不应激活低血狂暴泛红。");

            // 受伤超过 50% 血量（260 -> 104，比例 0.4）
            bool tookBigHit = zombie.TakeDamage(156f, Vector3.back);
            Assert.IsTrue(tookBigHit);
            Assert.IsTrue(visual.IsLowHealthVisualActive, "血量低于 50% 后应激活低血狂暴泛红。");
            Assert.Greater(visual.HitFlashNormalized, 0.5f, "受击后应激活瞬时猩红闪光。");
            Assert.AreEqual(0.4f, healthBar.TargetFillAmount, 0.01f, "目标血条比例应立即更新为 0.4。");

            // 推进少量帧验证主血条下降且残影滞后于主血条
            float elapsed = 0f;
            while (elapsed < 0.1f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.Less(healthBar.DisplayedFillAmount, 0.9f, "主血条应快速平滑逼近目标血量。");
            Assert.Greater(healthBar.TrailFillAmount, healthBar.DisplayedFillAmount + 0.05f, "伤害残影条应明显滞后于主血条。");

            // 致命伤害
            bool lethal = zombie.TakeDamage(500f, Vector3.back);
            Assert.IsTrue(lethal);
            Assert.AreEqual(ZombieStateId.Dead, zombie.CurrentState);
            Assert.IsFalse(col.enabled, "死亡后应立即禁用碰撞体。");
            Assert.IsFalse(healthBar.IsVisible, "死亡后头顶血条应立即隐藏。");

            yield return WaitUntil(() => spawner.AliveCount == 0 && spawner.TotalKilledCount == 1, 1.5f, "死亡延迟后应回池并计入击杀");
            Assert.AreEqual(35, exp.TotalExp, "击杀精英僵尸后应结算配置经验。");

            // 对象池复用
            EnemySpawnTracker second = spawner.SpawnOneNow();
            Assert.IsNotNull(second);
            Assert.AreSame(firstGo, second.gameObject, "二次生成应复用同一 ZombiePlus 实例。");
            yield return null;

            Assert.IsTrue(zombie.IsAlive);
            Assert.AreEqual(zombie.MaxHealth, zombie.CurrentHealth, 0.001f);
            Assert.IsTrue(col.enabled);
            Assert.IsTrue(healthBar.IsVisible, "复用后头顶血条应重新显示。");
            Assert.AreEqual(1.0f, healthBar.TargetFillAmount, 0.001f, "复用后目标血条应立即复位到 1.0。");
            Assert.AreEqual(1.0f, healthBar.DisplayedFillAmount, 0.001f, "复用后显示血条应立即吸附到 1.0。");
            Assert.AreEqual(1.0f, healthBar.TrailFillAmount, 0.001f, "复用后残影条应立即吸附到 1.0。");
            Assert.IsFalse(visual.IsLowHealthVisualActive, "复用后低血泛红视觉应复位为 false。");
            Assert.AreEqual(0f, visual.HitFlashNormalized, 0.001f, "复用后受击闪红应清零。");
        }

        [UnityTest]
        public IEnumerator PistolWeapon_CanDamageAndKillZombiePlusPrefab()
        {
            var zombie = InstantiateZombiePlus(new Vector3(0f, 0f, 5f));
            var healthBar = zombie.GetComponentInChildren<EnemyWorldHealthBar>(true);
            Assert.IsNotNull(healthBar);

            // 略微下调血量加速测试连续击杀闭环，同时保持多发命中
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 80f, hitDuration: 0.06f, deathDespawnDelay: 1.0f);
            yield return null;
            zombie.SetTarget(null);
            float initialHealth = zombie.CurrentHealth;

            var shooterGo = Track(new GameObject("TestEliteShooter"));
            shooterGo.transform.position = Vector3.zero;
            var muzzleGo = new GameObject("MuzzlePoint");
            muzzleGo.transform.SetParent(shooterGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 1.0f, 0.5f);
            var weapon = shooterGo.AddComponent<PistolWeapon>();

            Assert.IsTrue(weapon.TryFire(new Vector3(0f, 1.0f, 5f)), "手枪应成功开火。");
            yield return WaitUntil(() => zombie.CurrentHealth < initialHealth, 1.0f, "子弹应命中 ZombiePlus 并扣血");
            Assert.Less(healthBar.TargetFillAmount, 1.0f, "受击后头顶血条目标值应下降。");

            float timeout = 4.0f;
            float elapsed = 0f;
            while (zombie.IsAlive && elapsed < timeout)
            {
                if (weapon.CanFire)
                {
                    Vector3 targetPos = zombie.transform.position;
                    weapon.TryFire(new Vector3(targetPos.x, 1.0f, targetPos.z));
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(zombie.IsAlive, "连续射击后 ZombiePlus 应死亡。");
            Assert.AreEqual(ZombieStateId.Dead, zombie.CurrentState);
            Assert.IsFalse(healthBar.IsVisible, "击杀后头顶血条应隐藏。");
        }
    }
}
