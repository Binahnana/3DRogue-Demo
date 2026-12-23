using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 肉鸽三选一升级卡片视图：负责稀有度配色、文案刷新以及 unscaled 悬停/选中反馈。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UpgradeCardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>卡片点击回调委托。</summary>
        public delegate void CardClickedHandler(int slotIndex);

        public event CardClickedHandler OnCardClicked;

        // 与 PlayerHudController 暗蓝灰冷调体系保持一致。
        private static readonly Color CommonAccent = new Color(0.580f, 0.639f, 0.722f, 1f);    // #94A3B8
        private static readonly Color CommonBg = new Color(0.067f, 0.094f, 0.153f, 1f);        // #111827
        private static readonly Color CommonGlow = new Color(0.796f, 0.835f, 0.882f, 0.07f);   // #CBD5E1
        private static readonly Color CommonKeyBg = new Color(0.200f, 0.255f, 0.333f, 1f);     // #334155

        private static readonly Color RareAccent = new Color(0.220f, 0.741f, 0.973f, 1f);      // #38BDF8
        private static readonly Color RareBg = new Color(0.059f, 0.106f, 0.176f, 1f);          // #0F1B2D
        private static readonly Color RareGlow = new Color(0.220f, 0.741f, 0.973f, 0.12f);     // #38BDF8
        private static readonly Color RareKeyBg = new Color(0.012f, 0.412f, 0.631f, 1f);       // #0369A1

        private static readonly Color EpicAccent = new Color(0.984f, 0.749f, 0.141f, 1f);      // #FBBF24
        private static readonly Color EpicBg = new Color(0.122f, 0.094f, 0.051f, 1f);          // #1F180D
        private static readonly Color EpicGlow = new Color(1.000f, 0.820f, 0.400f, 0.16f);     // #FFD166
        private static readonly Color EpicKeyBg = new Color(0.706f, 0.325f, 0.035f, 1f);       // #B45309

        [Header("交互与容器组件")]
        [SerializeField] private Button _button;
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private RectTransform _visualRoot;

        [Header("稀有度与视觉层")]
        [SerializeField] private Image _cardBgImage;
        [SerializeField] private Image _rarityBorderImage;
        [SerializeField] private Image _topAccentBarImage;
        [SerializeField] private Image _glowOverlayImage;
        [SerializeField] private Image _keyBadgeBgImage;
        [SerializeField] private Image _iconImage;

        [Header("文本节点")]
        [SerializeField] private TMP_Text _rarityBadgeText;
        [SerializeField] private TMP_Text _keyBadgeText;
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _categoryAndStackText;
        [SerializeField] private TMP_Text _descriptionText;

        [Header("动效参数（unscaled）")]
        [SerializeField, Min(1f)] private float _hoverScale = 1.03f;
        [SerializeField, Min(1f)] private float _selectedScale = 1.045f;
        [SerializeField, Min(0f)] private float _hoverLiftPixels = 8f;
        [SerializeField, Min(1f)] private float _animSpeed = 14f;

        private int _slotIndex;
        private bool _isHovered;
        private bool _isInteractive = true;
        private bool _isSelectedHighlight;
        private bool _isDimmed;
        private float _targetGlowAlpha;
        private float _currentGlowAlpha;
        private Color _glowBaseColor = CommonGlow;
        private Vector2 _baseAnchoredPos;
        private bool _hasCapturedBasePos;

        private void Awake()
        {
            if (_visualRoot == null)
            {
                _visualRoot = transform as RectTransform;
            }

            if (_visualRoot != null && !_hasCapturedBasePos && _visualRoot != transform)
            {
                _baseAnchoredPos = _visualRoot.anchoredPosition;
                _hasCapturedBasePos = true;
            }

            if (_button != null)
            {
                _button.onClick.AddListener(HandleButtonClick);
            }
        }

        /// <summary>
        /// 供运行时 UI 工厂显式注入卡片节点引用。
        /// </summary>
        public void InitializeReferences(
            Button button,
            CanvasGroup canvasGroup,
            RectTransform visualRoot,
            Image cardBgImage,
            Image rarityBorderImage,
            Image topAccentBarImage,
            Image glowOverlayImage,
            Image keyBadgeBgImage,
            Image iconImage,
            TMP_Text rarityBadgeText,
            TMP_Text keyBadgeText,
            TMP_Text titleText,
            TMP_Text categoryAndStackText,
            TMP_Text descriptionText)
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleButtonClick);
            }

            _button = button;
            _canvasGroup = canvasGroup;
            _visualRoot = visualRoot != null ? visualRoot : transform as RectTransform;
            _cardBgImage = cardBgImage;
            _rarityBorderImage = rarityBorderImage;
            _topAccentBarImage = topAccentBarImage;
            _glowOverlayImage = glowOverlayImage;
            _keyBadgeBgImage = keyBadgeBgImage;
            _iconImage = iconImage;
            _rarityBadgeText = rarityBadgeText;
            _keyBadgeText = keyBadgeText;
            _titleText = titleText;
            _categoryAndStackText = categoryAndStackText;
            _descriptionText = descriptionText;

            if (_visualRoot != null)
            {
                _baseAnchoredPos = _visualRoot == transform ? Vector2.zero : _visualRoot.anchoredPosition;
                _hasCapturedBasePos = _visualRoot != transform;
            }

            if (_button != null)
            {
                _button.onClick.AddListener(HandleButtonClick);
            }
        }

        private void OnDestroy()
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(HandleButtonClick);
            }
        }

        /// <summary>
        /// 绑定槽位索引与词条内容，并按稀有度刷新配色。
        /// </summary>
        public void Bind(int slotIndex, UpgradeDefinition definition, int currentStack, Sprite icon = null)
        {
            _slotIndex = slotIndex;
            _isHovered = false;
            _isSelectedHighlight = false;
            _isDimmed = false;
            _isInteractive = definition != null;

            if (_button != null)
            {
                _button.interactable = _isInteractive;
            }

            if (definition == null)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);
            ApplyRarityPalette(definition.Rarity);

            if (_keyBadgeText != null)
            {
                _keyBadgeText.text = (slotIndex + 1).ToString();
            }

            if (_rarityBadgeText != null)
            {
                _rarityBadgeText.text = DefaultUpgradeTable.GetRarityName(definition.Rarity);
            }

            if (_titleText != null)
            {
                _titleText.text = definition.Title;
            }

            if (_categoryAndStackText != null)
            {
                string categoryName = DefaultUpgradeTable.GetCategoryName(definition.Category);
                if (definition.MaxStacks > 0)
                {
                    int nextStack = currentStack + 1;
                    string colorHex = nextStack >= definition.MaxStacks ? "#FBBF24" : "#4ADE80";
                    _categoryAndStackText.text = $"{categoryName}  ·  <color={colorHex}>Lv.{currentStack} → Lv.{nextStack}</color>";
                }
                else
                {
                    _categoryAndStackText.text = $"{categoryName}  ·  即时生效";
                }
            }

            if (_descriptionText != null)
            {
                _descriptionText.text = definition.Description;
            }

            if (_iconImage != null)
            {
                _iconImage.sprite = icon;
                _iconImage.enabled = icon != null;
            }

            ResetVisualInstant();
        }

        /// <summary>设置选中反馈状态（selected=true 高亮放大，否则淡出变暗）。</summary>
        public void SetSelectionFeedback(bool isSelected)
        {
            _isInteractive = false;
            _isSelectedHighlight = isSelected;
            _isDimmed = !isSelected;

            if (_button != null)
            {
                _button.interactable = false;
            }
        }

        /// <summary>由面板在 unscaled Update 中统一驱动悬停与选中动画。</summary>
        public void TickVisual(float unscaledDeltaTime)
        {
            float targetScale = 1f;
            float targetLift = 0f;
            float targetGroupAlpha = 1f;
            float targetGlow = 0f;

            if (_isSelectedHighlight)
            {
                targetScale = _selectedScale;
                targetLift = _hoverLiftPixels;
                targetGlow = _glowBaseColor.a;
            }
            else if (_isDimmed)
            {
                targetScale = 0.97f;
                targetGroupAlpha = 0.35f;
                targetGlow = 0f;
            }
            else if (_isHovered && _isInteractive)
            {
                targetScale = _hoverScale;
                targetLift = _hoverLiftPixels;
                targetGlow = _glowBaseColor.a;
            }

            float t = 1f - Mathf.Exp(-_animSpeed * Mathf.Max(0f, unscaledDeltaTime));

            if (_visualRoot != null)
            {
                Vector3 currentScale = _visualRoot.localScale;
                float nextScale = Mathf.Lerp(currentScale.x, targetScale, t);
                _visualRoot.localScale = new Vector3(nextScale, nextScale, 1f);

                if (_hasCapturedBasePos)
                {
                    Vector2 targetPos = _baseAnchoredPos + new Vector2(0f, targetLift);
                    _visualRoot.anchoredPosition = Vector2.Lerp(_visualRoot.anchoredPosition, targetPos, t);
                }
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = Mathf.Lerp(_canvasGroup.alpha, targetGroupAlpha, t);
            }

            _targetGlowAlpha = targetGlow;
            _currentGlowAlpha = Mathf.Lerp(_currentGlowAlpha, _targetGlowAlpha, t);
            if (_glowOverlayImage != null)
            {
                Color c = _glowBaseColor;
                c.a = _currentGlowAlpha;
                _glowOverlayImage.color = c;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_isInteractive)
            {
                _isHovered = true;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
        }

        private void HandleButtonClick()
        {
            if (!_isInteractive)
            {
                return;
            }

            OnCardClicked?.Invoke(_slotIndex);
        }

        private void ApplyRarityPalette(int rarity)
        {
            Color accent;
            Color bg;
            Color glow;
            Color keyBg;

            switch (rarity)
            {
                case UpgradeRarity.Rare:
                    accent = RareAccent;
                    bg = RareBg;
                    glow = RareGlow;
                    keyBg = RareKeyBg;
                    break;
                case UpgradeRarity.Epic:
                    accent = EpicAccent;
                    bg = EpicBg;
                    glow = EpicGlow;
                    keyBg = EpicKeyBg;
                    break;
                default:
                    accent = CommonAccent;
                    bg = CommonBg;
                    glow = CommonGlow;
                    keyBg = CommonKeyBg;
                    break;
            }

            _glowBaseColor = glow;

            if (_cardBgImage != null) _cardBgImage.color = bg;
            if (_rarityBorderImage != null) _rarityBorderImage.color = accent;
            if (_topAccentBarImage != null) _topAccentBarImage.color = accent;
            if (_rarityBadgeText != null) _rarityBadgeText.color = accent;
            if (_keyBadgeBgImage != null) _keyBadgeBgImage.color = keyBg;
        }

        private void ResetVisualInstant()
        {
            if (_visualRoot != null)
            {
                _visualRoot.localScale = Vector3.one;
                if (_hasCapturedBasePos)
                {
                    _visualRoot.anchoredPosition = _baseAnchoredPos;
                }
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 1f;
            }

            _currentGlowAlpha = 0f;
            _targetGlowAlpha = 0f;
            if (_glowOverlayImage != null)
            {
                Color c = _glowBaseColor;
                c.a = 0f;
                _glowOverlayImage.color = c;
            }
        }
    }
}
