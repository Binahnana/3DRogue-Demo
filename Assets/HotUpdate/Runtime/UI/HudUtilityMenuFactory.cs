using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 右上角「构筑/合成 [TAB] / 设置 [ESC]」常驻按钮与弹窗菜单工厂（统一 SciFiMenuStyle 切角青灰玻璃风格）。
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
            SetAnchoredRect(topBarRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(344f, 48f));

            Canvas topBarCanvas = topBarGo.AddComponent<Canvas>();
            topBarCanvas.overrideSorting = true;
            topBarCanvas.sortingOrder = TopBarSortingOrder;
            topBarGo.AddComponent<GraphicRaycaster>();

            bool isTouch = ControlSchemeDetector.IsTouchControlsActive;
            SafeAreaFitter.Attach(topBarGo, edgeInsetMode: true);

            HudUtilityMenuController controller = topBarGo.AddComponent<HudUtilityMenuController>();

            Button synergyQuickBtn = CreateButton("SynergyQuickBtn", topBarGo.transform, font, isTouch ? "构筑 / 合成" : "构筑/合成 [TAB]", 17f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(synergyQuickBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(178f, 44f));
            synergyQuickBtn.onClick.AddListener(() => controller.OpenMenu(HudUtilityMenuController.TabBuild));
            TMP_Text synergyQuickLabel = synergyQuickBtn.GetComponentInChildren<TMP_Text>(true);

            Button settingsQuickBtn = CreateButton("SettingsQuickBtn", topBarGo.transform, font, isTouch ? "设置" : "设置 [ESC]", 17f, SciFiMenuStyle.LabelColor, out _);
            SetAnchoredRect(settingsQuickBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(154f, 44f));
            settingsQuickBtn.onClick.AddListener(() => controller.OpenMenu(HudUtilityMenuController.TabSettings));
            TMP_Text settingsQuickLabel = settingsQuickBtn.GetComponentInChildren<TMP_Text>(true);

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

            // 顶部标签栏：当前构筑 | 合成说明 | 游戏设置 | 关闭
            GameObject tabBarGo = new GameObject("TabBar", typeof(RectTransform));
            tabBarGo.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(tabBarGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(-64f, 52f));

            Button buildTabBtn = CreateButton("BuildTabBtn", tabBarGo.transform, font, "当前构筑", 22f, SciFiMenuStyle.TitleColor, out Image buildTabBg);
            SetAnchoredRect(buildTabBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(176f, 48f));
            buildTabBtn.onClick.AddListener(() => controller.SwitchTab(HudUtilityMenuController.TabBuild));

            Button synergyTabBtn = CreateButton("SynergyTabBtn", tabBarGo.transform, font, "合成说明", 22f, SciFiMenuStyle.TitleColor, out Image synergyTabBg);
            SetAnchoredRect(synergyTabBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(188f, 0f), new Vector2(176f, 48f));
            synergyTabBtn.onClick.AddListener(() => controller.SwitchTab(HudUtilityMenuController.TabSynergy));

            Button settingsTabBtn = CreateButton("SettingsTabBtn", tabBarGo.transform, font, "游戏设置", 22f, SciFiMenuStyle.TitleColor, out Image settingsTabBg);
            SetAnchoredRect(settingsTabBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(376f, 0f), new Vector2(176f, 48f));
            settingsTabBtn.onClick.AddListener(() => controller.SwitchTab(HudUtilityMenuController.TabSettings));

            Button closeBtn = CreateButton("CloseBtn", tabBarGo.transform, font, isTouch ? "关闭" : "关闭 [ESC]", 19f, SciFiMenuStyle.LabelColor, out _);
            SetAnchoredRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(146f, 44f));
            closeBtn.onClick.AddListener(controller.CloseMenu);
            TMP_Text closeBtnLabel = closeBtn.GetComponentInChildren<TMP_Text>(true);

            // 分隔线
            CreateBar("HeaderDivider", modalGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(-64f, 1.5f), new Color(0.482f, 0.914f, 0.969f, 0.25f));

            // 当前构筑页
            GameObject buildRoot = BuildCurrentBuildTab(
                modalGo.transform,
                font,
                out TMP_Text buildStatsText,
                out TMP_Text buildSummaryText,
                out TMP_Text buildEmptyHintText,
                out RectTransform buildListContent,
                out ScrollRect buildScrollRect);

            // 合成说明页
            GameObject synergyRoot = BuildSynergyTab(
                modalGo.transform,
                font,
                out HudUtilityMenuController.SynergyRowView[] synergyRows,
                out TMP_Text synergyTipText,
                out ScrollRect synergyScrollRect);

            // 游戏设置页
            GameObject settingsRoot = BuildSettingsTab(
                modalGo.transform,
                font,
                controller,
                out Slider volumeSlider,
                out TMP_Text volumeValueText,
                out Slider sfxVolumeSlider,
                out TMP_Text sfxVolumeValueText,
                out GameObject displayModeRow,
                out Image fullscreenBtnBg,
                out Image windowedBtnBg,
                out GameObject resolutionRow,
                out TMP_Text resolutionValueText,
                out Image applyResolutionBtnBg,
                out RectTransform controlModeRowRect,
                out Image controlAutoBtnBg,
                out Image controlTouchBtnBg,
                out Image controlDesktopBtnBg,
                out RectTransform controlsCardRect,
                out TMP_Text controlsBodyText);

            controller.InitializeViews(
                menuCanvas,
                menuCanvasGroup,
                synergyRoot,
                settingsRoot,
                synergyTabBg,
                settingsTabBg,
                volumeSlider,
                volumeValueText,
                synergyRows,
                buildRoot,
                buildTabBg,
                buildStatsText,
                buildSummaryText,
                buildEmptyHintText,
                buildListContent,
                buildScrollRect,
                synergyTipText,
                synergyScrollRect,
                font,
                sfxVolumeSlider,
                sfxVolumeValueText,
                fullscreenBtnBg,
                windowedBtnBg,
                resolutionValueText,
                applyResolutionBtnBg,
                synergyQuickLabel,
                settingsQuickLabel,
                closeBtnLabel,
                displayModeRow,
                resolutionRow,
                controlModeRowRect,
                controlAutoBtnBg,
                controlTouchBtnBg,
                controlDesktopBtnBg,
                controlsCardRect,
                controlsBodyText);

            return controller;
        }

        private static GameObject BuildCurrentBuildTab(
            Transform modalParent,
            TMP_FontAsset font,
            out TMP_Text statsText,
            out TMP_Text summaryText,
            out TMP_Text emptyHintText,
            out RectTransform listContent,
            out ScrollRect scrollRect)
        {
            GameObject root = new GameObject("BuildTabRoot", typeof(RectTransform));
            root.transform.SetParent(modalParent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(32f, 28f);
            rt.offsetMax = new Vector2(-32f, -106f);

            // 左栏：战斗属性总览卡片 (360px 宽)
            GameObject statsCard = new GameObject("StatsCard", typeof(RectTransform), typeof(Image));
            statsCard.transform.SetParent(root.transform, false);
            RectTransform statsCardRt = statsCard.GetComponent<RectTransform>();
            statsCardRt.anchorMin = new Vector2(0f, 0f);
            statsCardRt.anchorMax = new Vector2(0f, 1f);
            statsCardRt.pivot = new Vector2(0f, 0.5f);
            statsCardRt.anchoredPosition = Vector2.zero;
            statsCardRt.sizeDelta = new Vector2(360f, 0f);

            Image statsBg = statsCard.GetComponent<Image>();
            statsBg.sprite = SciFiMenuStyle.CardSprite;
            statsBg.type = Image.Type.Sliced;
            statsBg.color = new Color(0.09f, 0.22f, 0.27f, 0.88f);
            statsBg.raycastTarget = false;

            TMP_Text statsTitle = CreateText("StatsTitle", statsCard.transform, font, "当前战斗属性", 24f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(statsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(-48f, 36f));

            CreateBar("StatsDivider", statsCard.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -62f), new Vector2(-48f, 1.5f), new Color(0.482f, 0.914f, 0.969f, 0.28f));

            statsText = CreateText("BuildStatsText", statsCard.transform, font, string.Empty, 19f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.TopLeft);
            RectTransform statsBodyRt = statsText.rectTransform;
            statsBodyRt.anchorMin = Vector2.zero;
            statsBodyRt.anchorMax = Vector2.one;
            statsBodyRt.offsetMin = new Vector2(24f, 20f);
            statsBodyRt.offsetMax = new Vector2(-24f, -80f);
            statsText.textWrappingMode = TextWrappingModes.Normal;
            statsText.lineSpacing = 14f;

            // 右栏：已获取词条滚动列表
            GameObject rightCol = new GameObject("OwnedUpgradesColumn", typeof(RectTransform));
            rightCol.transform.SetParent(root.transform, false);
            RectTransform rightRt = rightCol.GetComponent<RectTransform>();
            rightRt.anchorMin = Vector2.zero;
            rightRt.anchorMax = Vector2.one;
            rightRt.offsetMin = new Vector2(384f, 0f);
            rightRt.offsetMax = Vector2.zero;

            summaryText = CreateText("BuildSummaryText", rightCol.transform, font, "已获取词条 0 项  ·  累计 0 层  ·  神话觉醒 0 / 9", 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(summaryText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 34f));

            GameObject viewportGo = new GameObject("BuildScrollViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewportGo.transform.SetParent(rightCol.transform, false);
            RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = new Vector2(0f, 0f);
            viewportRt.offsetMax = new Vector2(-22f, -44f);
            Image viewportBg = viewportGo.GetComponent<Image>();
            viewportBg.color = new Color(0f, 0f, 0f, 0.001f);
            viewportBg.raycastTarget = true;

            GameObject contentGo = new GameObject("BuildScrollContent", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            listContent = contentGo.GetComponent<RectTransform>();
            listContent.anchorMin = new Vector2(0f, 1f);
            listContent.anchorMax = new Vector2(1f, 1f);
            listContent.pivot = new Vector2(0.5f, 1f);
            listContent.anchoredPosition = Vector2.zero;
            listContent.sizeDelta = Vector2.zero;

            emptyHintText = CreateText(
                "BuildEmptyHintText",
                viewportGo.transform,
                font,
                "尚未获取升级词条 —— 击败敌人升级即可开始构筑流派，可切到「合成说明」查看 9 套神话觉醒配方。",
                20f,
                FontStyles.Normal,
                SciFiMenuStyle.MutedColor,
                TextAlignmentOptions.Center);
            RectTransform emptyRt = emptyHintText.rectTransform;
            emptyRt.anchorMin = Vector2.zero;
            emptyRt.anchorMax = Vector2.one;
            emptyRt.offsetMin = new Vector2(36f, 36f);
            emptyRt.offsetMax = new Vector2(-36f, -36f);
            emptyHintText.textWrappingMode = TextWrappingModes.Normal;
            emptyHintText.lineSpacing = 12f;

            Scrollbar scrollbar = CreateVerticalScrollbar("BuildScrollbar", rightCol.transform, -44f);

            scrollRect = viewportGo.GetComponent<ScrollRect>();
            scrollRect.viewport = viewportRt;
            scrollRect.content = listContent;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scrollRect.verticalScrollbarSpacing = 6f;

            return root;
        }

        private static GameObject BuildSynergyTab(
            Transform modalParent,
            TMP_FontAsset font,
            out HudUtilityMenuController.SynergyRowView[] rows,
            out TMP_Text tipText,
            out ScrollRect scrollRect)
        {
            GameObject root = new GameObject("SynergyTabRoot", typeof(RectTransform));
            root.transform.SetParent(modalParent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(32f, 28f);
            rt.offsetMax = new Vector2(-32f, -106f);

            tipText = CreateText("SynergyTip", root.transform, font, "满足任意一组双前置词条且对局满 05:00 后，对应神话觉醒卡将在升级池中优先出现。", 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(tipText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 34f));

            var evolutions = new List<UpgradeDefinition>(10);
            var all = DefaultUpgradeTable.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].IsEvolution)
                {
                    evolutions.Add(all[i]);
                }
            }

            rows = new HudUtilityMenuController.SynergyRowView[evolutions.Count];
            float cardHeight = HudUtilityMenuController.SynergyCardHeight;
            float spacing = HudUtilityMenuController.SynergyCardSpacing;
            float totalContentHeight = evolutions.Count > 0
                ? evolutions.Count * cardHeight + (evolutions.Count - 1) * spacing + 8f
                : 0f;

            // 滚动视口（右侧预留 22px 放置可见垂直滚动条）
            GameObject viewportGo = new GameObject("SynergyScrollViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewportGo.transform.SetParent(root.transform, false);
            RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = new Vector2(0f, 0f);
            viewportRt.offsetMax = new Vector2(-22f, -44f);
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

            Scrollbar scrollbar = CreateVerticalScrollbar("SynergyScrollbar", root.transform, -44f);

            scrollRect = viewportGo.GetComponent<ScrollRect>();
            scrollRect.viewport = viewportRt;
            scrollRect.content = contentRt;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scrollRect.verticalScrollbarSpacing = 6f;

            for (int i = 0; i < evolutions.Count; i++)
            {
                UpgradeDefinition def = evolutions[i];
                float y = -i * (cardHeight + spacing);

                GameObject cardGo = new GameObject($"SynergyRow_{def.Id}", typeof(RectTransform), typeof(Image));
                cardGo.transform.SetParent(contentGo.transform, false);
                RectTransform cardRt = cardGo.GetComponent<RectTransform>();
                SetAnchoredRect(cardRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, cardHeight));

                Image bg = cardGo.GetComponent<Image>();
                bg.sprite = SciFiMenuStyle.CardSprite;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(0.11f, 0.25f, 0.30f, 0.85f);
                bg.raycastTarget = false;

                Image leftBorder = CreateBar("StatusBar", cardGo.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(5f, -18f), SciFiMenuStyle.LabelColor);

                TMP_Text title = CreateText("Title", cardGo.transform, font, $"{def.Title}  <size=17><color=#7EC9D6>[{DefaultUpgradeTable.GetCategoryName(def.Category)}]</color></size>", 24f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
                SetAnchoredRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -12f), new Vector2(280f, 34f));

                TMP_Text req = CreateText("Req", cardGo.transform, font, string.Empty, 19f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
                SetAnchoredRect(req.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(300f, -12f), new Vector2(-554f, 34f));

                TMP_Text status = CreateText("Status", cardGo.transform, font, "未解锁", 18f, FontStyles.Bold, SciFiMenuStyle.MutedColor, TextAlignmentOptions.MidlineRight);
                SetAnchoredRect(status.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -12f), new Vector2(220f, 34f));

                TMP_Text desc = CreateText("Desc", cardGo.transform, font, def.Description.Replace("\n", "  "), 19f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.MidlineLeft);
                desc.textWrappingMode = TextWrappingModes.Normal;
                SetAnchoredRect(desc.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(4f, 10f), new Vector2(-48f, 48f));

                rows[i] = new HudUtilityMenuController.SynergyRowView
                {
                    EvolutionId = def.Id,
                    OriginalOrder = i,
                    CardRect = cardRt,
                    TitleText = title,
                    RequirementText = req,
                    StatusText = status,
                    DescriptionText = desc,
                    BorderImage = leftBorder
                };
            }

            return root;
        }

        private static Scrollbar CreateVerticalScrollbar(string name, Transform parent, float topOffset)
        {
            GameObject scrollbarGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            scrollbarGo.transform.SetParent(parent, false);
            RectTransform sbRt = scrollbarGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.offsetMin = new Vector2(-14f, 0f);
            sbRt.offsetMax = new Vector2(0f, topOffset);

            Image trackImg = scrollbarGo.GetComponent<Image>();
            trackImg.sprite = SciFiMenuStyle.SliderTrackSprite;
            trackImg.type = Image.Type.Sliced;
            trackImg.color = new Color(0.22f, 0.44f, 0.52f, 0.65f);
            trackImg.raycastTarget = true;

            GameObject slideAreaGo = new GameObject("Sliding Area", typeof(RectTransform));
            slideAreaGo.transform.SetParent(scrollbarGo.transform, false);
            RectTransform slideRt = slideAreaGo.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 4f);
            slideRt.offsetMax = new Vector2(-2f, -4f);

            GameObject handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slideAreaGo.transform, false);
            RectTransform handleRt = handleGo.GetComponent<RectTransform>();
            StretchFull(handleRt);

            Image handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = SciFiMenuStyle.SliderFillSprite;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = SciFiMenuStyle.AccentCyan;
            handleImg.raycastTarget = true;

            Scrollbar scrollbar = scrollbarGo.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handleRt;
            scrollbar.targetGraphic = handleImg;
            scrollbar.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = scrollbar.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = SciFiMenuStyle.ButtonHoverTint;
            cb.pressedColor = SciFiMenuStyle.ButtonActiveTint;
            cb.selectedColor = Color.white;
            scrollbar.colors = cb;
            return scrollbar;
        }

        private static GameObject BuildSettingsTab(
            Transform modalParent,
            TMP_FontAsset font,
            HudUtilityMenuController controller,
            out Slider volumeSlider,
            out TMP_Text volumeValueText,
            out Slider sfxVolumeSlider,
            out TMP_Text sfxVolumeValueText,
            out GameObject displayRow,
            out Image fullscreenBtnBg,
            out Image windowedBtnBg,
            out GameObject resRow,
            out TMP_Text resolutionValueText,
            out Image applyResolutionBtnBg,
            out RectTransform controlModeRowRect,
            out Image controlAutoBtnBg,
            out Image controlTouchBtnBg,
            out Image controlDesktopBtnBg,
            out RectTransform ctrlCardRect,
            out TMP_Text ctrlBody)
        {
            GameObject root = new GameObject("SettingsTabRoot", typeof(RectTransform));
            root.transform.SetParent(modalParent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(48f, 28f);
            rt.offsetMax = new Vector2(-48f, -112f);

            // 音频与显示设置标题
            TMP_Text audioTitle = CreateText("AudioTitle", root.transform, font, "音频与操作设置", 32f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(audioTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(0f, 38f));

            // 主音量行
            GameObject volRow = new GameObject("VolumeRow", typeof(RectTransform));
            volRow.transform.SetParent(root.transform, false);
            SetAnchoredRect(volRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(0f, 40f));

            TMP_Text volLabel = CreateText("VolumeLabel", volRow.transform, font, "主音量", 22f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(volLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(190f, 34f));

            volumeSlider = CreateSciFiSlider("VolumeSlider", volRow.transform);
            SetAnchoredRect(volumeSlider.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(52f, 0f), new Vector2(-330f, 20f));
            volumeSlider.onValueChanged.AddListener(controller.OnVolumeChanged);

            volumeValueText = CreateText("VolumeValue", volRow.transform, font, "100%", 21f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(volumeValueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(96f, 34f));

            // 音效音量行（枪声、换弹、空仓、受击/死亡语音等）
            GameObject sfxVolRow = new GameObject("SfxVolumeRow", typeof(RectTransform));
            sfxVolRow.transform.SetParent(root.transform, false);
            SetAnchoredRect(sfxVolRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -94f), new Vector2(0f, 40f));

            TMP_Text sfxVolLabel = CreateText("SfxVolumeLabel", sfxVolRow.transform, font, "音效音量", 22f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(sfxVolLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(190f, 34f));

            sfxVolumeSlider = CreateSciFiSlider("SfxVolumeSlider", sfxVolRow.transform);
            SetAnchoredRect(sfxVolumeSlider.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(52f, 0f), new Vector2(-330f, 20f));
            sfxVolumeSlider.onValueChanged.AddListener(controller.OnSfxVolumeChanged);

            sfxVolumeValueText = CreateText("SfxVolumeValue", sfxVolRow.transform, font, "100%", 21f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(sfxVolumeValueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(96f, 34f));

            // 操作方式行（自动 / 触控摇杆 / 键鼠）
            GameObject controlModeRow = new GameObject("ControlModeRow", typeof(RectTransform));
            controlModeRow.transform.SetParent(root.transform, false);
            controlModeRowRect = controlModeRow.GetComponent<RectTransform>();
            SetAnchoredRect(controlModeRowRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -142f), new Vector2(0f, 44f));

            TMP_Text controlLabel = CreateText("ControlModeLabel", controlModeRow.transform, font, "操作方式", 22f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(controlLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(190f, 34f));

            Button ctrlAutoBtn = CreateButton("ControlAutoBtn", controlModeRow.transform, font, "自动", 20f, SciFiMenuStyle.TitleColor, out controlAutoBtnBg);
            SetAnchoredRect(ctrlAutoBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(198f, 0f), new Vector2(138f, 40f));
            ctrlAutoBtn.onClick.AddListener(() => controller.SetControlModePreference(ControlSchemeDetector.ModeAuto));

            Button ctrlTouchBtn = CreateButton("ControlTouchBtn", controlModeRow.transform, font, "触控摇杆", 20f, SciFiMenuStyle.TitleColor, out controlTouchBtnBg);
            SetAnchoredRect(ctrlTouchBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(352f, 0f), new Vector2(158f, 40f));
            ctrlTouchBtn.onClick.AddListener(() => controller.SetControlModePreference(ControlSchemeDetector.ModeTouch));

            Button ctrlDesktopBtn = CreateButton("ControlDesktopBtn", controlModeRow.transform, font, "键鼠", 20f, SciFiMenuStyle.TitleColor, out controlDesktopBtnBg);
            SetAnchoredRect(ctrlDesktopBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(526f, 0f), new Vector2(138f, 40f));
            ctrlDesktopBtn.onClick.AddListener(() => controller.SetControlModePreference(ControlSchemeDetector.ModeDesktop));

            // 显示模式行
            displayRow = new GameObject("DisplayModeRow", typeof(RectTransform));
            displayRow.transform.SetParent(root.transform, false);
            SetAnchoredRect(displayRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -194f), new Vector2(0f, 42f));

            TMP_Text displayLabel = CreateText("DisplayLabel", displayRow.transform, font, "显示模式", 22f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(displayLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(190f, 34f));

            Button fullscreenBtn = CreateButton("FullscreenBtn", displayRow.transform, font, "全屏模式", 20f, SciFiMenuStyle.TitleColor, out fullscreenBtnBg);
            SetAnchoredRect(fullscreenBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(198f, 0f), new Vector2(172f, 40f));
            fullscreenBtn.onClick.AddListener(() => controller.SetFullscreenMode(true));

            Button windowedBtn = CreateButton("WindowedBtn", displayRow.transform, font, "窗口模式", 20f, SciFiMenuStyle.TitleColor, out windowedBtnBg);
            SetAnchoredRect(windowedBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(388f, 0f), new Vector2(172f, 40f));
            windowedBtn.onClick.AddListener(() => controller.SetFullscreenMode(false));

            // 分辨率行
            resRow = new GameObject("ResolutionRow", typeof(RectTransform));
            resRow.transform.SetParent(root.transform, false);
            SetAnchoredRect(resRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -242f), new Vector2(0f, 42f));

            TMP_Text resLabel = CreateText("ResolutionLabel", resRow.transform, font, "分辨率", 22f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(resLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(190f, 34f));

            Button prevResBtn = CreateButton("PrevResBtn", resRow.transform, font, "<", 22f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(prevResBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(198f, 0f), new Vector2(52f, 40f));
            prevResBtn.onClick.AddListener(() => controller.StepResolution(-1));

            GameObject resValueBox = new GameObject("ResolutionValueBox", typeof(RectTransform), typeof(Image));
            resValueBox.transform.SetParent(resRow.transform, false);
            SetAnchoredRect(resValueBox.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(260f, 0f), new Vector2(228f, 40f));
            Image resValueBg = resValueBox.GetComponent<Image>();
            resValueBg.sprite = SciFiMenuStyle.CardSprite;
            resValueBg.type = Image.Type.Sliced;
            resValueBg.color = new Color(0.08f, 0.19f, 0.24f, 0.85f);
            resValueBg.raycastTarget = false;

            resolutionValueText = CreateText("ResolutionValueText", resValueBox.transform, font, "1920 × 1080", 20f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            StretchFull(resolutionValueText.rectTransform);

            Button nextResBtn = CreateButton("NextResBtn", resRow.transform, font, ">", 22f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(nextResBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(498f, 0f), new Vector2(52f, 40f));
            nextResBtn.onClick.AddListener(() => controller.StepResolution(1));

            Button applyResBtn = CreateButton("ApplyResBtn", resRow.transform, font, "应用", 20f, SciFiMenuStyle.TitleColor, out applyResolutionBtnBg);
            SetAnchoredRect(applyResBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(568f, 0f), new Vector2(124f, 40f));
            applyResBtn.onClick.AddListener(controller.ApplySelectedResolution);

            // 操作说明切角卡片
            GameObject ctrlCard = new GameObject("ControlsCard", typeof(RectTransform), typeof(Image));
            ctrlCard.transform.SetParent(root.transform, false);
            ctrlCardRect = ctrlCard.GetComponent<RectTransform>();
            SetAnchoredRect(ctrlCardRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -294f), new Vector2(0f, 146f));
            Image ctrlCardBg = ctrlCard.GetComponent<Image>();
            ctrlCardBg.sprite = SciFiMenuStyle.CardSprite;
            ctrlCardBg.type = Image.Type.Sliced;
            ctrlCardBg.color = new Color(0.11f, 0.25f, 0.30f, 0.72f);
            ctrlCardBg.raycastTarget = false;

            TMP_Text ctrlTitle = CreateText("CtrlTitle", ctrlCard.transform, font, "操作说明", 23f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(ctrlTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(-52f, 28f));

            string initialCtrlBody = ControlSchemeDetector.IsTouchControlsActive
                ? "左摇杆     ：移动走位（自由落指，多点触控独立响应）\n右摇杆     ：轻推仅转向瞄准 · 推过阈值自动连续射击\n冲刺按钮   ：位于右摇杆左侧（无敌穿怪脱困）\n换弹按钮   ：位于右摇杆左上方 · 右上角打开构筑与设置"
                : "WASD       ：移动走位              鼠标左键：瞄准并射击\nSpace/Shift：战术冲刺（无敌穿怪脱困）\nR          ：主动换弹/刷新选卡      1 / 2 / 3：升级快速选卡\nTAB        ：当前构筑/合成          ESC：游戏设置（均自动暂停）";
            ctrlBody = CreateText(
                "CtrlBody",
                ctrlCard.transform,
                font,
                initialCtrlBody,
                17.5f,
                FontStyles.Normal,
                SciFiMenuStyle.BodyColor,
                TextAlignmentOptions.TopLeft);
            ctrlBody.lineSpacing = 7f;
            SetAnchoredRect(ctrlBody.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -16f), new Vector2(-52f, -46f));

            // 底部切角按钮行（4 按钮居中对齐）
            Button resumeBtn = CreateButton("ResumeBtn", root.transform, font, "继续游戏", 22f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(resumeBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-318f, 10f), new Vector2(196f, 50f));
            resumeBtn.onClick.AddListener(controller.CloseMenu);

            Button restartBtn = CreateButton("RestartBtn", root.transform, font, "重新开始", 22f, SciFiMenuStyle.AccentGold, out _);
            SetAnchoredRect(restartBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-106f, 10f), new Vector2(196f, 50f));
            restartBtn.onClick.AddListener(controller.RestartGame);

            Button mainMenuBtn = CreateButton("MainMenuBtn", root.transform, font, "返回主菜单", 22f, SciFiMenuStyle.LabelColor, out _);
            SetAnchoredRect(mainMenuBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(106f, 10f), new Vector2(196f, 50f));
            mainMenuBtn.onClick.AddListener(controller.ReturnToMainMenu);

            Button quitBtn = CreateButton("QuitBtn", root.transform, font, "退出游戏", 22f, SciFiMenuStyle.DangerColor, out _);
            SetAnchoredRect(quitBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(318f, 10f), new Vector2(196f, 50f));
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
