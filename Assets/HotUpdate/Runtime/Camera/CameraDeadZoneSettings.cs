using System;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 摄像机中心死区几何形状。
    /// </summary>
    public enum CameraDeadZoneShape
    {
        /// <summary>轴对齐矩形死区（沿摄像机水平朝向基底计算）。</summary>
        Rectangle = 0,

        /// <summary>各向同性圆形死区（斜向移动手感一致）。</summary>
        Circle = 1
    }

    /// <summary>
    /// 摄像机中心死区尺寸定义空间。
    /// </summary>
    public enum CameraDeadZoneSpace
    {
        /// <summary>世界 XZ 平面米制尺寸。</summary>
        WorldXZ = 0,

        /// <summary>屏幕视口比例尺寸（随分辨率、FOV 或正交尺寸自适应）。</summary>
        Viewport = 1
    }

    /// <summary>
    /// 摄像机中心死区参数配置，支持矩形/圆形、世界空间/视口比例、硬边界防出屏与静止自动回中。
    /// </summary>
    [Serializable]
    public sealed class CameraDeadZoneSettings
    {
        [Header("基础开关与模式")]
        [Tooltip("是否启用中心死区跟随。关闭后退化为直接平滑跟随目标。")]
        [SerializeField] private bool _enabled = true;

        [Tooltip("中心死区几何形状：矩形或圆形。")]
        [SerializeField] private CameraDeadZoneShape _shape = CameraDeadZoneShape.Rectangle;

        [Tooltip("死区尺寸计算空间：世界 XZ 米制或屏幕视口比例。")]
        [SerializeField] private CameraDeadZoneSpace _space = CameraDeadZoneSpace.WorldXZ;

        [Header("死区尺寸")]
        [Tooltip("世界空间矩形死区的半宽（X）与半深（Z），单位：米。")]
        [SerializeField] private Vector2 _worldHalfExtentsXZ = new Vector2(2.2f, 1.5f);

        [Tooltip("世界空间圆形死区半径，单位：米。")]
        [SerializeField] private float _worldRadius = 2.0f;

        [Tooltip("视口比例模式下的死区宽高占比（范围 0.01~0.95）。")]
        [SerializeField] private Vector2 _viewportSize = new Vector2(0.24f, 0.24f);

        [Tooltip("垂直 Y 轴方向的死区半高，单位：米。")]
        [SerializeField] private float _verticalHalfExtent = 0.5f;

        [Header("硬边界防出屏")]
        [Tooltip("是否启用硬边界钳位，防止高速位移时目标脱离屏幕。")]
        [SerializeField] private bool _enableHardBounds = true;

        [Tooltip("矩形硬边界相对于死区边界的额外余量（X/Z），单位：米。")]
        [SerializeField] private Vector2 _hardBoundsPaddingXZ = new Vector2(2.5f, 1.8f);

        [Tooltip("圆形硬边界相对于死区半径的额外余量，单位：米。")]
        [SerializeField] private float _hardBoundsRadiusPadding = 2.2f;

        [Header("静止自动回中")]
        [Tooltip("目标静止一段时间后是否自动将死区锚点缓慢回中。")]
        [SerializeField] private bool _enableIdleRecenter = false;

        [Tooltip("目标静止后触发自动回中的延迟时间，单位：秒。")]
        [SerializeField] private float _idleRecenterDelay = 1.5f;

        [Tooltip("静止自动回中的平滑时间，单位：秒。")]
        [SerializeField] private float _idleRecenterSmoothTime = 0.5f;

        [Tooltip("判定目标处于静止状态的速度阈值，单位：米/秒。")]
        [SerializeField] private float _idleSpeedThreshold = 0.05f;

        /// <summary>是否启用中心死区。</summary>
        public bool Enabled
        {
            get => _enabled;
            set => _enabled = value;
        }

        /// <summary>死区几何形状。</summary>
        public CameraDeadZoneShape Shape
        {
            get => _shape;
            set => _shape = value;
        }

        /// <summary>死区尺寸计算空间。</summary>
        public CameraDeadZoneSpace Space
        {
            get => _space;
            set => _space = value;
        }

        /// <summary>世界空间矩形死区半宽/半深（米），自动钳位 >= 0。</summary>
        public Vector2 WorldHalfExtentsXZ
        {
            get => _worldHalfExtentsXZ;
            set => _worldHalfExtentsXZ = new Vector2(Mathf.Max(0f, value.x), Mathf.Max(0f, value.y));
        }

        /// <summary>世界空间圆形死区半径（米），自动钳位 >= 0。</summary>
        public float WorldRadius
        {
            get => _worldRadius;
            set => _worldRadius = Mathf.Max(0f, value);
        }

        /// <summary>视口比例死区宽高占比，自动钳位到 [0.01, 0.95]。</summary>
        public Vector2 ViewportSize
        {
            get => _viewportSize;
            set => _viewportSize = new Vector2(
                Mathf.Clamp(value.x, 0.01f, 0.95f),
                Mathf.Clamp(value.y, 0.01f, 0.95f));
        }

        /// <summary>垂直 Y 轴死区半高（米），自动钳位 >= 0。</summary>
        public float VerticalHalfExtent
        {
            get => _verticalHalfExtent;
            set => _verticalHalfExtent = Mathf.Max(0f, value);
        }

        /// <summary>是否启用硬边界防出屏。</summary>
        public bool EnableHardBounds
        {
            get => _enableHardBounds;
            set => _enableHardBounds = value;
        }

        /// <summary>矩形硬边界相对于死区的额外余量（米），自动钳位 >= 0。</summary>
        public Vector2 HardBoundsPaddingXZ
        {
            get => _hardBoundsPaddingXZ;
            set => _hardBoundsPaddingXZ = new Vector2(Mathf.Max(0f, value.x), Mathf.Max(0f, value.y));
        }

        /// <summary>圆形硬边界相对于死区半径的额外余量（米），自动钳位 >= 0。</summary>
        public float HardBoundsRadiusPadding
        {
            get => _hardBoundsRadiusPadding;
            set => _hardBoundsRadiusPadding = Mathf.Max(0f, value);
        }

        /// <summary>目标静止后是否自动缓慢回中。</summary>
        public bool EnableIdleRecenter
        {
            get => _enableIdleRecenter;
            set => _enableIdleRecenter = value;
        }

        /// <summary>静止回中触发延迟（秒），自动钳位 >= 0。</summary>
        public float IdleRecenterDelay
        {
            get => _idleRecenterDelay;
            set => _idleRecenterDelay = Mathf.Max(0f, value);
        }

        /// <summary>静止回中平滑时间（秒），自动钳位 >= 0.01。</summary>
        public float IdleRecenterSmoothTime
        {
            get => _idleRecenterSmoothTime;
            set => _idleRecenterSmoothTime = Mathf.Max(0.01f, value);
        }

        /// <summary>判定静止的速度阈值（米/秒），自动钳位 >= 0。</summary>
        public float IdleSpeedThreshold
        {
            get => _idleSpeedThreshold;
            set => _idleSpeedThreshold = Mathf.Max(0f, value);
        }

        /// <summary>
        /// 校验并钳位全部参数到安全范围。
        /// </summary>
        public void Validate()
        {
            _worldHalfExtentsXZ = new Vector2(Mathf.Max(0f, _worldHalfExtentsXZ.x), Mathf.Max(0f, _worldHalfExtentsXZ.y));
            _worldRadius = Mathf.Max(0f, _worldRadius);
            _viewportSize = new Vector2(
                Mathf.Clamp(_viewportSize.x, 0.01f, 0.95f),
                Mathf.Clamp(_viewportSize.y, 0.01f, 0.95f));
            _verticalHalfExtent = Mathf.Max(0f, _verticalHalfExtent);
            _hardBoundsPaddingXZ = new Vector2(Mathf.Max(0f, _hardBoundsPaddingXZ.x), Mathf.Max(0f, _hardBoundsPaddingXZ.y));
            _hardBoundsRadiusPadding = Mathf.Max(0f, _hardBoundsRadiusPadding);
            _idleRecenterDelay = Mathf.Max(0f, _idleRecenterDelay);
            _idleRecenterSmoothTime = Mathf.Max(0.01f, _idleRecenterSmoothTime);
            _idleSpeedThreshold = Mathf.Max(0f, _idleSpeedThreshold);
        }
    }
}
