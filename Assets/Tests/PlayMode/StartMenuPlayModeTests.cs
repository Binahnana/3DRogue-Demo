using System.Collections;
using Game.HotUpdate;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Game.Tests.PlayMode
{
    public sealed class StartMenuPlayModeTests
    {
        private const string StartMenuSceneName = "Startmenu";
        private const string RunSceneName = "Run";
        private const string MasterVolumePrefsKey = "GameSettings.MasterVolume";

        private bool _hadVolumePref;
        private float _originalVolumePref;
        private float _originalAudioListenerVolume;

        [SetUp]
        public void SetUp()
        {
            _hadVolumePref = PlayerPrefs.HasKey(MasterVolumePrefsKey);
            _originalVolumePref = PlayerPrefs.GetFloat(MasterVolumePrefsKey, 1f);
            _originalAudioListenerVolume = AudioListener.volume;
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            AudioListener.volume = _originalAudioListenerVolume;
            if (_hadVolumePref)
            {
                PlayerPrefs.SetFloat(MasterVolumePrefsKey, _originalVolumePref);
            }
            else
            {
                PlayerPrefs.DeleteKey(MasterVolumePrefsKey);
            }
        }

        private static IEnumerator LoadStartMenuAndWaitFrames(int frames = 2)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(StartMenuSceneName, LoadSceneMode.Single);
            Assert.IsNotNull(op, $"无法加载主菜单场景: {StartMenuSceneName}");
            while (!op.isDone)
            {
                yield return null;
            }

            for (int i = 0; i < frames; i++)
            {
                yield return null;
            }
        }

        private static bool CanResolveCharacter(TMP_FontAsset font, char ch)
        {
            if (font == null)
            {
                return false;
            }

            if (char.IsWhiteSpace(ch))
            {
                return true;
            }

            if (font.HasCharacter(ch, true, true))
            {
                return true;
            }

            if (TMP_Settings.fallbackFontAssets != null)
            {
                for (int i = 0; i < TMP_Settings.fallbackFontAssets.Count; i++)
                {
                    TMP_FontAsset fb = TMP_Settings.fallbackFontAssets[i];
                    if (fb != null && fb.HasCharacter(ch, true, true))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        [UnityTest]
        public IEnumerator StartMenuScene_HasCompleteReferencesChineseGlyphsAndCursorState()
        {
            yield return LoadStartMenuAndWaitFrames(2);

            StartMenuController controller = Object.FindFirstObjectByType<StartMenuController>();
            Assert.IsNotNull(controller, "Startmenu 场景缺少 StartMenuController。");
            Assert.AreEqual(4, controller.ItemCount, "主菜单应包含 4 个菜单项。");
            Assert.AreEqual(0, controller.SelectedIndex, "默认选中项应为第 0 项（开始作战）。");
            Assert.AreEqual(RunSceneName, controller.GameplaySceneName, "目标玩法场景名应为 Run。");
            Assert.IsTrue(Cursor.visible, "主菜单鼠标光标应可见。");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState, "主菜单鼠标应处于未锁定状态。");
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "主菜单 Time.timeScale 应为 1。");

#if UNITY_EDITOR
            var so = new UnityEditor.SerializedObject(controller);
            string[] requiredProps =
            {
                "_backgroundMotionRoot",
                "_leftVignetteImage",
                "_verticalVignetteImage",
                "_emblemHaloImage",
                "_topDividerImage",
                "_bottomDividerImage",
                "_emberContainer",
                "_menuColumnGroup",
                "_selectionIndicator",
                "_selectionIndicatorImage",
                "_subModalHost",
                "_fadeOverlayGroup",
                "_loadingHintText",
                "_bgmSource",
                "_sfxSource",
                "_bgmClip",
                "_hoverSfx",
                "_confirmSfx",
                "_cancelSfx"
            };

            for (int i = 0; i < requiredProps.Length; i++)
            {
                UnityEditor.SerializedProperty prop = so.FindProperty(requiredProps[i]);
                Assert.IsNotNull(prop, $"序列化字段不存在: {requiredProps[i]}");
                Assert.IsNotNull(prop.objectReferenceValue, $"序列化引用未绑定: {requiredProps[i]}");
            }

            UnityEditor.SerializedProperty itemsProp = so.FindProperty("_menuItems");
            Assert.AreEqual(4, itemsProp.arraySize, "_menuItems 数组长度应为 4。");
            for (int i = 0; i < itemsProp.arraySize; i++)
            {
                Assert.IsNotNull(itemsProp.GetArrayElementAtIndex(i).objectReferenceValue, $"_menuItems[{i}] 引用为空。");
            }
#endif

            TMP_Text[] allTexts = Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.Greater(allTexts.Length, 0, "场景中应存在 TMP_Text。");

            for (int i = 0; i < allTexts.Length; i++)
            {
                TMP_Text t = allTexts[i];
                if (t == null || string.IsNullOrEmpty(t.text))
                {
                    continue;
                }

                Assert.IsNotNull(t.font, $"TMP_Text '{t.name}' 未绑定字体。");
                for (int c = 0; c < t.text.Length; c++)
                {
                    char ch = t.text[c];
                    Assert.IsFalse(ch == '\u2726' || ch == '\u2756' || ch == '\u25C6',
                        $"TMP_Text '{t.name}' 包含不支持的装饰符: U+{(int)ch:X4}");
                    Assert.IsTrue(CanResolveCharacter(t.font, ch),
                        $"TMP_Text '{t.name}' 文案 \"{t.text}\" 中字符 '{ch}' (U+{(int)ch:X4}) 无法在字体或回退字体中找到字形。");
                }
            }
        }

        [UnityTest]
        public IEnumerator SelectionAndModals_SwitchIndexOpenCodexAndSyncSettingsVolume()
        {
            yield return LoadStartMenuAndWaitFrames(2);

            StartMenuController controller = Object.FindFirstObjectByType<StartMenuController>();
            Assert.IsNotNull(controller);

            controller.SelectIndex(2, playSfx: false);
            Assert.AreEqual(2, controller.SelectedIndex);
            controller.SelectIndex(-1, playSfx: false);
            Assert.AreEqual(3, controller.SelectedIndex);
            controller.SelectIndex(4, playSfx: false);
            Assert.AreEqual(0, controller.SelectedIndex);

            // 打开觉醒图鉴并验证加载全部 9 套神话觉醒
            controller.OpenCodexModal();
            yield return null;
            Assert.IsTrue(controller.IsCodexModalOpen, "觉醒图鉴弹窗应打开。");
            Assert.IsFalse(controller.IsSettingsModalOpen, "打开图鉴时设置弹窗应关闭。");
            Assert.AreEqual(9, controller.CodexEvolutionEntryCount, "觉醒图鉴应完整展示 9 套神话觉醒。");

            controller.CloseActiveModal();
            yield return null;
            Assert.IsFalse(controller.IsCodexModalOpen, "觉醒图鉴弹窗应关闭。");

            // 打开游戏设置并测试音量双向同步
            controller.OpenSettingsModal();
            yield return null;
            Assert.IsTrue(controller.IsSettingsModalOpen, "游戏设置弹窗应打开。");
            Assert.IsFalse(controller.IsCodexModalOpen, "打开设置时图鉴弹窗应关闭。");

            Slider volumeSlider = null;
            Slider[] sliders = Object.FindObjectsByType<Slider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sliders.Length; i++)
            {
                if (sliders[i] != null && sliders[i].name == "VolumeSlider")
                {
                    volumeSlider = sliders[i];
                    break;
                }
            }

            Assert.IsNotNull(volumeSlider, "设置弹窗中未找到 VolumeSlider。");
            volumeSlider.value = 0.42f;
            yield return null;

            Assert.AreEqual(0.42f, AudioListener.volume, 0.01f, "调整滑条后 AudioListener.volume 应同步更新。");
            Assert.AreEqual(0.42f, PlayerPrefs.GetFloat(MasterVolumePrefsKey, -1f), 0.01f, "调整滑条后 PlayerPrefs 主音量应同步写入。");

            controller.CloseActiveModal();
            yield return null;
            Assert.IsFalse(controller.IsSettingsModalOpen, "游戏设置弹窗应关闭。");
        }

        [UnityTest]
        public IEnumerator StartGame_EntersTransitionAndLoadsRunScene()
        {
            yield return LoadStartMenuAndWaitFrames(2);

            StartMenuController controller = Object.FindFirstObjectByType<StartMenuController>();
            Assert.IsNotNull(controller);

            controller.StartGame();
            Assert.IsTrue(controller.IsTransitioning, "调用 StartGame() 后应进入过渡态。");

            float elapsed = 0f;
            const float timeout = 12f;
            while (SceneManager.GetActiveScene().name != RunSceneName)
            {
                if (elapsed >= timeout)
                {
                    Assert.Fail($"等待切入 {RunSceneName} 场景超时（当前场景: {SceneManager.GetActiveScene().name}）。");
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.AreEqual(RunSceneName, SceneManager.GetActiveScene().name, "应成功切入 Run 玩法场景。");
        }
    }
}
