using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 右上角「合成 [TAB] / 设置 [ESC]」常驻按钮与弹窗菜单工厂（统一 SciFiMenuStyle 切角青灰玻璃风格）。
    /// </summary>
    public static class HudUtilityMenuFactory
    {
        private const int TopBarSortingOrder = 40;
        private const int MenuSortingOrder = 60;

        /// <summary>
        /// 查找已有菜单控制器；若不存在则在 /Canvas 下创建右上角按钮条与居中弹窗菜单。
        /// </summary>
        public static HudUtilityMenuController CreateOrFind()
        {
            var existing = Object.FindFirstObjectByType<HudUtilityMenuController>();
            if (existing != null)
            {
                return existing;
            }

            EnsureEventSystem();
            Canvas rootCanvas = FindOrCreateRootCanvas();
            TMP_FontAsset font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;

            // 1. 右上角常驻切角按钮条（独立子 Canvas，sortingOrder=40）
            GameObject topBarGo = new GameObject("HudUtilityBar", typeof(RectTransform));
            topBarGo.transform.SetParent(rootCanvas.transform, false);
            RectTransform topBarRect = topBarGo.GetComponent<RectTransform>();
            SetAnchoredRect(topBarRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(320f, 48f));

            Canvas topBarCanvas = topBarGo.AddComponent<Canvas>();
            topBarCanvas.overrideSorting = true;
            topBarCanvas.sortingOrder = TopBarSortingOrder;
            topBarGo.AddComponent<GraphicRaycaster>();

            HudUtilityMenuController controller = topBarGo.AddComponent<HudUtilityMenuController>();

            Button synergyQuickBtn = CreateButton("SynergyQuickBtn", topBarGo.transform, font, "合成 [TAB]", 18f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(synergyQuickBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(150f, 44f));
            synergyQuickBtn.onClick.AddListener(() => controller.OpenMenu(HudUtilityMenuController.TabSynergy));

            Button settingsQuickBtn = CreateButton("SettingsQuickBtn", topBarGo.transform, font, "设置 [ESC]", 18f, SciFiMenuStyle.LabelColor, out _);
            SetAnchoredRect(settingsQuickBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(158f, 44f));
            settingsQuickBtn.onClick.AddListener(() => controller.OpenMenu(HudUtilityMenuController.TabSettings));

            // 2. 全屏弹窗菜单（独立子 Canvas，sortingOrder=60，默认禁用）
            GameObject menuGo = new GameObject("HudUtilityMenuOverlay", typeof(RectTransform));
            menuGo.transform.SetParent(rootCanvas.transform, false);
            StretchFull(menuGo.GetComponent<RectTransform>());

            Canvas menuCanvas = menuGo.AddComponent<Canvas>();
            menuCanvas.overrideSorting = true;
            menuCanvas.sortingOrder = MenuSortingOrder;
            menuGo.AddComponent<GraphicRaycaster>();
            CanvasGroup menuCanvasGroup = menuGo.AddComponent<CanvasGroup>();

            // 点击遮罩空白处关闭菜单
            GameObject backdropGo = new GameObject("DimmerBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            backdropGo.transform.SetParent(menuGo.transform, false);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.GetComponent<Image>();
            backdropImg.color = SciFiMenuStyle.BackdropColor;
            backdropImg.raycastTarget = true;
            Button backdropBtn = backdropGo.GetComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(controller.CloseMenu);

            // 居中切角主面板 (1080 x 660)
            GameObject modalGo = new GameObject("ModalRoot", typeof(RectTransform), typeof(Image));
            modalGo.transform.SetParent(menuGo.transform, false);
            RectTransform modalRect = modalGo.GetComponent<RectTransform>();
            SetAnchoredRect(modalRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080f, 660f));
            Image modalBg = modalGo.GetComponent<Image>();
            SciFiMenuStyle.ApplyPanelStyle(modalBg);
            modalBg.raycastTarget = true;

            // 顶部标签栏
            GameObject tabBarGo = new GameObject("TabBar", typeof(RectTransform));
            tabBarGo.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(tabBarGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(-64f, 52f));

            Button synergyTabBtn = CreateButton("SynergyTabBtn", tabBarGo.transform, font, "合成说明", 22f, SciFiMenuStyle.TitleColor, out Image synergyTabBg);
            SetAnchoredRect(synergyTabBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(184f, 48f));
            synergyTabBtn.onClick.AddListener(() => controller.SwitchTab(HudUtilityMenuController.TabSynergy));

            Button settingsTabBtn = CreateButton("SettingsTabBtn", tabBarGo.transform, font, "游戏设置", 22f, SciFiMenuStyle.TitleColor, out Image settingsTabBg);
            SetAnchoredRect(settingsTabBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(198f, 0f), new Vector2(184f, 48f));
            settingsTabBtn.onClick.AddListener(() => controller.SwitchTab(HudUtilityMenuController.TabSettings));

            Button closeBtn = CreateButton("CloseBtn", tabBarGo.transform, font, "关闭 [ESC]", 19f, SciFiMenuStyle.LabelColor, out _);
            SetAnchoredRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(146f, 44f));
            closeBtn.onClick.AddListener(controller.CloseMenu);

            // 分隔线
            CreateBar("HeaderDivider", modalGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(-64f, 1.5f), new Color(0.482f, 0.914f, 0.969f, 0.25f));

            // 合成说明页
            GameObject synergyRoot = BuildSynergyTab(modalGo.transform, font, out HudUtilityMenuController.SynergyRowView[] synergyRows);

            // 游戏设置页
            GameObject settingsRoot = BuildSettingsTab(modalGo.transform, font, controller, out Slider volumeSlider, out TMP_Text volumeValueText);

            controller.InitializeViews(
                menuCanvas,
                menuCanvasGroup,
                synergyRoot,
                settingsRoot,
                synergyTabBg,
                settingsTabBg,
                volumeSlider,
                volumeValueText,
                synergyRows);

            return controller;
        }

        private static GameObject BuildSynergyTab(
            Transform modalParent,
            TMP_FontAsset font,
            out HudUtilityMenuController.SynergyRowView[] rows)
        {
            GameObject root = new GameObject("SynergyTabRoot", typeof(RectTransform));
            root.transform.SetParent(modalParent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(32f, 28f);
            rt.offsetMax = new Vector2(-32f, -106f);

            TMP_Text tip = CreateText("SynergyTip", root.transform, font, "满足任意一组双前置词条后，对应的传说觉醒卡将在升级池中优先保底出现。", 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(tip.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 34f));

            var evolutions = new List<UpgradeDefinition>(4);
            var all = DefaultUpgradeTable.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].IsEvolution)
                {
                    evolutions.Add(all[i]);
                }
            }

            rows = new HudUtilityMenuController.SynergyRowView[evolutions.Count];
            float cardHeight = 104f;
            float spacing = 12f;
            float totalContentHeight = evolutions.Count > 0
                ? evolutions.Count * cardHeight + (evolutions.Count - 1) * spacing + 8f
                : 0f;

            // 滚动视口（容纳 8 套以上传说觉醒合成卡片）
            GameObject viewportGo = new GameObject("SynergyScrollViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewportGo.transform.SetParent(root.transform, false);
            RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = new Vector2(0f, 0f);
            viewportRt.offsetMax = new Vector2(0f, -44f);
            Image viewportBg = viewportGo.GetComponent<Image>();
            viewportBg.color = new Color(0f, 0f, 0f, 0.001f);
            viewportBg.raycastTarget = true;

            GameObject contentGo = new GameObject("SynergyScrollContent", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            RectTransform contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, totalContentHeight);

            ScrollRect scrollRect = viewportGo.GetComponent<ScrollRect>();
            scrollRect.viewport = viewportRt;
            scrollRect.content = contentRt;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;

            for (int i = 0; i < evolutions.Count; i++)
            {
                UpgradeDefinition def = evolutions[i];
                float y = -i * (cardHeight + spacing);

                GameObject cardGo = new GameObject($"SynergyRow_{def.Id}", typeof(RectTransform), typeof(Image));
                cardGo.transform.SetParent(contentGo.transform, false);
                SetAnchoredRect(cardGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, cardHeight));

                Image bg = cardGo.GetComponent<Image>();
                bg.sprite = SciFiMenuStyle.CardSprite;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(0.11f, 0.25f, 0.30f, 0.85f);
                bg.raycastTarget = false;

                Image leftBorder = CreateBar("StatusBar", cardGo.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(5f, -18f), SciFiMenuStyle.LabelColor);

                TMP_Text title = CreateText("Title", cardGo.transform, font, $"{def.Title}  <size=17><color=#7EC9D6>[{DefaultUpgradeTable.GetCategoryName(def.Category)}]</color></size>", 24f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
                SetAnchoredRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -12f), new Vector2(280f, 34f));

                TMP_Text req = CreateText("Req", cardGo.transform, font, string.Empty, 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
                SetAnchoredRect(req.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(300f, -12f), new Vector2(-460f, 34f));

                TMP_Text status = CreateText("Status", cardGo.transform, font, "未解锁", 18f, FontStyles.Bold, SciFiMenuStyle.MutedColor, TextAlignmentOptions.MidlineRight);
                SetAnchoredRect(status.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -12f), new Vector2(150f, 34f));

                TMP_Text desc = CreateText("Desc", cardGo.transform, font, def.Description.Replace("\n", "  "), 19f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.MidlineLeft);
                desc.textWrappingMode = TextWrappingModes.Normal;
                SetAnchoredRect(desc.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(4f, 10f), new Vector2(-48f, 48f));

                rows[i] = new HudUtilityMenuController.SynergyRowView
                {
                    EvolutionId = def.Id,
                    TitleText = title,
                    RequirementText = req,
                    StatusText = status,
                    DescriptionText = desc,
                    BorderImage = leftBorder
                };
            }

            return root;
        }

        private static GameObject BuildSettingsTab(
            Transform modalParent,
            TMP_FontAsset font,
            HudUtilityMenuController controller,
            out Slider volumeSlider,
            out TMP_Text volumeValueText)
        {
            GameObject root = new GameObject("SettingsTabRoot", typeof(RectTransform));
            root.transform.SetParent(modalParent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(48f, 36f);
            rt.offsetMax = new Vector2(-48f, -112f);

            // 音频设置标题（对齐参考图 Audio Settings）
            TMP_Text audioTitle = CreateText("AudioTitle", root.transform, font, "音频设置", 38f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(audioTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(0f, 52f));

            // 音量行（细圆槽 + 发光冰青填充 + 光晕圆球手柄）
            GameObject volRow = new GameObject("VolumeRow", typeof(RectTransform));
            volRow.transform.SetParent(root.transform, false);
            SetAnchoredRect(volRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(0f, 56f));

            TMP_Text volLabel = CreateText("VolumeLabel", volRow.transform, font, "主音量", 24f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(volLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(200f, 40f));

            volumeSlider = CreateSciFiSlider("VolumeSlider", volRow.transform);
            SetAnchoredRect(volumeSlider.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(56f, 0f), new Vector2(-340f, 20f));
            volumeSlider.onValueChanged.AddListener(controller.OnVolumeChanged);

            volumeValueText = CreateText("VolumeValue", volRow.transform, font, "100%", 22f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(volumeValueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(96f, 40f));

            // 操作说明切角卡片
            GameObject ctrlCard = new GameObject("ControlsCard", typeof(RectTransform), typeof(Image));
            ctrlCard.transform.SetParent(root.transform, false);
            SetAnchoredRect(ctrlCard.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -158f), new Vector2(0f, 186f));
            Image ctrlCardBg = ctrlCard.GetComponent<Image>();
            ctrlCardBg.sprite = SciFiMenuStyle.CardSprite;
            ctrlCardBg.type = Image.Type.Sliced;
            ctrlCardBg.color = new Color(0.11f, 0.25f, 0.30f, 0.72f);
            ctrlCardBg.raycastTarget = false;

            TMP_Text ctrlTitle = CreateText("CtrlTitle", ctrlCard.transform, font, "操作说明", 26f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(ctrlTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(-56f, 36f));

            TMP_Text ctrlBody = CreateText(
                "CtrlBody",
                ctrlCard.transform,
                font,
                "WASD  ：移动走位          鼠标左键：瞄准并射击\nR     ：主动换弹          1 / 2 / 3：升级快速选卡\nTAB   ：合成说明          ESC：游戏设置（均自动暂停）",
                21f,
                FontStyles.Normal,
                SciFiMenuStyle.BodyColor,
                TextAlignmentOptions.TopLeft);
            ctrlBody.lineSpacing = 18f;
            SetAnchoredRect(ctrlBody.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(-56f, -68f));

            // 底部切角按钮行
            Button resumeBtn = CreateButton("ResumeBtn", root.transform, font, "继续游戏", 25f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(resumeBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-260f, 22f), new Vector2(220f, 58f));
            resumeBtn.onClick.AddListener(controller.CloseMenu);

            Button restartBtn = CreateButton("RestartBtn", root.transform, font, "重新开始", 25f, SciFiMenuStyle.AccentGold, out _);
            SetAnchoredRect(restartBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(220f, 58f));
            restartBtn.onClick.AddListener(controller.RestartGame);

            Button quitBtn = CreateButton("QuitBtn", root.transform, font, "退出游戏", 25f, SciFiMenuStyle.DangerColor, out _);
            SetAnchoredRect(quitBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(260f, 22f), new Vector2(220f, 58f));
            quitBtn.onClick.AddListener(controller.QuitGame);

            return root;
        }

        private static Slider CreateSciFiSlider(string name, Transform parent)
        {
            GameObject sliderGo = new GameObject(name, typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(parent, false);
            Slider slider = sliderGo.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;

            GameObject bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(bgGo.GetComponent<RectTransform>());
            Image bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = SciFiMenuStyle.SliderTrackSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;

            GameObject fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(fillAreaGo.GetComponent<RectTransform>());

            GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            StretchFull(fillRect);
            Image fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = SciFiMenuStyle.SliderFillSprite;
            fillImg.type = Image.Type.Sliced;
            fillImg.color = Color.white;

            GameObject handleAreaGo = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(handleAreaGo.GetComponent<RectTransform>());

            GameObject handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleAreaGo.transform, false);
            RectTransform handleRect = handleGo.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(36f, 36f);
            Image handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = SciFiMenuStyle.SliderHandleSprite;
            handleImg.color = Color.white;

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            return slider;
        }

        private static Button CreateButton(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string label,
            float fontSize,
            Color textColor,
            out Image bgImage)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            bgImage = go.GetComponent<Image>();
            bgImage.raycastTarget = true;

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            SciFiMenuStyle.ApplyButtonStyle(btn, bgImage);

            TMP_Text text = CreateText("Label", go.transform, font, label, fontSize, FontStyles.Bold, textColor, TextAlignmentOptions.Center);
            StretchFull(text.rectTransform);
            return btn;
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
    }
}
