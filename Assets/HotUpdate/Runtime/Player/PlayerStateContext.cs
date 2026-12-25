using Game.HotUpdate.FSM;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家双通道状态机共享上下文：封装组件引用、实时参数读取、运动/瞄准计算、自动换弹计时与状态切换辅助。
    /// </summary>
    public sealed class PlayerStateContext
    {
        private const float MoveInputThresholdSqr = 0.0001f;
        private const float StopSpeedThresholdSqr = 0.0004f;
        private const float CrowdQueryRadius = 1.45f;
        private const float NormalSoftRadius = 0.65f;
        private const float EliteSoftRadius = 0.80f;
        private const float BossSoftRadius = 1.35f;
        private const float MaxCrowdDragRatio = 0.30f;
        private const float StickAimMinDistance = 4.5f;
        private const float StickAimMaxDistance = 9.5f;
        private const float StickAimHoldDurationAfterRelease = 0.38f;

        private readonly PlayerController _owner;
        private readonly Collider[] _crowdOverlapBuffer = new Collider[24];
        private readonly ZombieController[] _crowdSeenZombies = new ZombieController[16];
        private float _pendingHitDuration;
        private bool _hasPendingHitDuration;
        private float _dashRemaining;
        private float _dashCooldownRemaining;
        private Vector3 _dashDirectionXZ = Vector3.forward;
        private float _escapeGraceRemaining;
        private float _escapeSpeedBoostRemaining;
        private float _stickAimHoldTimer;

        /// <summary>玩家根节点变换。</summary>
        public Transform Transform { get; }

        /// <summary>角色控制器组件。</summary>
        public CharacterController CharacterController { get; }

        /// <summary>玩家输入处理器。</summary>
        public PlayerInputHandler InputHandler { get; }

        /// <summary>玩家手枪武器组件。</summary>
        public PistolWeapon Weapon { get; }

        /// <summary>脊柱偏航补偿器。</summary>
        public PlayerSpineAimRig SpineAimRig { get; }

        /// <summary>玩家动画桥接器。</summary>
        public PlayerAnimatorBridge AnimatorBridge { get; }

        /// <summary>移动通道状态机引用。</summary>
        public StateMachine<PlayerLocomotionStateId, PlayerStateContext> LocomotionStateMachine { get; internal set; }

        /// <summary>动作通道状态机引用。</summary>
        public StateMachine<PlayerActionStateId, PlayerStateContext> ActionStateMachine { get; internal set; }

        /// <summary>注入的主摄像机（为空时回退 Camera.main）。</summary>
        public Camera Camera { get; set; }

        /// <summary>当前鼠标在瞄准平面上的世界坐标。</summary>
        public Vector3 AimWorldPoint { get; private set; }

        /// <summary>当前水平瞄准方向（归一化 XZ 向量）。</summary>
        public Vector3 AimDirectionXZ { get; private set; } = Vector3.forward;

        /// <summary>当前水平速度。</summary>
        public Vector3 HorizontalVelocity { get; private set; }

        /// <summary>当前垂直速度。</summary>
        public float VerticalVelocity { get; private set; }

        /// <summary>当前合成速度。</summary>
        public Vector3 Velocity => IsDashing
            ? new Vector3(_dashDirectionXZ.x * _owner.DashSpeed, VerticalVelocity, _dashDirectionXZ.z * _owner.DashSpeed)
            : new Vector3(HorizontalVelocity.x, VerticalVelocity, HorizontalVelocity.z);

        /// <summary>当前帧移动输入。</summary>
        public Vector2 MoveInput => InputHandler != null ? InputHandler.MoveInput : Vector2.zero;

        /// <summary>是否存在有效移动输入。</summary>
        public bool HasMoveInput => MoveInput.sqrMagnitude > MoveInputThresholdSqr;

        /// <summary>当前水平速度是否高于停止阈值。</summary>
        public bool IsHorizontallyMoving => HorizontalVelocity.sqrMagnitude > StopSpeedThresholdSqr;

        /// <summary>是否处于空弹匣自动换弹倒计时中。</summary>
        public bool IsAutoReloadPending { get; private set; }

        /// <summary>自动换弹剩余等待时间（秒）。</summary>
        public float AutoReloadTimer { get; private set; }

        /// <summary>当前是否处于主动冲刺闪避中。</summary>
        public bool IsDashing => _dashRemaining > 0f;

        /// <summary>当前是否处于受击脱困宽限期中。</summary>
        public bool IsInEscapeGrace => _escapeGraceRemaining > 0f;

        /// <summary>当前是否处于受击脱身加速期中。</summary>
        public bool IsEscapeSpeedBoostActive => _escapeSpeedBoostRemaining > 0f;

        /// <summary>冲刺剩余冷却时间（秒）。</summary>
        public float DashCooldownRemaining => _dashCooldownRemaining;

        /// <summary>启动主动冲刺闪避计时与方向。</summary>
        public void StartDash(Vector3 directionXZ, float duration, float cooldown)
        {
            Vector3 flat = new Vector3(directionXZ.x, 0f, directionXZ.z);
            _dashDirectionXZ = flat.sqrMagnitude > MoveInputThresholdSqr ? flat.normalized : Vector3.forward;
            _dashRemaining = Mathf.Max(0f, duration);
            _dashCooldownRemaining = Mathf.Max(0f, cooldown);
        }

        /// <summary>触发受击脱困宽限期与短暂脱身加速。</summary>
        public void TriggerEscapeGrace(float graceDuration, float speedBoostDuration)
        {
            _escapeGraceRemaining = Mathf.Max(_escapeGraceRemaining, Mathf.Max(0f, graceDuration));
            _escapeSpeedBoostRemaining = Mathf.Max(_escapeSpeedBoostRemaining, Mathf.Max(0f, speedBoostDuration));
        }

        /// <summary>推进冲刺、冷却与脱困宽限计时器。</summary>
        public void TickDashAndEscapeTimers(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            if (_dashRemaining > 0f)
            {
                _dashRemaining = Mathf.Max(0f, _dashRemaining - dt);
            }

            if (_dashCooldownRemaining > 0f)
            {
                _dashCooldownRemaining = Mathf.Max(0f, _dashCooldownRemaining - dt);
            }

            if (_escapeGraceRemaining > 0f)
            {
                _escapeGraceRemaining = Mathf.Max(0f, _escapeGraceRemaining - dt);
            }

            if (_escapeSpeedBoostRemaining > 0f)
            {
                _escapeSpeedBoostRemaining = Mathf.Max(0f, _escapeSpeedBoostRemaining - dt);
            }
        }

        /// <summary>立即取消冲刺与脱困宽限（例如角色死亡时）。</summary>
        public void CancelDashAndEscape()
        {
            _dashRemaining = 0f;
            _escapeGraceRemaining = 0f;
            _escapeSpeedBoostRemaining = 0f;
        }

        /// <summary>动画混合参数阻尼时间（实时读取 Inspector 值）。</summary>
        public float AnimDampTime => _owner.AnimDampTime;

        /// <summary>默认受击硬直持续时间（实时读取 Inspector 值）。</summary>
        public float DefaultHitDuration => _owner.HitDuration;

        /// <summary>
        /// 构造玩家状态上下文。
        /// </summary>
        public PlayerStateContext(
            PlayerController owner,
            CharacterController characterController,
            PlayerInputHandler inputHandler,
            PistolWeapon weapon,
            PlayerSpineAimRig spineAimRig,
            PlayerAnimatorBridge animatorBridge)
        {
            _owner = owner;
            Transform = owner.transform;
            CharacterController = characterController;
            InputHandler = inputHandler;
            Weapon = weapon;
            SpineAimRig = spineAimRig;
            AnimatorBridge = animatorBridge;
        }

        /// <summary>切换移动通道状态。</summary>
        public bool ChangeLocomotionState(PlayerLocomotionStateId targetStateId, bool allowReenter = false)
        {
            return LocomotionStateMachine != null && LocomotionStateMachine.ChangeState(targetStateId, allowReenter);
        }

        /// <summary>切换动作通道状态。</summary>
        public bool ChangeActionState(PlayerActionStateId targetStateId, bool allowReenter = false)
        {
            return ActionStateMachine != null && ActionStateMachine.ChangeState(targetStateId, allowReenter);
        }

        /// <summary>
        /// 根据当前朝向初始化瞄准方向与默认瞄准点。
        /// </summary>
        public void InitializeAimPose()
        {
            Vector3 fwd = Vector3.ProjectOnPlane(Transform.forward, Vector3.up);
            AimDirectionXZ = fwd.sqrMagnitude > MoveInputThresholdSqr ? fwd.normalized : Vector3.forward;
            AimWorldPoint = Transform.position + AimDirectionXZ * 5f;
        }

        /// <summary>
        /// 更新瞄准世界点与角色朝向（兼容桌面鼠标射线与移动端右摇杆方向瞄准）。
        /// </summary>
        public void UpdateAim(float dt)
        {
            if (InputHandler == null)
            {
                return;
            }

            if (InputHandler.HasVirtualAimInput)
            {
                Vector3 stickDir = ComputeWorldMoveDirection(InputHandler.VirtualAimInput);
                if (stickDir.sqrMagnitude > MoveInputThresholdSqr)
                {
                    AimDirectionXZ = stickDir.normalized;
                    float mag = Mathf.Clamp01(InputHandler.VirtualAimInput.magnitude);
                    float projDist = Mathf.Lerp(StickAimMinDistance, StickAimMaxDistance, mag);
                    AimWorldPoint = new Vector3(
                        Transform.position.x + AimDirectionXZ.x * projDist,
                        Transform.position.y + _owner.AimPlaneHeightOffset,
                        Transform.position.z + AimDirectionXZ.z * projDist);

                    Quaternion stickRotation = Quaternion.LookRotation(AimDirectionXZ, Vector3.up);
                    Transform.rotation = Quaternion.RotateTowards(Transform.rotation, stickRotation, _owner.TurnSpeed * dt);
                    _stickAimHoldTimer = StickAimHoldDurationAfterRelease;
                }

                return;
            }

            if (InputHandler.IsUsingStickAim || ControlSchemeDetector.IsTouchControlsActive)
            {
                if (_stickAimHoldTimer > 0f)
                {
                    _stickAimHoldTimer = Mathf.Max(0f, _stickAimHoldTimer - dt);
                }
                else if (HasMoveInput)
                {
                    Vector3 moveDir = ComputeWorldMoveDirection(MoveInput);
                    if (moveDir.sqrMagnitude > MoveInputThresholdSqr)
                    {
                        AimDirectionXZ = moveDir.normalized;
                        Quaternion moveRotation = Quaternion.LookRotation(AimDirectionXZ, Vector3.up);
                        Transform.rotation = Quaternion.RotateTowards(Transform.rotation, moveRotation, _owner.TurnSpeed * dt);
                    }
                }

                AimWorldPoint = new Vector3(
                    Transform.position.x + AimDirectionXZ.x * StickAimMinDistance,
                    Transform.position.y + _owner.AimPlaneHeightOffset,
                    Transform.position.z + AimDirectionXZ.z * StickAimMinDistance);
                return;
            }

            Camera cam = Camera != null ? Camera : Camera.main;
            if (cam == null)
            {
                return;
            }

            float aimPlaneY = Transform.position.y + _owner.AimPlaneHeightOffset;
            var aimPlane = new Plane(Vector3.up, new Vector3(0f, aimPlaneY, 0f));
            Ray ray = cam.ScreenPointToRay(InputHandler.PointerScreenPosition);

            if (!aimPlane.Raycast(ray, out float enterDistance))
            {
                return;
            }

            AimWorldPoint = ray.GetPoint(enterDistance);
            Vector3 toAim = AimWorldPoint - Transform.position;
            toAim.y = 0f;

            float minAimDistance = _owner.MinAimDistance;
            if (toAim.sqrMagnitude < minAimDistance * minAimDistance)
            {
                return;
            }

            AimDirectionXZ = toAim.normalized;
            Quaternion targetRotation = Quaternion.LookRotation(AimDirectionXZ, Vector3.up);
            Transform.rotation = Quaternion.RotateTowards(Transform.rotation, targetRotation, _owner.TurnSpeed * dt);
        }

        /// <summary>
        /// 基于相机相对方向执行移动加减速与重力位移。
        /// </summary>
        public void UpdateMovement(float dt)
        {
            Vector3 desiredDirection = ComputeWorldMoveDirection(MoveInput);
            if (IsDashing)
            {
                // 冲刺高速仅作用于当帧位移，不污染持久 HorizontalVelocity，防止冲刺结束出现冰面滑行过冲。
                HorizontalVelocity = HasMoveInput ? desiredDirection * _owner.MoveSpeed : Vector3.zero;
                ApplyGravityAndMove(dt, _dashDirectionXZ * _owner.DashSpeed);
                return;
            }

            float effectiveMoveSpeed = _owner.MoveSpeed * (IsEscapeSpeedBoostActive ? _owner.DamageEscapeSpeedMultiplier : 1f);
            Vector3 targetVelocity = desiredDirection * effectiveMoveSpeed;
            float rate = desiredDirection.sqrMagnitude > MoveInputThresholdSqr ? _owner.Acceleration : _owner.Deceleration;
            HorizontalVelocity = Vector3.MoveTowards(HorizontalVelocity, targetVelocity, rate * dt);

            Vector3 frameVelocity = HorizontalVelocity;
            if (!IsInEscapeGrace)
            {
                frameVelocity = ApplyCrowdSoftDragAndSeparation(frameVelocity, desiredDirection, effectiveMoveSpeed);
            }

            ApplyGravityAndMove(dt, frameVelocity);
        }

        /// <summary>
        /// 在待机期间继续平滑减速至零并保持重力贴地。
        /// </summary>
        public void UpdateIdlePhysics(float dt)
        {
            if (IsDashing)
            {
                HorizontalVelocity = HasMoveInput ? ComputeWorldMoveDirection(MoveInput) * _owner.MoveSpeed : Vector3.zero;
                ApplyGravityAndMove(dt, _dashDirectionXZ * _owner.DashSpeed);
                return;
            }

            if (IsHorizontallyMoving)
            {
                HorizontalVelocity = Vector3.MoveTowards(HorizontalVelocity, Vector3.zero, _owner.Deceleration * dt);
            }
            else
            {
                HorizontalVelocity = Vector3.zero;
            }

            ApplyGravityAndMove(dt);
        }

        /// <summary>
        /// 立即清零水平速度。
        /// </summary>
        public void StopHorizontalVelocity()
        {
            HorizontalVelocity = Vector3.zero;
        }

        /// <summary>
        /// 将当前局部水平速度映射到动画混合树参数。
        /// </summary>
        public void UpdateLocomotionAnimator(float dt)
        {
            if (!HasMoveInput && !IsHorizontallyMoving)
            {
                AnimatorBridge.SetLocomotion(0f, 0f, _owner.AnimDampTime, dt);
                return;
            }

            float moveSpeed = _owner.MoveSpeed;
            float invSpeed = moveSpeed > MoveInputThresholdSqr ? 1f / moveSpeed : 0f;
            Vector3 localVel = Transform.InverseTransformDirection(HorizontalVelocity * invSpeed);
            AnimatorBridge.SetLocomotion(
                Mathf.Clamp(localVel.x, -1f, 1f),
                Mathf.Clamp(localVel.z, -1f, 1f),
                _owner.AnimDampTime,
                dt);
        }

        /// <summary>设置输入采样开关。</summary>
        public void SetInputEnabled(bool enabled)
        {
            if (InputHandler != null)
            {
                InputHandler.InputEnabled = enabled;
            }
        }

        /// <summary>设置脊柱偏航补偿开关。</summary>
        public void SetSpineCompensationEnabled(bool enabled)
        {
            if (SpineAimRig != null)
            {
                SpineAimRig.SetCompensationEnabled(enabled);
            }
        }

        /// <summary>设置下一次进入受击状态时使用的时长覆盖值。</summary>
        public void SetPendingHitDuration(float duration)
        {
            _pendingHitDuration = duration;
            _hasPendingHitDuration = true;
        }

        /// <summary>清除待生效的受击时长覆盖值。</summary>
        public void ClearPendingHitDuration()
        {
            _hasPendingHitDuration = false;
            _pendingHitDuration = 0f;
        }

        /// <summary>读取并消费待生效的受击时长；若无覆盖值则返回默认时长。</summary>
        public float ConsumePendingHitDuration(float defaultDuration)
        {
            if (_hasPendingHitDuration)
            {
                _hasPendingHitDuration = false;
                return _pendingHitDuration;
            }

            return defaultDuration;
        }

        /// <summary>
        /// 若武器允许自动换弹且当前尚未挂起，则启动自动换弹倒计时。
        /// </summary>
        public void ArmAutoReload()
        {
            if (IsAutoReloadPending || Weapon == null || !Weapon.CanAutoReload)
            {
                return;
            }

            IsAutoReloadPending = true;
            AutoReloadTimer = Mathf.Max(0f, Weapon.AutoReloadDelay);
        }

        /// <summary>
        /// 清除待执行的自动换弹状态。
        /// </summary>
        public void ClearAutoReload()
        {
            IsAutoReloadPending = false;
            AutoReloadTimer = 0f;
        }

        /// <summary>
        /// 推进自动换弹倒计时；当计时归零且仍满足条件时清除挂起并返回 true。
        /// </summary>
        public bool TickAutoReload(float deltaTime)
        {
            if (!IsAutoReloadPending)
            {
                return false;
            }

            if (Weapon == null || !Weapon.CanAutoReload)
            {
                ClearAutoReload();
                return false;
            }

            AutoReloadTimer -= deltaTime;
            if (AutoReloadTimer <= 0f)
            {
                ClearAutoReload();
                return true;
            }

            return false;
        }

        private void ApplyGravityAndMove(float dt)
        {
            ApplyGravityAndMove(dt, HorizontalVelocity);
        }

        private void ApplyGravityAndMove(float dt, Vector3 horizontalVelocity)
        {
            if (CharacterController == null)
            {
                return;
            }

            if (CharacterController.isGrounded && VerticalVelocity < 0f)
            {
                VerticalVelocity = _owner.GroundedGravity;
            }
            else
            {
                VerticalVelocity += _owner.Gravity * dt;
            }

            Vector3 motion = new Vector3(horizontalVelocity.x, VerticalVelocity, horizontalVelocity.z) * dt;
            CharacterController.Move(motion);
        }

        internal Vector3 ComputeWorldMoveDirection(Vector2 moveInput)
        {
            if (moveInput.sqrMagnitude < MoveInputThresholdSqr)
            {
                return Vector3.zero;
            }

            Camera cam = Camera != null ? Camera : Camera.main;
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;

            if (cam != null)
            {
                Vector3 camFwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                Vector3 camRight = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up);
                if (camFwd.sqrMagnitude > MoveInputThresholdSqr) forward = camFwd.normalized;
                if (camRight.sqrMagnitude > MoveInputThresholdSqr) right = camRight.normalized;
            }

            Vector3 dir = forward * moveInput.y + right * moveInput.x;
            if (dir.sqrMagnitude > 1f)
            {
                dir.Normalize();
            }

            return dir;
        }

        private Vector3 ApplyCrowdSoftDragAndSeparation(Vector3 baseHorizontalVelocity, Vector3 desiredDirection, float moveSpeed)
        {
            if (moveSpeed <= 0.0001f)
            {
                return baseHorizontalVelocity;
            }

            Vector3 playerPos = Transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(
                playerPos + Vector3.up * 0.9f,
                CrowdQueryRadius,
                _crowdOverlapBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            if (hitCount <= 0)
            {
                return baseHorizontalVelocity;
            }

            int seenCount = 0;
            Vector3 separationAccum = Vector3.zero;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _crowdOverlapBuffer[i];
                if (col == null || col.isTrigger || col.transform.IsChildOf(Transform))
                {
                    continue;
                }

                ZombieController zombie = col.GetComponentInParent<ZombieController>();
                if (zombie == null || !zombie.IsAlive)
                {
                    continue;
                }

                bool alreadySeen = false;
                for (int j = 0; j < seenCount; j++)
                {
                    if (_crowdSeenZombies[j] == zombie)
                    {
                        alreadySeen = true;
                        break;
                    }
                }

                if (alreadySeen)
                {
                    continue;
                }

                if (seenCount < _crowdSeenZombies.Length)
                {
                    _crowdSeenZombies[seenCount++] = zombie;
                }

                float softRadius = zombie.IsBossInstance
                    ? BossSoftRadius
                    : (zombie.IsEliteInstance ? EliteSoftRadius : NormalSoftRadius);

                Vector3 away = playerPos - zombie.transform.position;
                away.y = 0f;
                float dist = away.magnitude;
                if (dist >= softRadius)
                {
                    continue;
                }

                Vector3 awayDir = dist > 0.001f
                    ? (away / dist)
                    : (desiredDirection.sqrMagnitude > MoveInputThresholdSqr ? desiredDirection.normalized : Vector3.forward);

                float overlap = Mathf.Clamp01((softRadius - dist) / softRadius);
                separationAccum += awayDir * overlap;
            }

            for (int j = 0; j < seenCount; j++)
            {
                _crowdSeenZombies[j] = null;
            }

            if (separationAccum.sqrMagnitude <= 0.0001f)
            {
                return baseHorizontalVelocity;
            }

            float maxPush = moveSpeed * MaxCrowdDragRatio;
            Vector3 separation = separationAccum * maxPush;
            if (separation.sqrMagnitude > maxPush * maxPush)
            {
                separation = separation.normalized * maxPush;
            }

            // 剔除超过 30% 的反向阻滞分量（起步阶段亦不超过当前同向速度的 30%），
            // 保证有移动输入时起步不被倒推且稳态沿输入方向净速度永远 >= 70% 移速。
            if (desiredDirection.sqrMagnitude > MoveInputThresholdSqr)
            {
                Vector3 dirNorm = desiredDirection.normalized;
                float baseAlong = Vector3.Dot(baseHorizontalVelocity, dirNorm);
                float sepAlong = Vector3.Dot(separation, dirNorm);
                float allowedOpposing = Mathf.Min(maxPush, Mathf.Max(0f, baseAlong * MaxCrowdDragRatio));
                if (sepAlong < -allowedOpposing)
                {
                    separation += dirNorm * (-allowedOpposing - sepAlong);
                }
            }

            return baseHorizontalVelocity + separation;
        }
    }
}
