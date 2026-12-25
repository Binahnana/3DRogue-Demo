using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 平台与操作模式检测器（支持自动检测、强制触控摇杆、强制键鼠与测试覆盖）。
    /// 使用 int 常量与自定义委托确保 HybridCLR 安全。
    /// </summary>
    public static class ControlSchemeDetector
    {
        /// <summary>操作模式：自动检测（移动平台启用触控摇杆，桌面启用键鼠）。</summary>
        public const int ModeAuto = 0;

        /// <summary>操作模式：强制启用触控双摇杆。</summary>
        public const int ModeTouch = 1;

        /// <summary>操作模式：强制启用键鼠操作。</summary>
        public const int ModeDesktop = 2;

        /// <summary>操作模式持久化 PlayerPrefs 键。</summary>
        public const string ControlModePrefsKey = "GameSettings.ControlMode";

        /// <summary>触控模式激活状态变化回调委托。</summary>
        public delegate void TouchControlsModeChangedHandler(bool isTouchActive);

        /// <summary>当触控摇杆是否激活的状态发生变化时派发。</summary>
        public static event TouchControlsModeChangedHandler OnTouchControlsModeChanged;

        private static bool? s_touchOverrideForTesting;
        private static int s_cachedPreference = -1;
        private static bool s_hasLastNotified;
        private static bool s_lastNotifiedTouchActive;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_touchOverrideForTesting = null;
            s_cachedPreference = -1;
            s_hasLastNotified = false;
            s_lastNotifiedTouchActive = false;
            OnTouchControlsModeChanged = null;
        }

        /// <summary>当前是否运行在移动平台真机（供隐藏 PC 专属分辨率/显示模式设置使用）。</summary>
        public static bool IsMobilePlatform => Application.isMobilePlatform;

        /// <summary>
        /// 幂等应用移动端运行环境推荐设置（60 FPS 与防息屏）；桌面端空操作。
        /// </summary>
        public static void ApplyMobileRuntimeSettings()
        {
            if (!Application.isMobilePlatform)
            {
                return;
            }

            if (Application.targetFrameRate != 60)
            {
                Application.targetFrameRate = 60;
            }

            if (Screen.sleepTimeout != SleepTimeout.NeverSleep)
            {
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
        }

        /// <summary>
        /// 玩家选择的操作方式偏好（0=自动，1=触控摇杆，2=键鼠），持久化保存于 PlayerPrefs。
        /// </summary>
        public static int Preference
        {
            get
            {
                if (s_cachedPreference < 0)
                {
                    s_cachedPreference = ClampPreference(PlayerPrefs.GetInt(ControlModePrefsKey, ModeAuto));
                }

                return s_cachedPreference;
            }
            set
            {
                int clamped = ClampPreference(value);
                bool previousActive = IsTouchControlsActive;
                s_cachedPreference = clamped;
                PlayerPrefs.SetInt(ControlModePrefsKey, clamped);
                PlayerPrefs.Save();

                NotifyIfChanged(previousActive);
            }
        }

        /// <summary>
        /// 当前是否应激活移动端触控双摇杆与触屏 UI 布局。
        /// </summary>
        public static bool IsTouchControlsActive
        {
            get
            {
                if (s_touchOverrideForTesting.HasValue)
                {
                    return s_touchOverrideForTesting.Value;
                }

                int pref = Preference;
                if (pref == ModeTouch)
                {
                    return true;
                }

                if (pref == ModeDesktop)
                {
                    return false;
                }

                return Application.isMobilePlatform;
            }
        }

        /// <summary>
        /// 供 PlayMode 测试强制覆盖触控模式（传 null 恢复正常偏好/平台检测）。
        /// </summary>
        public static void SetTouchOverrideForTesting(bool? forceTouch)
        {
            bool previousActive = IsTouchControlsActive;
            s_touchOverrideForTesting = forceTouch;
            NotifyIfChanged(previousActive);
        }

        /// <summary>返回操作模式偏好的中文名称。</summary>
        public static string GetPreferenceDisplayName(int mode)
        {
            switch (mode)
            {
                case ModeTouch:
                    return "触控摇杆";
                case ModeDesktop:
                    return "键鼠";
                default:
                    return "自动";
            }
        }

        private static int ClampPreference(int value)
        {
            if (value == ModeTouch || value == ModeDesktop)
            {
                return value;
            }

            return ModeAuto;
        }

        private static void NotifyIfChanged(bool previousActive)
        {
            bool currentActive = IsTouchControlsActive;
            if (!s_hasLastNotified || previousActive != currentActive || s_lastNotifiedTouchActive != currentActive)
            {
                s_hasLastNotified = true;
                s_lastNotifiedTouchActive = currentActive;
                OnTouchControlsModeChanged?.Invoke(currentActive);
            }
        }
    }
}
