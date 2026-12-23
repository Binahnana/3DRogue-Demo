using System;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

namespace Game.AoT
{
    /// <summary>
    /// 热更新启动配置（供 GameLauncher 在 Inspector 中直接配置）。
    /// </summary>
    [Serializable]
    public class HotUpdateConfig
    {
        [Header("YooAsset 运行配置")]
        [Tooltip("资源运行模式。真机环境下若误选 EditorSimulateMode，将自动回退为 OfflinePlayMode。")]
        public EPlayMode PlayMode = EPlayMode.EditorSimulateMode;

        [Tooltip("主资源包裹名称。")]
        public string PackageName = "DefaultPackage";

        [Tooltip("主 CDN 服务器地址。")]
        public string HostServerUrl = "http://127.0.0.1:8080/CDN";

        [Tooltip("备用 CDN 服务器地址（留空或与主服相同时不追加回退地址）。")]
        public string FallbackHostServerUrl = "http://127.0.0.1:8080/CDN";

        [Tooltip("资源版本号目录名。")]
        public string AppVersion = "v1.0";

        [Tooltip("最大并发下载数。")]
        public int DownloadingMaxNum = 10;

        [Tooltip("下载失败重试次数。")]
        public int FailedTryAgain = 3;

        [Tooltip("加载资源清单超时时间（秒）。")]
        public int ManifestLoadTimeoutSeconds = 60;

        [Header("HybridCLR 热更程序集配置")]
        [Tooltip("Editor 模式下从 AppDomain 查找的热更程序集名称。")]
        public string HotUpdateAssemblyName = "HotUpdate";

        [Tooltip("YooAsset AddressByFileName 下 HotUpdate.dll.bytes 对应的资源地址。")]
        public string HotUpdateDllLocation = "HotUpdate.dll";

        [Tooltip("热更新入口类型全名。")]
        public string EntryTypeName = "Game.HotUpdate.HotUpdateEntry";

        [Tooltip("热更新入口静态方法名。")]
        public string EntryMethodName = "StartGame";

        [Tooltip("额外需要补充元数据的 AOT DLL 列表（会与 AOTGenericReferences.PatchedAOTAssemblyList 合并去重）。")]
        public List<string> ExtraAotMetaDlls = new List<string>();
    }
}
