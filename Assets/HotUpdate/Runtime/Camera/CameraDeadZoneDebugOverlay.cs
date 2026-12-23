using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// Game 视图中心死区辅助调试叠加层（可选挂载）。
    /// 将死区轮廓、硬边界、锚点与目标位置投影到屏幕并用轻量 GUI 绘制，零额外材质/贴图分配。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TopDownCamera))]
    public sealed class CameraDeadZoneDebugOverlay : MonoBehaviour
    {
        private const int CircleSegments = 32;

        [SerializeField] private bool _showOverlay = true;
        [SerializeField] private bool _showStatusText = true;
        [SerializeField] private float _lineThickness = 2f;

        private TopDownCamera _topDownCamera;
        private Camera _camera;
        private GUIStyle _labelStyle;

        private void Awake()
        {
            _topDownCamera = GetComponent<TopDownCamera>();
            _camera = GetComponent<Camera>();
        }

        private void OnGUI()
        {
            if (!_showOverlay || _topDownCamera == null || _camera == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            CameraDeadZoneSettings dz = _topDownCamera.DeadZoneSettings;
            if (!dz.Enabled)
            {
                DrawStatusText("DeadZone: DISABLED");
                return;
            }

            Quaternion planarYaw = Quaternion.Euler(0f, _topDownCamera.YawAngle, 0f);
            Vector3 right = planarYaw * Vector3.right;
            Vector3 forward = planarYaw * Vector3.forward;
            Vector3 anchor = _topDownCamera.DeadZoneAnchor;
            Vector2 halfExtents = _topDownCamera.CurrentDeadZoneHalfExtentsXZ;

            Color dzColor = _topDownCamera.IsTargetOutsideDeadZone
                ? new Color(1f, 0.55f, 0.1f, 0.9f)
                : new Color(0.2f, 0.95f, 0.35f, 0.9f);

            if (dz.Shape == CameraDeadZoneShape.Circle)
            {
                DrawWorldCircle(anchor, right, forward, halfExtents.x, dzColor, _lineThickness);
            }
            else
            {
                DrawWorldRect(anchor, right, forward, halfExtents, dzColor, _lineThickness);
            }

            if (dz.EnableHardBounds)
            {
                Vector2 hardHalf = CameraDeadZoneSolver.ResolveHardBoundsHalfExtentsXZ(dz, halfExtents);
                Color hardColor = new Color(1f, 0.92f, 0.15f, 0.75f);
                if (dz.Shape == CameraDeadZoneShape.Circle)
                {
                    DrawWorldCircle(anchor, right, forward, hardHalf.x, hardColor, Mathf.Max(1f, _lineThickness * 0.8f));
                }
                else
                {
                    DrawWorldRect(anchor, right, forward, hardHalf, hardColor, Mathf.Max(1f, _lineThickness * 0.8f));
                }
            }

            DrawWorldCross(anchor, 8f, Color.cyan, 2f);

            if (_topDownCamera.Target != null)
            {
                Vector3 targetFocus = _topDownCamera.Target.position + Vector3.up * (anchor.y - _topDownCamera.Target.position.y);
                DrawWorldLine(anchor, targetFocus, new Color(1f, 1f, 1f, 0.75f), 1.5f);
                DrawWorldCross(targetFocus, 6f, Color.white, 2f);
            }

            if (_showStatusText)
            {
                string stateText = _topDownCamera.IsTargetOutsideDeadZone ? "PUSHING" : "INSIDE";
                DrawStatusText(
                    $"DeadZone [{dz.Shape} / {dz.Space}]  State: {stateText}\n" +
                    $"HalfXZ: ({halfExtents.x:F2}, {halfExtents.y:F2})  Anchor: ({anchor.x:F2}, {anchor.z:F2})");
            }
        }

        private void DrawStatusText(string text)
        {
            if (!_showStatusText)
            {
                return;
            }

            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.UpperLeft,
                    fontSize = 12,
                    normal = { textColor = Color.white }
                };
            }

            GUI.Box(new Rect(12f, 12f, 320f, 44f), text, _labelStyle);
        }

        private void DrawWorldRect(Vector3 center, Vector3 right, Vector3 forward, Vector2 halfExtents, Color color, float thickness)
        {
            Vector3 dx = right * halfExtents.x;
            Vector3 dz = forward * halfExtents.y;
            Vector3 p0 = center - dx - dz;
            Vector3 p1 = center + dx - dz;
            Vector3 p2 = center + dx + dz;
            Vector3 p3 = center - dx + dz;

            DrawWorldLine(p0, p1, color, thickness);
            DrawWorldLine(p1, p2, color, thickness);
            DrawWorldLine(p2, p3, color, thickness);
            DrawWorldLine(p3, p0, color, thickness);
        }

        private void DrawWorldCircle(Vector3 center, Vector3 right, Vector3 forward, float radius, Color color, float thickness)
        {
            float step = (Mathf.PI * 2f) / CircleSegments;
            Vector3 prev = center + right * radius;
            for (int i = 1; i <= CircleSegments; i++)
            {
                float angle = step * i;
                Vector3 next = center + (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * radius;
                DrawWorldLine(prev, next, color, thickness);
                prev = next;
            }
        }

        private void DrawWorldLine(Vector3 a, Vector3 b, Color color, float thickness)
        {
            Vector3 sa = _camera.WorldToScreenPoint(a);
            Vector3 sb = _camera.WorldToScreenPoint(b);
            if (sa.z <= 0f || sb.z <= 0f)
            {
                return;
            }

            Vector2 p0 = new Vector2(sa.x, Screen.height - sa.y);
            Vector2 p1 = new Vector2(sb.x, Screen.height - sb.y);
            DrawGuiLine(p0, p1, color, thickness);
        }

        private void DrawWorldCross(Vector3 worldPos, float halfPixelSize, Color color, float thickness)
        {
            Vector3 sp = _camera.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f)
            {
                return;
            }

            Vector2 p = new Vector2(sp.x, Screen.height - sp.y);
            DrawGuiLine(new Vector2(p.x - halfPixelSize, p.y), new Vector2(p.x + halfPixelSize, p.y), color, thickness);
            DrawGuiLine(new Vector2(p.x, p.y - halfPixelSize), new Vector2(p.x, p.y + halfPixelSize), color, thickness);
        }

        private static void DrawGuiLine(Vector2 start, Vector2 end, Color color, float thickness)
        {
            Vector2 diff = end - start;
            float length = diff.magnitude;
            if (length < 0.001f)
            {
                return;
            }

            float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
            Color prevColor = GUI.color;
            Matrix4x4 prevMatrix = GUI.matrix;

            GUI.color = color;
            GUIUtility.RotateAroundPivot(angle, start);
            GUI.DrawTexture(new Rect(start.x, start.y - thickness * 0.5f, length, thickness), Texture2D.whiteTexture);

            GUI.matrix = prevMatrix;
            GUI.color = prevColor;
        }
    }
}
