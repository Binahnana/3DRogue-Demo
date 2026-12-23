using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    public sealed class TopDownCameraDeadZonePlayModeTests
    {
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

        private TopDownCamera CreateTestCamera(
            out Camera cameraComponent,
            float pitch = 56f,
            float yaw = 0f,
            float distance = 13.5f,
            float followSmoothTime = 0.08f)
        {
            var camGo = Track(new GameObject("TestTopDownCamera"));
            cameraComponent = camGo.AddComponent<Camera>();
            cameraComponent.fieldOfView = 50f;
            cameraComponent.aspect = 16f / 9f;

            var topDownCam = camGo.AddComponent<TopDownCamera>();
            topDownCam.PitchAngle = pitch;
            topDownCam.YawAngle = yaw;
            topDownCam.Distance = distance;
            topDownCam.FollowSmoothTime = followSmoothTime;
            topDownCam.EnableLookAhead = false;
            topDownCam.UpdateMode = CameraUpdateMode.LateUpdate;
            topDownCam.WorldBounds.Enabled = false;
            topDownCam.DeadZoneSettings.Enabled = true;
            topDownCam.DeadZoneSettings.EnableIdleRecenter = false;
            return topDownCam;
        }

        private GameObject CreateTestTarget(Vector3 position, bool withPlayerController = false)
        {
            var go = Track(new GameObject("TestCameraTarget"));
            go.transform.position = position;
            if (withPlayerController)
            {
                var ctrl = go.AddComponent<PlayerController>();
                // 保持 Awake 初始化后的 AimWorldPoint 固定，且关闭逐帧重力避免无地面时 Y 漂移
                ctrl.enabled = false;
            }

            return go;
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator RectangleDeadZone_KeepsCameraStationary_WhenTargetMovesInsideDeadZone()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.08f);
            CameraDeadZoneSettings dz = cam.DeadZoneSettings;
            dz.Shape = CameraDeadZoneShape.Rectangle;
            dz.Space = CameraDeadZoneSpace.WorldXZ;
            dz.WorldHalfExtentsXZ = new Vector2(2.2f, 1.5f);
            dz.VerticalHalfExtent = 0.5f;

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);
            yield return WaitFrames(2);

            Vector3 initialAnchor = cam.DeadZoneAnchor;
            Vector3 initialCamPos = cam.transform.position;

            Vector3[] insideOffsets =
            {
                new Vector3(1.0f, 0f, 0.5f),
                new Vector3(-2.15f, 0.25f, 1.45f),
                new Vector3(2.19f, -0.4f, -1.49f),
                new Vector3(0.0f, 0.0f, 0.0f)
            };

            foreach (Vector3 offset in insideOffsets)
            {
                target.transform.position = offset;
                yield return WaitFrames(2);

                Assert.IsFalse(cam.IsTargetOutsideDeadZone, $"偏移 {offset} 应在矩形死区内。");
                Assert.Less(Vector3.Distance(cam.DeadZoneAnchor, initialAnchor), 1e-4f, "死区内移动时锚点必须零漂移。");
                Assert.Less(Vector3.Distance(cam.transform.position, initialCamPos), 1e-4f, "死区内移动时摄像机必须完全静止。");
            }
        }

        [UnityTest]
        public IEnumerator RectangleDeadZone_PushesAnchorAtEdge_WithoutOvershoot()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.06f);
            CameraDeadZoneSettings dz = cam.DeadZoneSettings;
            dz.Shape = CameraDeadZoneShape.Rectangle;
            dz.Space = CameraDeadZoneSpace.WorldXZ;
            dz.WorldHalfExtentsXZ = new Vector2(2.0f, 1.5f);
            dz.EnableHardBounds = false;

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);
            yield return WaitFrames(1);

            // 目标向 +X、+Z 明显超出矩形边界
            target.transform.position = new Vector3(5.0f, 0f, 4.0f);
            yield return WaitFrames(1);

            Assert.IsTrue(cam.IsTargetOutsideDeadZone, "超出矩形死区边界时应标记为越界推框。");
            Assert.AreEqual(3.0f, cam.DeadZoneAnchor.x, 1e-4f, "X 轴锚点应恰好贴边推出 (5.0 - 2.0 = 3.0)。");
            Assert.AreEqual(2.5f, cam.DeadZoneAnchor.z, 1e-4f, "Z 轴锚点应恰好贴边推出 (4.0 - 1.5 = 2.5)。");

            // 停止移动，等待平滑跟随收敛后，锚点与焦点都应稳停在边缘而非吸回中心
            yield return WaitSeconds(0.55f);

            Assert.AreEqual(3.0f, cam.DeadZoneAnchor.x, 1e-4f, "停下后锚点 X 不得吸回中心。");
            Assert.AreEqual(2.5f, cam.DeadZoneAnchor.z, 1e-4f, "停下后锚点 Z 不得吸回中心。");
            Assert.AreEqual(3.0f, cam.SmoothedFocusPoint.x, 0.02f, "平滑焦点 X 应收敛到死区边缘锚点。");
            Assert.AreEqual(2.5f, cam.SmoothedFocusPoint.z, 0.02f, "平滑焦点 Z 应收敛到死区边缘锚点。");
        }

        [UnityTest]
        public IEnumerator CircleDeadZone_IsIsotropicOnDiagonals()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.0f);
            CameraDeadZoneSettings dz = cam.DeadZoneSettings;
            dz.Shape = CameraDeadZoneShape.Circle;
            dz.Space = CameraDeadZoneSpace.WorldXZ;
            dz.WorldRadius = 2.0f;

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);
            Vector3 initialAnchor = cam.DeadZoneAnchor;

            // 斜向 45 度半径 1.95（在圆形死区内；若误用矩形半宽 2.0 会不同）
            Vector3 diagDir = new Vector3(1f, 0f, 1f).normalized;
            target.transform.position = diagDir * 1.95f;
            yield return WaitFrames(2);

            Assert.IsFalse(cam.IsTargetOutsideDeadZone, "斜向距离 1.95 应在半径 2.0 的圆形死区内。");
            Assert.Less(Vector3.Distance(cam.DeadZoneAnchor, initialAnchor), 1e-4f);

            // 斜向 45 度半径 2.5（超出半径 0.5，矩形半宽 2.0 下每个分量 1.768 < 2.0 不会推框，但圆形必须推框）
            target.transform.position = diagDir * 2.5f;
            yield return WaitFrames(1);

            Assert.IsTrue(cam.IsTargetOutsideDeadZone, "斜向距离 2.5 应超出半径 2.0 的圆形死区。");
            Vector3 expectedAnchor = initialAnchor + diagDir * 0.5f;
            Assert.Less(Vector3.Distance(cam.DeadZoneAnchor, expectedAnchor), 1e-3f,
                $"圆形死区应沿径向精确推移 0.5m（期望 {expectedAnchor}，实际 {cam.DeadZoneAnchor}）。");
        }

        [UnityTest]
        public IEnumerator ViewportDeadZone_ComputesWorldExtentsAndFollowsProperly()
        {
            TopDownCamera cam = CreateTestCamera(out Camera cameraComp, pitch: 56f, yaw: 0f, distance: 14f, followSmoothTime: 0.0f);
            CameraDeadZoneSettings dz = cam.DeadZoneSettings;
            dz.Shape = CameraDeadZoneShape.Rectangle;
            dz.Space = CameraDeadZoneSpace.Viewport;
            dz.ViewportSize = new Vector2(0.25f, 0.25f);

            Vector2 expectedHalf = CameraDeadZoneSolver.ResolveHalfExtentsXZ(dz, cameraComp, cam.Distance, cam.PitchAngle);
            Assert.Greater(expectedHalf.x, 0.5f);
            Assert.Greater(expectedHalf.y, 0.5f);

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);
            Vector3 initialAnchor = cam.DeadZoneAnchor;

            // 在解析出的视口死区内移动
            target.transform.position = new Vector3(expectedHalf.x * 0.85f, 0f, -expectedHalf.y * 0.85f);
            yield return WaitFrames(2);

            Assert.IsFalse(cam.IsTargetOutsideDeadZone, "视口死区内移动应保持不动。");
            Assert.Less(Vector3.Distance(cam.DeadZoneAnchor, initialAnchor), 1e-4f);

            // 超出视口死区 1 米
            target.transform.position = new Vector3(expectedHalf.x + 1.0f, 0f, 0f);
            yield return WaitFrames(1);

            Assert.IsTrue(cam.IsTargetOutsideDeadZone, "超出视口死区后应开始推移。");
            Assert.AreEqual(1.0f, cam.DeadZoneAnchor.x, 1e-3f, "视口死区超出 1m 后锚点应精准推移 1m。");
            Assert.AreEqual(expectedHalf.x, cam.CurrentDeadZoneHalfExtentsXZ.x, 1e-4f);
            Assert.AreEqual(expectedHalf.y, cam.CurrentDeadZoneHalfExtentsXZ.y, 1e-4f);
        }

        [UnityTest]
        public IEnumerator HardBounds_PreventsTargetFromEscapingDuringFastDash()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 2.0f);
            CameraDeadZoneSettings dz = cam.DeadZoneSettings;
            dz.Shape = CameraDeadZoneShape.Rectangle;
            dz.Space = CameraDeadZoneSpace.WorldXZ;
            dz.WorldHalfExtentsXZ = new Vector2(2.0f, 1.5f);
            dz.EnableHardBounds = true;
            dz.HardBoundsPaddingXZ = new Vector2(2.5f, 1.8f);

            float hardHalfW = 4.5f;
            float hardHalfD = 3.3f;

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);

            // 单帧瞬间大位移（模拟闪现或高速冲刺）
            target.transform.position = new Vector3(30f, 0f, 20f);
            yield return WaitFrames(1);

            float diffX = Mathf.Abs(target.transform.position.x - cam.SmoothedFocusPoint.x);
            float diffZ = Mathf.Abs(target.transform.position.z - cam.SmoothedFocusPoint.z);

            Assert.LessOrEqual(diffX, hardHalfW + 0.01f, $"硬边界应限制 X 脱屏偏移（实际 {diffX:F3}, 上限 {hardHalfW:F3}）。");
            Assert.LessOrEqual(diffZ, hardHalfD + 0.01f, $"硬边界应限制 Z 脱屏偏移（实际 {diffZ:F3}, 上限 {hardHalfD:F3}）。");
            Assert.Greater(cam.SmoothedFocusPoint.x, 20f, "平滑焦点应被硬边界快速拉至目标附近。");
            Assert.Greater(cam.SmoothedFocusPoint.z, 10f, "平滑焦点应被硬边界快速拉至目标附近。");
        }

        [UnityTest]
        public IEnumerator IdleRecenter_SmoothlyRecentersAnchorAfterDelay()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.0f);
            CameraDeadZoneSettings dz = cam.DeadZoneSettings;
            dz.Shape = CameraDeadZoneShape.Rectangle;
            dz.Space = CameraDeadZoneSpace.WorldXZ;
            dz.WorldHalfExtentsXZ = new Vector2(2.5f, 2.0f);
            dz.EnableIdleRecenter = true;
            dz.IdleRecenterDelay = 0.25f;
            dz.IdleRecenterSmoothTime = 0.15f;
            dz.IdleSpeedThreshold = 0.05f;

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);

            // 将目标移到死区边缘偏右 2m（仍在死区内，但锚点偏离目标 2m）
            target.transform.position = new Vector3(2.0f, 0f, 0f);
            yield return WaitFrames(1);
            Assert.AreEqual(0f, cam.DeadZoneAnchor.x, 1e-4f, "刚移动停下时未超过延迟，不应立即回中。");

            // 等待短于延迟时间（0.1s < 0.25s），锚点应仍保持在 0
            yield return WaitSeconds(0.1f);
            Assert.AreEqual(0f, cam.DeadZoneAnchor.x, 1e-4f, "静止时间未达延迟时不应触发回中。");

            // 继续等待超过延迟时间，验证锚点开始并逐渐向 2.0 平滑回中
            yield return WaitSeconds(0.30f);
            float midAnchorX = cam.DeadZoneAnchor.x;
            Assert.Greater(midAnchorX, 0.05f, "超过静止延迟后锚点应向目标回中。");

            // 再次微小移动（仍在死区内但速度 > 阈值），验证中断回中计时
            target.transform.position = new Vector3(2.0f, 0f, 0.5f);
            yield return WaitFrames(1);
            float anchorAtInterrupt = cam.DeadZoneAnchor.x;
            yield return WaitSeconds(0.10f);
            Assert.AreEqual(anchorAtInterrupt, cam.DeadZoneAnchor.x, 1e-3f, "再次移动应重置静止回中计时并中断回中。");

            // 再次静止足够久，验证最终收敛回中到目标 X=2.0, Z=0.5
            yield return WaitSeconds(1.2f);
            Assert.AreEqual(2.0f, cam.DeadZoneAnchor.x, 0.05f, "重新静止足够久后锚点 X 应回中至目标。");
            Assert.AreEqual(0.5f, cam.DeadZoneAnchor.z, 0.05f, "重新静止足够久后锚点 Z 应回中至目标。");
        }

        [UnityTest]
        public IEnumerator WorldBounds_ClampsAnchorAndFocusWithinConfiguredArea()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.0f);
            cam.DeadZoneSettings.Enabled = true;
            cam.DeadZoneSettings.WorldHalfExtentsXZ = new Vector2(1.0f, 1.0f);
            cam.DeadZoneSettings.EnableHardBounds = false;

            CameraWorldBounds bounds = cam.WorldBounds;
            bounds.Enabled = true;
            // 故意反写 Min > Max 验证自动兼容
            bounds.MinXZ = new Vector2(10f, 8f);
            bounds.MaxXZ = new Vector2(-10f, -8f);

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);

            target.transform.position = new Vector3(50f, 0f, -40f);
            yield return WaitFrames(2);

            Assert.AreEqual(10f, cam.DeadZoneAnchor.x, 1e-4f, "死区锚点 X 应被世界边界钳位在 10。");
            Assert.AreEqual(-8f, cam.DeadZoneAnchor.z, 1e-4f, "死区锚点 Z 应被世界边界钳位在 -8。");
            Assert.AreEqual(10f, cam.SmoothedFocusPoint.x, 1e-4f, "平滑焦点 X 应被世界边界钳位在 10。");
            Assert.AreEqual(-8f, cam.SmoothedFocusPoint.z, 1e-4f, "平滑焦点 Z 应被世界边界钳位在 -8。");
        }

        [UnityTest]
        public IEnumerator DisabledDeadZone_AndSnapToTarget_WorkAsExpected()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.0f);
            cam.DeadZoneSettings.Enabled = false;

            GameObject target = CreateTestTarget(Vector3.zero);
            cam.SetTarget(target.transform, snapImmediately: true);

            // 关闭死区后任何微移都直接跟随
            target.transform.position = new Vector3(0.3f, 0f, -0.2f);
            yield return WaitFrames(1);

            Assert.AreEqual(0.3f, cam.DeadZoneAnchor.x, 1e-4f);
            Assert.AreEqual(-0.2f, cam.DeadZoneAnchor.z, 1e-4f);
            Assert.AreEqual(0.3f, cam.SmoothedFocusPoint.x, 1e-4f);
            Assert.AreEqual(-0.2f, cam.SmoothedFocusPoint.z, 1e-4f);
            Assert.IsFalse(cam.IsTargetOutsideDeadZone);

            // 高平滑时间下 SnapToTarget 应瞬间对齐并清零速度
            cam.DeadZoneSettings.Enabled = true;
            cam.DeadZoneSettings.WorldHalfExtentsXZ = new Vector2(2f, 2f);
            cam.FollowSmoothTime = 1.5f;

            target.transform.position = new Vector3(12f, 0f, 9f);
            cam.SnapToTarget();

            Assert.AreEqual(12f, cam.DeadZoneAnchor.x, 1e-4f);
            Assert.AreEqual(9f, cam.DeadZoneAnchor.z, 1e-4f);
            Assert.AreEqual(12f, cam.SmoothedFocusPoint.x, 1e-4f);
            Assert.AreEqual(9f, cam.SmoothedFocusPoint.z, 1e-4f);

            // Snap 后静止等待，不应因残留平滑速度发生漂移
            Vector3 snappedCamPos = cam.transform.position;
            yield return WaitFrames(3);
            Assert.Less(Vector3.Distance(cam.transform.position, snappedCamPos), 1e-4f, "SnapToTarget 清零速度后摄像机不应发生惯性漂移。");
        }

        [UnityTest]
        public IEnumerator LookAhead_UsesDeadZoneAnchor_SoTargetMovementInsideDeadZoneDoesNotJitterCamera()
        {
            TopDownCamera cam = CreateTestCamera(out _, followSmoothTime: 0.0f);
            cam.EnableLookAhead = true;
            cam.DeadZoneSettings.Enabled = true;
            cam.DeadZoneSettings.Shape = CameraDeadZoneShape.Rectangle;
            cam.DeadZoneSettings.Space = CameraDeadZoneSpace.WorldXZ;
            cam.DeadZoneSettings.WorldHalfExtentsXZ = new Vector2(2.2f, 1.5f);

            GameObject target = CreateTestTarget(Vector3.zero, withPlayerController: true);
            PlayerController playerCtrl = target.GetComponent<PlayerController>();

            cam.SetTarget(target.transform, playerCtrl, snapImmediately: true);
            yield return WaitFrames(2);

            Vector3 initialAnchor = cam.DeadZoneAnchor;
            Vector3 initialLookAhead = cam.CurrentLookAhead;
            Vector3 initialCamPos = cam.transform.position;

            Assert.Greater(initialLookAhead.magnitude, 0.1f, "开启前瞻且存在瞄准偏移时，前瞻偏移应非零。");

            // 玩家在中心死区内移动，但 AimWorldPoint 保持不变
            Vector3[] insideMoves =
            {
                new Vector3(1.5f, 0f, 1.0f),
                new Vector3(-1.8f, 0f, -0.9f),
                new Vector3(0.7f, 0f, -1.2f)
            };

            foreach (Vector3 pos in insideMoves)
            {
                target.transform.position = pos;
                yield return WaitFrames(2);

                Assert.IsFalse(cam.IsTargetOutsideDeadZone, $"位置 {pos} 应在死区内。");
                Assert.Less(Vector3.Distance(cam.DeadZoneAnchor, initialAnchor), 1e-4f, "死区内移动锚点不应变化。");
                Assert.Less(Vector3.Distance(cam.CurrentLookAhead, initialLookAhead), 1e-4f, "瞄准点未变且在死区内移动时前瞻不应抖动。");
                Assert.Less(Vector3.Distance(cam.transform.position, initialCamPos), 1e-4f, "瞄准点未变且在死区内移动时摄像机不应产生任何位移抖动。");
            }
        }
    }
}
