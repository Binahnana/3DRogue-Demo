using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家输入采样处理器（基于新版 InputSystem 的项目级 InputSystem.actions）。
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
        /// 当前帧是否刚刚按下冲刺闪避键（Space / Left Shift）。
        /// </summary>
        public bool DashPressedThisFrame { get; private set; }

        private void OnEnable()
        {
            ResolveActions();
            if (_playerMap != null && !_playerMap.enabled)
            {
                _playerMap.Enable();
            }
        }

        private void OnDisable()
        {
            // 不全局禁用共享的 InputSystem.actions / Player Map，仅清理自身采样状态。
            ClearInputState();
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

            MoveInput = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;

            if (_aimPositionAction != null)
            {
                PointerScreenPosition = _aimPositionAction.ReadValue<Vector2>();
            }
            else if (Mouse.current != null)
            {
                PointerScreenPosition = Mouse.current.position.ReadValue();
            }
            else
            {
                PointerScreenPosition = Vector2.zero;
            }

            if (_attackAction != null)
            {
                IsFireHeld = _attackAction.IsPressed();
                FirePressedThisFrame = _attackAction.WasPressedThisFrame();
            }
            else if (Mouse.current != null)
            {
                IsFireHeld = Mouse.current.leftButton.isPressed;
                FirePressedThisFrame = Mouse.current.leftButton.wasPressedThisFrame;
            }
            else
            {
                IsFireHeld = false;
                FirePressedThisFrame = false;
            }

            if (_reloadAction != null)
            {
                ReloadPressedThisFrame = _reloadAction.WasPressedThisFrame();
            }
            else if (Keyboard.current != null)
            {
                ReloadPressedThisFrame = Keyboard.current.rKey.wasPressedThisFrame;
            }
            else
            {
                ReloadPressedThisFrame = false;
            }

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

            DashPressedThisFrame = dashPressed;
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
            MoveInput = Vector2.zero;
            IsFireHeld = false;
            FirePressedThisFrame = false;
            ReloadPressedThisFrame = false;
            DashPressedThisFrame = false;
        }
    }
}
