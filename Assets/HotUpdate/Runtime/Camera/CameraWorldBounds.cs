using System;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 摄像机世界 XZ 活动边界配置，用于防止死区锚点与平滑焦点超出地图范围。
    /// </summary>
    [Serializable]
    public sealed class CameraWorldBounds
    {
        [Tooltip("是否启用世界 XZ 边界限制。")]
        [SerializeField] private bool _enabled = false;

        [Tooltip("世界活动区域最小 XZ 坐标。")]
        [SerializeField] private Vector2 _minXZ = new Vector2(-45f, -45f);

        [Tooltip("世界活动区域最大 XZ 坐标。")]
        [SerializeField] private Vector2 _maxXZ = new Vector2(45f, 45f);

        /// <summary>是否启用世界边界限制。</summary>
        public bool Enabled
        {
            get => _enabled;
            set => _enabled = value;
        }

        /// <summary>世界边界最小 XZ 坐标。</summary>
        public Vector2 MinXZ
        {
            get => _minXZ;
            set => _minXZ = value;
        }

        /// <summary>世界边界最大 XZ 坐标。</summary>
        public Vector2 MaxXZ
        {
            get => _maxXZ;
            set => _maxXZ = value;
        }

        /// <summary>
        /// 将世界坐标的 X/Z 钳位到边界矩形内（自动兼容 Min &gt; Max 误填，保持 Y 不变）。
        /// </summary>
        public Vector3 ClampPoint(Vector3 point)
        {
            if (!_enabled)
            {
                return point;
            }

            float minX = Mathf.Min(_minXZ.x, _maxXZ.x);
            float maxX = Mathf.Max(_minXZ.x, _maxXZ.x);
            float minZ = Mathf.Min(_minXZ.y, _maxXZ.y);
            float maxZ = Mathf.Max(_minXZ.y, _maxXZ.y);

            point.x = Mathf.Clamp(point.x, minX, maxX);
            point.z = Mathf.Clamp(point.z, minZ, maxZ);
            return point;
        }
    }
}
