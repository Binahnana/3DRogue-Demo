using System;
using System.Collections;
using System.IO;
using UnityEngine;
using YooAsset;

namespace Game.AoT
{
    /// <summary>
    /// 游戏启动引导器：串联 YooAsset 资源热更新与 HybridCLR 热更代码加载启动，并提供启动日志落盘与失败兜底诊断 UI。
    /// </summary>
    public class GameLauncher : MonoBehaviour
    {
        private const string BootTraceFileName = "boot_trace.log";
        private const int MaxUnityLogEntries = 300;

        private static readonly string[] KeyLogPrefixes =
        {
            "[YooAssetUpdater]",
            "[HybridClrLoader]",
            "[HotUpdate]",
            "[GameSession]"
        };

        private static GameLauncher s_instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_instance = null;
        }

        [SerializeField]
        private HotUpdateConfig _config = new HotUpdateConfig();

        private YooAssetUpdater _updater;
        private HybridClrLoader _loader;
        private Coroutine _launchCoroutine;

        private string _bootLogPath;
        private int _unityLogCount;
        private bool _isLogHookRegistered;

        private bool _hasFailed;
        private string _lastError;
        private string _lastStatus;
        private bool _showDiagnosticOverlay;

        private int _cachedFontSize;
        private Texture2D _panelBgTexture;
        private Texture2D _buttonBgTexture;
        private Texture2D _buttonHoverTexture;
        private GUIStyle _panelStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _buttonStyle;
        private Vector2 _scrollPosition;

        /// <summary>
        /// 状态文案更新事件（供启动 UI 订阅）。
        /// </summary>
        public event Action<string> OnStatusChanged;

        /// <summary>
        /// 下载进度事件（参数：progress, downloadedBytes, totalBytes）。
        /// </summary>
        public event Action<float, long, long> OnDownloadProgress;

        /// <summary>
        /// 启动或热更新失败事件（参数：error）。
        /// </summary>
        public event Action<string> OnFailed;

        /// <summary>
        /// 热更新与入口启动完成事件。
        /// </summary>
        public event Action OnHotUpdateCompleted;

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;
            DontDestroyOnLoad(gameObject);

            ResolveBootLogPath();
            Application.logMessageReceived += HandleUnityLog;
            _isLogHookRegistered = true;
        }

        private void Start()
        {
            BeginLaunch();
        }

        private void OnDestroy()
        {
            if (_isLogHookRegistered)
            {
                Application.logMessageReceived -= HandleUnityLog;
                _isLogHookRegistered = false;
            }

            UnsubscribeUpdater();
            ReleaseOverlayTextures();

            if (s_instance == this)
            {
                s_instance = null;
            }
        }

        /// <summary>
        /// 重新执行热更新与热更入口启动流程（供失败重试按钮调用）。
        /// </summary>
        public void Retry()
        {
            if (_launchCoroutine != null)
            {
                StopCoroutine(_launchCoroutine);
                _launchCoroutine = null;
            }

            _hasFailed = false;
            _lastError = null;
            _showDiagnosticOverlay = false;
            _scrollPosition = Vector2.zero;

            UnsubscribeUpdater();
            BeginLaunch();
        }

        private void BeginLaunch()
        {
            ResetBootTraceLog();
            _launchCoroutine = StartCoroutine(LaunchRoutine());
        }

        private IEnumerator LaunchRoutine()
        {
            _updater = new YooAssetUpdater();
            _updater.OnStatusChanged += HandleStatusChanged;
            _updater.OnDownloadProgress += HandleDownloadProgress;
            _updater.OnFailed += HandleFailed;

            yield return _updater.Run(_config);

            bool updateSucceeded = _updater.Succeeded;
            UnsubscribeUpdater();

            if (!updateSucceeded)
            {
                _launchCoroutine = null;
                yield break;
            }

            _loader = new HybridClrLoader();
            yield return _loader.LoadAndStart(_config, HandleStatusChanged);

            if (!_loader.Succeeded)
            {
                HandleFailed(_loader.LastError);
                _launchCoroutine = null;
                yield break;
            }

            _showDiagnosticOverlay = false;
            _launchCoroutine = null;
            AppendBootTraceLine("COMPLETE", "HotUpdate completed and entry invoked.");
            OnHotUpdateCompleted?.Invoke();
        }

        private void UnsubscribeUpdater()
        {
            if (_updater == null)
            {
                return;
            }

            _updater.OnStatusChanged -= HandleStatusChanged;
            _updater.OnDownloadProgress -= HandleDownloadProgress;
            _updater.OnFailed -= HandleFailed;
        }

        private void HandleStatusChanged(string status)
        {
            _lastStatus = status;
            AppendBootTraceLine("STATUS", status);
            OnStatusChanged?.Invoke(status);
        }

        private void HandleDownloadProgress(DownloadProgressChangedEventArgs args)
        {
            OnDownloadProgress?.Invoke(args.Progress, args.CurrentDownloadBytes, args.TotalDownloadBytes);
        }

        private void HandleFailed(string error)
        {
            _hasFailed = true;
            _lastError = string.IsNullOrEmpty(error) ? "未知启动错误 (Unknown Error)" : error;
            _showDiagnosticOverlay = true;
            AppendBootTraceLine("FAILED", $"Stage={_lastStatus} | Error={_lastError}");
            OnFailed?.Invoke(error);
        }

        private void HandleUnityLog(string condition, string stackTrace, LogType type)
        {
            if (_unityLogCount >= MaxUnityLogEntries)
            {
                return;
            }

            bool isErrorLevel = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
            bool isKeyInfo = !string.IsNullOrEmpty(condition) && HasKeyPrefix(condition);
            if (!isErrorLevel && !isKeyInfo)
            {
                return;
            }

            _unityLogCount++;
            string message = condition ?? string.Empty;
            if (isErrorLevel && !string.IsNullOrWhiteSpace(stackTrace))
            {
                message = $"{message}\n{stackTrace.TrimEnd()}";
            }

            AppendBootTraceLine($"UNITY:{type}", message);
            if (_unityLogCount == MaxUnityLogEntries)
            {
                AppendBootTraceLine("INFO", $"Unity log capture limit reached ({MaxUnityLogEntries} entries).");
            }
        }

        private static bool HasKeyPrefix(string message)
        {
            for (int i = 0; i < KeyLogPrefixes.Length; i++)
            {
                if (message.StartsWith(KeyLogPrefixes[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private void ResolveBootLogPath()
        {
            try
            {
                _bootLogPath = Path.Combine(Application.persistentDataPath, BootTraceFileName);
            }
            catch
            {
                _bootLogPath = null;
            }
        }

        private void ResetBootTraceLog()
        {
            _unityLogCount = 0;
            if (string.IsNullOrEmpty(_bootLogPath))
            {
                ResolveBootLogPath();
            }

            if (string.IsNullOrEmpty(_bootLogPath))
            {
                return;
            }

            try
            {
                string dir = Path.GetDirectoryName(_bootLogPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string playMode = _config != null ? _config.PlayMode.ToString() : "null";
                string packageName = _config != null ? _config.PackageName : "null";
                string header =
                    $"=== Boot Trace Started ==={Environment.NewLine}" +
                    $"UTC: {DateTime.UtcNow:O}{Environment.NewLine}" +
                    $"Platform: {Application.platform}{Environment.NewLine}" +
                    $"UnityVersion: {Application.unityVersion}{Environment.NewLine}" +
                    $"PlayMode: {playMode}{Environment.NewLine}" +
                    $"PackageName: {packageName}{Environment.NewLine}" +
                    $"StreamingAssetsPath: {Application.streamingAssetsPath}{Environment.NewLine}" +
                    $"PersistentDataPath: {Application.persistentDataPath}{Environment.NewLine}" +
                    $"=========================={Environment.NewLine}";

                File.WriteAllText(_bootLogPath, header);
            }
            catch
            {
                // 诊断日志写入失败不应影响游戏正常启动流程
            }
        }

        private void AppendBootTraceLine(string category, string message)
        {
            if (string.IsNullOrEmpty(_bootLogPath))
            {
                return;
            }

            try
            {
                string line = $"[{DateTime.UtcNow:O}] [{category}] {message}{Environment.NewLine}";
                File.AppendAllText(_bootLogPath, line);
            }
            catch
            {
                // 诊断日志写入失败不应影响游戏正常启动流程
            }
        }

        private void OnGUI()
        {
            if (!_showDiagnosticOverlay)
            {
                return;
            }

            int fontSize = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(Screen.width, Screen.height) * 0.032f), 18, 42);
            EnsureOverlayStyles(fontSize);

            float panelWidth = Mathf.Clamp(Screen.width * 0.82f, 320f, Screen.width - 32f);
            float panelHeight = Mathf.Clamp(Screen.height * 0.72f, 260f, Screen.height - 32f);
            Rect panelRect = new Rect(
                (Screen.width - panelWidth) * 0.5f,
                (Screen.height - panelHeight) * 0.5f,
                panelWidth,
                panelHeight);

            GUI.Box(panelRect, GUIContent.none, _panelStyle);

            float innerPadding = Mathf.RoundToInt(fontSize * 1.1f);
            Rect contentRect = new Rect(
                panelRect.x + innerPadding,
                panelRect.y + innerPadding,
                panelRect.width - innerPadding * 2f,
                panelRect.height - innerPadding * 2f);

            GUILayout.BeginArea(contentRect);
            GUILayout.Label("启动失败 / Boot Failed", _titleStyle);
            GUILayout.Space(fontSize * 0.45f);

            string stageText = string.IsNullOrWhiteSpace(_lastStatus) ? "（未记录阶段）" : _lastStatus;
            string errorText = _hasFailed && !string.IsNullOrEmpty(_lastError) ? _lastError : "（无详细信息）";
            string detailContent = $"阶段：{stageText}\n\n错误：{errorText}";

            _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, GUILayout.ExpandHeight(true));
            GUILayout.Label(detailContent, _bodyStyle);
            GUILayout.EndScrollView();

            GUILayout.Space(fontSize * 0.45f);
            string logDisplayPath = string.IsNullOrEmpty(_bootLogPath)
                ? "Application.persistentDataPath/boot_trace.log"
                : _bootLogPath;
            GUILayout.Label($"诊断日志：{logDisplayPath}", _hintStyle);

            GUILayout.Space(fontSize * 0.65f);
            float buttonHeight = Mathf.Clamp(Mathf.RoundToInt(fontSize * 2.5f), 56, 110);
            if (GUILayout.Button("重试启动 / Retry", _buttonStyle, GUILayout.Height(buttonHeight)))
            {
                Retry();
            }

            GUILayout.EndArea();
        }

        private void EnsureOverlayStyles(int fontSize)
        {
            if (_panelBgTexture == null)
            {
                _panelBgTexture = CreateSolidTexture(new Color(0.06f, 0.08f, 0.12f, 0.92f));
            }

            if (_buttonBgTexture == null)
            {
                _buttonBgTexture = CreateSolidTexture(new Color(0.14f, 0.44f, 0.72f, 0.98f));
            }

            if (_buttonHoverTexture == null)
            {
                _buttonHoverTexture = CreateSolidTexture(new Color(0.20f, 0.56f, 0.86f, 1.0f));
            }

            if (_panelStyle != null && _cachedFontSize == fontSize)
            {
                return;
            }

            _cachedFontSize = fontSize;

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _panelBgTexture }
            };

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(fontSize * 1.35f),
                fontStyle = FontStyle.Bold,
                wordWrap = true,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1.0f, 0.42f, 0.38f, 1.0f) }
            };

            _bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                wordWrap = true,
                richText = false,
                alignment = TextAnchor.UpperLeft,
                normal = { textColor = new Color(0.94f, 0.96f, 0.99f, 1.0f) }
            };

            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(14, Mathf.RoundToInt(fontSize * 0.78f)),
                wordWrap = true,
                richText = false,
                alignment = TextAnchor.UpperLeft,
                normal = { textColor = new Color(0.72f, 0.82f, 0.92f, 1.0f) }
            };

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(fontSize * 1.15f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = _buttonBgTexture, textColor = Color.white },
                hover = { background = _buttonHoverTexture, textColor = Color.white },
                active = { background = _buttonHoverTexture, textColor = Color.white }
            };
        }

        private static Texture2D CreateSolidTexture(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private void ReleaseOverlayTextures()
        {
            DestroySafe(ref _panelBgTexture);
            DestroySafe(ref _buttonBgTexture);
            DestroySafe(ref _buttonHoverTexture);
            _panelStyle = null;
            _titleStyle = null;
            _bodyStyle = null;
            _hintStyle = null;
            _buttonStyle = null;
        }

        private static void DestroySafe(ref Texture2D tex)
        {
            if (tex == null)
            {
                return;
            }

            Destroy(tex);
            tex = null;
        }
    }
}
