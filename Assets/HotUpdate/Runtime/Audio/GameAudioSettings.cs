using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 全局音频与显示设置共享工具（主菜单与局内 ESC 菜单共用同一套 PlayerPrefs 与运行时状态）。
    /// </summary>
    public static class GameAudioSettings
    {
        public const string MasterVolumePrefsKey = "GameSettings.MasterVolume";
        public const string SfxVolumePrefsKey = "GameSettings.SfxVolume";
        public const string ResolutionWidthPrefsKey = "GameSettings.ResolutionWidth";
        public const string ResolutionHeightPrefsKey = "GameSettings.ResolutionHeight";
        public const string FullscreenPrefsKey = "GameSettings.Fullscreen";

        /// <summary>音效音量变化事件（参数为 0~1 的新音量倍率）。</summary>
        public static event Action<float> SfxVolumeChanged;

        private static bool _sfxLoaded;
        private static float _cachedSfxVolume = 1f;

        /// <summary>主音量（0~1），直接控制 AudioListener.volume。</summary>
        public static float MasterVolume
        {
            get
            {
                if (PlayerPrefs.HasKey(MasterVolumePrefsKey))
                {
                    return Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePrefsKey, 1f));
                }

                return Mathf.Clamp01(AudioListener.volume);
            }
            set
            {
                float clamped = Mathf.Clamp01(value);
                AudioListener.volume = clamped;
                PlayerPrefs.SetFloat(MasterVolumePrefsKey, clamped);
            }
        }

        /// <summary>音效音量倍率（0~1），控制枪声、换弹、空仓、受击/死亡语音与 UI 音效（不影响 BGM）。</summary>
        public static float SfxVolume
        {
            get
            {
                if (!_sfxLoaded)
                {
                    _cachedSfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumePrefsKey, 1f));
                    _sfxLoaded = true;
                }

                return _cachedSfxVolume;
            }
            set
            {
                float clamped = Mathf.Clamp01(value);
                _cachedSfxVolume = clamped;
                _sfxLoaded = true;
                PlayerPrefs.SetFloat(SfxVolumePrefsKey, clamped);
                SfxVolumeChanged?.Invoke(clamped);
            }
        }

        /// <summary>从 PlayerPrefs 重新加载主音量与音效音量并应用到全局。</summary>
        public static void LoadAndApplyAudio()
        {
            float master = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePrefsKey, 1f));
            AudioListener.volume = master;

            _cachedSfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumePrefsKey, 1f));
            _sfxLoaded = true;
            SfxVolumeChanged?.Invoke(_cachedSfxVolume);
        }

        /// <summary>收集并去重系统可用分辨率（按面积升序排列）。</summary>
        public static void BuildAvailableResolutions(List<Vector2Int> output)
        {
            if (output == null)
            {
                return;
            }

            output.Clear();
            var seen = new HashSet<Vector2Int>();

            Resolution[] systemResolutions = Screen.resolutions;
            if (systemResolutions != null)
            {
                for (int i = 0; i < systemResolutions.Length; i++)
                {
                    int w = systemResolutions[i].width;
                    int h = systemResolutions[i].height;
                    if (w < 800 || h < 600)
                    {
                        continue;
                    }

                    var size = new Vector2Int(w, h);
                    if (seen.Add(size))
                    {
                        output.Add(size);
                    }
                }
            }

            if (output.Count == 0)
            {
                output.Add(new Vector2Int(1280, 720));
                output.Add(new Vector2Int(1600, 900));
                output.Add(new Vector2Int(1920, 1080));
                output.Add(new Vector2Int(2560, 1440));
            }

            output.Sort((a, b) =>
            {
                int areaCmp = (a.x * a.y).CompareTo(b.x * b.y);
                return areaCmp != 0 ? areaCmp : a.x.CompareTo(b.x);
            });
        }

        /// <summary>查找最接近指定宽高的分辨率索引。</summary>
        public static int FindClosestResolutionIndex(IReadOnlyList<Vector2Int> list, int width, int height)
        {
            if (list == null || list.Count == 0)
            {
                return 0;
            }

            int bestIndex = 0;
            long bestDist = long.MaxValue;
            for (int i = 0; i < list.Count; i++)
            {
                Vector2Int r = list[i];
                if (r.x == width && r.y == height)
                {
                    return i;
                }

                long dx = (long)r.x - width;
                long dy = (long)r.y - height;
                long dist = dx * dx + dy * dy;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        /// <summary>立即应用并持久化分辨率与显示模式。</summary>
        public static void ApplyDisplaySettings(int width, int height, bool fullscreen)
        {
            if (width >= 800 && height >= 600)
            {
                FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                Screen.SetResolution(width, height, mode);
                PlayerPrefs.SetInt(ResolutionWidthPrefsKey, width);
                PlayerPrefs.SetInt(ResolutionHeightPrefsKey, height);
            }
            else
            {
                Screen.fullScreen = fullscreen;
            }

            PlayerPrefs.SetInt(FullscreenPrefsKey, fullscreen ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>启动时恢复上次保存的显示设置（编辑器与移动平台跳过自动切分辨率）。</summary>
        public static void ApplySavedDisplaySettingsOnBoot()
        {
            if (Application.isEditor || Application.isMobilePlatform)
            {
                return;
            }

            bool hasSavedRes = PlayerPrefs.HasKey(ResolutionWidthPrefsKey) && PlayerPrefs.HasKey(ResolutionHeightPrefsKey);
            bool hasSavedFullscreen = PlayerPrefs.HasKey(FullscreenPrefsKey);
            if (!hasSavedRes && !hasSavedFullscreen)
            {
                return;
            }

            int width = hasSavedRes ? PlayerPrefs.GetInt(ResolutionWidthPrefsKey, Screen.width) : Screen.width;
            int height = hasSavedRes ? PlayerPrefs.GetInt(ResolutionHeightPrefsKey, Screen.height) : Screen.height;
            bool fullscreen = hasSavedFullscreen ? PlayerPrefs.GetInt(FullscreenPrefsKey, 1) != 0 : Screen.fullScreen;

            if (width >= 800 && height >= 600)
            {
                FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                Screen.SetResolution(width, height, mode);
            }
        }
    }
}
