using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    public sealed class ZombieStateMachinePlayModeTests
    {
        private const string ZombiePrefabPath = "Assets/Resource/Prefab/Zombie.prefab";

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

        private GameObject LoadZombiePrefab()
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
            Assert.IsNotNull(prefab, $"未找到僵尸预制体: {ZombiePrefabPath}");
            return prefab;
#else
            Assert.Fail("此测试需要在 Unity Editor PlayMode 下加载 Zombie.prefab。");
            return null;
#endif
        }

        private ZombieController CreateStandaloneZombie(Vector3 position, bool useRealPrefab = false)
        {
            GameObject go;
            if (useRealPrefab)
            {
                go = Object.Instantiate(LoadZombiePrefab(), position, Quaternion.identity);
            }
            else
            {
                go = new GameObject("TestZombie");
                go.transform.position = position;
                var capsule = go.AddComponent<CapsuleCollider>();
                capsule.center = new Vector3(0f, 1.0f, 0f);
                capsule.radius = 0.42f;
                capsule.height = 2.0f;
                go.AddComponent<ZombieController>();
            }

            Track(go);
            return go.GetComponent<ZombieController>();
        }

        private EnemySpawner CreateSpawnerWithZombiePrefab(GameObject target, int experienceReward = 15, int prewarmCount = 0)
        {
            var spawnerGo = Track(new GameObject("TestEnemySpawner"));
            var spawner = spawnerGo.AddComponent<EnemySpawner>();

            var entry = new EnemySpawnEntry(
                enemyId: "Zombie",
                prefab: LoadZombiePrefab(),
                yooAssetLocation: "",
                weight: 1f,
                experienceReward: experienceReward,
                unlockElapsedTime: 0f,
                prewarmCount: prewarmCount);

            var entries = new List<EnemySpawnEntry> { entry };
            spawner.SetSpawnEntries(entries);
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
        public IEnumerator Idle_TransitionsToChase_WhenTargetEntersDetectionRange()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(detectionRange: 10f, loseTargetRange: 20f, moveSpeed: 3.0f);

            var target = Track(new GameObject("TestTarget"));
            target.transform.position = new Vector3(0f, 0f, 15f);
            zombie.SetTarget(target.transform);

            yield return null;
            yield return null;
            Assert.AreEqual(ZombieStateId.Idle, zombie.CurrentState, "目标在侦测范围外时应保持 Idle。");

            target.transform.position = new Vector3(0f, 0f, 6f);
            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Chase, 1.0f, "目标进入侦测范围后未切换至 Chase");

            float initialDist = Vector3.Distance(zombie.transform.position, target.transform.position);
            float moveWait = 0f;
            while (moveWait < 0.35f)
            {
                moveWait += Time.deltaTime;
                yield return null;
            }

            float newDist = Vector3.Distance(zombie.transform.position, target.transform.position);
            Assert.Less(newDist, initialDist - 0.3f, $"追击状态下僵尸应向目标靠近（初始距离={initialDist:F2}, 当前距离={newDist:F2}）。");
        }

        [UnityTest]
        public IEnumerator Chase_ReturnsToIdle_WhenTargetLostOrDead()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(
                detectionRange: 10f,
                loseTargetRange: 12f,
                moveSpeed: 1.5f,
                persistAggroWhenSpawned: false);

            var playerGo = Track(new GameObject("TestPlayer"));
            playerGo.transform.position = new Vector3(0f, 0f, 6f);
            var playerCtrl = playerGo.AddComponent<PlayerController>();
            zombie.SetTarget(playerGo.transform, playerCtrl);

            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Chase, 1.0f, "应先进入 Chase 状态");

            // 1. 目标脱离脱战距离
            playerGo.transform.position = new Vector3(0f, 0f, 20f);
            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Idle, 1.0f, "目标脱离脱战距离后应回到 Idle");
            Assert.IsFalse(zombie.HasAggro, "脱战后应清除仇恨。");

            // 2. 目标死亡
            playerGo.transform.position = new Vector3(0f, 0f, 6f);
            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Chase, 1.0f, "目标重新靠近后应进入 Chase");
            playerCtrl.SetDead(true);
            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Idle, 1.0f, "目标死亡后应回到 Idle");
        }

        [UnityTest]
        public IEnumerator Chase_TransitionsToAttack_AndHitsTarget()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(
                detectionRange: 10f,
                attackRange: 2.0f,
                attackHitRange: 2.6f,
                attackHitTime: 0.08f,
                attackDuration: 0.25f,
                attackCooldown: 0.8f);

            var targetGo = Track(new GameObject("TestDummyTarget"));
            targetGo.transform.position = new Vector3(0f, 0f, 1.5f);
            var dummy = targetGo.AddComponent<DummyDamageable>();
            zombie.SetTarget(targetGo.transform);

            bool enteredAttack = false;
            bool attackHitEventFired = false;
            float hitEventDamage = 0f;

            zombie.OnStateChanged += (prev, curr) =>
            {
                if (curr == ZombieStateId.Attack)
                {
                    enteredAttack = true;
                }
            };
            zombie.OnAttackHit += (z, t, dmg) =>
            {
                attackHitEventFired = true;
                hitEventDamage = dmg;
            };

            yield return WaitUntil(() => enteredAttack, 1.0f, "目标进入攻击范围后未进入 Attack 状态");
            yield return WaitUntil(() => attackHitEventFired && dummy.HitCount > 0, 1.0f, "攻击命中帧未触发 OnAttackHit 或未对目标造成伤害");
            Assert.Greater(hitEventDamage, 0f, "攻击命中伤害应大于 0。");
            Assert.AreEqual(hitEventDamage, dummy.TotalDamageReceived, 0.001f, "目标累计受伤应与攻击伤害一致。");

            yield return WaitUntil(
                () => zombie.CurrentState == ZombieStateId.Idle || zombie.CurrentState == ZombieStateId.Chase,
                1.0f,
                "攻击结束后应切回 Idle 或 Chase");
        }

        [UnityTest]
        public IEnumerator TakeDamage_TriggersHitState_AndRecoversToChase()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(
                baseMaxHealth: 100f,
                detectionRange: 2f,
                loseTargetRange: 30f,
                attackRange: 1.5f,
                hitDuration: 0.18f);

            var targetGo = Track(new GameObject("TestTarget"));
            targetGo.transform.position = new Vector3(0f, 0f, 8f);
            zombie.SetTarget(targetGo.transform);

            yield return null;
            yield return null;
            Assert.AreEqual(ZombieStateId.Idle, zombie.CurrentState);
            Assert.IsFalse(zombie.HasAggro);

            bool tookFirst = zombie.TakeDamage(25f, Vector3.back);
            Assert.IsTrue(tookFirst);
            Assert.AreEqual(75f, zombie.CurrentHealth, 0.001f);
            Assert.AreEqual(ZombieStateId.Hit, zombie.CurrentState, "受非致命伤害应进入 Hit 状态。");
            Assert.IsTrue(zombie.HasAggro, "受击后应自动获得仇恨。");

            float wait = 0f;
            while (wait < 0.06f)
            {
                wait += Time.deltaTime;
                yield return null;
            }

            // 再次受击验证 Hit 重入
            bool tookSecond = zombie.TakeDamage(15f, Vector3.back);
            Assert.IsTrue(tookSecond);
            Assert.AreEqual(60f, zombie.CurrentHealth, 0.001f);
            Assert.AreEqual(ZombieStateId.Hit, zombie.CurrentState, "受击期间再次受伤应重新进入 Hit。");
            Assert.Less(zombie.StateMachine.StateElapsedTime, 0.05f, "Hit 重入后状态计时应重置。");

            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Chase, 1.0f, "受击硬直结束后应恢复 Chase");
        }

        [UnityTest]
        public IEnumerator FatalDamage_EntersDead_DisablesCollider_AndNotifiesSpawnerAndGrantsExp()
        {
            var playerGo = Track(new GameObject("TestPlayerExpTarget"));
            playerGo.transform.position = new Vector3(0f, 0f, 25f);
            var exp = playerGo.AddComponent<PlayerExperience>();
            exp.EnsureInitialized();

            var spawner = CreateSpawnerWithZombiePrefab(playerGo, experienceReward: 15, prewarmCount: 1);
            spawner.StartSpawning();
            yield return null;

            EnemySpawnTracker tracker = spawner.SpawnOneNow();
            Assert.IsNotNull(tracker, "SpawnOneNow 应成功生成真实 Zombie.prefab。");

            var zombie = tracker.GetComponent<ZombieController>();
            Assert.IsNotNull(zombie);
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 50f, deathDespawnDelay: 0.2f);

            var col = zombie.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(col);
            Assert.IsTrue(col.enabled, "存活时碰撞体应启用。");

            bool lethalApplied = zombie.TakeDamage(100f, Vector3.back);
            Assert.IsTrue(lethalApplied);
            Assert.IsFalse(zombie.IsAlive);
            Assert.IsTrue(zombie.IsDead);
            Assert.AreEqual(ZombieStateId.Dead, zombie.CurrentState);
            Assert.IsFalse(col.enabled, "死亡后应立即禁用受击碰撞体。");

            bool damageWhileDead = zombie.TakeDamage(50f, Vector3.back);
            Assert.IsFalse(damageWhileDead, "死亡状态下再次受伤应返回 false。");
            Assert.AreEqual(0f, zombie.CurrentHealth, 0.001f);

            yield return WaitUntil(
                () => spawner.AliveCount == 0 && spawner.TotalKilledCount == 1,
                1.5f,
                "死亡延迟结束后应自动回收回池并增加击杀计数");

            Assert.AreEqual(15, exp.TotalExp, "击杀僵尸后应结算 15 点经验。");
        }

        [UnityTest]
        public IEnumerator PoolReuse_ResetsHealthCollidersAndStateMachine()
        {
            var playerGo = Track(new GameObject("TestPlayerPoolTarget"));
            playerGo.transform.position = new Vector3(0f, 0f, 25f);
            playerGo.AddComponent<PlayerExperience>().EnsureInitialized();

            var spawner = CreateSpawnerWithZombiePrefab(playerGo, experienceReward: 15, prewarmCount: 0);
            EnemySpawnTracker first = spawner.SpawnOneNow();
            Assert.IsNotNull(first);

            GameObject firstGo = first.gameObject;
            var zombie = first.GetComponent<ZombieController>();
            var col = zombie.GetComponent<CapsuleCollider>();
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 80f, deathDespawnDelay: 0.05f);

            zombie.TakeDamage(200f, Vector3.back);
            yield return WaitUntil(() => spawner.AliveCount == 0 && spawner.TotalKilledCount == 1, 1.5f, "首次击杀后应回收回池");

            EnemySpawnTracker second = spawner.SpawnOneNow();
            Assert.IsNotNull(second);
            Assert.AreSame(firstGo, second.gameObject, "二次生成应复用对象池中的同一僵尸实例。");
            Assert.IsTrue(zombie.IsAlive, "复用后应恢复存活状态。");
            Assert.AreEqual(zombie.MaxHealth, zombie.CurrentHealth, 0.001f, "复用后应满血复位。");
            Assert.IsTrue(col.enabled, "复用后应重新启用碰撞体。");
            Assert.IsTrue(zombie.StateMachine.IsRunning, "复用后状态机应正常运行。");
            Assert.AreNotEqual(ZombieStateId.Dead, zombie.CurrentState, "复用后不应停留在 Dead 状态。");

            // 二次击杀验证状态机健康闭环
            zombie.TakeDamage(zombie.MaxHealth + 10f, Vector3.back);
            yield return WaitUntil(() => spawner.AliveCount == 0 && spawner.TotalKilledCount == 2, 1.5f, "复用实例二次击杀后应再次回池并结算");
        }

        [UnityTest]
        public IEnumerator PistolWeapon_BulletHit_DamagesAndKillsZombie()
        {
            var zombie = CreateStandaloneZombie(new Vector3(0f, 0f, 5f), useRealPrefab: true);
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 60f, hitDuration: 0.06f, deathDespawnDelay: 1.0f);
            yield return null;

            // 不设目标保持待机原地受击靶子
            zombie.SetTarget(null);
            float initialHealth = zombie.CurrentHealth;

            var shooterGo = Track(new GameObject("TestShooter"));
            shooterGo.transform.position = Vector3.zero;
            var muzzleGo = new GameObject("MuzzlePoint");
            muzzleGo.transform.SetParent(shooterGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 1.0f, 0.5f);
            var weapon = shooterGo.AddComponent<PistolWeapon>();

            bool enteredHit = false;
            zombie.OnStateChanged += (prev, curr) =>
            {
                if (curr == ZombieStateId.Hit)
                {
                    enteredHit = true;
                }
            };

            // 第一枪验证子弹命中 -> 扣血 -> 触发 Hit
            Vector3 aimPoint = new Vector3(0f, 1.0f, 5f);
            bool fired = weapon.TryFire(aimPoint);
            Assert.IsTrue(fired, "手枪第一枪应成功发射。");

            yield return WaitUntil(() => zombie.CurrentHealth < initialHealth, 1.0f, "子弹命中应扣减僵尸生命值");
            Assert.IsTrue(enteredHit, "手枪非致命命中后僵尸应进入 Hit 状态。");

            // 连续开火直至击杀
            float timeout = 3.0f;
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

            Assert.IsFalse(zombie.IsAlive, "连续射击后僵尸应死亡。");
            Assert.AreEqual(ZombieStateId.Dead, zombie.CurrentState, "连续射击致死后应处于 Dead 状态。");
        }

        [UnityTest]
        public IEnumerator DestroyWhileDead_DoesNotThrowOrTriggerRevive()
        {
            LogAssert.NoUnexpectedReceived();

            var zombie = CreateStandaloneZombie(Vector3.zero, useRealPrefab: true);
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 50f, deathDespawnDelay: 5.0f);
            yield return null;

            bool transitionedOutOfDead = false;
            zombie.OnStateChanged += (prev, curr) =>
            {
                if (prev == ZombieStateId.Dead && curr != ZombieStateId.Dead)
                {
                    transitionedOutOfDead = true;
                }
            };

            zombie.Kill();
            Assert.AreEqual(ZombieStateId.Dead, zombie.CurrentState);
            var col = zombie.GetComponent<CapsuleCollider>();
            Assert.IsFalse(col.enabled);

            GameObject go = zombie.gameObject;
            Object.Destroy(go);
            yield return null;
            yield return null;

            Assert.IsTrue(go == null, "僵尸对象应已被销毁。");
            Assert.IsFalse(transitionedOutOfDead, "死亡状态下销毁不应触发任何复活状态切换。");
        }

        [UnityTest]
        public IEnumerator ZombieMeleeHit_TriggersPlayerHitState()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(
                detectionRange: 10f,
                attackRange: 2.0f,
                attackHitRange: 2.6f,
                attackHitTime: 0.06f,
                attackDuration: 0.25f,
                attackCooldown: 0.8f);

            var playerGo = Track(new GameObject("TestPlayerTarget"));
            playerGo.transform.position = new Vector3(0f, 0f, 1.4f);
            var playerCtrl = playerGo.AddComponent<PlayerController>();

            bool playerEnteredHit = false;
            playerCtrl.OnActionStateChanged += (prev, curr) =>
            {
                if (curr == PlayerActionStateId.Hit)
                {
                    playerEnteredHit = true;
                }
            };

            zombie.SetTarget(playerGo.transform, playerCtrl);
            yield return WaitUntil(() => playerEnteredHit, 1.0f, "僵尸近战命中 PlayerController 后未触发玩家进入 Hit 状态");
        }

        [UnityTest]
        public IEnumerator OnDied_FiresInDeadStateWithColliderDisabled_AndBeforeImmediateDespawn()
        {
            var playerGo = Track(new GameObject("TestPlayerImmediateDespawn"));
            playerGo.transform.position = new Vector3(0f, 0f, 25f);
            playerGo.AddComponent<PlayerExperience>().EnsureInitialized();

            var spawner = CreateSpawnerWithZombiePrefab(playerGo, experienceReward: 15, prewarmCount: 0);
            EnemySpawnTracker tracker = spawner.SpawnOneNow();
            Assert.IsNotNull(tracker);

            var zombie = tracker.GetComponent<ZombieController>();
            var col = zombie.GetComponent<CapsuleCollider>();
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 40f, deathDespawnDelay: 0f);

            var order = new List<string>();
            bool stateWasDeadInCallback = false;
            bool aliveWasFalseInCallback = false;
            bool colliderWasDisabledInCallback = false;

            zombie.OnDied += z =>
            {
                order.Add("OnDied");
                stateWasDeadInCallback = z.CurrentState == ZombieStateId.Dead;
                aliveWasFalseInCallback = !z.IsAlive;
                colliderWasDisabledInCallback = !col.enabled;
            };
            spawner.OnEnemyKilled += (t, exp, pos) => order.Add("OnEnemyKilled");

            zombie.TakeDamage(100f, Vector3.back);
            yield return null;

            Assert.IsTrue(stateWasDeadInCallback, "OnDied 回调触发时 CurrentState 应已为 Dead。");
            Assert.IsTrue(aliveWasFalseInCallback, "OnDied 回调触发时 IsAlive 应已为 false。");
            Assert.IsTrue(colliderWasDisabledInCallback, "OnDied 回调触发时碰撞体应已禁用。");
            CollectionAssert.AreEqual(new[] { "OnDied", "OnEnemyKilled" }, order, "deathDespawnDelay=0 时 OnDied 应严格先于 OnEnemyKilled。");
            Assert.AreEqual(0, spawner.AliveCount);
        }

        [UnityTest]
        public IEnumerator NonFatalDamage_WithInstigator_LocksTargetAndChases()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(
                baseMaxHealth: 100f,
                detectionRange: 2f,
                loseTargetRange: 30f,
                attackRange: 1.5f,
                hitDuration: 0.12f);

            var attackerGo = Track(new GameObject("TestAttacker"));
            attackerGo.transform.position = new Vector3(0f, 0f, 8f);

            yield return null;
            Assert.AreEqual(ZombieStateId.Idle, zombie.CurrentState);
            Assert.IsNull(zombie.TargetTransform);

            var info = new DamageInfo(20f, new Vector3(0f, 1f, 0f), Vector3.back, Vector3.forward, attackerGo);
            Assert.IsTrue(zombie.TakeDamage(in info));
            Assert.AreEqual(attackerGo.transform, zombie.TargetTransform, "无目标僵尸受到带 Instigator 的伤害后应自动锁定攻击者。");
            Assert.AreEqual(ZombieStateId.Hit, zombie.CurrentState);

            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Chase, 1.0f, "硬直结束后应切入 Chase 追击攻击者");
        }

        [UnityTest]
        public IEnumerator ChaseAndAttack_BlockedByWall_DoesNotAttackThroughWall_AndHitsWhenClear()
        {
            var zombie = CreateStandaloneZombie(Vector3.zero);
            zombie.ConfigureTimingsForTesting(
                detectionRange: 10f,
                loseTargetRange: 20f,
                moveSpeed: 0.05f,
                attackRange: 1.6f,
                attackHitRange: 2.1f,
                attackHitTime: 0.08f,
                attackDuration: 0.25f,
                attackCooldown: 0.5f);

            var targetGo = Track(new GameObject("TestWallBlockedTarget"));
            targetGo.transform.position = new Vector3(0f, 0f, 1.3f);
            var dummy = targetGo.AddComponent<DummyDamageable>();

            var wallGo = Track(new GameObject("TestBlockingWall"));
            wallGo.transform.position = new Vector3(0f, 0.6f, 0.65f);
            var wallCol = wallGo.AddComponent<BoxCollider>();
            wallCol.size = new Vector3(3.0f, 1.2f, 0.4f);
            Physics.SyncTransforms();

            bool enteredAttackWhileBlocked = false;
            zombie.OnStateChanged += (prev, curr) =>
            {
                if (curr == ZombieStateId.Attack && wallGo != null)
                {
                    enteredAttackWhileBlocked = true;
                }
            };

            zombie.SetTarget(targetGo.transform);

            float blockedElapsed = 0f;
            while (blockedElapsed < 0.5f)
            {
                blockedElapsed += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(enteredAttackWhileBlocked, "墙体阻挡时僵尸不应进入 Attack 状态。");
            Assert.AreEqual(ZombieStateId.Chase, zombie.CurrentState, "墙体阻挡时僵尸应保持 Chase 状态绕路。");
            Assert.AreEqual(0, dummy.HitCount, "墙体阻挡时僵尸不应隔墙命中目标。");

            Object.DestroyImmediate(wallGo);
            Physics.SyncTransforms();

            yield return WaitUntil(() => zombie.CurrentState == ZombieStateId.Attack, 1.0f, "移除墙体后僵尸应立即进入 Attack 状态");
            yield return WaitUntil(() => dummy.HitCount > 0, 1.0f, "移除墙体后僵尸攻击应命中目标");
            Assert.Greater(dummy.TotalDamageReceived, 0f);
        }

        [UnityTest]
        public IEnumerator SampleScene_NavMeshAndZombieChase_NavigatesAroundObstacleWithoutPenetrating()
        {
            var loadOp = SceneManager.LoadSceneAsync("Run", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "未能加载 Run 场景。");
            while (!loadOp.isDone)
            {
                yield return null;
            }

            var spawner = Object.FindFirstObjectByType<EnemySpawner>();
            if (spawner != null)
            {
                spawner.StopSpawning(true);
            }

            yield return null;

            var map = GameObject.Find("/Map");
            Assert.IsNotNull(map, "SampleScene 中应存在 /Map 节点。");

            Collider[] mapCols = map.GetComponentsInChildren<Collider>(true);
            Assert.Greater(mapCols.Length, 0, "/Map 下应存在障碍物碰撞体。");

            int leakGround = 0;
            int leakTop = 0;
            Collider barrierCol = null;
            for (int i = 0; i < mapCols.Length; i++)
            {
                Collider col = mapCols[i];
                if (col.name == "Barrier_NE_Mid" || (col.transform.parent != null && col.transform.parent.name == "Barrier_NE_Mid"))
                {
                    barrierCol = col;
                }

                Bounds b = col.bounds;
                Vector3 gPt = new Vector3(b.center.x, 0.05f, b.center.z);
                if (NavMesh.SamplePosition(gPt, out _, 0.1f, NavMesh.AllAreas))
                {
                    leakGround++;
                }

                Vector3 tPt = new Vector3(b.center.x, b.max.y + 0.05f, b.center.z);
                if (NavMesh.SamplePosition(tPt, out NavMeshHit th, 0.25f, NavMesh.AllAreas) && th.position.y >= b.max.y - 0.15f)
                {
                    leakTop++;
                }
            }

            Assert.AreEqual(0, leakGround, $"/Map 障碍物地面 NavMesh 渗漏数应为 0，实际={leakGround}。");
            Assert.AreEqual(0, leakTop, $"/Map 障碍物顶面 NavMesh 渗漏数应为 0，实际={leakTop}。");
            Assert.IsNotNull(barrierCol, "SampleScene 中应存在 Barrier_NE_Mid 碰撞体。");

            Bounds barrierBounds = barrierCol.bounds;
            Vector3 startPos = new Vector3(5.2f, 0f, 9.8f);
            Vector3 targetPos = new Vector3(5.2f, 0f, 13.8f);

            var targetGo = Track(new GameObject("TestObstacleTarget"));
            targetGo.transform.position = targetPos;

            var zombie = CreateStandaloneZombie(startPos, useRealPrefab: true);
            zombie.ConfigureTimingsForTesting(
                detectionRange: 20f,
                loseTargetRange: 30f,
                moveSpeed: 3.5f,
                attackRange: 1.6f);
            zombie.SetTarget(targetGo.transform);

            var agent = zombie.GetComponent<NavMeshAgent>();
            Assert.IsNotNull(agent, "Zombie.prefab 应包含 NavMeshAgent。");

            yield return null;
            yield return null;

            Assert.IsTrue(agent.enabled && agent.isOnNavMesh, "僵尸在 SampleScene 中应成功绑定到 NavMesh。");

            bool penetratedBarrier = false;
            float maxAbsDeltaX = 0f;
            float elapsed = 0f;
            while (elapsed < 1.6f)
            {
                Assert.IsTrue(agent.enabled && agent.isOnNavMesh, "追击过程中僵尸应始终保持在 NavMesh 上。");

                Vector3 pos = zombie.transform.position;
                bool insideX = pos.x > barrierBounds.min.x + 0.02f && pos.x < barrierBounds.max.x - 0.02f;
                bool insideZ = pos.z > barrierBounds.min.z + 0.02f && pos.z < barrierBounds.max.z - 0.02f;
                if (insideX && insideZ)
                {
                    penetratedBarrier = true;
                    break;
                }

                float dx = Mathf.Abs(pos.x - startPos.x);
                if (dx > maxAbsDeltaX)
                {
                    maxAbsDeltaX = dx;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.IsFalse(penetratedBarrier, $"僵尸不应穿透 Barrier_NE_Mid 碰撞体（当前位置={zombie.transform.position}, 障碍边界={barrierBounds}）。");
            Assert.Greater(maxAbsDeltaX, 0.5f, $"僵尸应绕过 Barrier_NE_Mid 而非直线顶墙穿障（maxAbsDeltaX={maxAbsDeltaX:F3}）。");
        }

        [UnityTest]
        public IEnumerator NormalZombieVariants_HaveValidHumanoidUrpSetup_AndDieOnFatalDamage()
        {
#if UNITY_EDITOR
            string[] variantPaths =
            {
                "Assets/Resource/Prefab/Zombie.prefab",
                "Assets/Resource/Prefab/Zombie2.prefab"
            };

            for (int v = 0; v < variantPaths.Length; v++)
            {
                string path = variantPaths[v];
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"未找到普通僵尸预制体: {path}");

                var anim = prefab.GetComponent<Animator>();
                Assert.IsNotNull(anim, $"{path} 应挂载 Animator。");
                Assert.IsNotNull(anim.avatar, $"{path} 应绑定 Avatar。");
                Assert.IsTrue(anim.avatar.isValid && anim.avatar.isHuman, $"{path} 应为有效 Humanoid Avatar。");
                Assert.IsNotNull(anim.runtimeAnimatorController, $"{path} 应绑定 Controller。");
                Assert.AreEqual("ZombieAnimator", anim.runtimeAnimatorController.name, $"{path} 应绑定 ZombieAnimator。");
                Assert.IsFalse(anim.applyRootMotion, $"{path} 应关闭 applyRootMotion。");

                var comps = prefab.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < comps.Length; i++)
                {
                    if (comps[i] != null)
                    {
                        Assert.AreNotEqual("FreeZombie_EyesGlow", comps[i].GetType().Name, $"{path} 不应残留 FreeZombie_EyesGlow。");
                    }
                }

                var smrs = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.Greater(smrs.Length, 0, $"{path} 应包含 SkinnedMeshRenderer。");
                for (int i = 0; i < smrs.Length; i++)
                {
                    Material[] mats = smrs[i].sharedMaterials;
                    for (int j = 0; j < mats.Length; j++)
                    {
                        Assert.IsNotNull(mats[j], $"{path}/{smrs[i].name} 槽位 {j} 材质不应为空。");
                        Assert.AreEqual("Universal Render Pipeline/Lit", mats[j].shader.name, $"{path}/{smrs[i].name} 槽位 {j} 材质应为 URP Lit。");
                    }
                }

                var instance = Track(Object.Instantiate(prefab, new Vector3(v * 3f, 0f, 0f), Quaternion.identity));
                var zombie = instance.GetComponent<ZombieController>();
                Assert.IsNotNull(zombie, $"{path} 应挂载 ZombieController。");
                zombie.ConfigureTimingsForTesting(baseMaxHealth: 40f, deathDespawnDelay: 1.0f);
                yield return null;

                Assert.IsTrue(zombie.IsAlive);
                Assert.IsTrue(zombie.TakeDamage(100f, Vector3.back), $"{path} 应能正常承受致命伤害。");
                Assert.IsFalse(zombie.IsAlive, $"{path} 承受致命伤害后应死亡。");
                Assert.AreEqual(ZombieStateId.Dead, zombie.CurrentState, $"{path} 死亡后状态应为 Dead。");
            }
#else
            Assert.Inconclusive("此测试仅在 Unity Editor PlayMode 下执行。");
            yield return null;
#endif
        }
    }
}
