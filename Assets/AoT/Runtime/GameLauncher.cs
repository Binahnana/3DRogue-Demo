using System;
using System.Collections;
using UnityEngine;
using YooAsset;

namespace Game.AoT
{
    /// <summary>
    /// 游戏启动引导器：串联 YooAsset 资源热更新与 HybridCLR 热更代码加载启动。
    /// </summary>
    public class GameLauncher : MonoBehaviour
    {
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
        }

        private void Start()
        {
            BeginLaunch();
        }

        private void OnDestroy()
        {
            UnsubscribeUpdater();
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

            UnsubscribeUpdater();
            BeginLaunch();
        }

        private void BeginLaunch()
        {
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

            _launchCoroutine = null;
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
            OnStatusChanged?.Invoke(status);
        }

        private void HandleDownloadProgress(DownloadProgressChangedEventArgs args)
        {
            OnDownloadProgress?.Invoke(args.Progress, args.CurrentDownloadBytes, args.TotalDownloadBytes);
        }

        private void HandleFailed(string error)
        {
            OnFailed?.Invoke(error);
        }
    }
}
