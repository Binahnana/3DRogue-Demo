using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 摄像机更新时机枚举。
    /// </summary>
    public enum CameraUpdateMode
    {
        /// <summary>在 LateUpdate 中更新（默认，适合跟随常规 Update 移动的目标）。</summary>
        LateUpdate = 0,

        /// <summary>在 FixedUpdate 中更新（适合跟随纯物理步进的目标）。</summary>
        FixedUpdate = 1
    }

    /// <summary>
    /// 俯视角跟随摄像机：采用逻辑死区锚点与平滑焦点双锚点分离架构，
    /// 支持中心死区（矩形/圆形、世界/视口）、硬边界防出屏、静止自动回中、世界边界及瞄准前瞻。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class TopDownCamera : MonoBehaviour
    {
        private const float AutoFindIntervalSeconds = 0.5f;
        private const float InstantSmoothThreshold = 0.0001f;
        private const float IdleRecenterSnapEpsilonSqr = 0.000001f;
        private const int CircleGizmoSegments = 48;

        [Header("视角参数")]
        [SerializeField] private float _pitchAngle = 56f;
        [SerializeField] private float _yawAngle = 0f;
        [SerializeField] private float _distance = 13.5f;
        [SerializeField] private float _targetHeightOffset = 1.0f;
        [SerializeField] private float _followSmoothTime = 0.12f;

        [Header("瞄准前瞻")]
        [SerializeField] private bool _enableLookAhead = true;
        [SerializeField] private float _lookAheadFactor = 0.2f;
        [SerializeField] private float _maxLookAheadDistance = 2.2f;
        [SerializeField] private float _lookAheadSmoothTime = 0.16f;

        [Header("跟随目标")]
        [Tooltip("可选的默认跟随目标。留空且开启自动查找时会在运行期自动绑定 PlayerController。")]
        [SerializeField] private Transform _target;

        [Tooltip("目标为空时是否自动查找场景中的 PlayerController。")]
        [SerializeField] private bool _autoFindPlayer = true;

        [Header("中心死区")]
        [SerializeField] private CameraDeadZoneSettings _deadZone = new CameraDeadZoneSettings();

        [Header("世界边界限制")]
        [SerializeField] private CameraWorldBounds _worldBounds = new CameraWorldBounds();

        [Header("更新与调试")]
        [SerializeField] private CameraUpdateMode _updateMode = CameraUpdateMode.LateUpdate;
        [SerializeField] private bool _showDebugGizmos = true;

        private Camera _cachedCamera;
        private PlayerController _playerController;
        private Vector3 _deadZoneAnchor;
        private Vector3 _smoothedFocus;
        private Vector3 _lastTargetFocus;
        private Vector3 _positionVelocity;
        private Vector3 _currentLookAhead;
        private Vector3 _lookAheadVelocity;
        private Vector3 _idleRecenterVelocity;
        private Vector2 _currentDeadZoneHalfExtentsXZ;
        private float _idleTimer;
        private float _nextAutoFindTime;
        private bool _hasInitializedAnchor;
        private bool _isTargetOutsideDeadZone;

        /// <summary>当前跟随目标。</summary>
        public Transform Target => _target;

        /// <summary>当前逻辑死区锚点（世界坐标）。</summary>
        public Vector3 DeadZoneAnchor => _deadZoneAnchor;

        /// <summary>当前平滑后的摄像机焦点（世界坐标）。</summary>
        public Vector3 SmoothedFocusPoint => _smoothedFocus;

        /// <summary>当前生效的瞄准前瞻偏移量（世界坐标）。</summary>
        public Vector3 CurrentLookAhead => _currentLookAhead;

        /// <summary>目标在最近一次求解中是否超出中心死区。</summary>
        public bool IsTargetOutsideDeadZone => _isTargetOutsideDeadZone;

        /// <summary>当前生效的水平死区半宽/半深（圆形模式 X=Y=半径）。</summary>
        public Vector2 CurrentDeadZoneHalfExtentsXZ => _currentDeadZoneHalfExtentsXZ;

        /// <summary>中心死区参数配置。</summary>
        public CameraDeadZoneSettings DeadZoneSettings
        {
            get
            {
                if (_deadZone == null)
                {
                    _deadZone = new CameraDeadZoneSettings();
                }

                return _deadZone;
            }
        }

        /// <summary>世界边界配置。</summary>
        public CameraWorldBounds WorldBounds
        {
            get
            {
                if (_worldBounds == null)
                {
                    _worldBounds = new CameraWorldBounds();
                }

                return _worldBounds;
            }
        }

        /// <summary>是否启用瞄准前瞻。</summary>
        public bool EnableLookAhead
        {
            get => _enableLookAhead;
            set => _enableLookAhead = value;
        }

        /// <summary>平滑跟随时间（秒）。</summary>
        public float FollowSmoothTime
        {
            get => _followSmoothTime;
            set => _followSmoothTime = Mathf.Max(0f, value);
        }

        /// <summary>摄像机与焦点之间的距离（米）。</summary>
        public float Distance
        {
            get => _distance;
            set => _distance = Mathf.Max(0.1f, value);
        }

        /// <summary>摄像机俯仰角（度）。</summary>
        public float PitchAngle
        {
            get => _pitchAngle;
            set => _pitchAngle = Mathf.Clamp(value, 5f, 89f);
        }

        /// <summary>摄像机偏航角（度）。</summary>
        public float YawAngle
        {
            get => _yawAngle;
            set => _yawAngle = value;
        }

        /// <summary>摄像机更新时机。</summary>
        public CameraUpdateMode UpdateMode
        {
            get => _updateMode;
            set => _updateMode = value;
        }

        private void Awake()
        {
            _cachedCamera = GetComponent<Camera>();
            if (_deadZone == null) _deadZone = new CameraDeadZoneSettings();
            if (_worldBounds == null) _worldBounds = new CameraWorldBounds();
            _deadZone.Validate();

            if (_target != null && _playerController == null)
            {
                _playerController = _target.GetComponent<PlayerController>();
            }
        }

        private void Start()
        {
            if (_target == null && _autoFindPlayer)
            {
                TryAutoFindPlayer(snapImmediately: true);
            }
            else if (_target != null && !_hasInitializedAnchor)
            {
                SnapToTarget();
            }
        }

        private void OnValidate()
        {
            _pitchAngle = Mathf.Clamp(_pitchAngle, 5f, 89f);
            _distance = Mathf.Max(0.1f, _distance);
            _followSmoothTime = Mathf.Max(0f, _followSmoothTime);
            _lookAheadFactor = Mathf.Max(0f, _lookAheadFactor);
            _maxLookAheadDistance = Mathf.Max(0f, _maxLookAheadDistance);
            _lookAheadSmoothTime = Mathf.Max(0f, _lookAheadSmoothTime);
            if (_deadZone != null)
            {
                _deadZone.Validate();
            }
        }

        /// <summary>
        /// 设置跟随目标及可选的 PlayerController（用于读取瞄准点实现前瞻）。
        /// </summary>
        public void SetTarget(Transform target, PlayerController playerController = null, bool snapImmediately = false)
        {
            _target = target;
            _playerController = playerController != null
                ? playerController
                : (target != null ? target.GetComponent<PlayerController>() : null);

            _idleTimer = 0f;
            _idleRecenterVelocity = Vector3.zero;

            if (_target == null)
            {
                _hasInitializedAnchor = false;
                _positionVelocity = Vector3.zero;
                _lookAheadVelocity = Vector3.zero;
                _currentLookAhead = Vector3.zero;
                _isTargetOutsideDeadZone = false;
                return;
            }

            if (snapImmediately || !_hasInitializedAnchor)
            {
                SnapToTarget();
            }
            else
            {
                _lastTargetFocus = ComputeFocusPoint();
            }
        }

        /// <summary>
        /// 立即将死区锚点、平滑焦点与摄像机吸附到目标理想位置并清零全部平滑速度。
        /// </summary>
        public void SnapToTarget()
        {
            if (_target == null)
            {
                return;
            }

            EnsureCameraCached();
            Vector3 targetFocus = ComputeFocusPoint();
            Vector3 clampedFocus = ClampWorldBounds(targetFocus);

            _deadZoneAnchor = clampedFocus;
            _smoothedFocus = clampedFocus;
            _lastTargetFocus = targetFocus;
            _hasInitializedAnchor = true;

            _positionVelocity = Vector3.zero;
            _lookAheadVelocity = Vector3.zero;
            _idleRecenterVelocity = Vector3.zero;
            _idleTimer = 0f;
            _isTargetOutsideDeadZone = false;

            _currentDeadZoneHalfExtentsXZ = CameraDeadZoneSolver.ResolveHalfExtentsXZ(
                DeadZoneSettings,
                _cachedCamera,
                _distance,
                _pitchAngle);

            _currentLookAhead = ComputeDesiredLookAhead();
            ApplyCameraTransform();
        }

        /// <summary>
        /// 立即将逻辑死区锚点对齐到当前目标焦点（经世界边界裁剪），让摄像机平滑回中而不瞬移。
        /// </summary>
        public void RecenterImmediately()
        {
            if (_target == null)
            {
                return;
            }

            Vector3 targetFocus = ClampWorldBounds(ComputeFocusPoint());
            _deadZoneAnchor = targetFocus;
            _idleRecenterVelocity = Vector3.zero;
            _idleTimer = 0f;
            _isTargetOutsideDeadZone = false;
            _hasInitializedAnchor = true;
        }

        private void LateUpdate()
        {
            if (_updateMode != CameraUpdateMode.LateUpdate)
            {
                return;
            }

            StepCamera(Time.deltaTime);
        }

        private void FixedUpdate()
        {
            if (_updateMode != CameraUpdateMode.FixedUpdate)
            {
                return;
            }

            StepCamera(Time.fixedDeltaTime);
        }

        private void StepCamera(float dt)
        {
            if (_target == null)
            {
                if (_autoFindPlayer && Time.unscaledTime >= _nextAutoFindTime)
                {
                    _nextAutoFindTime = Time.unscaledTime + AutoFindIntervalSeconds;
                    TryAutoFindPlayer(snapImmediately: true);
                }

                if (_target == null)
                {
                    return;
                }
            }

            if (dt <= 0f)
            {
                return;
            }

            EnsureCameraCached();

            if (!_hasInitializedAnchor)
            {
                SnapToTarget();
                return;
            }

            Vector3 targetFocus = ComputeFocusPoint();
            float targetSpeed = (targetFocus - _lastTargetFocus).magnitude / dt;
            _lastTargetFocus = targetFocus;

            Quaternion planarYaw = Quaternion.Euler(0f, _yawAngle, 0f);
            CameraDeadZoneSettings dz = DeadZoneSettings;

            CameraDeadZoneEvaluation eval = CameraDeadZoneSolver.EvaluateAnchor(
                _deadZoneAnchor,
                targetFocus,
                planarYaw,
                dz,
                _cachedCamera,
                _distance,
                _pitchAngle);

            _deadZoneAnchor = eval.AnchorPoint;
            _currentDeadZoneHalfExtentsXZ = eval.HalfExtentsXZ;
            _isTargetOutsideDeadZone = eval.IsTargetOutsideDeadZone;

            // 静止自动回中：仅在死区开启、目标位于死区内且速度低于阈值超过延迟时缓慢把死区锚点拉向目标焦点
            if (dz.Enabled && dz.EnableIdleRecenter && !_isTargetOutsideDeadZone)
            {
                if (targetSpeed <= dz.IdleSpeedThreshold)
                {
                    _idleTimer += dt;
                    if (_idleTimer >= dz.IdleRecenterDelay)
                    {
                        if ((targetFocus - _deadZoneAnchor).sqrMagnitude <= IdleRecenterSnapEpsilonSqr)
                        {
                            _deadZoneAnchor = targetFocus;
                            _idleRecenterVelocity = Vector3.zero;
                        }
                        else
                        {
                            _deadZoneAnchor = Vector3.SmoothDamp(
                                _deadZoneAnchor,
                                targetFocus,
                                ref _idleRecenterVelocity,
                                dz.IdleRecenterSmoothTime,
                                Mathf.Infinity,
                                dt);
                        }
                    }
                }
                else
                {
                    _idleTimer = 0f;
                    _idleRecenterVelocity = Vector3.zero;
                }
            }
            else
            {
                _idleTimer = 0f;
                _idleRecenterVelocity = Vector3.zero;
            }

            // 对逻辑死区锚点应用世界边界限制
            _deadZoneAnchor = ClampWorldBounds(_deadZoneAnchor);

            // 平滑焦点追踪逻辑死区锚点
            if (_followSmoothTime <= InstantSmoothThreshold)
            {
                _smoothedFocus = _deadZoneAnchor;
                _positionVelocity = Vector3.zero;
            }
            else
            {
                _smoothedFocus = Vector3.SmoothDamp(
                    _smoothedFocus,
                    _deadZoneAnchor,
                    ref _positionVelocity,
                    _followSmoothTime,
                    Mathf.Infinity,
                    dt);
            }

            // 硬边界防出屏钳位（高速位移时硬拉回边界并消除超界方向惯性）
            _smoothedFocus = CameraDeadZoneSolver.ClampAnchorToHardBounds(
                _smoothedFocus,
                targetFocus,
                planarYaw,
                dz,
                _currentDeadZoneHalfExtentsXZ,
                ref _positionVelocity);

            // 对平滑焦点应用世界边界限制并清零撞边分量速度
            ClampSmoothedFocusToWorldBounds();

            // 瞄准前瞻以死区锚点为参考，避免玩家在死区内走动且瞄准点静止时引起画面抖动
            Vector3 desiredLookAhead = ComputeDesiredLookAhead();
            if (_lookAheadSmoothTime <= InstantSmoothThreshold)
            {
                _currentLookAhead = desiredLookAhead;
                _lookAheadVelocity = Vector3.zero;
            }
            else
            {
                _currentLookAhead = Vector3.SmoothDamp(
                    _currentLookAhead,
                    desiredLookAhead,
                    ref _lookAheadVelocity,
                    _lookAheadSmoothTime,
                    Mathf.Infinity,
                    dt);
            }

            ApplyCameraTransform();
        }

        private void ApplyCameraTransform()
        {
            Quaternion rot = Quaternion.Euler(_pitchAngle, _yawAngle, 0f);
            Vector3 desiredPos = _smoothedFocus + _currentLookAhead + rot * new Vector3(0f, 0f, -_distance);
            transform.SetPositionAndRotation(desiredPos, rot);
        }

        private Vector3 ComputeFocusPoint()
        {
            return _target.position + Vector3.up * _targetHeightOffset;
        }

        private Vector3 ComputeDesiredLookAhead()
        {
            if (!_enableLookAhead || _playerController == null || _playerController.IsDead || _target == null)
            {
                return Vector3.zero;
            }

            Vector3 delta = _playerController.AimWorldPoint - _deadZoneAnchor;
            delta.y = 0f;
            Vector3 lookAhead = delta * _lookAheadFactor;
            if (lookAhead.magnitude > _maxLookAheadDistance)
            {
                lookAhead = lookAhead.normalized * _maxLookAheadDistance;
            }

            return lookAhead;
        }

        private Vector3 ClampWorldBounds(Vector3 point)
        {
            if (_worldBounds == null || !_worldBounds.Enabled)
            {
                return point;
            }

            return _worldBounds.ClampPoint(point);
        }

        private void ClampSmoothedFocusToWorldBounds()
        {
            if (_worldBounds == null || !_worldBounds.Enabled)
            {
                return;
            }

            Vector3 clamped = _worldBounds.ClampPoint(_smoothedFocus);
            if (!Mathf.Approximately(clamped.x, _smoothedFocus.x))
            {
                _positionVelocity.x = 0f;
            }

            if (!Mathf.Approximately(clamped.z, _smoothedFocus.z))
            {
                _positionVelocity.z = 0f;
            }

            _smoothedFocus = clamped;
        }

        private void EnsureCameraCached()
        {
            if (_cachedCamera == null)
            {
                _cachedCamera = GetComponent<Camera>();
            }
        }

        private void TryAutoFindPlayer(bool snapImmediately)
        {
            PlayerController player = FindFirstObjectByType<PlayerController>();
            if (player != null)
            {
                SetTarget(player.transform, player, snapImmediately);
            }
        }

        private void OnDrawGizmos()
        {
            if (!_showDebugGizmos)
            {
                return;
            }

            DrawDebugGizmosInternal();
        }

        private void DrawDebugGizmosInternal()
        {
            EnsureCameraCached();
            CameraDeadZoneSettings dz = DeadZoneSettings;
            Quaternion planarYaw = Quaternion.Euler(0f, _yawAngle, 0f);
            Vector3 planarRight = planarYaw * Vector3.right;
            Vector3 planarForward = planarYaw * Vector3.forward;

            Vector3 anchor;
            Vector3 targetFocus;
            bool hasTarget = _target != null;

            if (Application.isPlaying && _hasInitializedAnchor)
            {
                anchor = _deadZoneAnchor;
                targetFocus = hasTarget ? ComputeFocusPoint() : anchor;
            }
            else if (hasTarget)
            {
                anchor = ComputeFocusPoint();
                targetFocus = anchor;
            }
            else
            {
                anchor = ComputePreviewAnchor();
                targetFocus = anchor;
            }

            if (dz.Enabled)
            {
                Vector2 halfExtents = CameraDeadZoneSolver.ResolveHalfExtentsXZ(dz, _cachedCamera, _distance, _pitchAngle);
                Gizmos.color = _isTargetOutsideDeadZone ? new Color(1f, 0.55f, 0.1f, 0.95f) : new Color(0.2f, 0.95f, 0.35f, 0.95f);

                if (dz.Shape == CameraDeadZoneShape.Circle)
                {
                    DrawGizmoCircle(anchor, planarRight, planarForward, halfExtents.x);
                }
                else
                {
                    DrawGizmoRect(anchor, planarRight, planarForward, halfExtents);
                }

                if (dz.EnableHardBounds)
                {
                    Vector2 hardHalf = CameraDeadZoneSolver.ResolveHardBoundsHalfExtentsXZ(dz, halfExtents);
                    Gizmos.color = new Color(1f, 0.92f, 0.15f, 0.8f);

                    if (dz.Shape == CameraDeadZoneShape.Circle)
                    {
                        DrawGizmoCircle(anchor, planarRight, planarForward, hardHalf.x);
                    }
                    else
                    {
                        DrawGizmoRect(anchor, planarRight, planarForward, hardHalf);
                    }
                }
            }

            // 逻辑锚点青色十字
            Gizmos.color = Color.cyan;
            const float crossSize = 0.35f;
            Gizmos.DrawLine(anchor - planarRight * crossSize, anchor + planarRight * crossSize);
            Gizmos.DrawLine(anchor - planarForward * crossSize, anchor + planarForward * crossSize);

            if (hasTarget)
            {
                Gizmos.color = Color.white;
                Gizmos.DrawLine(anchor, targetFocus);
            }

            // 世界活动边界蓝框
            if (_worldBounds != null && _worldBounds.Enabled)
            {
                float minX = Mathf.Min(_worldBounds.MinXZ.x, _worldBounds.MaxXZ.x);
                float maxX = Mathf.Max(_worldBounds.MinXZ.x, _worldBounds.MaxXZ.x);
                float minZ = Mathf.Min(_worldBounds.MinXZ.y, _worldBounds.MaxXZ.y);
                float maxZ = Mathf.Max(_worldBounds.MinXZ.y, _worldBounds.MaxXZ.y);
                float y = anchor.y;

                Vector3 p0 = new Vector3(minX, y, minZ);
                Vector3 p1 = new Vector3(maxX, y, minZ);
                Vector3 p2 = new Vector3(maxX, y, maxZ);
                Vector3 p3 = new Vector3(minX, y, maxZ);

                Gizmos.color = new Color(0.25f, 0.6f, 1f, 0.65f);
                Gizmos.DrawLine(p0, p1);
                Gizmos.DrawLine(p1, p2);
                Gizmos.DrawLine(p2, p3);
                Gizmos.DrawLine(p3, p0);
            }
        }

        private Vector3 ComputePreviewAnchor()
        {
            Plane plane = new Plane(Vector3.up, new Vector3(0f, _targetHeightOffset, 0f));
            Ray ray = new Ray(transform.position, transform.forward);
            if (plane.Raycast(ray, out float enter) && enter > 0f)
            {
                return ray.GetPoint(enter);
            }

            return transform.position + transform.forward * _distance;
        }

        private static void DrawGizmoRect(Vector3 center, Vector3 right, Vector3 forward, Vector2 halfExtents)
        {
            Vector3 dx = right * halfExtents.x;
            Vector3 dz = forward * halfExtents.y;
            Vector3 p0 = center - dx - dz;
            Vector3 p1 = center + dx - dz;
            Vector3 p2 = center + dx + dz;
            Vector3 p3 = center - dx + dz;

            Gizmos.DrawLine(p0, p1);
            Gizmos.DrawLine(p1, p2);
            Gizmos.DrawLine(p2, p3);
            Gizmos.DrawLine(p3, p0);
        }

        private static void DrawGizmoCircle(Vector3 center, Vector3 right, Vector3 forward, float radius)
        {
            float step = (Mathf.PI * 2f) / CircleGizmoSegments;
            Vector3 prev = center + right * radius;
            for (int i = 1; i <= CircleGizmoSegments; i++)
            {
                float angle = step * i;
                Vector3 next = center + (right * Mathf.Cos(angle) + forward * Mathf.Sin(angle)) * radius;
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
