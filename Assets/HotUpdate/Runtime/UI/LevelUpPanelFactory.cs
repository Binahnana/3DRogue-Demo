using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 三选一升级面板运行时构建工厂：当场景未预置 LevelUpPanelController 时，按 1920x1080 规范自动在 /Canvas 下生成独立子 Canvas。
    /// </summary>
    public static class LevelUpPanelFactory
    {
        private const int PanelSortingOrder = 50;
        private const int CardCount = 3;
        private const float CardWidth = 380f;
        private const float CardHeight = 480f;
        private const float CardSpacing = 36f;

        private static readonly Color BackdropColor = new Color(0.027f, 0.043f, 0.078f, 0.78f);   // #070B14
        private static readonly Color TitleColor = new Color(0.973f, 0.980f, 0.988f, 1f);         // #F8FAFC
        private static readonly Color MutedTextColor = new Color(0.580f, 0.639f, 0.722f, 1f);     // #94A3B8
        private static readonly Color BodyTextColor = new Color(0.886f, 0.910f, 0.941f, 1f);      // #E2E8F0
        private static readonly Color CardBgColor = new Color(0.067f, 0.094f, 0.153f, 1f);        // #111827
        private static readonly Color BorderColor = new Color(0.580f, 0.639f, 0.722f, 1f);        // #94A3B8
        private static readonly Color KeyBgColor = new Color(0.200f, 0.255f, 0.333f, 1f);         // #334155

        /// <summary>
        /// 查找场景中已有面板；若不存在则自动创建并初始化。
        /// </summary>
        public static LevelUpPanelController CreateOrFind()
        {
            var existing = Object.FindFirstObjectByType<LevelUpPanelController>();
            if (existing != null)
            {
                return existing;
            }

            EnsureEventSystem();
            Canvas rootCanvas = FindOrCreateRootCanvas();
            TMP_FontAsset font = ResolveDefaultFont();

            // Panel Root (独立子 Canvas + GraphicRaycaster + CanvasGroup)
            GameObject panelGo = new GameObject("LevelUpPanel", typeof(RectTransform));
            panelGo.transform.SetParent(rootCanvas.transform, false);
            RectTransform panelRect = panelGo.GetComponent<RectTransform>();
            StretchFull(panelRect);

            Canvas panelCanvas = panelGo.AddComponent<Canvas>();
            panelCanvas.overrideSorting = true;
            panelCanvas.sortingOrder = PanelSortingOrder;
            panelGo.AddComponent<GraphicRaycaster>();
            CanvasGroup canvasGroup = panelGo.AddComponent<CanvasGroup>();

            // DimmerBackdrop (阻断底层点击)
            GameObject backdropGo = new GameObject("DimmerBackdrop", typeof(RectTransform), typeof(Image));
            backdropGo.transform.SetParent(panelGo.transform, false);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.GetComponent<Image>();
            backdropImg.color = BackdropColor;
            backdropImg.raycastTarget = true;

            // ContentRoot (1280 x 720 居中，直接用显式 anchoredPosition 定位 Header / CardRow / Footer，彻底规避嵌套 LayoutGroup 塌缩)
            GameObject contentGo = new GameObject("ContentRoot", typeof(RectTransform));
            contentGo.transform.SetParent(panelGo.transform, false);
            RectTransform contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0.5f, 0.5f);
            contentRect.anchorMax = new Vector2(0.5f, 0.5f);
            contentRect.pivot = new Vector2(0.5f, 0.5f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(1280f, 700f);

            // Header (顶部 96px)
            GameObject headerGo = new GameObject("Header", typeof(RectTransform));
            headerGo.transform.SetParent(contentGo.transform, false);
            RectTransform headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.anchoredPosition = Vector2.zero;
            headerRect.sizeDelta = new Vector2(0f, 96f);

            TMP_Text titleText = CreateText("TitleText", headerGo.transform, font, "升级选择", 48f, FontStyles.Bold, TitleColor, TextAlignmentOptions.Center);
            SetAnchoredRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 58f));

            TMP_Text subtitleText = CreateText("SubtitleText", headerGo.transform, font, "Lv.1", 22f, FontStyles.Normal, MutedTextColor, TextAlignmentOptions.Center);
            SetAnchoredRect(subtitleText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 34f));

            // CardRow (居中 1212 x 480，手动按 X 坐标精确排列 3 张卡，永不重叠/飞偏)
            GameObject cardRowGo = new GameObject("CardRow", typeof(RectTransform));
            cardRowGo.transform.SetParent(contentGo.transform, false);
            RectTransform cardRowRect = cardRowGo.GetComponent<RectTransform>();
            cardRowRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRowRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRowRect.pivot = new Vector2(0.5f, 0.5f);
            cardRowRect.anchoredPosition = new Vector2(0f, -14f);
            float totalRowWidth = CardWidth * CardCount + CardSpacing * (CardCount - 1);
            cardRowRect.sizeDelta = new Vector2(totalRowWidth, CardHeight);

            var cardViews = new UpgradeCardView[CardCount];
            for (int i = 0; i < CardCount; i++)
            {
                float x = (i - (CardCount - 1) * 0.5f) * (CardWidth + CardSpacing);
                cardViews[i] = CreateCardView(cardRowGo.transform, i, x, font);
            }

            // Footer (底部 48px)
            GameObject footerGo = new GameObject("Footer", typeof(RectTransform));
            footerGo.transform.SetParent(contentGo.transform, false);
            RectTransform footerRect = footerGo.GetComponent<RectTransform>();
            footerRect.anchorMin = new Vector2(0f, 0f);
            footerRect.anchorMax = new Vector2(1f, 0f);
            footerRect.pivot = new Vector2(0.5f, 0f);
            footerRect.anchoredPosition = Vector2.zero;
            footerRect.sizeDelta = new Vector2(0f, 44f);

            TMP_Text hintText = CreateText("HintText", footerGo.transform, font, "点击卡片或按  [1]  [2]  [3]  选择", 20f, FontStyles.Normal, MutedTextColor, TextAlignmentOptions.Center);
            StretchFull(hintText.rectTransform);

            // 控制器挂载与初始化
            LevelUpPanelController controller = panelGo.AddComponent<LevelUpPanelController>();
            controller.InitializeReferences(
                panelCanvas,
                canvasGroup,
                contentRect,
                titleText,
                subtitleText,
                hintText,
                cardViews);

            return controller;
        }

        private static UpgradeCardView CreateCardView(Transform parent, int slotIndex, float anchoredX, TMP_FontAsset font)
        {
            // 外层槽位（固定尺寸与水平位置，动画不改它的位置）
            GameObject slotGo = new GameObject($"UpgradeCard_{slotIndex}", typeof(RectTransform));
            slotGo.transform.SetParent(parent, false);
            RectTransform slotRect = slotGo.GetComponent<RectTransform>();
            slotRect.anchorMin = new Vector2(0.5f, 0.5f);
            slotRect.anchorMax = new Vector2(0.5f, 0.5f);
            slotRect.pivot = new Vector2(0.5f, 0.5f);
            slotRect.anchoredPosition = new Vector2(anchoredX, 0f);
            slotRect.sizeDelta = new Vector2(CardWidth, CardHeight);

            // 内层 VisualRoot（悬停放大/上移只动这一层，与外层定位彻底解耦）
            GameObject visualGo = new GameObject("VisualRoot", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(Button));
            visualGo.transform.SetParent(slotGo.transform, false);
            RectTransform visualRect = visualGo.GetComponent<RectTransform>();
            StretchFull(visualRect);

            Image cardBg = visualGo.GetComponent<Image>();
            cardBg.color = CardBgColor;
            cardBg.raycastTarget = true;

            Button button = visualGo.GetComponent<Button>();
            button.targetGraphic = cardBg;
            button.transition = Selectable.Transition.None;
            Navigation nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;

            CanvasGroup cardGroup = visualGo.GetComponent<CanvasGroup>();

            // RarityBorder (四条细边代替贴图九宫格)
            Image topAccentBar = CreateBar("TopAccentBar", visualGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 8f), BorderColor);
            CreateBar("BottomBorder", visualGo.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 2f), BorderColor);
            CreateBar("LeftBorder", visualGo.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(2f, 0f), BorderColor);
            CreateBar("RightBorder", visualGo.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(2f, 0f), BorderColor);

            // GlowOverlay
            GameObject glowGo = new GameObject("GlowOverlay", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(visualGo.transform, false);
            StretchFull(glowGo.GetComponent<RectTransform>());
            Image glowImg = glowGo.GetComponent<Image>();
            glowImg.color = new Color(1f, 1f, 1f, 0f);
            glowImg.raycastTarget = false;

            // TopMetaRow (RarityBadge + KeyBadge)
            GameObject metaGo = new GameObject("TopMetaRow", typeof(RectTransform));
            metaGo.transform.SetParent(visualGo.transform, false);
            SetAnchoredRect(metaGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(-56f, 36f));

            TMP_Text rarityBadge = CreateText("RarityBadge", metaGo.transform, font, "普通", 19f, FontStyles.Bold, BorderColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(rarityBadge.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-48f, 0f));

            GameObject keyBadgeGo = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image));
            keyBadgeGo.transform.SetParent(metaGo.transform, false);
            SetAnchoredRect(keyBadgeGo.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(36f, 36f));
            Image keyBadgeBg = keyBadgeGo.GetComponent<Image>();
            keyBadgeBg.color = KeyBgColor;
            keyBadgeBg.raycastTarget = false;

            TMP_Text keyBadgeText = CreateText("KeyText", keyBadgeGo.transform, font, (slotIndex + 1).ToString(), 18f, FontStyles.Bold, TitleColor, TextAlignmentOptions.Center);
            StretchFull(keyBadgeText.rectTransform);

            // Title
            TMP_Text cardTitle = CreateText("CardTitleText", visualGo.transform, font, "词条名称", 32f, FontStyles.Bold, TitleColor, TextAlignmentOptions.Center);
            SetAnchoredRect(cardTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(-56f, 48f));

            // Category & Stack
            TMP_Text categoryAndStack = CreateText("CategoryAndStackText", visualGo.transform, font, "火力  ·  Lv.0 → Lv.1", 19f, FontStyles.Normal, MutedTextColor, TextAlignmentOptions.Center);
            SetAnchoredRect(categoryAndStack.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(-56f, 32f));

            // Divider
            GameObject dividerGo = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            dividerGo.transform.SetParent(visualGo.transform, false);
            SetAnchoredRect(dividerGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(-56f, 2f));
            Image dividerImg = dividerGo.GetComponent<Image>();
            dividerImg.color = new Color(0.580f, 0.639f, 0.722f, 0.25f);
            dividerImg.raycastTarget = false;

            // Description
            TMP_Text descText = CreateText("DescriptionText", visualGo.transform, font, "词条效果描述", 23f, FontStyles.Normal, BodyTextColor, TextAlignmentOptions.TopLeft);
            RectTransform descRect = descText.rectTransform;
            descRect.anchorMin = new Vector2(0f, 0f);
            descRect.anchorMax = new Vector2(1f, 1f);
            descRect.offsetMin = new Vector2(28f, 32f);
            descRect.offsetMax = new Vector2(-28f, -224f);
            descText.textWrappingMode = TextWrappingModes.Normal;
            descText.lineSpacing = 14f;

            // UpgradeCardView 挂在 visualGo 上，保证 IPointerEnterHandler 与 Button 点击直接生效
            UpgradeCardView view = visualGo.AddComponent<UpgradeCardView>();
            view.InitializeReferences(
                button,
                cardGroup,
                visualRect,
                cardBg,
                null,
                topAccentBar,
                glowImg,
                keyBadgeBg,
                null,
                rarityBadge,
                keyBadgeText,
                cardTitle,
                categoryAndStack,
                descText);

            return view;
        }

        private static Image CreateBar(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            SetAnchoredRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static TMP_Text CreateText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string content,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null)
            {
                tmp.font = font;
            }
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableAutoSizing = false;
            tmp.raycastTarget = false;
            tmp.richText = true;
            return tmp;
        }

        private static void SetAnchoredRect(
            RectTransform rt,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Canvas FindOrCreateRootCanvas()
        {
            GameObject namedCanvas = GameObject.Find("Canvas");
            if (namedCanvas != null)
            {
                Canvas c = namedCanvas.GetComponent<Canvas>();
                if (c != null)
                {
                    return c;
                }
            }

            Canvas existing = Object.FindFirstObjectByType<Canvas>();
            if (existing != null && existing.isRootCanvas)
            {
                return existing;
            }

            GameObject go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null)
            {
                return;
            }

            GameObject esGo = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            esGo.name = "EventSystem";
        }

        private static TMP_FontAsset ResolveDefaultFont()
        {
            return TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;
        }
    }
}
