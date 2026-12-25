using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 移动端自由落指多点触控虚拟摇杆（支持独立 pointerId 追踪与双段瞄准+开火阈值模式）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VirtualJoystickView : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const float IdleAlpha = 0.52f;
        private const float ActiveAlpha = 0.95f;
        private const float InvalidPointerId = -99999;

        private static readonly Color BaseNormalTint = Color.white;
        private static readonly Color BaseAimTint = new Color(1.08f, 1.04f, 0.92f, 1f);
        private static readonly Color BaseFireTint = new Color(1.22f, 0.68f, 0.52f, 1f);
        private static readonly Color KnobNormalTint = Color.white;
        private static readonly Color KnobFireTint = new Color(1.0f, 0.42f, 0.34f, 1f);
        private static readonly Color ArrowAimTint = new Color(1.0f, 0.84f, 0.42f, 0.95f);
        private static readonly Color ArrowFireTint = new Color(1.0f, 0.36f, 0.28f, 1f);

        private RectTransform _zoneRect;
        private RectTransform _baseRect;
        private CanvasGroup _baseCanvasGroup;
        private Image _baseImage;
        private RectTransform _knobRect;
        private Image _knobImage;
        private RectTransform _aimArrowRect;
        private Image _aimArrowImage;

        private Vector2 _defaultBasePosition;
        private float _baseHalfSize;
        private float _maxHandleRadius = 84f;
        private float _deadZone = 0.12f;
        private float _fireThreshold = 0.28f;
        private bool _enableFireThreshold;
        private bool _enableFloatingOrigin = true;

        private int _activePointerId = (int)InvalidPointerId;
        private bool _hasSimulatedInput;
        private Vector2 _originLocalPos;
        private Vector2 _inputVector;
        private float _rawMagnitude;
        private bool _isPressed;
        private bool _isPastFireThreshold;

        /// <summary>死区外平滑映射后的输出向量（长度 0~1）。</summary>
        public Vector2 InputVector => _inputVector;

        /// <summary>归一化原始推力模长（0~1）。</summary>
        public float RawMagnitude => _rawMagnitude;

        /// <summary>当前是否处于手指按住或测试模拟按下状态。</summary>
        public bool IsPressed => _isPressed;

        /// <summary>当前推力是否已超过开火阈值。</summary>
        public bool IsPastFireThreshold => _isPastFireThreshold;

        /// <summary>死区阈值（0~1）。</summary>
        public float DeadZone => _deadZone;

        /// <summary>右摇杆开火阈值（0~1）。</summary>
        public float FireThreshold => _fireThreshold;

        /// <summary>摇杆头最大拖拽半径（参考像素）。</summary>
        public float MaxHandleRadius => _maxHandleRadius;

        /// <summary>摇杆底座 RectTransform。</summary>
        public RectTransform BaseRect => _baseRect;

        /// <summary>摇杆触控热区 RectTransform。</summary>
        public RectTransform ZoneRect => _zoneRect;

        /// <summary>
        /// 初始化摇杆节点引用与参数。
        /// </summary>
        public void Initialize(
            RectTransform zoneRect,
            RectTransform baseRect,
            CanvasGroup baseCanvasGroup,
            Image baseImage,
            RectTransform knobRect,
            Image knobImage,
            Vector2 defaultBasePosition,
            float baseHalfSize,
            float maxHandleRadius,
            float deadZone,
            bool enableFireThreshold,
            float fireThreshold,
            RectTransform aimArrowRect = null,
            Image aimArrowImage = null,
            bool enableFloatingOrigin = true)
        {
            _zoneRect = zoneRect != null ? zoneRect : transform as RectTransform;
            _baseRect = baseRect;
            _baseCanvasGroup = baseCanvasGroup;
            _baseImage = baseImage;
            _knobRect = knobRect;
            _knobImage = knobImage;
            _aimArrowRect = aimArrowRect;
            _aimArrowImage = aimArrowImage;
            _defaultBasePosition = defaultBasePosition;
            _baseHalfSize = Mathf.Max(40f, baseHalfSize);
            _maxHandleRadius = Mathf.Max(12f, maxHandleRadius);
            _deadZone = Mathf.Clamp(deadZone, 0f, 0.8f);
            _enableFireThreshold = enableFireThreshold;
            _fireThreshold = Mathf.Clamp(fireThreshold, _deadZone, 0.98f);
            _enableFloatingOrigin = enableFloatingOrigin;

            ForceReset();
        }

        /// <inheritdoc />
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null || _activePointerId != (int)InvalidPointerId || _zoneRect == null)
            {
                return;
            }

            _hasSimulatedInput = false;
            _activePointerId = eventData.pointerId;
            _isPressed = true;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _zoneRect,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPos))
            {
                ForceReset();
                return;
            }

            if (_enableFloatingOrigin)
            {
                _originLocalPos = ClampOriginInsideZone(localPos);
                if (_baseRect != null)
                {
                    _baseRect.localPosition = new Vector3(_originLocalPos.x, _originLocalPos.y, 0f);
                }
            }
            else if (_baseRect != null)
            {
                _originLocalPos = new Vector2(_baseRect.localPosition.x, _baseRect.localPosition.y);
            }
            else
            {
                _originLocalPos = _defaultBasePosition;
            }

            UpdateStickFromOffset(localPos - _originLocalPos);
            ApplyVisualState();
        }

        /// <inheritdoc />
        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null || !_isPressed || eventData.pointerId != _activePointerId || _zoneRect == null)
            {
                return;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _zoneRect,
                eventData.position,
                eventData.pressEventCamera,
                out Vector2 localPos))
            {
                return;
            }

            UpdateStickFromOffset(localPos - _originLocalPos);
            ApplyVisualState();
        }

        /// <inheritdoc />
        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData != null && eventData.pointerId != _activePointerId)
            {
                return;
            }

            ForceReset();
        }

        /// <summary>
        /// 强制复位摇杆输出、pointerId 与视觉位置。
        /// </summary>
        public void ForceReset()
        {
            _activePointerId = (int)InvalidPointerId;
            _hasSimulatedInput = false;
            _isPressed = false;
            _inputVector = Vector2.zero;
            _rawMagnitude = 0f;
            _isPastFireThreshold = false;
            _originLocalPos = _defaultBasePosition;

            if (_baseRect != null)
            {
                _baseRect.anchoredPosition = _defaultBasePosition;
                _originLocalPos = new Vector2(_baseRect.localPosition.x, _baseRect.localPosition.y);
            }
            else
            {
                _originLocalPos = _defaultBasePosition;
            }

            if (_knobRect != null)
            {
                _knobRect.anchoredPosition = Vector2.zero;
            }

            ApplyVisualState();
        }

        /// <summary>
        /// 供 PlayMode 自动化测试编程驱动摇杆输入与按下状态。
        /// </summary>
        public void SetSimulatedInputForTesting(Vector2 input, bool pressed)
        {
            if (!pressed)
            {
                ForceReset();
                return;
            }

            _hasSimulatedInput = true;
            _activePointerId = (int)InvalidPointerId;
            _isPressed = true;

            Vector2 clamped = input.sqrMagnitude > 1f ? input.normalized : input;
            UpdateStickFromNormalized(clamped);
            ApplyVisualState();
        }

        private void OnDisable()
        {
            if (_isPressed || _hasSimulatedInput || _inputVector.sqrMagnitude > 0f)
            {
                ForceReset();
            }
        }

        private void UpdateStickFromOffset(Vector2 pixelOffset)
        {
            Vector2 normalized = pixelOffset / _maxHandleRadius;
            if (normalized.sqrMagnitude > 1f)
            {
                normalized.Normalize();
            }

            UpdateStickFromNormalized(normalized);
        }

        private void UpdateStickFromNormalized(Vector2 normalized)
        {
            float rawMag = Mathf.Clamp01(normalized.magnitude);
            _rawMagnitude = rawMag;

            if (_knobRect != null)
            {
                _knobRect.anchoredPosition = normalized * _maxHandleRadius;
            }

            if (rawMag <= _deadZone)
            {
                _inputVector = Vector2.zero;
                _isPastFireThreshold = false;
                return;
            }

            float remappedMag = Mathf.Clamp01((rawMag - _deadZone) / Mathf.Max(0.01f, 1f - _deadZone));
            _inputVector = (normalized / rawMag) * remappedMag;
            _isPastFireThreshold = _enableFireThreshold && rawMag >= _fireThreshold;
        }

        private Vector2 ClampOriginInsideZone(Vector2 localPos)
        {
            if (_zoneRect == null)
            {
                return localPos;
            }

            Rect r = _zoneRect.rect;
            float margin = _baseHalfSize * 0.85f;
            float minX = r.xMin + margin;
            float maxX = r.xMax - margin;
            float minY = r.yMin + margin;
            float maxY = r.yMax - margin;

            float x = minX <= maxX ? Mathf.Clamp(localPos.x, minX, maxX) : r.center.x;
            float y = minY <= maxY ? Mathf.Clamp(localPos.y, minY, maxY) : r.center.y;
            return new Vector2(x, y);
        }

        private void ApplyVisualState()
        {
            if (_baseCanvasGroup != null)
            {
                _baseCanvasGroup.alpha = _isPressed ? ActiveAlpha : IdleAlpha;
            }

            if (_baseImage != null)
            {
                if (_isPastFireThreshold)
                {
                    _baseImage.color = BaseFireTint;
                }
                else if (_isPressed && _inputVector.sqrMagnitude > 0.0001f)
                {
                    _baseImage.color = BaseAimTint;
                }
                else
                {
                    _baseImage.color = BaseNormalTint;
                }
            }

            if (_knobImage != null)
            {
                _knobImage.color = _isPastFireThreshold ? KnobFireTint : KnobNormalTint;
            }

            if (_aimArrowRect != null && _aimArrowImage != null)
            {
                bool showArrow = _isPressed && _inputVector.sqrMagnitude > 0.0001f;
                _aimArrowImage.enabled = showArrow;
                if (showArrow)
                {
                    Vector2 dir = _inputVector.normalized;
                    float arrowDist = _baseHalfSize + 10f;
                    _aimArrowRect.anchoredPosition = dir * arrowDist;
                    float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                    _aimArrowRect.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                    _aimArrowImage.color = _isPastFireThreshold ? ArrowFireTint : ArrowAimTint;
                }
            }
        }
    }
}
