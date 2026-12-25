using System;
using System.Collections;
using UnityEngine;
using YooAsset;

namespace Game.AoT
{
    /// <summary>
    /// 基于 YooAsset 3.0.7 的资源初始化、版本校验、清单加载、差异下载与缓存清理流程。
    /// </summary>
    public sealed class YooAssetUpdater
    {
        /// <summary>
        /// 状态文案变更事件。
        /// </summary>
        public event Action<string> OnStatusChanged;

        /// <summary>
        /// 下载进度变更事件。
        /// </summary>
        public event Action<DownloadProgressChangedEventArgs> OnDownloadProgress;

        /// <summary>
        /// 单个文件下载失败事件。
        /// </summary>
        public event Action<DownloadErrorEventArgs> OnDownloadError;

        /// <summary>
        /// 热更新失败事件。
        /// </summary>
        public event Action<string> OnFailed;

        /// <summary>
        /// 是否已成功完成全部资源更新流程。
        /// </summary>
        public bool Succeeded { get; private set; }

        /// <summary>
        /// 最近一次错误信息。
        /// </summary>
        public string LastError { get; private set; }

        /// <summary>
        /// 执行 YooAsset 资源初始化与热更新协程。
        /// </summary>
        /// <param name="config">热更新配置。</param>
        public IEnumerator Run(HotUpdateConfig config)
        {
            Succeeded = false;
            LastError = null;

            if (config == null)
            {
                Fail("HotUpdateConfig 不能为空。");
                yield break;
            }

            if (string.IsNullOrWhiteSpace(config.PackageName))
            {
                Fail("PackageName 不能为空。");
                yield break;
            }

            // 1. 初始化 YooAssets
            if (!YooAssets.IsInitialized)
            {
                NotifyStatus("正在初始化资源系统...");
                YooAssets.Initialize();
            }

            // 2. 计算生效运行模式（真机回退保护）
            EPlayMode effectivePlayMode = config.PlayMode;
#if !UNITY_EDITOR
            if (effectivePlayMode == EPlayMode.EditorSimulateMode)
            {
                Debug.LogWarning("[YooAssetUpdater] 真机环境不支持 EditorSimulateMode，自动回退为 OfflinePlayMode。");
                effectivePlayMode = EPlayMode.OfflinePlayMode;
            }
#endif

            // 3. 获取或创建主包裹
            if (!YooAssets.TryGetPackage(config.PackageName, out var package))
            {
                package = YooAssets.CreatePackage(config.PackageName);
            }

            // 4. 初始化包裹
            if (package.InitializeStatus != EOperationStatus.Succeeded)
            {
                NotifyStatus($"正在初始化资源包 ({effectivePlayMode})...");
                InitializePackageOperation initOp = CreateInitializeOperation(package, effectivePlayMode, config);
                if (initOp == null)
                {
                    Fail($"不支持的运行模式: {effectivePlayMode}");
                    yield break;
                }

                yield return initOp;
                if (initOp.Status != EOperationStatus.Succeeded)
                {
                    Fail($"资源包初始化失败: {initOp.Error}");
                    yield break;
                }
            }

            // 5. 请求远端/模拟包裹版本号
            NotifyStatus("正在检查资源版本...");
            var versionOp = package.RequestPackageVersionAsync();
            yield return versionOp;
            if (versionOp.Status != EOperationStatus.Succeeded)
            {
                Fail($"请求资源版本失败: {versionOp.Error}");
                yield break;
            }

            string packageVersion = versionOp.PackageVersion;
            Debug.Log($"[YooAssetUpdater] 当前资源版本: {packageVersion}");

            // 6. 加载资源清单
            NotifyStatus($"正在加载资源清单 ({packageVersion})...");
            var manifestOp = package.LoadPackageManifestAsync(
                new LoadPackageManifestOptions(packageVersion, config.ManifestLoadTimeoutSeconds));
            yield return manifestOp;
            if (manifestOp.Status != EOperationStatus.Succeeded)
            {
                Fail($"加载资源清单失败: {manifestOp.Error}");
                yield break;
            }

            // 7. 下载差异资源并清理过期缓存
            if (effectivePlayMode == EPlayMode.HostPlayMode || effectivePlayMode == EPlayMode.WebPlayMode)
            {
                NotifyStatus("正在检查需要更新的资源...");
                var downloader = package.CreateResourceDownloader(
                    new ResourceDownloaderOptions(config.DownloadingMaxNum, config.FailedTryAgain));

                if (downloader.TotalDownloadCount > 0)
                {
                    NotifyStatus($"正在下载更新资源 ({downloader.TotalDownloadCount} 个文件)...");
                    downloader.DownloadProgressChanged += HandleDownloadProgress;
                    downloader.DownloadError += HandleDownloadError;
                    downloader.StartDownload();
                    yield return downloader;
                    downloader.DownloadProgressChanged -= HandleDownloadProgress;
                    downloader.DownloadError -= HandleDownloadError;

                    if (downloader.Status != EOperationStatus.Succeeded)
                    {
                        Fail($"资源下载失败: {downloader.Error}");
                        yield break;
                    }

                    NotifyStatus("正在清理过期缓存...");
                    var clearOp = package.ClearCacheAsync(
                        new ClearCacheOptions(ClearCacheMethods.ClearUnusedBundleFiles));
                    yield return clearOp;
                    if (clearOp.Status != EOperationStatus.Succeeded)
                    {
                        Debug.LogWarning($"[YooAssetUpdater] 清理无用缓存未完全成功: {clearOp.Error}");
                    }
                }
            }

            // 8. 注册主包裹
            ResourceCenter.SetMainPackage(package);
            Succeeded = true;
            NotifyStatus("资源更新完成");
            Debug.Log($"[YooAssetUpdater] 资源包 {config.PackageName} 就绪 (Mode={effectivePlayMode}, Version={packageVersion})。");
        }

        private static InitializePackageOperation CreateInitializeOperation(
            ResourcePackage package,
            EPlayMode playMode,
            HotUpdateConfig config)
        {
            switch (playMode)
            {
#if UNITY_EDITOR
                case EPlayMode.EditorSimulateMode:
                {
                    var buildResult = EditorSimulateBuildInvoker.Build(
                        config.PackageName,
                        (int)EBundleType.VirtualAssetBundle);
                    var options = new EditorSimulateModeOptions
                    {
                        EditorFileSystemParameters =
                            FileSystemParameters.CreateDefaultEditorFileSystemParameters(buildResult.PackageRootDirectory)
                    };
                    return package.InitializePackageAsync(options);
                }
#endif
                case EPlayMode.OfflinePlayMode:
                {
                    var builtinParams = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters();
                    builtinParams.AddParameter(EFileSystemParameter.InstallCleanupMode, EInstallCleanupMode.ClearAllCacheFiles);
                    var options = new OfflinePlayModeOptions
                    {
                        BuiltinFileSystemParameters = builtinParams
                    };
                    return package.InitializePackageAsync(options);
                }

                case EPlayMode.HostPlayMode:
                {
                    if (string.IsNullOrWhiteSpace(config.HostServerUrl))
                    {
                        Debug.LogError("[YooAssetUpdater] HostPlayMode 下 HostServerUrl 不能为空。");
                        return null;
                    }

                    var remoteService = new RemoteUrlService(
                        config.HostServerUrl,
                        config.FallbackHostServerUrl,
                        config.AppVersion);
                    var builtinParams = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters();
                    builtinParams.AddParameter(EFileSystemParameter.CopyBuiltinPackageManifest, true);
                    var cacheParams = FileSystemParameters.CreateDefaultSandboxFileSystemParameters(remoteService);
                    cacheParams.AddParameter(EFileSystemParameter.DownloadMaxConcurrency, config.DownloadingMaxNum);
                    var options = new HostPlayModeOptions
                    {
                        BuiltinFileSystemParameters = builtinParams,
                        CacheFileSystemParameters = cacheParams
                    };
                    return package.InitializePackageAsync(options);
                }

                case EPlayMode.WebPlayMode:
                {
                    var options = new WebPlayModeOptions
                    {
                        WebServerFileSystemParameters = FileSystemParameters.CreateDefaultWebServerFileSystemParameters()
                    };
                    return package.InitializePackageAsync(options);
                }

                default:
                    return null;
            }
        }

        private void HandleDownloadProgress(DownloadProgressChangedEventArgs args)
        {
            OnDownloadProgress?.Invoke(args);
        }

        private void HandleDownloadError(DownloadErrorEventArgs args)
        {
            Debug.LogWarning($"[YooAssetUpdater] 下载文件出错: {args.FileName} -> {args.ErrorInfo}");
            OnDownloadError?.Invoke(args);
        }

        private void NotifyStatus(string status)
        {
            OnStatusChanged?.Invoke(status);
        }

        private void Fail(string error)
        {
            LastError = error;
            Succeeded = false;
            Debug.LogError($"[YooAssetUpdater] {error}");
            OnFailed?.Invoke(error);
        }
    }
}
