using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 顶部波次 HUD、Boss 专属血条、切波/警告横幅与开局键位指引条运行时构建工厂。
    /// 独立子 Canvas（sortingOrder=25，无 GraphicRaycaster，全部关闭 raycastTarget）以隔离高频重绘且绝不挡点击。
    /// </summary>
    public static class WaveHudFactory
    {
        private const int WaveHudSortingOrder = 25;

        private static Texture2D s_whiteTex;
        private static Sprite s_whiteSprite;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssets()
        {
            if (s_whiteSprite != null)
            {
                Object.Destroy(s_whiteSprite);
                s_whiteSprite = null;
            }

            if (s_whiteTex != null)
            {
                Object.Destroy(s_whiteTex);
                s_whiteTex = null;
            }
        }

        private static Sprite WhiteFillSprite
        {
            get
            {
                if (s_whiteSprite == null)
                {
                    s_whiteTex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp
                    };

                    var pixels = new Color[16];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        pixels[i] = Color.white;
                    }

                    s_whiteTex.SetPixels(pixels);
                    s_whiteTex.Apply(false, false);
                    s_whiteSprite = Sprite.Create(s_whiteTex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                }

                return s_whiteSprite;
            }
        }

        /// <summary>查找已有波次 HUD 控制器；若不存在则在 /Canvas 下创建。</summary>
        public static WaveHudController CreateOrFind()
        {
            var existing = Object.FindFirstObjectByType<WaveHudController>();
            if (existing != null)
            {
                return existing;
            }

            Canvas rootCanvas = FindOrCreateRootCanvas();
            TMP_FontAsset font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;

            GameObject overlayGo = new GameObject("WaveHudOverlay", typeof(RectTransform));
            overlayGo.transform.SetParent(rootCanvas.transform, false);
            StretchFull(overlayGo.GetComponent<RectTransform>());
            SafeAreaFitter.Attach(overlayGo, edgeInsetMode: false);

            Canvas overlayCanvas = overlayGo.AddComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = WaveHudSortingOrder;
            // 不挂 GraphicRaycaster，避免常驻 HUD 拦截任何射线点击。

            WaveHudController controller = overlayGo.AddComponent<WaveHudController>();

            // 1. 顶部居中波次面板 (640 x 114)
            BuildTopWavePanel(
                overlayGo.transform,
                font,
                out TMP_Text waveTitleText,
                out TMP_Text timerText,
                out TMP_Text killCountText,
                out TMP_Text countdownText,
                out Image countdownBg,
                out Image waveProgressFill,
                out TMP_Text objectiveText);

            // 2. 顶部居中 Boss 专属血条 (640 x 70)
            BuildBossHealthBar(
                overlayGo.transform,
                font,
                out GameObject bossHealthBarRoot,
                out TMP_Text bossNameText,
                out TMP_Text bossPhaseText,
                out TMP_Text bossHpValueText,
                out Image bossTrailFill,
                out Image bossHealthFill);

            // 3. 居中偏上切波 / Boss 警告横幅 (560 x 88)
            BuildWaveBanner(
                overlayGo.transform,
                font,
                out GameObject waveBannerRoot,
                out CanvasGroup waveBannerGroup,
                out Image waveBannerBg,
                out TMP_Text bannerTitleText,
                out TMP_Text bannerSubText);

            // 4. 底部居中开局新手键位指引条 (960 x 44)
            BuildOnboardingHint(
                overlayGo.transform,
                font,
                out GameObject onboardingHintRoot,
                out CanvasGroup onboardingHintGroup,
                out TMP_Text onboardingHintText);

            // 5. 左下角战术冲刺冷却槽 (210 x 44)
            BuildDashStatusSlot(
                overlayGo.transform,
                font,
                out GameObject dashSlotRoot,
                out TMP_Text dashStatusText,
                out Image dashFillImage);

            controller.InitializeViews(
                waveTitleText,
                timerText,
                killCountText,
                waveProgressFill,
                objectiveText,
                bossHealthBarRoot,
                bossNameText,
                bossPhaseText,
                bossHpValueText,
                bossTrailFill,
                bossHealthFill,
                waveBannerRoot,
                waveBannerGroup,
                waveBannerBg,
                bannerTitleText,
                bannerSubText,
                onboardingHintRoot,
                onboardingHintGroup,
                countdownText,
                countdownBg,
                dashStatusText,
                dashFillImage,
                dashSlotRoot,
                onboardingHintText);

            return controller;
        }

        private static void BuildTopWavePanel(
            Transform parent,
            TMP_FontAsset font,
            out TMP_Text waveTitleText,
            out TMP_Text timerText,
            out TMP_Text killCountText,
            out TMP_Text countdownText,
            out Image countdownBg,
            out Image waveProgressFill,
            out TMP_Text objectiveText)
        {
            GameObject panelGo = new GameObject("TopWavePanel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(parent, false);
            SetAnchoredRect(panelGo.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(640f, 114f));

            Image panelBg = panelGo.GetComponent<Image>();
            panelBg.sprite = SciFiMenuStyle.CardSprite;
            panelBg.type = Image.Type.Sliced;
            panelBg.color = new Color(0.16f, 0.34f, 0.40f, 0.86f);
            panelBg.raycastTarget = false;

            // 第 1 行：波次标题 / 存活时间 / 击杀计数
            GameObject topRow = new GameObject("TopRow", typeof(RectTransform));
            topRow.transform.SetParent(panelGo.transform, false);
            SetAnchoredRect(topRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(-40f, 26f));

            waveTitleText = CreateText("WaveTitleText", topRow.transform, font, "第 1 波 · 初潮热身", 21f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(waveTitleText.rectTransform, new Vector2(0f, 0f), new Vector2(0.42f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            timerText = CreateText("TimerText", topRow.transform, font, "存活 00:00", 18f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.Center);
            SetAnchoredRect(timerText.rectTransform, new Vector2(0.42f, 0f), new Vector2(0.76f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            killCountText = CreateText("KillCountText", topRow.transform, font, "击杀 0", 20f, FontStyles.Bold, SciFiMenuStyle.AccentGold, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(killCountText.rectTransform, new Vector2(0.76f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);

            // 第 2 行：醒目倒计时条带
            GameObject countdownBannerGo = new GameObject("CountdownBanner", typeof(RectTransform));
            countdownBannerGo.transform.SetParent(panelGo.transform, false);
            SetAnchoredRect(countdownBannerGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(-40f, 34f));

            GameObject countdownBgGo = new GameObject("CountdownBg", typeof(RectTransform), typeof(Image));
            countdownBgGo.transform.SetParent(countdownBannerGo.transform, false);
            StretchFull(countdownBgGo.GetComponent<RectTransform>());
            countdownBg = countdownBgGo.GetComponent<Image>();
            countdownBg.sprite = WhiteFillSprite;
            countdownBg.color = new Color(0.03f, 0.10f, 0.14f, 0.82f);
            countdownBg.raycastTarget = false;

            countdownText = CreateText("CountdownText", countdownBannerGo.transform, font, "下一波怪物刷新倒计时  01:00", 23f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            StretchFull(countdownText.rectTransform);

            // 第 3 行：波次进度条
            GameObject trackGo = new GameObject("WaveProgressTrack", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(panelGo.transform, false);
            SetAnchoredRect(trackGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(-40f, 7f));
            Image trackImg = trackGo.GetComponent<Image>();
            trackImg.sprite = WhiteFillSprite;
            trackImg.color = new Color(0.02f, 0.06f, 0.08f, 0.90f);
            trackImg.raycastTarget = false;

            GameObject fillGo = new GameObject("WaveProgressFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            StretchFull(fillGo.GetComponent<RectTransform>());
            waveProgressFill = fillGo.GetComponent<Image>();
            waveProgressFill.sprite = WhiteFillSprite;
            waveProgressFill.type = Image.Type.Filled;
            waveProgressFill.fillMethod = Image.FillMethod.Horizontal;
            waveProgressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            waveProgressFill.fillAmount = 0f;
            waveProgressFill.color = SciFiMenuStyle.AccentCyan;
            waveProgressFill.raycastTarget = false;

            // 第 4 行：目标提示
            objectiveText = CreateText("ObjectiveText", panelGo.transform, font, "目标：抵御 6 波尸潮，第 7 波击败关底 Boss", 15f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.Center);
            SetAnchoredRect(objectiveText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -89f), new Vector2(-40f, 20f));
        }

        private static void BuildBossHealthBar(
            Transform parent,
            TMP_FontAsset font,
            out GameObject bossHealthBarRoot,
            out TMP_Text bossNameText,
            out TMP_Text bossPhaseText,
            out TMP_Text bossHpValueText,
            out Image bossTrailFill,
            out Image bossHealthFill)
        {
            bossHealthBarRoot = new GameObject("BossHealthBarRoot", typeof(RectTransform), typeof(Image));
            bossHealthBarRoot.transform.SetParent(parent, false);
            SetAnchoredRect(bossHealthBarRoot.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -134f), new Vector2(640f, 70f));

            Image bg = bossHealthBarRoot.GetComponent<Image>();
            bg.sprite = SciFiMenuStyle.CardSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.45f, 0.12f, 0.16f, 0.90f);
            bg.raycastTarget = false;

            // 顶行文字
            GameObject topRow = new GameObject("BossTopRow", typeof(RectTransform));
            topRow.transform.SetParent(bossHealthBarRoot.transform, false);
            SetAnchoredRect(topRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(-44f, 26f));

            bossNameText = CreateText("BossNameText", topRow.transform, font, "终焉战将 · 博尔欣", 21f, FontStyles.Bold, new Color(1f, 0.88f, 0.88f, 1f), TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(bossNameText.rectTransform, new Vector2(0f, 0f), new Vector2(0.35f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            bossPhaseText = CreateText("BossPhaseText", topRow.transform, font, "阶段 I", 17f, FontStyles.Bold, SciFiMenuStyle.AccentCyan, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(bossPhaseText.rectTransform, new Vector2(0.36f, 0f), new Vector2(0.66f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            bossHpValueText = CreateText("BossHpValueText", topRow.transform, font, "3360 / 3360", 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(bossHpValueText.rectTransform, new Vector2(0.66f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);

            // 血条轨道
            GameObject trackGo = new GameObject("BossHealthTrack", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(bossHealthBarRoot.transform, false);
            SetAnchoredRect(trackGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -41f), new Vector2(-44f, 18f));
            Image trackImg = trackGo.GetComponent<Image>();
            trackImg.sprite = WhiteFillSprite;
            trackImg.color = new Color(0.08f, 0.02f, 0.03f, 0.95f);
            trackImg.raycastTarget = false;

            // 残影缓降条
            GameObject trailGo = new GameObject("BossTrailFill", typeof(RectTransform), typeof(Image));
            trailGo.transform.SetParent(trackGo.transform, false);
            StretchFull(trailGo.GetComponent<RectTransform>());
            bossTrailFill = trailGo.GetComponent<Image>();
            bossTrailFill.sprite = WhiteFillSprite;
            bossTrailFill.type = Image.Type.Filled;
            bossTrailFill.fillMethod = Image.FillMethod.Horizontal;
            bossTrailFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            bossTrailFill.fillAmount = 1f;
            bossTrailFill.color = new Color(1.0f, 0.78f, 0.30f, 0.95f);
            bossTrailFill.raycastTarget = false;

            // 主血条
            GameObject fillGo = new GameObject("BossHealthFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            StretchFull(fillGo.GetComponent<RectTransform>());
            bossHealthFill = fillGo.GetComponent<Image>();
            bossHealthFill.sprite = WhiteFillSprite;
            bossHealthFill.type = Image.Type.Filled;
            bossHealthFill.fillMethod = Image.FillMethod.Horizontal;
            bossHealthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            bossHealthFill.fillAmount = 1f;
            bossHealthFill.color = new Color(0.92f, 0.14f, 0.22f, 1f);
            bossHealthFill.raycastTarget = false;

            // 中央 50% 阶段刻度线
            GameObject dividerGo = new GameObject("PhaseDivider", typeof(RectTransform), typeof(Image));
            dividerGo.transform.SetParent(trackGo.transform, false);
            RectTransform divRt = dividerGo.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0.5f, 0f);
            divRt.anchorMax = new Vector2(0.5f, 1f);
            divRt.pivot = new Vector2(0.5f, 0.5f);
            divRt.anchoredPosition = Vector2.zero;
            divRt.sizeDelta = new Vector2(2f, 2f);
            Image divImg = dividerGo.GetComponent<Image>();
            divImg.sprite = WhiteFillSprite;
            divImg.color = new Color(1.0f, 0.86f, 0.36f, 0.95f);
            divImg.raycastTarget = false;

            bossHealthBarRoot.SetActive(false);
        }

        private static void BuildWaveBanner(
            Transform parent,
            TMP_FontAsset font,
            out GameObject waveBannerRoot,
            out CanvasGroup waveBannerGroup,
            out Image waveBannerBg,
            out TMP_Text bannerTitleText,
            out TMP_Text bannerSubText)
        {
            waveBannerRoot = new GameObject("WaveBannerRoot", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            waveBannerRoot.transform.SetParent(parent, false);
            SetAnchoredRect(waveBannerRoot.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -224f), new Vector2(560f, 88f));

            waveBannerBg = waveBannerRoot.GetComponent<Image>();
            waveBannerBg.sprite = SciFiMenuStyle.CardSprite;
            waveBannerBg.type = Image.Type.Sliced;
            waveBannerBg.color = new Color(0.14f, 0.32f, 0.38f, 0.92f);
            waveBannerBg.raycastTarget = false;

            waveBannerGroup = waveBannerRoot.GetComponent<CanvasGroup>();
            waveBannerGroup.alpha = 0f;
            waveBannerGroup.interactable = false;
            waveBannerGroup.blocksRaycasts = false;

            bannerTitleText = CreateText("BannerTitleText", waveBannerRoot.transform, font, "第 1 波 · 初潮热身", 30f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            SetAnchoredRect(bannerTitleText.rectTransform, new Vector2(0f, 0.42f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(-36f, 0f));

            bannerSubText = CreateText("BannerSubText", waveBannerRoot.transform, font, "尸潮即将来袭", 18f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.Center);
            SetAnchoredRect(bannerSubText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.46f), new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(-36f, 0f));

            waveBannerRoot.SetActive(false);
        }

        private static void BuildOnboardingHint(
            Transform parent,
            TMP_FontAsset font,
            out GameObject onboardingHintRoot,
            out CanvasGroup onboardingHintGroup,
            out TMP_Text hintText)
        {
            bool isTouch = ControlSchemeDetector.IsTouchControlsActive;
            onboardingHintRoot = new GameObject("OnboardingHintRoot", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            onboardingHintRoot.transform.SetParent(parent, false);
            SetAnchoredRect(
                onboardingHintRoot.GetComponent<RectTransform>(),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, isTouch ? 26f : 24f),
                new Vector2(isTouch ? 740f : 960f, 44f));

            Image bg = onboardingHintRoot.GetComponent<Image>();
            bg.sprite = SciFiMenuStyle.CardSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.12f, 0.28f, 0.34f, 0.78f);
            bg.raycastTarget = false;

            onboardingHintGroup = onboardingHintRoot.GetComponent<CanvasGroup>();
            onboardingHintGroup.alpha = 1f;
            onboardingHintGroup.interactable = false;
            onboardingHintGroup.blocksRaycasts = false;

            hintText = CreateText(
                "HintText",
                onboardingHintRoot.transform,
                font,
                isTouch
                    ? "左摇杆 移动走位  ·  右摇杆 瞄准并自动射击  ·  右侧按钮 冲刺 / 换弹  ·  右上角 构筑与设置"
                    : "WASD 移动  ·  Space/Shift 冲刺  ·  鼠标左键 射击  ·  R 换弹  ·  TAB 构筑  ·  ESC 设置",
                17f,
                FontStyles.Normal,
                SciFiMenuStyle.BodyColor,
                TextAlignmentOptions.Center);
            StretchFull(hintText.rectTransform);
        }

        private static void BuildDashStatusSlot(
            Transform parent,
            TMP_FontAsset font,
            out GameObject slotGo,
            out TMP_Text dashStatusText,
            out Image dashFillImage)
        {
            bool isTouch = ControlSchemeDetector.IsTouchControlsActive;
            slotGo = new GameObject("DashStatusSlot", typeof(RectTransform), typeof(Image));
            slotGo.transform.SetParent(parent, false);
            SetAnchoredRect(slotGo.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(26f, 24f), new Vector2(210f, 44f));

            Image bg = slotGo.GetComponent<Image>();
            bg.sprite = SciFiMenuStyle.CardSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.12f, 0.28f, 0.34f, 0.84f);
            bg.raycastTarget = false;

            dashStatusText = CreateText(
                "DashStatusText",
                slotGo.transform,
                font,
                isTouch ? "冲刺 就绪" : "冲刺 [SPACE] 就绪",
                15f,
                FontStyles.Bold,
                SciFiMenuStyle.TitleColor,
                TextAlignmentOptions.Center);
            SetAnchoredRect(dashStatusText.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), new Vector2(-16f, 0f));
            slotGo.SetActive(!isTouch);

            GameObject trackGo = new GameObject("DashProgressTrack", typeof(RectTransform), typeof(Image));
            trackGo.transform.SetParent(slotGo.transform, false);
            SetAnchoredRect(trackGo.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), new Vector2(-24f, 5f));
            Image trackImg = trackGo.GetComponent<Image>();
            trackImg.sprite = WhiteFillSprite;
            trackImg.color = new Color(0.02f, 0.06f, 0.08f, 0.90f);
            trackImg.raycastTarget = false;

            GameObject fillGo = new GameObject("DashProgressFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(trackGo.transform, false);
            StretchFull(fillGo.GetComponent<RectTransform>());
            dashFillImage = fillGo.GetComponent<Image>();
            dashFillImage.sprite = WhiteFillSprite;
            dashFillImage.type = Image.Type.Filled;
            dashFillImage.fillMethod = Image.FillMethod.Horizontal;
            dashFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            dashFillImage.fillAmount = 1f;
            dashFillImage.color = SciFiMenuStyle.AccentCyan;
            dashFillImage.raycastTarget = false;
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
    }
}
