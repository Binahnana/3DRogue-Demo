using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家输入采样处理器（基于新版 InputSystem 的项目级 InputSystem.actions，兼容 PC 键鼠与移动端虚拟双摇杆）。
    /// </summary>
    public sealed class PlayerInputHandler : MonoBehaviour
    {
        private const string PlayerMapName = "Player";
        private const string MoveActionName = "Move";
        private const string AttackActionName = "Attack";
        private const string ReloadActionName = "Reload";
        private const string AimPositionActionName = "AimPosition";
        private const string JumpActionName = "Jump";
        private const string SprintActionName = "Sprint";

        [SerializeField] private bool _inputEnabled = true;

        private InputActionAsset _actionAsset;
        private InputActionMap _playerMap;
        private InputAction _moveAction;
        private InputAction _attackAction;
        private InputAction _reloadAction;
        private InputAction _aimPositionAction;
        private InputAction _jumpAction;
        private InputAction _sprintAction;

        private bool _virtualDashQueued;
        private bool _virtualReloadQueued;
        private bool _wasVirtualFireHeld;

        /// <summary>
        /// 是否允许响应玩家输入。
        /// </summary>
        public bool InputEnabled
        {
            get => _inputEnabled;
            set
            {
                if (_inputEnabled == value)
                {
                    return;
                }

                _inputEnabled = value;
                if (!_inputEnabled)
                {
                    ClearInputState();
                }
            }
        }

        /// <summary>
        /// 当前帧平面移动输入向量。
        /// </summary>
        public Vector2 MoveInput { get; private set; }

        /// <summary>
        /// 当前帧指针屏幕坐标（像素）。
        /// </summary>
        public Vector2 PointerScreenPosition { get; private set; }

        /// <summary>
        /// 当前帧开火键是否按住。
        /// </summary>
        public bool IsFireHeld { get; private set; }

        /// <summary>
        /// 当前帧是否刚刚按下开火键。
        /// </summary>
        public bool FirePressedThisFrame { get; private set; }

        /// <summary>
        /// 当前帧是否刚刚按下换弹键。
        /// </summary>
        public bool ReloadPressedThisFrame { get; private set; }

        /// <summary>
        /// 当前帧是否刚刚按下冲刺闪避键（Space / Left Shift 或触屏冲刺按钮）。
        /// </summary>
        public bool DashPressedThisFrame { get; private set; }

        /// <summary>当前虚拟左摇杆移动输入（已限幅至长度 <= 1）。</summary>
        public Vector2 VirtualMoveInput { get; private set; }

        /// <summary>当前虚拟右摇杆瞄准方向（已限幅至长度 <= 1）。</summary>
        public Vector2 VirtualAimInput { get; private set; }

        /// <summary>当前是否处于虚拟右摇杆有效瞄准输入中。</summary>
        public bool HasVirtualAimInput { get; private set; }

        /// <summary>当前虚拟右摇杆是否越过开火阈值持续射击。</summary>
        public bool IsVirtualFireHeld { get; private set; }

        /// <summary>当前是否使用摇杆方向瞄准（而非屏幕鼠标射线）。</summary>
        public bool IsUsingStickAim { get; private set; }

        /// <summary>设置虚拟左摇杆移动输入。</summary>
        public void SetVirtualMoveInput(Vector2 move)
        {
            VirtualMoveInput = move.sqrMagnitude > 1f ? move.normalized : move;
        }

        /// <summary>设置虚拟右摇杆瞄准方向与开火状态。</summary>
        public void SetVirtualAimInput(Vector2 aimDirection, bool isFiring)
        {
            if (aimDirection.sqrMagnitude > 0.0001f)
            {
                VirtualAimInput = aimDirection.sqrMagnitude > 1f ? aimDirection.normalized : aimDirection;
                HasVirtualAimInput = true;
                IsUsingStickAim = true;
            }
            else
            {
                VirtualAimInput = Vector2.zero;
                HasVirtualAimInput = false;
            }

            IsVirtualFireHeld = isFiring;
        }

        /// <summary>触发一次单帧虚拟冲刺请求。</summary>
        public void TriggerVirtualDash()
        {
            if (!_inputEnabled)
            {
                return;
            }

            _virtualDashQueued = true;
        }

        /// <summary>触发一次单帧虚拟换弹请求。</summary>
        public void TriggerVirtualReload()
        {
            if (!_inputEnabled)
            {
                return;
            }

            _virtualReloadQueued = true;
        }

        /// <summary>清空全部虚拟双摇杆与待消费按钮脉冲。</summary>
        public void ClearVirtualInputs()
        {
            VirtualMoveInput = Vector2.zero;
            VirtualAimInput = Vector2.zero;
            HasVirtualAimInput = false;
            IsVirtualFireHeld = false;
            _wasVirtualFireHeld = false;
            _virtualDashQueued = false;
            _virtualReloadQueued = false;
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
            IsUsingStickAim = ControlSchemeDetector.IsTouchControlsActive;

            ResolveActions();
            if (_playerMap != null && !_playerMap.enabled)
            {
                _playerMap.Enable();
            }
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            // 不全局禁用共享的 InputSystem.actions / Player Map，仅清理自身采样状态。
            ClearInputState();
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            IsUsingStickAim = isTouchActive;
            if (!isTouchActive)
            {
                ClearVirtualInputs();
            }
        }

        private void Update()
        {
            if (!_inputEnabled)
            {
                ClearInputState();
                return;
            }

            if (_actionAsset != InputSystem.actions || _playerMap == null)
            {
                ResolveActions();
                if (_playerMap != null && !_playerMap.enabled)
                {
                    _playerMap.Enable();
                }
            }

            bool touchModeActive = ControlSchemeDetector.IsTouchControlsActive;

            Vector2 physicalMove = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
            if (VirtualMoveInput.sqrMagnitude > 0.0001f)
            {
                MoveInput = Vector2.ClampMagnitude(physicalMove + VirtualMoveInput, 1f);
            }
            else
            {
                MoveInput = physicalMove;
            }

            Mouse mouse = Mouse.current;
            if (touchModeActive)
            {
                // 触控模式（含 PC 触控预览）全程保持摇杆/移动朝向瞄准并屏蔽鼠标左键误开火。
                IsUsingStickAim = true;
            }
            else
            {
                if (!HasVirtualAimInput)
                {
                    IsUsingStickAim = false;
                }

                if (_aimPositionAction != null)
                {
                    PointerScreenPosition = _aimPositionAction.ReadValue<Vector2>();
                }
                else if (mouse != null)
                {
                    PointerScreenPosition = mouse.position.ReadValue();
                }
                else
                {
                    PointerScreenPosition = Vector2.zero;
                }
            }

            bool physicalFireHeld = false;
            bool physicalFirePressed = false;
            bool ignorePhysicalFire = touchModeActive;

            if (!ignorePhysicalFire)
            {
                if (_attackAction != null)
                {
                    physicalFireHeld = _attackAction.IsPressed();
                    physicalFirePressed = _attackAction.WasPressedThisFrame();
                }
                else if (mouse != null)
                {
                    physicalFireHeld = mouse.leftButton.isPressed;
                    physicalFirePressed = mouse.leftButton.wasPressedThisFrame;
                }
            }

            bool virtualFirePressed = IsVirtualFireHeld && !_wasVirtualFireHeld;
            _wasVirtualFireHeld = IsVirtualFireHeld;

            IsFireHeld = physicalFireHeld || IsVirtualFireHeld;
            FirePressedThisFrame = physicalFirePressed || virtualFirePressed;

            bool physicalReload = false;
            if (_reloadAction != null)
            {
                physicalReload = _reloadAction.WasPressedThisFrame();
            }
            else if (Keyboard.current != null)
            {
                physicalReload = Keyboard.current.rKey.wasPressedThisFrame;
            }

            ReloadPressedThisFrame = physicalReload || _virtualReloadQueued;
            _virtualReloadQueued = false;

            bool dashPressed = false;
            if (_jumpAction != null && _jumpAction.WasPressedThisFrame())
            {
                dashPressed = true;
            }

            if (_sprintAction != null && _sprintAction.WasPressedThisFrame())
            {
                dashPressed = true;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.leftShiftKey.wasPressedThisFrame))
            {
                dashPressed = true;
            }

            DashPressedThisFrame = dashPressed || _virtualDashQueued;
            _virtualDashQueued = false;
        }

        private void ResolveActions()
        {
            _actionAsset = InputSystem.actions;
            if (_actionAsset == null)
            {
                _playerMap = null;
                _moveAction = null;
                _attackAction = null;
                _reloadAction = null;
                _aimPositionAction = null;
                _jumpAction = null;
                _sprintAction = null;
                return;
            }

            _playerMap = _actionAsset.FindActionMap(PlayerMapName, false);
            if (_playerMap == null)
            {
                _moveAction = null;
                _attackAction = null;
                _reloadAction = null;
                _aimPositionAction = null;
                _jumpAction = null;
                _sprintAction = null;
                return;
            }

            _moveAction = _playerMap.FindAction(MoveActionName, false);
            _attackAction = _playerMap.FindAction(AttackActionName, false);
            _reloadAction = _playerMap.FindAction(ReloadActionName, false);
            _aimPositionAction = _playerMap.FindAction(AimPositionActionName, false);
            _jumpAction = _playerMap.FindAction(JumpActionName, false);
            _sprintAction = _playerMap.FindAction(SprintActionName, false);
        }

        private void ClearInputState()
        {
            ClearVirtualInputs();
            IsUsingStickAim = ControlSchemeDetector.IsTouchControlsActive;
            MoveInput = Vector2.zero;
            IsFireHeld = false;
            FirePressedThisFrame = false;
            ReloadPressedThisFrame = false;
            DashPressedThisFrame = false;
        }
    }
}
