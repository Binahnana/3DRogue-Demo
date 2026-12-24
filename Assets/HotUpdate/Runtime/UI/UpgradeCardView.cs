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

        // 统一暗金末日工业风：烟熏黑铁基底，靠边框/顶条/高光拉开普通与金卡、红卡的仪式感。
        private static readonly Color CommonAccent = new Color(0.620f, 0.560f, 0.460f, 1f);    // 钝铁灰铜
        private static readonly Color CommonBg = new Color(0.115f, 0.102f, 0.086f, 0.94f);
        private static readonly Color CommonGlow = new Color(0.720f, 0.620f, 0.460f, 0.10f);
        private static readonly Color CommonKeyBg = new Color(0.240f, 0.205f, 0.165f, 1f);

        private static readonly Color RareAccent = new Color(0.320f, 0.720f, 0.960f, 1f);      // 工业冷钢蓝
        private static readonly Color RareBg = new Color(0.085f, 0.145f, 0.205f, 0.95f);
        private static readonly Color RareGlow = new Color(0.320f, 0.720f, 0.960f, 0.18f);
        private static readonly Color RareKeyBg = new Color(0.120f, 0.320f, 0.480f, 1f);

        private static readonly Color EpicAccent = new Color(0.780f, 0.520f, 0.980f, 1f);      // 史诗紫晶
        private static readonly Color EpicBg = new Color(0.180f, 0.100f, 0.250f, 0.95f);
        private static readonly Color EpicGlow = new Color(0.780f, 0.520f, 0.980f, 0.24f);
        private static readonly Color EpicKeyBg = new Color(0.380f, 0.160f, 0.540f, 1f);

        private static readonly Color LegendaryAccent = new Color(0.984f, 0.784f, 0.259f, 1f); // 鎏金传说 #FBC842
        private static readonly Color LegendaryBg = new Color(0.260f, 0.195f, 0.080f, 0.96f);
        private static readonly Color LegendaryGlow = new Color(1.000f, 0.830f, 0.340f, 0.30f);
        private static readonly Color LegendaryKeyBg = new Color(0.580f, 0.390f, 0.060f, 1f);

        private static readonly Color MythicAccent = new Color(0.965f, 0.310f, 0.360f, 1f);    // 绯红神话 #F64F5C
        private static readonly Color MythicBg = new Color(0.300f, 0.090f, 0.120f, 0.97f);
        private static readonly Color MythicGlow = new Color(1.000f, 0.380f, 0.420f, 0.34f);
        private static readonly Color MythicKeyBg = new Color(0.640f, 0.070f, 0.180f, 1f);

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
        private bool _isPointerOver;
        private bool _isInteractive = true;
        private bool _isSelectedHighlight;
        private bool _isDimmed;
        private bool _isRevealing;
        private float _revealDelay;
        private float _revealDuration = 0.24f;
        private float _revealElapsed;
        private float _revealOffsetY = -52f;
        private float _revealStartScale = 0.84f;
        private float _readyFlashTimer;
        private float _targetGlowAlpha;
        private float _currentGlowAlpha;
        private Color _glowBaseColor = CommonGlow;
        private Vector2 _baseAnchoredPos;
        private bool _hasCapturedBasePos;

        private const float ReadyFlashDuration = 0.22f;

        private void Awake()
        {
            if (_visualRoot == null)
            {
                _visualRoot = transform as RectTransform;
            }

            if (_visualRoot != null && !_hasCapturedBasePos)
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
                _baseAnchoredPos = _visualRoot.anchoredPosition;
                _hasCapturedBasePos = true;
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
        /// 绑定槽位索引与词条内容，并按稀有度刷新配色（可选拼接觉醒线索）。
        /// </summary>
        public void Bind(int slotIndex, UpgradeDefinition definition, int currentStack, Sprite icon = null, string synergyCue = null)
        {
            _slotIndex = slotIndex;
            _isPointerOver = false;
            _isSelectedHighlight = false;
            _isDimmed = false;
            _isRevealing = false;
            _readyFlashTimer = 0f;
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
                if (!string.IsNullOrEmpty(synergyCue))
                {
                    _descriptionText.text = $"{definition.Description}\n\n<size=19>{synergyCue}</size>";
                }
                else
                {
                    _descriptionText.text = definition.Description;
                }
            }

            if (_iconImage != null)
            {
                _iconImage.sprite = icon;
                _iconImage.enabled = icon != null;
            }

            ResetVisualInstant();
        }

        /// <summary>设置卡片当前是否可交互（同步 Button.interactable）。</summary>
        public void SetInteractive(bool interactive)
        {
            _isInteractive = interactive && gameObject.activeSelf;
            if (_button != null)
            {
                _button.interactable = _isInteractive;
            }
        }

        /// <summary>准备卡片分批展开入场动画，立即置于入场前隐藏初态并禁用交互。</summary>
        public void PrepareForReveal(float delay, float duration, float offsetY, float startScale)
        {
            _isRevealing = true;
            _revealDelay = Mathf.Max(0f, delay);
            _revealDuration = Mathf.Max(0.05f, duration);
            _revealElapsed = 0f;
            _revealOffsetY = offsetY;
            _revealStartScale = startScale;
            _readyFlashTimer = 0f;

            if (!_hasCapturedBasePos && _visualRoot != null)
            {
                _baseAnchoredPos = _visualRoot.anchoredPosition;
                _hasCapturedBasePos = true;
            }

            ApplyPreRevealVisualState();
            SetInteractive(false);
        }

        /// <summary>触发约 0.22s 的柔和稀有度光晕脉冲，提示玩家此时已可点击选择。</summary>
        public void PlayUnlockPulse()
        {
            _readyFlashTimer = ReadyFlashDuration;
        }

        /// <summary>设置选中反馈状态（selected=true 高亮放大，否则淡出变暗）。</summary>
        public void SetSelectionFeedback(bool isSelected)
        {
            _isRevealing = false;
            _readyFlashTimer = 0f;
            _isInteractive = false;
            _isSelectedHighlight = isSelected;
            _isDimmed = !isSelected;

            if (_button != null)
            {
                _button.interactable = false;
            }
        }

        /// <summary>由面板在 unscaled Update 中统一驱动入场、解锁脉冲、悬停与选中动画。</summary>
        public void TickVisual(float unscaledDeltaTime)
        {
            float dt = Mathf.Max(0f, unscaledDeltaTime);

            if (_isRevealing)
            {
                _revealElapsed += dt;
                if (_revealElapsed < _revealDelay)
                {
                    ApplyPreRevealVisualState();
                    return;
                }

                float rawT = Mathf.Clamp01((_revealElapsed - _revealDelay) / _revealDuration);
                if (rawT >= 1f)
                {
                    ResetVisualInstant();
                    _isRevealing = false;
                    return;
                }

                // 快速淡入
                float alphaT = Mathf.Clamp01(rawT / 0.55f);
                float alpha = 1f - (1f - alphaT) * (1f - alphaT);

                // EaseOutCubic 位移
                float inv = 1f - rawT;
                float easeOutCubic = 1f - inv * inv * inv;
                float offsetY = Mathf.Lerp(_revealOffsetY, 0f, easeOutCubic);

                // 轻微 EaseOutBack 缩放（0.84 -> 1.0 时峰值约 1.02 再回落至 1.0）
                const float c1 = 1.9f;
                const float c3 = c1 + 1f;
                float easeOutBack = 1f + c3 * inv * inv * (-inv) + c1 * inv * inv;
                float scale = Mathf.LerpUnclamped(_revealStartScale, 1f, easeOutBack);

                // 落地瞬间柔和稀有度光晕闪动
                float landingT = Mathf.Clamp01((rawT - 0.38f) / 0.62f);
                float flash = Mathf.Sin(landingT * Mathf.PI);
                float revealGlow = _glowBaseColor.a * 0.9f * flash;

                if (_canvasGroup != null)
                {
                    _canvasGroup.alpha = alpha;
                }

                if (_visualRoot != null)
                {
                    _visualRoot.localScale = new Vector3(scale, scale, 1f);
                    if (_hasCapturedBasePos)
                    {
                        _visualRoot.anchoredPosition = _baseAnchoredPos + new Vector2(0f, offsetY);
                    }
                }

                _targetGlowAlpha = revealGlow;
                _currentGlowAlpha = revealGlow;
                if (_glowOverlayImage != null)
                {
                    Color c = _glowBaseColor;
                    c.a = _currentGlowAlpha;
                    _glowOverlayImage.color = c;
                }

                return;
            }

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
            else if (_isPointerOver && _isInteractive)
            {
                targetScale = _hoverScale;
                targetLift = _hoverLiftPixels;
                targetGlow = _glowBaseColor.a;
            }

            float pulseGlow = 0f;
            if (_readyFlashTimer > 0f)
            {
                _readyFlashTimer = Mathf.Max(0f, _readyFlashTimer - dt);
                float pulseT = _readyFlashTimer / ReadyFlashDuration;
                pulseGlow = _glowBaseColor.a * 1.15f * Mathf.Sin(pulseT * Mathf.PI);
                targetGlow = Mathf.Max(targetGlow, pulseGlow);
            }

            float t = 1f - Mathf.Exp(-_animSpeed * dt);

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
            _currentGlowAlpha = Mathf.Max(Mathf.Lerp(_currentGlowAlpha, _targetGlowAlpha, t), pulseGlow);
            if (_glowOverlayImage != null)
            {
                Color c = _glowBaseColor;
                c.a = _currentGlowAlpha;
                _glowOverlayImage.color = c;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isPointerOver = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isPointerOver = false;
        }

        private void HandleButtonClick()
        {
            if (!_isInteractive || _isRevealing)
            {
                return;
            }

            OnCardClicked?.Invoke(_slotIndex);
        }

        private void ApplyPreRevealVisualState()
        {
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
            }

            if (_visualRoot != null)
            {
                _visualRoot.localScale = new Vector3(_revealStartScale, _revealStartScale, 1f);
                if (_hasCapturedBasePos)
                {
                    _visualRoot.anchoredPosition = _baseAnchoredPos + new Vector2(0f, _revealOffsetY);
                }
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
                case UpgradeRarity.Legendary:
                    accent = LegendaryAccent;
                    bg = LegendaryBg;
                    glow = LegendaryGlow;
                    keyBg = LegendaryKeyBg;
                    break;
                case UpgradeRarity.Mythic:
                    accent = MythicAccent;
                    bg = MythicBg;
                    glow = MythicGlow;
                    keyBg = MythicKeyBg;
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
