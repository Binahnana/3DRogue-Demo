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

        [Header("冲刺闪避与受击脱困参数")]
        [SerializeField, Min(1f)] private float _dashSpeed = 15.5f;
        [SerializeField, Min(0.05f)] private float _dashDuration = 0.22f;
        [SerializeField, Min(0f)] private float _dashCooldown = 3.2f;
        [SerializeField, Min(0f)] private float _dashInvulnerabilityDuration = 0.28f;
        [SerializeField, Min(0f)] private float _dashPushRadius = 2.0f;
        [SerializeField, Min(0f)] private float _dashPushSpeed = 8.0f;
        [SerializeField, Min(0f)] private float _damageEscapeGraceDuration = 0.80f;
        [SerializeField, Min(0f)] private float _damageEscapeSpeedBoostDuration = 0.55f;
        [SerializeField, Min(1f)] private float _damageEscapeSpeedMultiplier = 1.18f;
        [SerializeField, Min(0f)] private float _damagePushRadius = 2.25f;
        [SerializeField, Min(0f)] private float _damagePushSpeed = 6.2f;

        private readonly Collider[] _pushOverlapBuffer = new Collider[24];
        private readonly ZombieController[] _pushSeenZombies = new ZombieController[16];

        private Camera _camera;
        private PlayerHealth _playerHealth;
        private PlayerAnimatorBridge _animatorBridge;
        private PlayerStateContext _context;
        private StateMachine<PlayerLocomotionStateId, PlayerStateContext> _locomotionStateMachine;
        private StateMachine<PlayerActionStateId, PlayerStateContext> _actionStateMachine;

        /// <summary>玩家触发冲刺闪避回调委托（HybridCLR 安全）。</summary>
        public delegate void PlayerDashHandler(Vector3 dashDirection);

        /// <summary>玩家成功触发冲刺闪避时派发。</summary>
        public event PlayerDashHandler OnDashed;

        /// <summary>角色是否处于死亡状态。</summary>
        public bool IsDead => _locomotionStateMachine != null && _locomotionStateMachine.CurrentStateId == PlayerLocomotionStateId.Dead;

        /// <summary>当前是否处于主动冲刺闪避中。</summary>
        public bool IsDashing => _context != null && _context.IsDashing;

        /// <summary>当前是否处于受击脱困宽限期中。</summary>
        public bool IsInEscapeGrace => _context != null && _context.IsInEscapeGrace;

        /// <summary>冲刺剩余冷却时间（秒）。</summary>
        public float DashCooldownRemaining => _context != null ? _context.DashCooldownRemaining : 0f;

        /// <summary>冲刺总冷却时长（秒）。</summary>
        public float DashCooldownDuration => _dashCooldown;

        /// <summary>冲刺就绪归一化进度（0~1，1 表示就绪）。</summary>
        public float DashReadyNormalized => _dashCooldown <= 0.0001f ? 1f : Mathf.Clamp01(1f - DashCooldownRemaining / _dashCooldown);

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
        internal float DashSpeed => _dashSpeed;
        internal float DamageEscapeSpeedMultiplier => _damageEscapeSpeedMultiplier;

        /// <summary>当前水平移动速度（供升级系统读取快照）。</summary>
        public float CurrentMoveSpeed => _moveSpeed;

        /// <summary>动态设置水平移动速度（供肉鸽升级系统调用）。</summary>
        public void SetMoveSpeed(float speed)
        {
            _moveSpeed = Mathf.Max(0.1f, speed);
        }

        /// <summary>动态设置主动冲刺冷却时长（供肉鸽升级系统调用）。</summary>
        public void SetDashCooldown(float cooldown)
        {
            _dashCooldown = Mathf.Max(0.2f, cooldown);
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
            _playerHealth = GetComponent<PlayerHealth>();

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

            if (GetComponent<PlayerVisibilityIndicator>() == null)
            {
                gameObject.AddComponent<PlayerVisibilityIndicator>();
            }

            if (GetComponent<PlayerVisionLight>() == null)
            {
                gameObject.AddComponent<PlayerVisionLight>();
            }
        }

        private void OnEnable()
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            CharacterCollisionFilter.RegisterPlayer(_characterController);
        }

        private void OnDisable()
        {
            CharacterCollisionFilter.UnregisterPlayer(_characterController);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _context?.TickDashAndEscapeTimers(dt);

            if (!IsDead && _inputHandler != null && _inputHandler.DashPressedThisFrame)
            {
                TryTriggerDash();
            }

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
            CharacterCollisionFilter.UnregisterPlayer(_characterController);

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
                _context?.CancelDashAndEscape();
                _locomotionStateMachine?.ChangeState(PlayerLocomotionStateId.Dead);
                _actionStateMachine?.ChangeState(PlayerActionStateId.Dead);
            }
            else
            {
                _locomotionStateMachine?.ChangeState(PlayerLocomotionStateId.Idle);
                _actionStateMachine?.ChangeState(PlayerActionStateId.Aim);
            }
        }

        /// <summary>
        /// 尝试触发主动冲刺闪避：短暂无敌帧、高速穿怪位移并轻度推开贴身非 Boss 僵尸。
        /// </summary>
        public bool TryTriggerDash(Vector3? directionOverride = null)
        {
            if (IsDead || _context == null || _context.IsDashing || _context.DashCooldownRemaining > 0.0001f)
            {
                return false;
            }

            Vector3 dashDir = ResolveDashDirection(directionOverride);
            _context.StartDash(dashDir, _dashDuration, _dashCooldown);

            if (_playerHealth == null)
            {
                _playerHealth = GetComponent<PlayerHealth>();
            }

            if (_playerHealth != null && _dashInvulnerabilityDuration > 0f)
            {
                _playerHealth.GrantTemporaryInvulnerability(_dashInvulnerabilityDuration);
            }

            PushNearbyNonBossZombies(_dashPushRadius, _dashPushSpeed, decay: 16f);
            OnDashed?.Invoke(dashDir);
            return true;
        }

        /// <summary>
        /// 通知玩家刚刚受到真实伤害：进入短暂脱困宽限期、赋予脱身移速加成并轻度推开贴身非 Boss 僵尸。
        /// </summary>
        public void NotifyDamagedEscapeGrace(float? graceDurationOverride = null)
        {
            if (IsDead || _context == null)
            {
                return;
            }

            float graceDuration = Mathf.Max(0f, graceDurationOverride ?? _damageEscapeGraceDuration);
            _context.TriggerEscapeGrace(graceDuration, _damageEscapeSpeedBoostDuration);
            PushNearbyNonBossZombies(_damagePushRadius, _damagePushSpeed, decay: 16f);
        }

        private Vector3 ResolveDashDirection(Vector3? directionOverride)
        {
            if (directionOverride.HasValue)
            {
                Vector3 overrideFlat = new Vector3(directionOverride.Value.x, 0f, directionOverride.Value.z);
                if (overrideFlat.sqrMagnitude > 0.0001f)
                {
                    return overrideFlat.normalized;
                }
            }

            Vector3 moveDir = _context.ComputeWorldMoveDirection(_context.MoveInput);
            if (moveDir.sqrMagnitude > 0.0001f)
            {
                return moveDir.normalized;
            }

            Vector3 aimFlat = new Vector3(AimDirectionXZ.x, 0f, AimDirectionXZ.z);
            if (aimFlat.sqrMagnitude > 0.0001f)
            {
                return aimFlat.normalized;
            }

            Vector3 fwdFlat = new Vector3(transform.forward.x, 0f, transform.forward.z);
            return fwdFlat.sqrMagnitude > 0.0001f ? fwdFlat.normalized : Vector3.forward;
        }

        private void PushNearbyNonBossZombies(float radius, float pushSpeed, float decay)
        {
            if (radius <= 0f || pushSpeed <= 0f)
            {
                return;
            }

            Vector3 origin = transform.position;
            int hitCount = Physics.OverlapSphereNonAlloc(
                origin + Vector3.up * 0.9f,
                radius,
                _pushOverlapBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int seenCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _pushOverlapBuffer[i];
                if (col == null || col.isTrigger || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                ZombieController zombie = col.GetComponentInParent<ZombieController>();
                if (zombie == null || !zombie.IsAlive || zombie.IsBossInstance)
                {
                    continue;
                }

                bool alreadySeen = false;
                for (int j = 0; j < seenCount; j++)
                {
                    if (_pushSeenZombies[j] == zombie)
                    {
                        alreadySeen = true;
                        break;
                    }
                }

                if (alreadySeen)
                {
                    continue;
                }

                if (seenCount < _pushSeenZombies.Length)
                {
                    _pushSeenZombies[seenCount++] = zombie;
                }

                Vector3 away = zombie.transform.position - origin;
                away.y = 0f;
                Vector3 pushDir = away.sqrMagnitude > 0.0001f
                    ? away.normalized
                    : (AimDirectionXZ.sqrMagnitude > 0.0001f ? AimDirectionXZ.normalized : Vector3.forward);

                zombie.ApplyExternalPush(pushDir, pushSpeed, decay, ignoreBoss: true);
            }

            for (int j = 0; j < seenCount; j++)
            {
                _pushSeenZombies[j] = null;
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
