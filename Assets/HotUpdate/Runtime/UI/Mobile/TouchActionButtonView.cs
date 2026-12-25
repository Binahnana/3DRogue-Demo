using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 移动端战术动作按钮（按下瞬间零延迟触发，支持 Radial360 冷却/进度环与三态配色）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TouchActionButtonView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>按钮按下回调委托（HybridCLR 安全）。</summary>
        public delegate void ActionPressedHandler();

        /// <summary>手指按下按钮瞬间派发。</summary>
        public event ActionPressedHandler OnPressed;

        private static readonly Color BgReadyTint = Color.white;
        private static readonly Color BgCoolingTint = new Color(0.56f, 0.56f, 0.58f, 0.85f);
        private static readonly Color BgActiveTint = new Color(1.22f, 1.06f, 0.72f, 1f);
        private static readonly Color BgPressedTint = new Color(0.84f, 0.78f, 0.68f, 1f);

        private static readonly Color TitleReadyColor = SciFiMenuStyle.TitleColor;
        private static readonly Color TitleCoolingColor = SciFiMenuStyle.MutedColor;
        private static readonly Color TitleActiveColor = SciFiMenuStyle.AccentGold;

        private static readonly Color FillCoolingColor = new Color(0.06f, 0.05f, 0.04f, 0.68f);
        private static readonly Color FillActiveColor = new Color(0.95f, 0.76f, 0.30f, 0.42f);

        private RectTransform _visualRect;
        private Image _bgImage;
        private Image _radialFillImage;
        private TMP_Text _titleText;
        private TMP_Text _subText;

        private bool _isCooling;
        private bool _isActiveState;
        private bool _isPointerDown;
        private int _activePointerId = -99999;

        /// <summary>当前标题文本。</summary>
        public string CurrentTitle => _titleText != null ? _titleText.text : string.Empty;

        /// <summary>当前副文本。</summary>
        public string CurrentSubText => _subText != null ? _subText.text : string.Empty;

        /// <summary>当前是否处于冷却视觉态。</summary>
        public bool IsCooling => _isCooling;

        /// <summary>当前是否处于激活视觉态。</summary>
        public bool IsActiveState => _isActiveState;

        /// <summary>
        /// 初始化按钮子组件引用。
        /// </summary>
        public void Initialize(
            RectTransform visualRect,
            Image bgImage,
            Image radialFillImage,
            TMP_Text titleText,
            TMP_Text subText,
            string initialTitle,
            string initialSubText)
        {
            _visualRect = visualRect != null ? visualRect : transform as RectTransform;
            _bgImage = bgImage;
            _radialFillImage = radialFillImage;
            _titleText = titleText;
            _subText = subText;

            SetState(initialTitle, initialSubText, 0f, isCooling: false, isActive: false);
        }

        /// <inheritdoc />
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData != null)
            {
                if (_isPointerDown)
                {
                    return;
                }

                _activePointerId = eventData.pointerId;
            }

            _isPointerDown = true;
            ApplyVisualState();
            OnPressed?.Invoke();
        }

        /// <inheritdoc />
        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData != null && eventData.pointerId != _activePointerId)
            {
                return;
            }

            _isPointerDown = false;
            _activePointerId = -99999;
            ApplyVisualState();
        }

        /// <summary>
        /// 供 PlayMode 自动化测试模拟一次零延迟按压触发。
        /// </summary>
        public void SimulatePressForTesting()
        {
            OnPressed?.Invoke();
        }

        /// <summary>
        /// 更新按钮标题、副文本、径向遮罩进度（0~1）与状态色。
        /// </summary>
        public void SetState(string title, string subText, float maskFillAmount, bool isCooling, bool isActive)
        {
            if (_titleText != null && _titleText.text != title)
            {
                _titleText.text = title;
            }

            if (_subText != null && _subText.text != subText)
            {
                _subText.text = subText;
            }

            if (_radialFillImage != null)
            {
                float clamped = Mathf.Clamp01(maskFillAmount);
                _radialFillImage.enabled = clamped > 0.001f;
                if (_radialFillImage.enabled)
                {
                    _radialFillImage.fillAmount = clamped;
                }
            }

            _isCooling = isCooling;
            _isActiveState = isActive;
            ApplyVisualState();
        }

        /// <summary>
        /// 仅更新径向冷却/进度遮罩填充比例（零字符串分配，适合每帧驱动）。
        /// </summary>
        public void SetRadialFillOnly(float maskFillAmount)
        {
            if (_radialFillImage == null)
            {
                return;
            }

            float clamped = Mathf.Clamp01(maskFillAmount);
            bool show = clamped > 0.001f;
            if (_radialFillImage.enabled != show)
            {
                _radialFillImage.enabled = show;
            }

            if (show)
            {
                _radialFillImage.fillAmount = clamped;
            }
        }

        /// <summary>复位按下态。</summary>
        public void ForceReset()
        {
            _isPointerDown = false;
            _activePointerId = -99999;
            ApplyVisualState();
        }

        private void OnDisable()
        {
            ForceReset();
        }

        private void ApplyVisualState()
        {
            if (_visualRect != null)
            {
                float scale = _isPointerDown ? 0.92f : 1.0f;
                _visualRect.localScale = new Vector3(scale, scale, 1f);
            }

            if (_bgImage != null)
            {
                if (_isPointerDown)
                {
                    _bgImage.color = BgPressedTint;
                }
                else if (_isActiveState)
                {
                    _bgImage.color = BgActiveTint;
                }
                else if (_isCooling)
                {
                    _bgImage.color = BgCoolingTint;
                }
                else
                {
                    _bgImage.color = BgReadyTint;
                }
            }

            if (_titleText != null)
            {
                if (_isActiveState)
                {
                    _titleText.color = TitleActiveColor;
                }
                else if (_isCooling)
                {
                    _titleText.color = TitleCoolingColor;
                }
                else
                {
                    _titleText.color = TitleReadyColor;
                }
            }

            if (_radialFillImage != null)
            {
                _radialFillImage.color = _isActiveState ? FillActiveColor : FillCoolingColor;
            }
        }
    }
}
