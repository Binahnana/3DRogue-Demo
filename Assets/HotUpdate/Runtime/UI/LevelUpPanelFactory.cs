using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 三选一升级面板运行时构建工厂（统一 SciFiMenuStyle 切角青灰玻璃风格，显式锚点定位零塌缩）。
    /// </summary>
    public static class LevelUpPanelFactory
    {
        private const int PanelSortingOrder = 50;
        private const int CardCount = 3;
        private const float CardWidth = 380f;
        private const float CardHeight = 480f;
        private const float CardSpacing = 36f;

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

            // DimmerBackdrop
            GameObject backdropGo = new GameObject("DimmerBackdrop", typeof(RectTransform), typeof(Image));
            backdropGo.transform.SetParent(panelGo.transform, false);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.GetComponent<Image>();
            backdropImg.color = SciFiMenuStyle.BackdropColor;
            backdropImg.raycastTarget = true;

            // ContentRoot (统一外层切角玻璃主框 1340 x 748)
            GameObject contentGo = new GameObject("ContentRoot", typeof(RectTransform), typeof(Image));
            contentGo.transform.SetParent(panelGo.transform, false);
            RectTransform contentRect = contentGo.GetComponent<RectTransform>();
            SetAnchoredRect(contentRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1340f, 748f));
            Image contentBg = contentGo.GetComponent<Image>();
            SciFiMenuStyle.ApplyPanelStyle(contentBg);
            contentBg.raycastTarget = true;

            // Header (顶部 88px)
            GameObject headerGo = new GameObject("Header", typeof(RectTransform));
            headerGo.transform.SetParent(contentGo.transform, false);
            SetAnchoredRect(headerGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(-64f, 88f));

            TMP_Text titleText = CreateText("TitleText", headerGo.transform, font, "升级选择", 46f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            SetAnchoredRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 54f));

            TMP_Text subtitleText = CreateText("SubtitleText", headerGo.transform, font, "Lv.1", 21f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.Center);
            SetAnchoredRect(subtitleText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 30f));

            // CardRow (居中 1212 x 480)
            GameObject cardRowGo = new GameObject("CardRow", typeof(RectTransform));
            cardRowGo.transform.SetParent(contentGo.transform, false);
            float totalRowWidth = CardWidth * CardCount + CardSpacing * (CardCount - 1);
            SetAnchoredRect(cardRowGo.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(totalRowWidth, CardHeight));

            var cardViews = new UpgradeCardView[CardCount];
            for (int i = 0; i < CardCount; i++)
            {
                float x = (i - (CardCount - 1) * 0.5f) * (CardWidth + CardSpacing);
                cardViews[i] = CreateCardView(cardRowGo.transform, i, x, font);
            }

            // Footer (底部 96px：刷新按钮 + 键位提示)
            GameObject footerGo = new GameObject("Footer", typeof(RectTransform));
            footerGo.transform.SetParent(contentGo.transform, false);
            SetAnchoredRect(footerGo.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(-64f, 92f));

            GameObject rerollBtnGo = new GameObject("RerollBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            rerollBtnGo.transform.SetParent(footerGo.transform, false);
            SetAnchoredRect(rerollBtnGo.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(268f, 44f));
            Image rerollBg = rerollBtnGo.GetComponent<Image>();
            rerollBg.raycastTarget = true;
            Button rerollBtn = rerollBtnGo.GetComponent<Button>();
            rerollBtn.targetGraphic = rerollBg;
            Navigation rerollNav = rerollBtn.navigation;
            rerollNav.mode = Navigation.Mode.None;
            rerollBtn.navigation = rerollNav;
            SciFiMenuStyle.ApplyButtonStyle(rerollBtn, rerollBg);

            string initialRerollText = ControlSchemeDetector.IsTouchControlsActive ? "刷新选项  (剩余 3)" : "刷新选项 [R]  (剩余 3)";
            TMP_Text rerollBtnText = CreateText("Label", rerollBtnGo.transform, font, initialRerollText, 19f, FontStyles.Bold, SciFiMenuStyle.AccentCyan, TextAlignmentOptions.Center);
            StretchFull(rerollBtnText.rectTransform);

            string initialHintText = ControlSchemeDetector.IsTouchControlsActive
                ? "点击卡片选择强化  ·  点击上方按钮刷新选项"
                : "点击卡片或按  [1] [2] [3]  选择   ·   按  [R]  刷新选项";
            TMP_Text hintText = CreateText("HintText", footerGo.transform, font, initialHintText, 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.Center);
            SetAnchoredRect(hintText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 34f));

            // 控制器挂载与初始化
            LevelUpPanelController controller = panelGo.AddComponent<LevelUpPanelController>();
            controller.InitializeReferences(
                panelCanvas,
                canvasGroup,
                contentRect,
                titleText,
                subtitleText,
                hintText,
                cardViews,
                rerollBtn,
                rerollBtnText);

            return controller;
        }

        private static UpgradeCardView CreateCardView(Transform parent, int slotIndex, float anchoredX, TMP_FontAsset font)
        {
            // 外层槽位（固定尺寸与水平位置，动画不改它的位置）
            GameObject slotGo = new GameObject($"UpgradeCard_{slotIndex}", typeof(RectTransform));
            slotGo.transform.SetParent(parent, false);
            SetAnchoredRect(slotGo.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(anchoredX, 0f), new Vector2(CardWidth, CardHeight));

            // 内层 VisualRoot（使用统一科幻切角 CardSprite，悬停放大只动这一层）
            GameObject visualGo = new GameObject("VisualRoot", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(Button));
            visualGo.transform.SetParent(slotGo.transform, false);
            RectTransform visualRect = visualGo.GetComponent<RectTransform>();
            StretchFull(visualRect);

            Image cardBg = visualGo.GetComponent<Image>();
            cardBg.sprite = SciFiMenuStyle.CardSprite;
            cardBg.type = Image.Type.Sliced;
            cardBg.color = new Color(0.11f, 0.25f, 0.30f, 0.92f);
            cardBg.raycastTarget = true;

            Button button = visualGo.GetComponent<Button>();
            button.targetGraphic = cardBg;
            button.transition = Selectable.Transition.None;
            Navigation nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;

            CanvasGroup cardGroup = visualGo.GetComponent<CanvasGroup>();

            // 顶部稀有度色条
            Image topAccentBar = CreateBar("TopAccentBar", visualGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(4f, -4f), new Vector2(-28f, 6f), SciFiMenuStyle.AccentCyan);

            // GlowOverlay
            GameObject glowGo = new GameObject("GlowOverlay", typeof(RectTransform), typeof(Image));
            glowGo.transform.SetParent(visualGo.transform, false);
            StretchFull(glowGo.GetComponent<RectTransform>());
            Image glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = SciFiMenuStyle.CardSprite;
            glowImg.type = Image.Type.Sliced;
            glowImg.color = new Color(1f, 1f, 1f, 0f);
            glowImg.raycastTarget = false;

            // TopMetaRow (RarityBadge + KeyBadge)
            GameObject metaGo = new GameObject("TopMetaRow", typeof(RectTransform));
            metaGo.transform.SetParent(visualGo.transform, false);
            SetAnchoredRect(metaGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(-56f, 36f));

            TMP_Text rarityBadge = CreateText("RarityBadge", metaGo.transform, font, "普通", 19f, FontStyles.Bold, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(rarityBadge.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-48f, 0f));

            GameObject keyBadgeGo = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image));
            keyBadgeGo.transform.SetParent(metaGo.transform, false);
            SetAnchoredRect(keyBadgeGo.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(38f, 38f));
            Image keyBadgeBg = keyBadgeGo.GetComponent<Image>();
            keyBadgeBg.sprite = SciFiMenuStyle.CardSprite;
            keyBadgeBg.type = Image.Type.Sliced;
            keyBadgeBg.color = new Color(0.18f, 0.42f, 0.48f, 1f);
            keyBadgeBg.raycastTarget = false;

            TMP_Text keyBadgeText = CreateText("KeyText", keyBadgeGo.transform, font, (slotIndex + 1).ToString(), 18f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            StretchFull(keyBadgeText.rectTransform);

            // Title
            TMP_Text cardTitle = CreateText("CardTitleText", visualGo.transform, font, "词条名称", 32f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            SetAnchoredRect(cardTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(-56f, 48f));

            // Category & Stack
            TMP_Text categoryAndStack = CreateText("CategoryAndStackText", visualGo.transform, font, "火力  ·  Lv.0 → Lv.1", 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.Center);
            SetAnchoredRect(categoryAndStack.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(-56f, 32f));

            // Divider
            CreateBar("Divider", visualGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(-56f, 1.5f), new Color(0.482f, 0.914f, 0.969f, 0.28f));

            // Description
            TMP_Text descText = CreateText("DescriptionText", visualGo.transform, font, "词条效果描述", 23f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.TopLeft);
            RectTransform descRect = descText.rectTransform;
            descRect.anchorMin = new Vector2(0f, 0f);
            descRect.anchorMax = new Vector2(1f, 1f);
            descRect.offsetMin = new Vector2(28f, 32f);
            descRect.offsetMax = new Vector2(-28f, -224f);
            descText.textWrappingMode = TextWrappingModes.Normal;
            descText.lineSpacing = 14f;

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

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static TMP_FontAsset ResolveDefaultFont()
        {
            return TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;
        }
    }
}
