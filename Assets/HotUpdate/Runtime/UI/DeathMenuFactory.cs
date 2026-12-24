using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 死亡结算菜单运行时构建工厂（采用统一 SciFiMenuStyle 切角青灰玻璃风格，sortingOrder=70）。
    /// </summary>
    public static class DeathMenuFactory
    {
        private const int DeathMenuSortingOrder = 70;

        /// <summary>查找已有死亡菜单控制器；若不存在则在 /Canvas 下自动构建。</summary>
        public static DeathMenuController CreateOrFind()
        {
            var existing = Object.FindFirstObjectByType<DeathMenuController>();
            if (existing != null)
            {
                return existing;
            }

            EnsureEventSystem();
            Canvas rootCanvas = FindOrCreateRootCanvas();
            TMP_FontAsset font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;

            GameObject menuGo = new GameObject("DeathMenuOverlay", typeof(RectTransform));
            menuGo.transform.SetParent(rootCanvas.transform, false);
            StretchFull(menuGo.GetComponent<RectTransform>());

            Canvas menuCanvas = menuGo.AddComponent<Canvas>();
            menuCanvas.overrideSorting = true;
            menuCanvas.sortingOrder = DeathMenuSortingOrder;
            menuGo.AddComponent<GraphicRaycaster>();
            CanvasGroup canvasGroup = menuGo.AddComponent<CanvasGroup>();

            DeathMenuController controller = menuGo.AddComponent<DeathMenuController>();

            // 暗青遮罩
            GameObject backdropGo = new GameObject("DimmerBackdrop", typeof(RectTransform), typeof(Image));
            backdropGo.transform.SetParent(menuGo.transform, false);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.GetComponent<Image>();
            backdropImg.color = SciFiMenuStyle.BackdropColor;
            backdropImg.raycastTarget = true;

            // 居中切角主面板 (760 x 520)
            GameObject modalGo = new GameObject("ModalRoot", typeof(RectTransform), typeof(Image));
            modalGo.transform.SetParent(menuGo.transform, false);
            RectTransform modalRect = modalGo.GetComponent<RectTransform>();
            SetAnchoredRect(modalRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 520f));
            Image modalBg = modalGo.GetComponent<Image>();
            SciFiMenuStyle.ApplyPanelStyle(modalBg);
            modalBg.raycastTarget = true;

            // 标题
            TMP_Text titleText = CreateText("TitleText", modalGo.transform, font, "已阵亡", 52f, FontStyles.Bold, SciFiMenuStyle.DangerColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(-104f, 64f));

            TMP_Text subTitle = CreateText("SubTitle", modalGo.transform, font, "防线已失守，本局作战记录：", 20f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(subTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -98f), new Vector2(-104f, 32f));

            int totalEvolutions = 0;
            var allUpgrades = DefaultUpgradeTable.All;
            for (int i = 0; i < allUpgrades.Count; i++)
            {
                if (allUpgrades[i] != null && allUpgrades[i].IsEvolution)
                {
                    totalEvolutions++;
                }
            }

            // 5 条结算统计行
            TMP_Text survivalText = CreateStatRow(modalGo.transform, font, "存活时长", "00:00", -150f);
            TMP_Text waveText = CreateStatRow(modalGo.transform, font, "坚持波次", "第 1 波", -196f);
            TMP_Text levelText = CreateStatRow(modalGo.transform, font, "到达等级", "Lv.1", -242f);
            TMP_Text killsText = CreateStatRow(modalGo.transform, font, "击杀总数", "0", -288f);
            TMP_Text buildSummaryText = CreateStatRow(modalGo.transform, font, "构筑觉醒", $"词条 0 项 · 觉醒 0/{totalEvolutions}", -334f);

            // 底部三切角按钮居中排列
            Button restartBtn = CreateButton("RestartBtn", modalGo.transform, font, "重新开始", 24f, SciFiMenuStyle.TitleColor);
            SetAnchoredRect(restartBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-224f, 38f), new Vector2(200f, 58f));
            restartBtn.onClick.AddListener(controller.RestartGame);

            Button mainMenuBtn = CreateButton("MainMenuBtn", modalGo.transform, font, "返回主菜单", 24f, SciFiMenuStyle.AccentGold);
            SetAnchoredRect(mainMenuBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(200f, 58f));
            mainMenuBtn.onClick.AddListener(controller.ReturnToMainMenu);

            Button quitBtn = CreateButton("QuitBtn", modalGo.transform, font, "退出游戏", 24f, SciFiMenuStyle.LabelColor);
            SetAnchoredRect(quitBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(224f, 38f), new Vector2(200f, 58f));
            quitBtn.onClick.AddListener(controller.QuitGame);

            controller.InitializeViews(
                menuCanvas,
                canvasGroup,
                modalRect,
                survivalText,
                waveText,
                levelText,
                killsText,
                titleText,
                subTitle,
                buildSummaryText);

            return controller;
        }

        private static TMP_Text CreateStatRow(Transform parent, TMP_FontAsset font, string label, string defaultValue, float yOffset)
        {
            GameObject rowGo = new GameObject($"Stat_{label}", typeof(RectTransform));
            rowGo.transform.SetParent(parent, false);
            SetAnchoredRect(rowGo.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, yOffset), new Vector2(-104f, 38f));

            TMP_Text labelText = CreateText("Label", rowGo.transform, font, label, 23f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(labelText.rectTransform, new Vector2(0f, 0f), new Vector2(0.55f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            TMP_Text valueText = CreateText("Value", rowGo.transform, font, defaultValue, 26f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(valueText.rectTransform, new Vector2(0.55f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);

            return valueText;
        }

        private static Button CreateButton(string name, Transform parent, TMP_FontAsset font, string label, float fontSize, Color textColor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            Image bg = go.GetComponent<Image>();
            bg.raycastTarget = true;

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            SciFiMenuStyle.ApplyButtonStyle(btn, bg);

            TMP_Text text = CreateText("Label", go.transform, font, label, fontSize, FontStyles.Bold, textColor, TextAlignmentOptions.Center);
            StretchFull(text.rectTransform);
            return btn;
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
