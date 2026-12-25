using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 移动端双摇杆 + 冲刺/换弹触控叠加层总控：
    /// 负责 SafeArea 适配、显隐守卫、失焦/暂停复位及将虚拟输入同步到 PlayerInputHandler。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TouchControlsController : MonoBehaviour
    {
        private const float AutoFindInterval = 0.5f;

        private Canvas _overlayCanvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _safeAreaRect;
        private VirtualJoystickView _moveJoystick;
        private VirtualJoystickView _aimFireJoystick;
        private TouchActionButtonView _dashButton;
        private TouchActionButtonView _reloadButton;

        private PlayerController _playerController;
        private PlayerInputHandler _inputHandler;
        private PistolWeapon _weapon;

        private bool _isVisible;
        private bool _hasFocus = true;
        private float _nextFindTime;
        private int _lastScreenWidth = -1;
        private int _lastScreenHeight = -1;
        private Rect _lastSafeArea;

        // 文本缓存避免每帧 GC
        private int _lastDashState = -1;
        private int _lastDashTenths = int.MinValue;
        private int _lastAmmo = int.MinValue;
        private int _lastMag = int.MinValue;
        private int _lastReloadState = -1;
        private int _lastReloadPct = int.MinValue;
        private float _reloadElapsed;

        /// <summary>触控层当前是否可见并接收交互。</summary>
        public bool IsVisible => _isVisible;

        /// <summary>左移动摇杆视图。</summary>
        public VirtualJoystickView MoveJoystick => _moveJoystick;

        /// <summary>右瞄准射击摇杆视图。</summary>
        public VirtualJoystickView AimFireJoystick => _aimFireJoystick;

        /// <summary>触屏冲刺按钮视图。</summary>
        public TouchActionButtonView DashButton => _dashButton;

        /// <summary>触屏换弹按钮视图。</summary>
        public TouchActionButtonView ReloadButton => _reloadButton;

        /// <summary>当前绑定的玩家输入处理器。</summary>
        public PlayerInputHandler BoundInputHandler => _inputHandler;

        /// <summary>
        /// 由运行时工厂注入所有 UI 节点引用。
        /// </summary>
        public void InitializeViews(
            Canvas overlayCanvas,
            CanvasGroup canvasGroup,
            RectTransform safeAreaRect,
            VirtualJoystickView moveJoystick,
            VirtualJoystickView aimFireJoystick,
            TouchActionButtonView dashButton,
            TouchActionButtonView reloadButton)
        {
            UnsubscribeButtons();

            _overlayCanvas = overlayCanvas;
            _canvasGroup = canvasGroup;
            _safeAreaRect = safeAreaRect;
            _moveJoystick = moveJoystick;
            _aimFireJoystick = aimFireJoystick;
            _dashButton = dashButton;
            _reloadButton = reloadButton;

            SubscribeButtons();
            ApplySafeAreaIfNeeded(force: true);
            SetVisibleImmediate(false);
            RefreshVisibilityAndSync();
        }

        /// <summary>
        /// 绑定目标玩家及其输入、武器组件。
        /// </summary>
        public void Bind(PlayerController playerController, PlayerInputHandler inputHandler = null, PistolWeapon weapon = null)
        {
            _playerController = playerController;
            _inputHandler = inputHandler != null
                ? inputHandler
                : (playerController != null ? playerController.GetComponent<PlayerInputHandler>() : null);
            _weapon = weapon != null
                ? weapon
                : (playerController != null ? playerController.GetComponent<PistolWeapon>() : null);

            _lastDashState = -1;
            _lastReloadState = -1;
            _lastReloadPct = int.MinValue;
            RefreshVisibilityAndSync();
            UpdateActionButtons(force: true);
        }

        /// <summary>
        /// 立即复位双摇杆、按钮与输入处理器上的全部虚拟状态。
        /// </summary>
        public void ResetAllInputs()
        {
            if (_moveJoystick != null)
            {
                _moveJoystick.ForceReset();
            }

            if (_aimFireJoystick != null)
            {
                _aimFireJoystick.ForceReset();
            }

            if (_dashButton != null)
            {
                _dashButton.ForceReset();
            }

            if (_reloadButton != null)
            {
                _reloadButton.ForceReset();
            }

            if (_inputHandler != null)
            {
                _inputHandler.ClearVirtualInputs();
            }
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchModeChanged;
            SubscribeButtons();
            ApplySafeAreaIfNeeded(force: true);
            RefreshVisibilityAndSync();
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchModeChanged;
            UnsubscribeButtons();
            ResetAllInputs();
            SetVisibleImmediate(false);
        }

        private void OnDestroy()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchModeChanged;
            UnsubscribeButtons();
            ResetAllInputs();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _hasFocus = hasFocus;
            if (!hasFocus)
            {
                ResetAllInputs();
                SetVisibleImmediate(false);
            }
            else
            {
                RefreshVisibilityAndSync();
            }
        }

        private void Update()
        {
            ApplySafeAreaIfNeeded(force: false);

            if ((_playerController == null || _inputHandler == null || _weapon == null) &&
                Time.unscaledTime >= _nextFindTime)
            {
                _nextFindTime = Time.unscaledTime + AutoFindInterval;
                TryAutoFindPlayer();
            }

            RefreshVisibilityAndSync();
            if (_isVisible)
            {
                UpdateActionButtons(force: false);
            }
        }

        private void HandleTouchModeChanged(bool isTouchActive)
        {
            RefreshVisibilityAndSync();
            if (isTouchActive && _isVisible)
            {
                UpdateActionButtons(force: true);
            }
        }

        private void RefreshVisibilityAndSync()
        {
            bool shouldShow =
                ControlSchemeDetector.IsTouchControlsActive &&
                _hasFocus &&
                Time.timeScale > 0.001f &&
                _inputHandler != null &&
                _inputHandler.InputEnabled &&
                _playerController != null &&
                !_playerController.IsDead;

            if (!shouldShow)
            {
                if (_isVisible)
                {
                    ResetAllInputs();
                    SetVisibleImmediate(false);
                }
                return;
            }

            if (!_isVisible)
            {
                SetVisibleImmediate(true);
                UpdateActionButtons(force: true);
            }

            Vector2 move = _moveJoystick != null ? _moveJoystick.InputVector : Vector2.zero;
            Vector2 aim = _aimFireJoystick != null ? _aimFireJoystick.InputVector : Vector2.zero;
            bool firing = _aimFireJoystick != null && _aimFireJoystick.IsPastFireThreshold;

            _inputHandler.SetVirtualMoveInput(move);
            _inputHandler.SetVirtualAimInput(aim, firing);
        }

        private void UpdateActionButtons(bool force)
        {
            if (_dashButton != null && _playerController != null)
            {
                bool isDashing = _playerController.IsDashing;
                float remaining = _playerController.DashCooldownRemaining;
                float readyNorm = _playerController.DashReadyNormalized;
                int dashState = isDashing ? 2 : (remaining > 0.05f ? 0 : 1);
                int tenths = dashState == 0 ? Mathf.CeilToInt(remaining * 10f) : -1;

                if (force || dashState != _lastDashState || tenths != _lastDashTenths)
                {
                    _lastDashState = dashState;
                    _lastDashTenths = tenths;
                    if (dashState == 2)
                    {
                        _dashButton.SetState("冲刺", "闪避中", 1f, isCooling: false, isActive: true);
                    }
                    else if (dashState == 1)
                    {
                        _dashButton.SetState("冲刺", "就绪", 0f, isCooling: false, isActive: false);
                    }
                    else
                    {
                        int sec = tenths / 10;
                        int frac = tenths % 10;
                        _dashButton.SetState("冲刺", $"{sec}.{frac}s", 1f - Mathf.Clamp01(readyNorm), isCooling: true, isActive: false);
                    }
                }
                else if (dashState == 0)
                {
                    _dashButton.SetRadialFillOnly(1f - Mathf.Clamp01(readyNorm));
                }
            }

            if (_reloadButton != null && _weapon != null)
            {
                bool isReloading = _weapon.IsReloading;
                int reloadState = isReloading ? 1 : 0;
                int curAmmo = _weapon.CurrentAmmo;
                int magSize = _weapon.MagazineSize;

                if (isReloading)
                {
                    if (_lastReloadState != 1)
                    {
                        _reloadElapsed = 0f;
                    }
                    else
                    {
                        _reloadElapsed += Time.deltaTime;
                    }

                    float progress = Mathf.Clamp01(_reloadElapsed / Mathf.Max(0.05f, _weapon.ReloadDuration));
                    int pct = Mathf.RoundToInt(progress * 100f);
                    if (force || _lastReloadState != 1 || pct != _lastReloadPct)
                    {
                        _lastReloadState = 1;
                        _lastReloadPct = pct;
                        _lastAmmo = curAmmo;
                        _lastMag = magSize;
                        _reloadButton.SetState("装填", $"{pct}%", 1f - progress, isCooling: false, isActive: true);
                    }
                    else
                    {
                        _reloadButton.SetRadialFillOnly(1f - progress);
                    }
                }
                else if (force || reloadState != _lastReloadState || curAmmo != _lastAmmo || magSize != _lastMag)
                {
                    _reloadElapsed = 0f;
                    _lastReloadState = 0;
                    _lastReloadPct = int.MinValue;
                    _lastAmmo = curAmmo;
                    _lastMag = magSize;
                    bool isFull = curAmmo >= magSize;
                    _reloadButton.SetState("换弹", $"{curAmmo}/{magSize}", 0f, isCooling: isFull, isActive: false);
                }
            }
        }

        private void HandleDashPressed()
        {
            if (!_isVisible || _inputHandler == null || !_inputHandler.InputEnabled)
            {
                return;
            }

            _inputHandler.TriggerVirtualDash();
        }

        private void HandleReloadPressed()
        {
            if (!_isVisible || _inputHandler == null || !_inputHandler.InputEnabled)
            {
                return;
            }

            _inputHandler.TriggerVirtualReload();
        }

        private void SubscribeButtons()
        {
            if (_dashButton != null)
            {
                _dashButton.OnPressed -= HandleDashPressed;
                _dashButton.OnPressed += HandleDashPressed;
            }

            if (_reloadButton != null)
            {
                _reloadButton.OnPressed -= HandleReloadPressed;
                _reloadButton.OnPressed += HandleReloadPressed;
            }
        }

        private void UnsubscribeButtons()
        {
            if (_dashButton != null)
            {
                _dashButton.OnPressed -= HandleDashPressed;
            }

            if (_reloadButton != null)
            {
                _reloadButton.OnPressed -= HandleReloadPressed;
            }
        }

        private void SetVisibleImmediate(bool visible)
        {
            _isVisible = visible;
            if (_overlayCanvas != null)
            {
                _overlayCanvas.enabled = true;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = visible ? 1f : 0f;
                _canvasGroup.interactable = visible;
                _canvasGroup.blocksRaycasts = visible;
            }
        }

        private void ApplySafeAreaIfNeeded(bool force)
        {
            if (_safeAreaRect == null)
            {
                return;
            }

            int sw = Screen.width;
            int sh = Screen.height;
            Rect safe = Screen.safeArea;

            if (!force && sw == _lastScreenWidth && sh == _lastScreenHeight && safe == _lastSafeArea)
            {
                return;
            }

            _lastScreenWidth = sw;
            _lastScreenHeight = sh;
            _lastSafeArea = safe;

            if (sw <= 0 || sh <= 0)
            {
                _safeAreaRect.anchorMin = Vector2.zero;
                _safeAreaRect.anchorMax = Vector2.one;
                _safeAreaRect.offsetMin = Vector2.zero;
                _safeAreaRect.offsetMax = Vector2.zero;
                return;
            }

            Vector2 minAnchor = new Vector2(Mathf.Clamp01(safe.xMin / sw), Mathf.Clamp01(safe.yMin / sh));
            Vector2 maxAnchor = new Vector2(Mathf.Clamp01(safe.xMax / sw), Mathf.Clamp01(safe.yMax / sh));
            _safeAreaRect.anchorMin = minAnchor;
            _safeAreaRect.anchorMax = maxAnchor;
            _safeAreaRect.offsetMin = Vector2.zero;
            _safeAreaRect.offsetMax = Vector2.zero;
        }

        private void TryAutoFindPlayer()
        {
            PlayerController pc = _playerController != null ? _playerController : FindFirstObjectByType<PlayerController>();
            if (pc == null)
            {
                return;
            }

            Bind(pc, pc.GetComponent<PlayerInputHandler>(), pc.GetComponent<PistolWeapon>());
        }
    }
}
