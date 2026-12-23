using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    public sealed class BloodEffectPlayModeTests
    {
        private const string ZombiePrefabPath = "Assets/Resource/Prefab/Zombie.prefab";
        private const string SplatterMat01Path = "Assets/Resource/Materials/VFX/Blood/Mat_BloodSplatter_01.mat";
        private const string PoolMat01Path = "Assets/Resource/Materials/VFX/Blood/Mat_BloodPool_01.mat";
        private const string VignetteSpritePath = "Assets/Resource/Textures/VFX/Blood/T_BloodVignette_HUD.png";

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

        private BloodEffectManager CreateTestManager(int maxActiveDecals = 24)
        {
            var go = Track(new GameObject("TestBloodEffectManager"));
            var manager = go.AddComponent<BloodEffectManager>();
            manager.ConfigureForTesting(
                maxActiveDecals: maxActiveDecals,
                splatterMaterials: LoadSplatterMaterials(),
                deathPoolMaterials: LoadPoolMaterials(),
                splatterHoldDuration: 20f,
                deathPoolHoldDuration: 20f,
                deathPoolExpandDuration: 0.35f,
                deathPoolInitialScale: 0.22f,
                decalFadeOutDuration: 0.5f,
                wallRayMaxDistance: 3.0f,
                groundSplatterForwardMin: 0.6f,
                groundSplatterForwardMax: 1.2f,
                groundSplatterSideJitter: 0.1f);
            return manager;
        }

        private GameObject CreateGroundPlane(float y = 0f)
        {
            var ground = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ground.name = "TestGround";
            ground.transform.position = new Vector3(0f, y - 0.5f, 0f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);
            return ground;
        }

        private static Material[] LoadSplatterMaterials()
        {
#if UNITY_EDITOR
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(SplatterMat01Path);
            Assert.IsNotNull(mat, $"未找到血渍材质: {SplatterMat01Path}");
            return new[] { mat };
#else
            return System.Array.Empty<Material>();
#endif
        }

        private static Material[] LoadPoolMaterials()
        {
#if UNITY_EDITOR
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(PoolMat01Path);
            Assert.IsNotNull(mat, $"未找到血泊材质: {PoolMat01Path}");
            return new[] { mat };
#else
            return System.Array.Empty<Material>();
#endif
        }

        private static GameObject LoadZombiePrefab()
        {
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ZombiePrefabPath);
            Assert.IsNotNull(prefab, $"未找到僵尸预制体: {ZombiePrefabPath}");
            return prefab;
#else
            return null;
#endif
        }

        private static Sprite LoadVignetteSprite()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(VignetteSpritePath);
#else
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator HitBlood_SpawnsGroundSplatterDecal_AlignedWithHitDirection()
        {
            CreateGroundPlane(0f);
            BloodEffectManager manager = CreateTestManager();
            yield return null;

            Vector3 hitPoint = new Vector3(0f, 1.1f, 0f);
            Vector3 hitDir = Vector3.forward;
            manager.SpawnHitBlood(hitPoint, hitDir, -hitDir, 25f, false);

            Assert.AreEqual(1, manager.ActiveDecalCount, "单次受击（无背后掩体）应生成 1 块地面血渍 Decal。");
            BloodDecalInstance decal = manager.ActiveDecals[0];
            Assert.IsNotNull(decal.Projector, "血渍实例缺少 DecalProjector 组件。");
            Assert.IsTrue(decal.IsActive, "血渍实例应处于激活状态。");

            // 投影方向应垂直向下贴合地面，纹理 +Y（local up）应沿子弹穿透方向 (+Z)
            Assert.Greater(Vector3.Dot(decal.transform.forward, Vector3.down), 0.99f, "地面血渍局部 +Z 应朝向 -groundNormal（向下）。");
            Assert.Greater(Vector3.Dot(decal.transform.up, hitDir), 0.99f, "地面血渍局部 +Y 应沿子弹穿透方向对齐。");
            Assert.Greater(decal.transform.position.z, hitPoint.z + 0.4f, "地面血渍应落在子弹穿透前方区域。");
            Assert.Less(Mathf.Abs(decal.transform.position.y), 0.3f, "地面血渍应紧贴地面高度。");
        }

        [UnityTest]
        public IEnumerator HitBlood_SpawnsWallSplatterDecal_WhenCoverBehindTarget()
        {
            CreateGroundPlane(0f);
            var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "TestCoverWall";
            wall.transform.position = new Vector3(0f, 1.5f, 2.0f);
            wall.transform.localScale = new Vector3(4f, 3f, 0.4f);

            BloodEffectManager manager = CreateTestManager();
            yield return new WaitForFixedUpdate();

            Vector3 hitPoint = new Vector3(0f, 1.2f, 0f);
            Vector3 hitDir = Vector3.forward;
            manager.SpawnHitBlood(hitPoint, hitDir, -hitDir, 25f, false);

            Assert.AreEqual(2, manager.ActiveDecalCount, "受击点背后存在竖直掩体时，应同时生成地面血渍与壁面血渍。");

            bool foundGround = false;
            bool foundWall = false;
            for (int i = 0; i < manager.ActiveDecals.Count; i++)
            {
                BloodDecalInstance inst = manager.ActiveDecals[i];
                if (Vector3.Dot(inst.transform.forward, Vector3.down) > 0.95f)
                {
                    foundGround = true;
                }
                else if (Vector3.Dot(inst.transform.forward, Vector3.forward) > 0.95f)
                {
                    foundWall = true;
                    // 掩体前表面在 z = 1.8f，壁面血渍应紧贴该立面并朝向 -wallNormal (+Z)
                    Assert.AreEqual(1.8f, inst.transform.position.z, 0.2f, "壁面血渍应紧贴掩体前立面。");
                }
            }

            Assert.IsTrue(foundGround, "未找到地面血渍 Decal。");
            Assert.IsTrue(foundWall, "未找到贴合竖直掩体的壁面血渍 Decal。");
        }

        [UnityTest]
        public IEnumerator DeathBloodPool_ExpandsSmoothlyOverTime()
        {
            CreateGroundPlane(0f);
            BloodEffectManager manager = CreateTestManager();
            manager.ConfigureForTesting(deathPoolExpandDuration: 0.40f, deathPoolInitialScale: 0.20f);
            yield return null;

            manager.SpawnDeathBloodPool(new Vector3(0f, 0f, 0f), Vector3.right);
            Assert.AreEqual(1, manager.ActiveDecalCount, "死亡应生成 1 块血泊 Decal。");

            BloodDecalInstance pool = manager.ActiveDecals[0];
            float targetWidth = pool.TargetSize.x;
            float initialWidth = pool.CurrentSize.x;
            Assert.Less(initialWidth, targetWidth * 0.35f, "血泊初始尺寸应明显小于目标尺寸。");

            // 等待扩散中期
            yield return new WaitForSeconds(0.15f);
            float midWidth = pool.CurrentSize.x;
            Assert.Greater(midWidth, initialWidth * 1.3f, "血泊在扩散过程中应持续变大。");

            // 等待扩散完成
            yield return new WaitForSeconds(0.40f);
            Assert.AreEqual(targetWidth, pool.CurrentSize.x, 0.02f, "扩散结束后血泊 X 尺寸应达到目标尺寸。");
            Assert.AreEqual(pool.TargetSize.y, pool.CurrentSize.y, 0.02f, "扩散结束后血泊 Y 尺寸应达到目标尺寸。");
        }

        [UnityTest]
        public IEnumerator DecalPool_RespectsMaxActiveCap_AndRecyclesOldest()
        {
            CreateGroundPlane(0f);
            BloodEffectManager manager = CreateTestManager(maxActiveDecals: 5);
            yield return null;

            for (int i = 0; i < 12; i++)
            {
                manager.SpawnHitBlood(new Vector3(i * 0.5f, 1.0f, 0f), Vector3.forward, Vector3.back, 20f, false);
                Assert.LessOrEqual(manager.ActiveDecalCount, 5, $"第 {i + 1} 次生成后活跃贴花数不应超过上限 5。");
            }

            Assert.AreEqual(5, manager.ActiveDecalCount, "连续生成 12 次后活跃贴花数应严格等于上限 5。");
            Assert.AreEqual(12, manager.TotalSpawnedDecals, "累计生成/复用计数应等于 12。");
        }

        [UnityTest]
        public IEnumerator ZombieTakeDamageAndDie_TriggersBloodFeedbackEndToEnd()
        {
            CreateGroundPlane(0f);
            BloodEffectManager manager = CreateTestManager(maxActiveDecals: 16);
            GameObject zombieGo = Track(Object.Instantiate(LoadZombiePrefab(), new Vector3(0f, 0f, 0f), Quaternion.identity));
            var feedback = zombieGo.GetComponent<ZombieBloodFeedback>();
            Assert.IsNotNull(feedback, "Zombie.prefab 应已挂载 ZombieBloodFeedback 组件。");

            var zombie = zombieGo.GetComponent<ZombieController>();
            Assert.IsNotNull(zombie, "Zombie.prefab 应包含 ZombieController 组件。");
            zombie.ConfigureTimingsForTesting(baseMaxHealth: 50f, deathDespawnDelay: 1.5f);
            yield return null;

            // 1. 非致命受击 -> 产生地面血渍
            var nonFatal = new DamageInfo(20f, new Vector3(0f, 1.1f, 0f), Vector3.forward, Vector3.back);
            Assert.IsTrue(zombie.TakeDamage(in nonFatal));
            Assert.AreEqual(1, manager.ActiveDecalCount, "僵尸受击应通过 ZombieBloodFeedback 自动生成血渍。");

            // 2. 致命一击 -> 产生受击血渍 + 死亡扩散血泊
            var fatal = new DamageInfo(40f, new Vector3(0f, 1.1f, 0f), Vector3.forward, Vector3.back);
            Assert.IsTrue(zombie.TakeDamage(in fatal));
            Assert.IsTrue(zombie.IsDead, "僵尸在致命伤害后应进入死亡状态。");
            yield return null;

            Assert.GreaterOrEqual(manager.ActiveDecalCount, 3, "僵尸被击杀后应至少存在 2 块受击血渍 + 1 块死亡血泊。");

            bool hasExpandingPool = false;
            for (int i = 0; i < manager.ActiveDecals.Count; i++)
            {
                if (manager.ActiveDecals[i].DrawOrder == 0)
                {
                    hasExpandingPool = true;
                    break;
                }
            }

            Assert.IsTrue(hasExpandingPool, "僵尸死亡后应生成 DrawOrder=0 的扩散血泊。");
        }

        [UnityTest]
        public IEnumerator PlayerHit_TriggersDamageVignetteFlashAndFadesOut()
        {
            var playerGo = Track(new GameObject("TestPlayer"));
            playerGo.AddComponent<CharacterController>();
            var player = playerGo.AddComponent<PlayerController>();

            var canvasGo = Track(new GameObject("TestCanvas"));
            canvasGo.AddComponent<Canvas>();
            var vignetteGo = new GameObject("TestPlayerDamageVignette");
            vignetteGo.transform.SetParent(canvasGo.transform, false);
            var img = vignetteGo.AddComponent<UnityEngine.UI.Image>();
            img.sprite = LoadVignetteSprite();
            var hud = vignetteGo.AddComponent<PlayerDamageVignetteHUD>();
            hud.ConfigureForTesting(
                vignetteImage: img,
                peakAlpha: 0.78f,
                maxStackedAlpha: 0.90f,
                fadeInDuration: 0.05f,
                holdDuration: 0.04f,
                fadeOutDuration: 0.30f);
            hud.BindPlayer(player);

            yield return null;
            Assert.IsFalse(img.raycastTarget, "受击血雾 Image 必须关闭 raycastTarget，绝不能阻挡点击。");
            Assert.AreEqual(0f, hud.CurrentAlpha, 0.001f, "初始状态下血雾透明度应为 0。");
            Assert.IsFalse(img.enabled, "初始状态下血雾 Image 应关闭以避免 Overdraw。");

            player.TriggerHit(0.25f);
            yield return new WaitForSeconds(0.08f);
            Assert.Greater(hud.CurrentAlpha, 0.5f, "玩家受击后血雾透明度应迅速攀升至 0.5 以上。");
            Assert.IsTrue(img.enabled, "受击闪红期间 Image 应处于启用状态。");

            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(0f, hud.CurrentAlpha, 0.001f, "淡出结束后血雾透明度应平滑归零。");
            Assert.IsFalse(img.enabled, "淡出完成后血雾 Image 应自动关闭以避免 Overdraw。");
        }

        [UnityTest]
        public IEnumerator BloodDecals_AutoRecycleAfterLifetime_AndDefaultTotalLifetimeIsTenSeconds()
        {
            CreateGroundPlane(0f);
            var defaultGo = Track(new GameObject("DefaultLifetimeCheckManager"));
            var defaultManager = defaultGo.AddComponent<BloodEffectManager>();
            Assert.AreEqual(10f, defaultManager.DefaultSplatterTotalLifetime, 0.01f, "受击血渍默认总生命周期应为 10 秒。");
            Assert.AreEqual(10f, defaultManager.DefaultDeathPoolTotalLifetime, 0.01f, "死亡血泊默认总生命周期应为 10 秒。");
            Object.Destroy(defaultGo);
            yield return null;

            BloodEffectManager manager = CreateTestManager(maxActiveDecals: 8);
            manager.ConfigureForTesting(
                splatterHoldDuration: 0.12f,
                deathPoolExpandDuration: 0.08f,
                deathPoolHoldDuration: 0.10f,
                decalFadeOutDuration: 0.12f);

            manager.SpawnHitBlood(new Vector3(0f, 1.0f, 0f), Vector3.forward, Vector3.back, 20f, false);
            manager.SpawnDeathBloodPool(new Vector3(2f, 0f, 0f), Vector3.forward);
            Assert.AreEqual(2, manager.ActiveDecalCount, "活跃期内应同时存在 1 块血渍与 1 块血泊。");

            BloodDecalInstance firstSplatter = manager.ActiveDecals[0];
            BloodDecalInstance firstPool = manager.ActiveDecals[1];

            // 等待超过生命周期（最长 0.08 + 0.10 + 0.12 = 0.30s）
            float elapsed = 0f;
            while (manager.ActiveDecalCount > 0 && elapsed < 1.2f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(0, manager.ActiveDecalCount, "超过生命周期后所有血迹与血泊应自动平滑淡出并回收。");

            // 再次生成应复用对象池内既有实例，避免重复分配
            manager.SpawnHitBlood(new Vector3(1f, 1.0f, 0f), Vector3.forward, Vector3.back, 20f, false);
            Assert.AreEqual(1, manager.ActiveDecalCount, "再次生成后活跃数应为 1。");
            BloodDecalInstance reused = manager.ActiveDecals[0];
            Assert.IsTrue(
                reused == firstSplatter || reused == firstPool,
                "回收后再次生成应复用池内既有 BloodDecalInstance 实例。");
        }
    }
}
