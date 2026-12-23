using Game.HotUpdate.FSM;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 俯视角玩家主控制器：装配并驱动移动/动作双通道并行状态机，对外保持统一的查询与控制接口。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        [Header("组件引用")]
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private Animator _animator;
        [SerializeField] private PlayerInputHandler _inputHandler;
        [SerializeField] private PistolWeapon _weapon;
        [SerializeField] private PlayerSpineAimRig _spineAimRig;

        [Header("移动与转向参数")]
        [SerializeField] private float _moveSpeed = 5.5f;
        [SerializeField] private float _acceleration = 24f;
        [SerializeField] private float _deceleration = 20f;
        [SerializeField] private float _gravity = -20f;
        [SerializeField] private float _groundedGravity = -2f;
        [SerializeField] private float _turnSpeed = 900f;
        [SerializeField] private float _animDampTime = 0.08f;
        [SerializeField] private float _minAimDistance = 0.35f;
        [SerializeField] private float _aimPlaneHeightOffset = 1.66f;

        [Header("状态参数")]
        [SerializeField] private float _hitDuration = 0.333f;

        private Camera _camera;
        private PlayerAnimatorBridge _animatorBridge;
        private PlayerStateContext _context;
        private StateMachine<PlayerLocomotionStateId, PlayerStateContext> _locomotionStateMachine;
        private StateMachine<PlayerActionStateId, PlayerStateContext> _actionStateMachine;

        /// <summary>角色是否处于死亡状态。</summary>
        public bool IsDead => _locomotionStateMachine != null && _locomotionStateMachine.CurrentStateId == PlayerLocomotionStateId.Dead;

        /// <summary>当前鼠标在瞄准平面上的世界坐标。</summary>
        public Vector3 AimWorldPoint => _context != null ? _context.AimWorldPoint : transform.position + Vector3.forward * 5f;

        /// <summary>当前水平瞄准方向（归一化 XZ 向量）。</summary>
        public Vector3 AimDirectionXZ => _context != null ? _context.AimDirectionXZ : Vector3.forward;

        /// <summary>当前合成速度。</summary>
        public Vector3 Velocity => _context != null ? _context.Velocity : Vector3.zero;

        /// <summary>当前移动通道状态标识。</summary>
        public PlayerLocomotionStateId CurrentLocomotionState =>
            _locomotionStateMachine != null ? _locomotionStateMachine.CurrentStateId : PlayerLocomotionStateId.Idle;

        /// <summary>当前动作通道状态标识。</summary>
        public PlayerActionStateId CurrentActionState =>
            _actionStateMachine != null ? _actionStateMachine.CurrentStateId : PlayerActionStateId.Aim;

        /// <summary>移动通道有限状态机。</summary>
        public StateMachine<PlayerLocomotionStateId, PlayerStateContext> LocomotionStateMachine => _locomotionStateMachine;

        /// <summary>动作通道有限状态机。</summary>
        public StateMachine<PlayerActionStateId, PlayerStateContext> ActionStateMachine => _actionStateMachine;

        /// <summary>移动通道状态变化事件。</summary>
        public event StateMachine<PlayerLocomotionStateId, PlayerStateContext>.StateChangedHandler OnLocomotionStateChanged;

        /// <summary>动作通道状态变化事件。</summary>
        public event StateMachine<PlayerActionStateId, PlayerStateContext>.StateChangedHandler OnActionStateChanged;

        internal float MoveSpeed => _moveSpeed;
        internal float Acceleration => _acceleration;
        internal float Deceleration => _deceleration;
        internal float Gravity => _gravity;
        internal float GroundedGravity => _groundedGravity;
        internal float TurnSpeed => _turnSpeed;
        internal float AnimDampTime => _animDampTime;
        internal float MinAimDistance => _minAimDistance;
        internal float AimPlaneHeightOffset => _aimPlaneHeightOffset;
        internal float HitDuration => _hitDuration;

        /// <summary>当前水平移动速度（供升级系统读取快照）。</summary>
        public float CurrentMoveSpeed => _moveSpeed;

        /// <summary>动态设置水平移动速度（供肉鸽升级系统调用）。</summary>
        public void SetMoveSpeed(float speed)
        {
            _moveSpeed = Mathf.Max(0.1f, speed);
        }

        /// <summary>动态设置受击硬直时长（供肉鸽升级系统调用）。</summary>
        public void SetHitDuration(float duration)
        {
            _hitDuration = Mathf.Max(0f, duration);
        }

        private void Awake()
        {
            if (_characterController == null) _characterController = GetComponent<CharacterController>();
            if (_animator == null) _animator = GetComponent<Animator>();
            if (_inputHandler == null) _inputHandler = GetComponent<PlayerInputHandler>();
            if (_weapon == null) _weapon = GetComponent<PistolWeapon>();
            if (_spineAimRig == null) _spineAimRig = GetComponent<PlayerSpineAimRig>();

            _animatorBridge = new PlayerAnimatorBridge(_animator);
            _context = new PlayerStateContext(this, _characterController, _inputHandler, _weapon, _spineAimRig, _animatorBridge)
            {
                Camera = _camera
            };

            _locomotionStateMachine = new StateMachine<PlayerLocomotionStateId, PlayerStateContext>(_context, static id => (int)id, 4);
            _locomotionStateMachine
                .AddState(new PlayerIdleState())
                .AddState(new PlayerMoveState())
                .AddState(new PlayerLocomotionDeadState());

            _actionStateMachine = new StateMachine<PlayerActionStateId, PlayerStateContext>(_context, static id => (int)id, 6);
            _actionStateMachine
                .AddState(new PlayerAimState())
                .AddState(new PlayerShootState())
                .AddState(new PlayerReloadState())
                .AddState(new PlayerHitState())
                .AddState(new PlayerActionDeadState());

            _context.LocomotionStateMachine = _locomotionStateMachine;
            _context.ActionStateMachine = _actionStateMachine;

            _locomotionStateMachine.OnStateChanged += HandleLocomotionStateChanged;
            _actionStateMachine.OnStateChanged += HandleActionStateChanged;

            _context.InitializeAimPose();
            _locomotionStateMachine.Start(PlayerLocomotionStateId.Idle);
            _actionStateMachine.Start(PlayerActionStateId.Aim);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _locomotionStateMachine?.Update(dt);
            _actionStateMachine?.Update(dt);
        }

        private void FixedUpdate()
        {
            float fdt = Time.fixedDeltaTime;
            _locomotionStateMachine?.FixedUpdate(fdt);
            _actionStateMachine?.FixedUpdate(fdt);
        }

        private void OnDestroy()
        {
            if (_locomotionStateMachine != null)
            {
                _locomotionStateMachine.OnStateChanged -= HandleLocomotionStateChanged;
                _locomotionStateMachine.Stop(notifyExit: false);
            }

            if (_actionStateMachine != null)
            {
                _actionStateMachine.OnStateChanged -= HandleActionStateChanged;
                _actionStateMachine.Stop(notifyExit: false);
            }
        }

        /// <summary>
        /// 注入主摄像机引用（未注入时自动回退到 Camera.main）。
        /// </summary>
        public void SetCamera(Camera cam)
        {
            _camera = cam;
            if (_context != null)
            {
                _context.Camera = cam;
            }
        }

        /// <summary>
        /// 切换角色死亡/存活状态（供里程碑 3 生命系统调用）。
        /// </summary>
        public void SetDead(bool isDead)
        {
            if (IsDead == isDead)
            {
                return;
            }

            if (isDead)
            {
                _locomotionStateMachine?.ChangeState(PlayerLocomotionStateId.Dead);
                _actionStateMachine?.ChangeState(PlayerActionStateId.Dead);
            }
            else
            {
                _locomotionStateMachine?.ChangeState(PlayerLocomotionStateId.Idle);
                _actionStateMachine?.ChangeState(PlayerActionStateId.Aim);
            }
        }

        private bool _reloadInterruptImmune;

        /// <summary>换弹期间是否免疫受击打断（坚定装填）。</summary>
        public bool ReloadInterruptImmune => _reloadInterruptImmune;

        /// <summary>设置换弹期间是否免疫受击打断（供肉鸽升级系统调用）。</summary>
        public void SetReloadInterruptImmune(bool immune)
        {
            _reloadInterruptImmune = immune;
        }

        /// <summary>
        /// 触发受击硬直动作状态（死亡状态下忽略；开启坚定装填时换弹期间不打断换弹）。
        /// </summary>
        /// <param name="durationOverride">可选的受击时长覆盖值（秒）。</param>
        public void TriggerHit(float? durationOverride = null)
        {
            if (IsDead || _actionStateMachine == null)
            {
                return;
            }

            if (_reloadInterruptImmune && CurrentActionState == PlayerActionStateId.Reload)
            {
                return;
            }

            if (durationOverride.HasValue && _context != null)
            {
                _context.SetPendingHitDuration(durationOverride.Value);
            }

            _actionStateMachine.ChangeState(PlayerActionStateId.Hit, allowReenter: true);
        }

        private void HandleLocomotionStateChanged(PlayerLocomotionStateId previousState, PlayerLocomotionStateId currentState)
        {
            OnLocomotionStateChanged?.Invoke(previousState, currentState);
        }

        private void HandleActionStateChanged(PlayerActionStateId previousState, PlayerActionStateId currentState)
        {
            OnActionStateChanged?.Invoke(previousState, currentState);
        }
    }
}
