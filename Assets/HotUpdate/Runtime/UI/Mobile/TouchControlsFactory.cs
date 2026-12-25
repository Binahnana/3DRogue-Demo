using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 移动端双摇杆 + 冲刺/换弹触控叠加层运行时构建工厂。
    /// 独立子 Canvas（sortingOrder=30，位于 WaveHudOverlay 之上、HudUtilityBar/弹窗菜单之下）。
    /// </summary>
    public static class TouchControlsFactory
    {
        private const int TouchOverlaySortingOrder = 30;
        private const float JoystickBaseSize = 224f;
        private const float JoystickKnobSize = 96f;
        private const float JoystickMaxHandleRadius = 84f;
        private const float MoveJoystickDeadZone = 0.12f;
        private const float AimJoystickDeadZone = 0.12f;
        private const float AimJoystickFireThreshold = 0.28f;

        /// <summary>
        /// 查找场景中已有的触控叠加层；若不存在则在 /Canvas 下自动构建。
        /// </summary>
        public static TouchControlsController CreateOrFind()
        {
            var existing = Object.FindFirstObjectByType<TouchControlsController>();
            if (existing != null)
            {
                return existing;
            }

            EnsureEventSystem();
            Canvas rootCanvas = FindOrCreateRootCanvas();
            TMP_FontAsset font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;

            GameObject overlayGo = new GameObject("TouchControlsOverlay", typeof(RectTransform));
            overlayGo.transform.SetParent(rootCanvas.transform, false);
            StretchFull(overlayGo.GetComponent<RectTransform>());

            Canvas overlayCanvas = overlayGo.AddComponent<Canvas>();
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = TouchOverlaySortingOrder;
            overlayGo.AddComponent<GraphicRaycaster>();
            CanvasGroup canvasGroup = overlayGo.AddComponent<CanvasGroup>();

            TouchControlsController controller = overlayGo.AddComponent<TouchControlsController>();

            // SafeArea 容器
            GameObject safeGo = new GameObject("SafeAreaContainer", typeof(RectTransform));
            safeGo.transform.SetParent(overlayGo.transform, false);
            RectTransform safeRect = safeGo.GetComponent<RectTransform>();
            StretchFull(safeRect);

            // 1. 左下半屏热区（44% 宽 x 60% 高）+ 移动摇杆
            VirtualJoystickView moveJoystick = BuildJoystickZone(
                safeGo.transform,
                "MoveTouchZone",
                "MoveJoystick",
                anchorMin: new Vector2(0f, 0f),
                anchorMax: new Vector2(0.44f, 0.60f),
                baseAnchor: new Vector2(0f, 0f),
                baseRestPos: new Vector2(210f, 200f),
                deadZone: MoveJoystickDeadZone,
                enableFireThreshold: false,
                fireThreshold: 1f,
                includeAimArrow: false);

            // 2. 右下半屏热区（44% 宽 x 60% 高）+ 瞄准/射击双段摇杆
            VirtualJoystickView aimFireJoystick = BuildJoystickZone(
                safeGo.transform,
                "AimFireTouchZone",
                "AimFireJoystick",
                anchorMin: new Vector2(0.56f, 0f),
                anchorMax: new Vector2(1f, 0.60f),
                baseAnchor: new Vector2(1f, 0f),
                baseRestPos: new Vector2(-210f, 200f),
                deadZone: AimJoystickDeadZone,
                enableFireThreshold: true,
                fireThreshold: AimJoystickFireThreshold,
                includeAimArrow: true);

            // 3. 冲刺按钮与换弹按钮（作为右热区之后的兄弟节点置于上层，绝不被底下的摇杆热区截走点击！）
            TouchActionButtonView dashButton = BuildActionButton(
                safeGo.transform,
                font,
                "DashTouchButton",
                anchoredPos: new Vector2(-396f, 136f),
                size: 112f,
                title: "冲刺",
                subText: "就绪");

            TouchActionButtonView reloadButton = BuildActionButton(
                safeGo.transform,
                font,
                "ReloadTouchButton",
                anchoredPos: new Vector2(-352f, 294f),
                size: 96f,
                title: "换弹",
                subText: "12/12");

            controller.InitializeViews(
                overlayCanvas,
                canvasGroup,
                safeRect,
                moveJoystick,
                aimFireJoystick,
                dashButton,
                reloadButton);

            return controller;
        }

        private static VirtualJoystickView BuildJoystickZone(
            Transform safeParent,
            string zoneName,
            string baseName,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 baseAnchor,
            Vector2 baseRestPos,
            float deadZone,
            bool enableFireThreshold,
            float fireThreshold,
            bool includeAimArrow)
        {
            GameObject zoneGo = new GameObject(zoneName, typeof(RectTransform), typeof(Image));
            zoneGo.transform.SetParent(safeParent, false);
            RectTransform zoneRect = zoneGo.GetComponent<RectTransform>();
            zoneRect.anchorMin = anchorMin;
            zoneRect.anchorMax = anchorMax;
            zoneRect.offsetMin = Vector2.zero;
            zoneRect.offsetMax = Vector2.zero;

            // 透明触控热区 Image（alpha = 0 仍接收 raycast）
            Image zoneHitImg = zoneGo.GetComponent<Image>();
            zoneHitImg.color = new Color(0f, 0f, 0f, 0f);
            zoneHitImg.raycastTarget = true;

            // 摇杆底座（anchor 与 restPos 统一换算到 zoneRect 的左下/右下原点）
            GameObject baseGo = new GameObject(baseName, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            baseGo.transform.SetParent(zoneGo.transform, false);
            RectTransform baseRect = baseGo.GetComponent<RectTransform>();
            baseRect.anchorMin = baseAnchor;
            baseRect.anchorMax = baseAnchor;
            baseRect.pivot = new Vector2(0.5f, 0.5f);
            baseRect.anchoredPosition = baseRestPos;
            baseRect.sizeDelta = new Vector2(JoystickBaseSize, JoystickBaseSize);

            CanvasGroup baseGroup = baseGo.GetComponent<CanvasGroup>();
            baseGroup.alpha = 0.52f;
            baseGroup.interactable = false;
            baseGroup.blocksRaycasts = false;

            Image baseImg = baseGo.GetComponent<Image>();
            baseImg.sprite = MobileTouchVisualAssets.JoystickBaseSprite;
            baseImg.color = Color.white;
            baseImg.raycastTarget = false;

            // 摇杆头
            GameObject knobGo = new GameObject("Knob", typeof(RectTransform), typeof(Image));
            knobGo.transform.SetParent(baseGo.transform, false);
            RectTransform knobRect = knobGo.GetComponent<RectTransform>();
            knobRect.anchorMin = new Vector2(0.5f, 0.5f);
            knobRect.anchorMax = new Vector2(0.5f, 0.5f);
            knobRect.pivot = new Vector2(0.5f, 0.5f);
            knobRect.anchoredPosition = Vector2.zero;
            knobRect.sizeDelta = new Vector2(JoystickKnobSize, JoystickKnobSize);

            Image knobImg = knobGo.GetComponent<Image>();
            knobImg.sprite = MobileTouchVisualAssets.JoystickKnobSprite;
            knobImg.color = Color.white;
            knobImg.raycastTarget = false;

            RectTransform arrowRect = null;
            Image arrowImg = null;
            if (includeAimArrow)
            {
                GameObject arrowGo = new GameObject("AimArrow", typeof(RectTransform), typeof(Image));
                arrowGo.transform.SetParent(baseGo.transform, false);
                arrowRect = arrowGo.GetComponent<RectTransform>();
                arrowRect.anchorMin = new Vector2(0.5f, 0.5f);
                arrowRect.anchorMax = new Vector2(0.5f, 0.5f);
                arrowRect.pivot = new Vector2(0.5f, 0.5f);
                arrowRect.sizeDelta = new Vector2(40f, 40f);
                arrowRect.anchoredPosition = new Vector2(0f, JoystickBaseSize * 0.5f + 10f);

                arrowImg = arrowGo.GetComponent<Image>();
                arrowImg.sprite = MobileTouchVisualAssets.AimArrowSprite;
                arrowImg.color = Color.white;
                arrowImg.raycastTarget = false;
                arrowImg.enabled = false;
            }

            VirtualJoystickView view = zoneGo.AddComponent<VirtualJoystickView>();
            view.Initialize(
                zoneRect,
                baseRect,
                baseGroup,
                baseImg,
                knobRect,
                knobImg,
                baseRestPos,
                JoystickBaseSize * 0.5f,
                JoystickMaxHandleRadius,
                deadZone,
                enableFireThreshold,
                fireThreshold,
                arrowRect,
                arrowImg,
                enableFloatingOrigin: true);

            return view;
        }

        private static TouchActionButtonView BuildActionButton(
            Transform safeParent,
            TMP_FontAsset font,
            string name,
            Vector2 anchoredPos,
            float size,
            string title,
            string subText)
        {
            GameObject btnGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            btnGo.transform.SetParent(safeParent, false);
            RectTransform rt = btnGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(size, size);

            Image bgImg = btnGo.GetComponent<Image>();
            bgImg.sprite = MobileTouchVisualAssets.ActionButtonBgSprite;
            bgImg.color = Color.white;
            bgImg.raycastTarget = true;

            // Radial360 冷却/进度填充遮罩
            GameObject fillGo = new GameObject("RadialCooldownMask", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(btnGo.transform, false);
            StretchFull(fillGo.GetComponent<RectTransform>());
            Image fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = MobileTouchVisualAssets.ActionButtonFillSprite;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Radial360;
            fillImg.fillOrigin = (int)Image.Origin360.Top;
            fillImg.fillClockwise = false;
            fillImg.fillAmount = 0f;
            fillImg.color = new Color(0.06f, 0.05f, 0.04f, 0.68f);
            fillImg.raycastTarget = false;
            fillImg.enabled = false;

            float titleSize = size >= 104f ? 26f : 23f;
            float subSize = size >= 104f ? 16f : 15f;

            TMP_Text titleTmp = CreateText("TitleText", btnGo.transform, font, title, titleSize, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            RectTransform titleRt = titleTmp.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 0.42f);
            titleRt.anchorMax = new Vector2(1f, 0.88f);
            titleRt.offsetMin = Vector2.zero;
            titleRt.offsetMax = Vector2.zero;

            TMP_Text subTmp = CreateText("SubText", btnGo.transform, font, subText, subSize, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.Center);
            RectTransform subRt = subTmp.rectTransform;
            subRt.anchorMin = new Vector2(0f, 0.14f);
            subRt.anchorMax = new Vector2(1f, 0.46f);
            subRt.offsetMin = Vector2.zero;
            subRt.offsetMax = Vector2.zero;

            TouchActionButtonView view = btnGo.AddComponent<TouchActionButtonView>();
            view.Initialize(rt, bgImg, fillImg, titleTmp, subTmp, title, subText);
            return view;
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
            tmp.richText = false;
            return tmp;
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
