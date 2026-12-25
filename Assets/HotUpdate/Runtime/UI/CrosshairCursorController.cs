using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 准星鼠标替换控制器：隐藏系统鼠标指针，并在屏幕上渲染跟随指针位置的 UI 准星贴图。
    /// 使用 RawImage 承载 Texture2D（如 Crosshair_11），避免系统光标尺寸限制并保持任意分辨率下的清晰缩放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrosshairCursorController : MonoBehaviour
    {
        [Header("准星资源与组件")]
        [SerializeField] private RawImage _crosshairImage;
        [SerializeField] private Texture2D _crosshairTexture;
        [SerializeField] private PlayerInputHandler _inputHandler;

        [Header("显示参数")]
        [SerializeField] private Vector2 _crosshairSize = new Vector2(48f, 48f);
        [SerializeField] private Color _crosshairColor = Color.white;
        [SerializeField] private bool _hideSystemCursor = true;
        [SerializeField] private bool _confineCursor = false;

        private RectTransform _crosshairRect;
        private RectTransform _canvasRect;
        private Canvas _rootCanvas;
        private Texture2D _hiddenCursorTexture;
        private bool _previousCursorVisible = true;
        private CursorLockMode _previousCursorLockState = CursorLockMode.None;
        private bool _cursorStateCaptured;
        private bool _isSystemCursorAppliedHidden;

        /// <summary>当前使用的准星贴图。</summary>
        public Texture2D CrosshairTexture => _crosshairTexture;

        /// <summary>当前准星逻辑尺寸（Canvas 参考分辨率像素）。</summary>
        public Vector2 CrosshairSize => _crosshairSize;

        /// <summary>准星图像当前是否可见。</summary>
        public bool IsCrosshairVisible => _crosshairImage != null && _crosshairImage.enabled;

        /// <summary>系统鼠标指针当前是否由本控制器应用为隐藏状态。</summary>
        public bool IsSystemCursorHidden => _isSystemCursorAppliedHidden;

        /// <summary>
        /// 统一恢复系统默认鼠标指针（清除隐藏光标贴图、显示指针并解除锁定），供各类菜单打开与切场时调用。
        /// </summary>
        public static void RestoreDefaultSystemCursor()
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private bool _pendingBringToFront;

        private void Awake()
        {
            ResolveReferences();
            ApplyVisualSettings();
            _pendingBringToFront = true;
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
            ResolveReferences();
            ApplyVisualSettings();
            _pendingBringToFront = true;

            if (Application.isPlaying)
            {
                if (ControlSchemeDetector.IsTouchControlsActive)
                {
                    ApplyTouchHiddenState();
                }
                else
                {
                    CaptureCursorState();
                    ApplyCursorState();
                }
            }

            UpdateCrosshairPosition();
        }

        private void Start()
        {
            if (Application.isPlaying)
            {
                if (ControlSchemeDetector.IsTouchControlsActive)
                {
                    ApplyTouchHiddenState();
                }
                else
                {
                    ApplyCursorState();
                }
            }
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            if (_crosshairImage != null)
            {
                _crosshairImage.enabled = false;
            }

            RestoreCursorState();
        }

        private void OnDestroy()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            RestoreCursorState();
            if (_hiddenCursorTexture != null)
            {
                Destroy(_hiddenCursorTexture);
                _hiddenCursorTexture = null;
            }
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                return;
            }

            if (isTouchActive)
            {
                ApplyTouchHiddenState();
            }
            else
            {
                ApplyVisualSettings();
                CaptureCursorState();
                ApplyCursorState();
                UpdateCrosshairPosition();
            }
        }

        private void ApplyTouchHiddenState()
        {
            if (_crosshairImage != null)
            {
                _crosshairImage.enabled = false;
            }

            RestoreCursorState();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
            {
                return;
            }

            if (ControlSchemeDetector.IsTouchControlsActive)
            {
                ApplyTouchHiddenState();
                return;
            }

            if (hasFocus)
            {
                if (_crosshairImage != null)
                {
                    _crosshairImage.enabled = _crosshairImage.texture != null;
                }

                ApplyCursorState();
            }
            else
            {
                if (_crosshairImage != null)
                {
                    _crosshairImage.enabled = false;
                }

                RestoreCursorState();
            }
        }

        private void LateUpdate()
        {
            if (ControlSchemeDetector.IsTouchControlsActive)
            {
                if (_crosshairImage != null && _crosshairImage.enabled)
                {
                    _crosshairImage.enabled = false;
                }

                if (_isSystemCursorAppliedHidden)
                {
                    RestoreCursorState();
                }

                return;
            }

            if (_pendingBringToFront)
            {
                _pendingBringToFront = false;
                transform.SetAsLastSibling();
            }

            if (_hideSystemCursor && Application.isFocused)
            {
                if (Cursor.visible || !_isSystemCursorAppliedHidden)
                {
                    ApplyCursorState();
                }
            }

            UpdateCrosshairPosition();
        }

        /// <summary>
        /// 动态切换准星贴图与可选尺寸。
        /// </summary>
        public void SetCrosshair(Texture2D texture, Vector2? size = null)
        {
            _crosshairTexture = texture;
            if (size.HasValue)
            {
                _crosshairSize = size.Value;
            }

            ApplyVisualSettings();
        }

        /// <summary>
        /// 显式绑定玩家输入处理器以同步瞄准指针坐标。
        /// </summary>
        public void BindInputHandler(PlayerInputHandler inputHandler)
        {
            _inputHandler = inputHandler;
        }

        private void ResolveReferences()
        {
            if (_crosshairImage == null)
            {
                _crosshairImage = GetComponent<RawImage>();
            }

            if (_crosshairImage != null)
            {
                _crosshairRect = _crosshairImage.rectTransform;
            }
            else
            {
                _crosshairRect = transform as RectTransform;
            }

            if (_rootCanvas == null)
            {
                _rootCanvas = GetComponentInParent<Canvas>();
                if (_rootCanvas != null)
                {
                    _rootCanvas = _rootCanvas.rootCanvas;
                    _canvasRect = _rootCanvas.transform as RectTransform;
                }
            }
        }

        private void ApplyVisualSettings()
        {
            if (_crosshairImage != null)
            {
                _crosshairImage.raycastTarget = false;
                if (_crosshairTexture != null)
                {
                    _crosshairImage.texture = _crosshairTexture;
                }

                _crosshairImage.color = _crosshairColor;
                _crosshairImage.enabled = _crosshairImage.texture != null && !ControlSchemeDetector.IsTouchControlsActive;
            }

            if (_crosshairRect != null)
            {
                _crosshairRect.pivot = new Vector2(0.5f, 0.5f);
                _crosshairRect.anchorMin = new Vector2(0.5f, 0.5f);
                _crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
                _crosshairRect.sizeDelta = _crosshairSize;
            }
        }

        private void UpdateCrosshairPosition()
        {
            if (_crosshairRect == null)
            {
                return;
            }

            if (!TryReadPointerScreenPosition(out Vector2 screenPos))
            {
                return;
            }

            if (_canvasRect != null && _rootCanvas != null)
            {
                Camera eventCamera = _rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                    ? null
                    : _rootCanvas.worldCamera;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screenPos, eventCamera, out Vector2 localPoint))
                {
                    _crosshairRect.localPosition = new Vector3(localPoint.x, localPoint.y, 0f);
                }
            }
            else
            {
                _crosshairRect.position = new Vector3(screenPos.x, screenPos.y, 0f);
            }
        }

        private bool TryReadPointerScreenPosition(out Vector2 screenPosition)
        {
            if (Mouse.current != null)
            {
                screenPosition = Mouse.current.position.ReadValue();
                return true;
            }

            if (_inputHandler != null)
            {
                screenPosition = _inputHandler.PointerScreenPosition;
                return true;
            }

            screenPosition = Vector2.zero;
            return false;
        }

        private Texture2D GetHiddenCursorTexture()
        {
            if (_hiddenCursorTexture == null)
            {
                _hiddenCursorTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "HiddenSystemCursor",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _hiddenCursorTexture.SetPixel(0, 0, Color.clear);
                _hiddenCursorTexture.Apply(false, false);
            }

            return _hiddenCursorTexture;
        }

        private void CaptureCursorState()
        {
            if (_cursorStateCaptured)
            {
                return;
            }

            _previousCursorVisible = Cursor.visible;
            _previousCursorLockState = Cursor.lockState;
            _cursorStateCaptured = true;
        }

        private void ApplyCursorState()
        {
            CaptureCursorState();

            if (_hideSystemCursor)
            {
                Cursor.visible = false;
                Cursor.SetCursor(GetHiddenCursorTexture(), Vector2.zero, CursorMode.Auto);
                _isSystemCursorAppliedHidden = true;
            }

            if (_confineCursor)
            {
                Cursor.lockState = CursorLockMode.Confined;
            }
        }

        private void RestoreCursorState()
        {
            if (!_cursorStateCaptured && !_isSystemCursorAppliedHidden)
            {
                return;
            }

            if (_isSystemCursorAppliedHidden || _hideSystemCursor)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                _isSystemCursorAppliedHidden = false;
                Cursor.visible = true;
            }
            else
            {
                Cursor.visible = _previousCursorVisible;
            }

            if (_confineCursor)
            {
                Cursor.lockState = CursorLockMode.None;
            }
            else if (_cursorStateCaptured)
            {
                Cursor.lockState = _previousCursorLockState;
            }

            _cursorStateCaptured = false;
        }
    }
}
