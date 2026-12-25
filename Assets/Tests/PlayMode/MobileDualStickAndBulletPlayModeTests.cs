using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// PC/Android 双端兼容、左移右瞄射击双摇杆与加粗宽体子弹 PlayMode 集成测试。
    /// </summary>
    public sealed class MobileDualStickAndBulletPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Resource/Prefab/Player.prefab";

        private static readonly string[] FactoryObjectNames =
        {
            "TouchControlsOverlay",
            "WaveHudOverlay",
            "HudUtilityBar",
            "HudUtilityMenuOverlay",
            "DeathMenuOverlay",
            "LevelUpPanel"
        };

        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private readonly List<Texture2D> _createdTextures = new List<Texture2D>();

        private sealed class DummyDamageable : MonoBehaviour, IDamageable
        {
            public float Health = 100f;
            public int HitCount;
            public float LastDamage;

            public bool IsAlive => Health > 0f;

            public bool TakeDamage(in DamageInfo damageInfo)
            {
                if (!IsAlive)
                {
                    return false;
                }

                HitCount++;
                LastDamage = damageInfo.Amount;
                Health -= damageInfo.Amount;
                return true;
            }
        }

        [TearDown]
        public void TearDown()
        {
            ControlSchemeDetector.SetTouchOverrideForTesting(null);
            Time.timeScale = 1f;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    _createdObjects[i].SetActive(false);
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }
            _createdObjects.Clear();

            for (int i = 0; i < FactoryObjectNames.Length; i++)
            {
                GameObject existing = GameObject.Find(FactoryObjectNames[i]);
                if (existing != null)
                {
                    existing.SetActive(false);
                    Object.DestroyImmediate(existing);
                }
            }

            DestroyOwners<TouchControlsController>();
            DestroyOwners<WaveHudController>();
            DestroyOwners<CrosshairCursorController>();
            DestroyOwners<PlayerHudController>();
            DestroyOwners<EventSystem>();
            DestroyOwners<Canvas>();

            for (int i = _createdTextures.Count - 1; i >= 0; i--)
            {
                if (_createdTextures[i] != null)
                {
                    Object.DestroyImmediate(_createdTextures[i]);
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

        private static void DestroyOwners<T>() where T : Component
        {
            var found = Object.FindObjectsByType<T>(FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && found[i].gameObject != null)
                {
                    found[i].gameObject.SetActive(false);
                    Object.DestroyImmediate(found[i].gameObject);
                }
            }
        }

        private void CreateTestGroundAndCamera(out Camera testCamera)
        {
            GameObject ground = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ground.name = "TestGround";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);

            GameObject camGo = Track(new GameObject("TestTopDownCam", typeof(Camera)));
            testCamera = camGo.GetComponent<Camera>();
            camGo.transform.position = new Vector3(0f, 14f, -10f);
            camGo.transform.rotation = Quaternion.Euler(55f, 0f, 0f);
            camGo.tag = "MainCamera";
        }

        private PlayerController SpawnTestPlayer(Camera cam, out PlayerInputHandler inputHandler, out PistolWeapon weapon)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"未找到玩家预制体: {PlayerPrefabPath}");

            GameObject playerGo = Track(Object.Instantiate(prefab, new Vector3(0f, 0.05f, 0f), Quaternion.identity));
            playerGo.name = "TestPlayer";

            PlayerController controller = playerGo.GetComponent<PlayerController>();
            Assert.IsNotNull(controller, "Player.prefab 缺少 PlayerController。");
            controller.SetCamera(cam);

            inputHandler = playerGo.GetComponent<PlayerInputHandler>();
            weapon = playerGo.GetComponent<PistolWeapon>();
            Assert.IsNotNull(inputHandler, "Player.prefab 缺少 PlayerInputHandler。");
            Assert.IsNotNull(weapon, "Player.prefab 缺少 PistolWeapon。");
            return controller;
        }

        [UnityTest]
        public IEnumerator Bullet_ThickDualLayerVisual_AndWideHitRespectsWalls()
        {
            GameObject poolRoot = Track(new GameObject("TestBulletPool"));
            BulletProjectile b1 = BulletProjectile.CreateDefaultBullet(poolRoot.transform);
            BulletProjectile b2 = BulletProjectile.CreateDefaultBullet(poolRoot.transform);

            Transform outer1 = b1.transform.Find("TracerVisual");
            Transform core1 = b1.transform.Find("TracerCore");
            Transform outer2 = b2.transform.Find("TracerVisual");
            Transform core2 = b2.transform.Find("TracerCore");

            Assert.IsNotNull(outer1, "加粗子弹应包含外层 TracerVisual。");
            Assert.IsNotNull(core1, "加粗子弹应包含内芯 TracerCore。");
            Assert.AreEqual(BulletProjectile.DefaultOuterVisualScale, outer1.localScale, "外层尺寸应匹配 DefaultOuterVisualScale。");
            Assert.AreEqual(BulletProjectile.DefaultCoreVisualScale, core1.localScale, "内芯尺寸应匹配 DefaultCoreVisualScale。");
            Assert.Greater(outer1.localScale.x, 0.045f * 3f, "外层粗度应显著大于旧版 0.045。");
            Assert.AreSame(
                outer1.GetComponent<MeshRenderer>().sharedMaterial,
                outer2.GetComponent<MeshRenderer>().sharedMaterial,
                "外层材质必须共享，防止克隆泄漏。");
            Assert.AreSame(
                core1.GetComponent<MeshRenderer>().sharedMaterial,
                core2.GetComponent<MeshRenderer>().sharedMaterial,
                "内芯材质必须共享，防止克隆泄漏。");
            Assert.GreaterOrEqual(
                outer1.GetComponent<MeshRenderer>().sharedMaterial.renderQueue,
                (int)UnityEngine.Rendering.RenderQueue.Transparent,
                "外层暖金光晕壳材质必须为透明渲染队列，避免遮住内部白金核心。");

            // 1. 偏移靶面边缘 0.10m（位于 DefaultHitRadius=0.14m 体积范围内）应命中目标
            GameObject offsetTargetGo = Track(new GameObject("OffsetDummyTarget", typeof(BoxCollider), typeof(DummyDamageable)));
            offsetTargetGo.transform.position = new Vector3(0.20f, 1.0f, 4.0f);
            offsetTargetGo.GetComponent<BoxCollider>().size = new Vector3(0.20f, 2.0f, 0.40f); // X 覆盖 [0.10, 0.30]
            DummyDamageable offsetDummy = offsetTargetGo.GetComponent<DummyDamageable>();

            bool offsetHitFired = false;
            b1.Launch(
                new Vector3(0f, 1.0f, 0f),
                Vector3.forward,
                speed: 45f,
                maxDistance: 12f,
                damage: 25f,
                hitMask: ~0,
                onRelease: _ => { },
                onHit: (hit, dmg) =>
                {
                    offsetHitFired = true;
                    IDamageable d = hit.collider.GetComponentInParent<IDamageable>();
                    if (d != null)
                    {
                        var info = new DamageInfo(dmg, hit.point, Vector3.forward, hit.normal, poolRoot);
                        d.TakeDamage(in info);
                    }
                },
                pierceCount: 0,
                hitRadius: BulletProjectile.DefaultHitRadius);

            yield return null;
            for (int i = 0; i < 20 && !offsetHitFired; i++)
            {
                yield return null;
            }

            Assert.IsTrue(offsetHitFired, "偏移 0.10m 的子弹应通过宽体 SphereCast 命中目标。");
            Assert.AreEqual(1, offsetDummy.HitCount, "偏移目标应精确受伤 1 次。");

            // 2. 窄墙位于子弹与墙后目标之间时，不得隔墙穿模命中目标
            Object.Destroy(offsetTargetGo);
            yield return null;

            GameObject wallGo = Track(new GameObject("BlockingWall", typeof(BoxCollider)));
            wallGo.transform.position = new Vector3(0f, 1.0f, 2.0f);
            wallGo.GetComponent<BoxCollider>().size = new Vector3(0.30f, 2.5f, 0.30f);

            GameObject behindTargetGo = Track(new GameObject("BehindWallTarget", typeof(BoxCollider), typeof(DummyDamageable)));
            behindTargetGo.transform.position = new Vector3(0f, 1.0f, 4.0f);
            behindTargetGo.GetComponent<BoxCollider>().size = new Vector3(0.80f, 2.0f, 0.40f);
            DummyDamageable behindDummy = behindTargetGo.GetComponent<DummyDamageable>();

            Collider hitCollider = null;
            b2.Launch(
                new Vector3(0f, 1.0f, 0f),
                Vector3.forward,
                speed: 45f,
                maxDistance: 12f,
                damage: 25f,
                hitMask: ~0,
                onRelease: _ => { },
                onHit: (hit, dmg) =>
                {
                    hitCollider = hit.collider;
                    IDamageable d = hit.collider.GetComponentInParent<IDamageable>();
                    if (d != null)
                    {
                        var info = new DamageInfo(dmg, hit.point, Vector3.forward, hit.normal, poolRoot);
                        d.TakeDamage(in info);
                    }
                },
                pierceCount: 0,
                hitRadius: BulletProjectile.DefaultHitRadius);

            for (int i = 0; i < 20 && hitCollider == null; i++)
            {
                yield return null;
            }

            Assert.IsNotNull(hitCollider, "子弹应命中前方墙体。");
            Assert.AreEqual(wallGo, hitCollider.gameObject, "子弹应首先被窄墙阻挡。");
            Assert.AreEqual(0, behindDummy.HitCount, "窄墙后的目标绝不能受到隔墙穿模伤害。");
        }

        [UnityTest]
        public IEnumerator DualStickControls_Move_AimOnlyBelowThreshold_AutoFireAboveThreshold_AndHoldDirectionOnRelease()
        {
            ControlSchemeDetector.SetTouchOverrideForTesting(true);
            CreateTestGroundAndCamera(out Camera cam);
            PlayerController player = SpawnTestPlayer(cam, out PlayerInputHandler inputHandler, out PistolWeapon weapon);

            TouchControlsController touchControls = TouchControlsFactory.CreateOrFind();
            touchControls.Bind(player, inputHandler, weapon);

            yield return null;
            yield return null;

            Assert.IsTrue(touchControls.IsVisible, "触控模式下双摇杆叠加层应可见。");
            int initialAmmo = weapon.CurrentAmmo;
            Assert.Greater(initialAmmo, 3, "玩家初始弹药应大于 3。");

            // A. 左摇杆向右推动 -> 角色沿 +X 移动
            float startX = player.transform.position.x;
            touchControls.MoveJoystick.SetSimulatedInputForTesting(new Vector2(1f, 0f), true);
            for (int i = 0; i < 18; i++)
            {
                yield return null;
            }
            touchControls.MoveJoystick.SetSimulatedInputForTesting(Vector2.zero, false);
            yield return null;

            Assert.Greater(player.transform.position.x, startX + 0.25f, "左摇杆向右推动应使角色沿 +X 方向移动。");

            // B. 右摇杆轻推（0.20，位于死区 0.12 与开火阈值 0.28 之间）-> 仅转向瞄准不开火
            touchControls.AimFireJoystick.SetSimulatedInputForTesting(new Vector2(0.20f, 0f), true);
            for (int i = 0; i < 10; i++)
            {
                yield return null;
            }

            Assert.IsFalse(touchControls.AimFireJoystick.IsPastFireThreshold, "轻推 0.20 不应超过开火阈值 0.28。");
            Assert.AreEqual(initialAmmo, weapon.CurrentAmmo, "轻推瞄准阶段不应消耗弹药。");
            Assert.Greater(player.AimDirectionXZ.x, 0.7f, "轻推右摇杆应使角色转向瞄准右侧方向。");

            // C. 右摇杆推满（1.0 > 0.28）-> 持续瞄准并自动射击消耗弹药
            touchControls.AimFireJoystick.SetSimulatedInputForTesting(new Vector2(1f, 0f), true);
            for (int i = 0; i < 14; i++)
            {
                yield return null;
            }

            Assert.IsTrue(touchControls.AimFireJoystick.IsPastFireThreshold, "推满右摇杆应越过开火阈值。");
            Assert.Less(weapon.CurrentAmmo, initialAmmo, "推满右摇杆应自动开火并消耗弹药。");
            Vector3 heldAimDir = player.AimDirectionXZ;
            Assert.Greater(heldAimDir.x, 0.9f, "射击时角色瞄准方向应稳定朝右。");

            // D. 松开右摇杆 -> 立即停火且保持当前瞄准朝向不歪回 (0,0)
            touchControls.AimFireJoystick.SetSimulatedInputForTesting(Vector2.zero, false);
            yield return null;
            yield return null;
            int ammoAfterRelease = weapon.CurrentAmmo;

            float elapsed = 0f;
            while (elapsed < 0.25f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.AreEqual(ammoAfterRelease, weapon.CurrentAmmo, "松开右摇杆后应立即停止射击，不得继续消耗弹药。");
            Assert.Greater(Vector3.Dot(player.AimDirectionXZ, heldAimDir), 0.95f, "松开右摇杆后应短暂保持当前朝向不歪回默认坐标。");
        }

        [UnityTest]
        public IEnumerator TouchActionButtons_AndDualPlatformUiAdaptation_AndResetOnPause()
        {
            ControlSchemeDetector.SetTouchOverrideForTesting(true);
            CreateTestGroundAndCamera(out Camera cam);
            PlayerController player = SpawnTestPlayer(cam, out PlayerInputHandler inputHandler, out PistolWeapon weapon);

            // 搭建测试 Canvas + Crosshair + PlayerHud (含 BottomRightAmmoPanel)
            GameObject canvasGo = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject crosshairGo = new GameObject("CrosshairCursor", typeof(RectTransform), typeof(RawImage));
            crosshairGo.transform.SetParent(canvasGo.transform, false);
            Texture2D crosshairTex = new Texture2D(8, 8);
            _createdTextures.Add(crosshairTex);
            CrosshairCursorController crosshair = crosshairGo.AddComponent<CrosshairCursorController>();
            crosshair.SetCrosshair(crosshairTex);

            GameObject hudRoot = new GameObject("GameplayHUD", typeof(RectTransform));
            hudRoot.transform.SetParent(canvasGo.transform, false);
            GameObject ammoPanelGo = new GameObject("BottomRightAmmoPanel", typeof(RectTransform));
            ammoPanelGo.transform.SetParent(hudRoot.transform, false);
            RectTransform ammoRect = ammoPanelGo.GetComponent<RectTransform>();
            Vector2 desktopAnchorMin = new Vector2(1f, 0f);
            Vector2 desktopAnchorMax = new Vector2(1f, 0f);
            Vector2 desktopPivot = new Vector2(1f, 0f);
            Vector2 desktopPos = new Vector2(-36f, 36f);
            ammoRect.anchorMin = desktopAnchorMin;
            ammoRect.anchorMax = desktopAnchorMax;
            ammoRect.pivot = desktopPivot;
            ammoRect.anchoredPosition = desktopPos;
            ammoRect.localScale = Vector3.one;

            GameObject ammoTextGo = new GameObject("AmmoText", typeof(RectTransform), typeof(TextMeshProUGUI));
            ammoTextGo.transform.SetParent(ammoPanelGo.transform, false);
            PlayerHudController playerHud = hudRoot.AddComponent<PlayerHudController>();
            playerHud.ConfigureForTesting(ammoText: ammoTextGo.GetComponent<TextMeshProUGUI>());
            playerHud.BindPlayer(player, weapon: weapon);

            WaveHudController waveHud = WaveHudFactory.CreateOrFind();
            waveHud.Bind(null, null, player.transform, player, weapon);

            TouchControlsController touchControls = TouchControlsFactory.CreateOrFind();
            touchControls.Bind(player, inputHandler, weapon);

            yield return null;
            yield return null;

            // 验证触控模式 UI 双端适配
            Assert.IsTrue(touchControls.IsVisible, "触控模式应显示触控层。");
            Assert.IsFalse(crosshair.IsCrosshairVisible, "触控模式应自动隐藏 PC 准星。");
            Assert.IsTrue(playerHud.IsAmmoPanelInTouchLayout, "触控模式弹药面板应切换至右上安全区布局。");
            Assert.AreEqual(Vector2.one, ammoRect.anchorMin, "触控模式弹药面板 anchorMin 应为右上角 (1,1)。");
            Assert.Less(ammoRect.anchoredPosition.y, 0f, "触控模式弹药面板应位于顶部按钮条下方。");
            Assert.IsFalse(waveHud.IsDashStatusSlotVisible, "触控模式应隐藏左下角 PC 冲刺冷却槽。");

            // 触发冲刺按钮
            touchControls.DashButton.SimulatePressForTesting();
            yield return null;
            yield return null;
            Assert.IsTrue(player.IsDashing, "点击触屏冲刺按钮应触发 PlayerController.IsDashing。");

            // 先消耗 1 发子弹确保可换弹，再点击换弹按钮
            Assert.IsTrue(weapon.TryFire(player.transform.position + Vector3.forward * 5f), "应成功射出 1 发子弹以允许换弹。");
            touchControls.ReloadButton.SimulatePressForTesting();
            yield return null;
            yield return null;
            Assert.IsTrue(weapon.IsReloading, "点击触屏换弹按钮应触发 PistolWeapon.IsReloading。");

            // 禁用输入 / 暂停时触控层应自动隐藏并清空虚拟状态
            touchControls.MoveJoystick.SetSimulatedInputForTesting(new Vector2(0.8f, 0.2f), true);
            touchControls.AimFireJoystick.SetSimulatedInputForTesting(new Vector2(0.9f, 0f), true);
            yield return null;
            Assert.IsTrue(inputHandler.HasVirtualAimInput, "暂停前应存在虚拟瞄准输入。");

            inputHandler.InputEnabled = false;
            yield return null;
            Assert.IsFalse(touchControls.IsVisible, "禁用输入时触控层应自动隐藏。");
            Assert.AreEqual(Vector2.zero, inputHandler.MoveInput, "禁用输入后 MoveInput 应归零。");
            Assert.IsFalse(inputHandler.IsVirtualFireHeld, "禁用输入后 IsVirtualFireHeld 应复位。");
            Assert.IsFalse(inputHandler.HasVirtualAimInput, "禁用输入后 HasVirtualAimInput 应复位。");

            // 恢复输入并切回桌面模式 -> 一切恢复正常
            inputHandler.InputEnabled = true;
            Time.timeScale = 1f;
            ControlSchemeDetector.SetTouchOverrideForTesting(null);
            yield return null;
            yield return null;

            Assert.IsFalse(touchControls.IsVisible, "切回桌面模式后触控层应隐藏。");
            Assert.IsTrue(crosshair.IsCrosshairVisible, "切回桌面模式后准星应恢复可见。");
            Assert.IsFalse(playerHud.IsAmmoPanelInTouchLayout, "切回桌面模式后弹药面板应恢复桌面布局。");
            Assert.AreEqual(desktopAnchorMin, ammoRect.anchorMin, "弹药面板 anchorMin 应还原。");
            Assert.AreEqual(desktopPos, ammoRect.anchoredPosition, "弹药面板 anchoredPosition 应还原。");
            Assert.IsTrue(waveHud.IsDashStatusSlotVisible, "切回桌面模式后左下角 PC 冲刺冷却槽应恢复显示。");
        }

        [UnityTest]
        public IEnumerator FloatingOriginAndMultiTouch_IndependentPointers_DoNotInterfereAndSnapAccurately()
        {
            ControlSchemeDetector.SetTouchOverrideForTesting(true);
            TouchControlsController touchControls = TouchControlsFactory.CreateOrFind();
            yield return null;
            yield return null;

            EventSystem es = Object.FindFirstObjectByType<EventSystem>();
            Assert.IsNotNull(es, "TouchControlsFactory 应确保场景存在 EventSystem。");

            VirtualJoystickView moveStick = touchControls.MoveJoystick;
            VirtualJoystickView aimStick = touchControls.AimFireJoystick;
            Assert.IsNotNull(moveStick);
            Assert.IsNotNull(aimStick);
            Assert.IsNotNull(moveStick.ZoneRect);
            Assert.IsNotNull(moveStick.BaseRect);
            Assert.IsNotNull(aimStick.ZoneRect);
            Assert.IsNotNull(aimStick.BaseRect);

            Canvas.ForceUpdateCanvases();

            Vector2 leftCenterScreen = RectTransformUtility.WorldToScreenPoint(null, moveStick.ZoneRect.TransformPoint(moveStick.ZoneRect.rect.center));
            Vector2 rightCenterScreen = RectTransformUtility.WorldToScreenPoint(null, aimStick.ZoneRect.TransformPoint(aimStick.ZoneRect.rect.center));

            Assert.IsTrue(RectTransformUtility.ScreenPointToLocalPointInRectangle(moveStick.ZoneRect, leftCenterScreen, null, out Vector2 expectedLeftLocal));

            // 1. pointerId=1 在左摇杆热区中心按下并向右拖 -> 底座精确吸附且不飞偏
            var p1Down = new PointerEventData(es)
            {
                pointerId = 1,
                position = leftCenterScreen,
                pressPosition = leftCenterScreen
            };
            moveStick.OnPointerDown(p1Down);

            Vector3 actualLeftLocal = moveStick.BaseRect.localPosition;
            float snapError = Vector2.Distance(new Vector2(actualLeftLocal.x, actualLeftLocal.y), expectedLeftLocal);
            Assert.Less(snapError, 1.0f, $"自由落指底座坐标应精确吸附到落指局部坐标，误差应 < 1px（实际={snapError:F3}px，expected={expectedLeftLocal}, actual={actualLeftLocal}）。");

            Vector2 leftDragScreen = RectTransformUtility.WorldToScreenPoint(null, moveStick.ZoneRect.TransformPoint(expectedLeftLocal + new Vector2(65f, 0f)));
            var p1Drag = new PointerEventData(es)
            {
                pointerId = 1,
                position = leftDragScreen
            };
            moveStick.OnDrag(p1Drag);
            Assert.Greater(moveStick.InputVector.x, 0.5f, "左摇杆 pointerId=1 向右拖动后应输出正确 X 方向。");

            // 2. 同时 pointerId=2 在右摇杆热区按下并向上推满 -> 双摇杆并发互不干扰
            Assert.IsTrue(RectTransformUtility.ScreenPointToLocalPointInRectangle(aimStick.ZoneRect, rightCenterScreen, null, out Vector2 expectedRightLocal));
            var p2Down = new PointerEventData(es)
            {
                pointerId = 2,
                position = rightCenterScreen,
                pressPosition = rightCenterScreen
            };
            aimStick.OnPointerDown(p2Down);

            Vector2 rightDragScreen = RectTransformUtility.WorldToScreenPoint(null, aimStick.ZoneRect.TransformPoint(expectedRightLocal + new Vector2(0f, 75f)));
            var p2Drag = new PointerEventData(es)
            {
                pointerId = 2,
                position = rightDragScreen
            };
            aimStick.OnDrag(p2Drag);

            Assert.IsTrue(moveStick.IsPressed && moveStick.InputVector.x > 0.5f, "右摇杆按下期间左摇杆应保持独立按下与输入。");
            Assert.IsTrue(aimStick.IsPressed && aimStick.InputVector.y > 0.5f && aimStick.IsPastFireThreshold, "右摇杆 pointerId=2 推满后应进入开火阈值。");

            // 3. 松开 pointerId=1 -> 仅复位左摇杆，右摇杆持续瞄准开火
            var p1Up = new PointerEventData(es) { pointerId = 1, position = p1Drag.position };
            moveStick.OnPointerUp(p1Up);

            Assert.IsFalse(moveStick.IsPressed, "松开 pointerId=1 后左摇杆应复位。");
            Assert.AreEqual(Vector2.zero, moveStick.InputVector, "松开 pointerId=1 后左摇杆输出应归零。");
            Assert.IsTrue(aimStick.IsPressed, "松开 pointerId=1 不得影响右摇杆按下状态。");
            Assert.IsTrue(aimStick.IsPastFireThreshold, "松开 pointerId=1 不得打断右摇杆开火状态。");
            Assert.Greater(aimStick.InputVector.y, 0.5f, "松开 pointerId=1 后右摇杆输入方向应保持不变。");

            // 4. 松开 pointerId=2 -> 右摇杆复位
            var p2Up = new PointerEventData(es) { pointerId = 2, position = p2Drag.position };
            aimStick.OnPointerUp(p2Up);
            Assert.IsFalse(aimStick.IsPressed, "松开 pointerId=2 后右摇杆应复位。");
            Assert.IsFalse(aimStick.IsPastFireThreshold, "松开 pointerId=2 后应停止开火阈值态。");
            Assert.AreEqual(Vector2.zero, aimStick.InputVector, "松开 pointerId=2 后右摇杆输出应归零。");
        }
    }
}
