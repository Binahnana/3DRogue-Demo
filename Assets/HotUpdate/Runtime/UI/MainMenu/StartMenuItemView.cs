using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 主菜单单个选项行视图组件：负责悬停/点击派发与平滑焦点动效（零 GC）。
    /// </summary>
    public sealed class StartMenuItemView : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        private const float FocusedSlideOffsetX = 14f;

        private static readonly Color UnfocusedTitleColor = new Color(0.608f, 0.667f, 0.710f, 0.80f);    // #9BAAB5
        private static readonly Color FocusedTitleColor = new Color(1.000f, 0.886f, 0.541f, 1.00f);      // #FFE28A
        private static readonly Color UnfocusedSubtitleColor = new Color(0.392f, 0.455f, 0.502f, 0.55f); // #647480
        private static readonly Color FocusedSubtitleColor = new Color(0.847f, 0.718f, 0.408f, 0.95f);   // #D8B768
        private static readonly Color RowGlowTint = new Color(1.00f, 0.88f, 0.55f, 1.00f);

        [SerializeField] private RectTransform _contentRoot;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _subtitleText;
        [SerializeField] private Image _rowGlowImage;
        [SerializeField] private Button _button;

        private StartMenuController _owner;
        private int _itemIndex;
        private float _baseContentX = 58f;
        private bool _baseXCaptured;
        private float _currentFocus;

        /// <summary>当前平滑焦点进度（0~1）。</summary>
        public float CurrentFocus => _currentFocus;

        /// <summary>关联的按钮组件。</summary>
        public Button Button => _button;

        /// <summary>
        /// 初始化选项行并绑定所属控制器与索引。
        /// </summary>
        public void Initialize(StartMenuController owner, int itemIndex)
        {
            _owner = owner;
            _itemIndex = itemIndex;

            if (_contentRoot != null && !_baseXCaptured)
            {
                _baseContentX = _contentRoot.anchoredPosition.x;
                _baseXCaptured = true;
            }

            if (_rowGlowImage != null)
            {
                _rowGlowImage.sprite = StartMenuVisualAssets.RowHighlightGlowSprite;
                _rowGlowImage.type = Image.Type.Simple;
                _rowGlowImage.raycastTarget = false;
            }

            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleButtonClick);
                _button.onClick.AddListener(HandleButtonClick);
            }

            SetVisualFocus(0f);
        }

        private void OnDestroy()
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleButtonClick);
            }
        }

        /// <summary>
        /// 应用当前焦点视觉状态（0=未选中，1=选中，零 GC）。
        /// </summary>
        public void SetVisualFocus(float focus01)
        {
            float f = Mathf.Clamp01(focus01);
            _currentFocus = f;

            if (_titleText != null)
            {
                _titleText.color = Color.LerpUnclamped(UnfocusedTitleColor, FocusedTitleColor, f);
            }

            if (_subtitleText != null)
            {
                _subtitleText.color = Color.LerpUnclamped(UnfocusedSubtitleColor, FocusedSubtitleColor, f);
            }

            if (_contentRoot != null)
            {
                Vector2 pos = _contentRoot.anchoredPosition;
                pos.x = _baseContentX + FocusedSlideOffsetX * f;
                _contentRoot.anchoredPosition = pos;
            }

            if (_rowGlowImage != null)
            {
                _rowGlowImage.color = new Color(RowGlowTint.r, RowGlowTint.g, RowGlowTint.b, f * 0.92f);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_owner != null)
            {
                _owner.HandlePointerHover(_itemIndex);
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            // 若已挂 Button 则交由 Button.onClick 统一派发，防止双重触发。
            if (_button != null)
            {
                return;
            }

            if (eventData != null && eventData.button == PointerEventData.InputButton.Left && _owner != null)
            {
                _owner.ActivateItem(_itemIndex);
            }
        }

        private void HandleButtonClick()
        {
            if (_owner != null)
            {
                _owner.ActivateItem(_itemIndex);
            }
        }
    }
}
