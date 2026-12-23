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

        private readonly PlayerController _owner;
        private float _pendingHitDuration;
        private bool _hasPendingHitDuration;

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
        public Vector3 Velocity => new Vector3(HorizontalVelocity.x, VerticalVelocity, HorizontalVelocity.z);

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
        /// 更新鼠标瞄准世界点与角色朝向。
        /// </summary>
        public void UpdateAim(float dt)
        {
            Camera cam = Camera != null ? Camera : Camera.main;
            if (cam == null || InputHandler == null)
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
            Vector3 targetVelocity = desiredDirection * _owner.MoveSpeed;
            float rate = desiredDirection.sqrMagnitude > MoveInputThresholdSqr ? _owner.Acceleration : _owner.Deceleration;
            HorizontalVelocity = Vector3.MoveTowards(HorizontalVelocity, targetVelocity, rate * dt);

            ApplyGravityAndMove(dt);
        }

        /// <summary>
        /// 在待机期间继续平滑减速至零并保持重力贴地。
        /// </summary>
        public void UpdateIdlePhysics(float dt)
        {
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

            Vector3 motion = new Vector3(HorizontalVelocity.x, VerticalVelocity, HorizontalVelocity.z) * dt;
            CharacterController.Move(motion);
        }

        private Vector3 ComputeWorldMoveDirection(Vector2 moveInput)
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
    }
}
