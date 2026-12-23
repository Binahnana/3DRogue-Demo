using System.Collections.Generic;
using UnityEngine;
using YooAsset;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Game.AoT
{
    /// <summary>
    /// YooAsset 3.0.7 远端资源地址服务实现（支持主备 CDN 回退）。
    /// </summary>
    public sealed class RemoteUrlService : IRemoteService
    {
        private readonly string _defaultHostServer;
        private readonly string _fallbackHostServer;
        private readonly string _appVersion;
        private readonly string _platformFolder;

        /// <summary>
        /// 初始化远端资源地址服务。
        /// </summary>
        /// <param name="defaultHostServer">主 CDN 服务器根地址。</param>
        /// <param name="fallbackHostServer">备用 CDN 服务器根地址。</param>
        /// <param name="appVersion">资源版本目录名。</param>
        public RemoteUrlService(string defaultHostServer, string fallbackHostServer, string appVersion)
        {
            _defaultHostServer = TrimTrailingSlash(defaultHostServer);
            _fallbackHostServer = TrimTrailingSlash(fallbackHostServer);
            _appVersion = string.IsNullOrWhiteSpace(appVersion) ? string.Empty : appVersion.Trim().Trim('/');
            _platformFolder = GetPlatformFolder();
        }

        /// <summary>
        /// 获取指定文件的远端候选 URL 列表（按优先级排序）。
        /// </summary>
        /// <param name="fileName">请求的文件名。</param>
        /// <returns>候选 URL 列表。</returns>
        public IReadOnlyList<string> GetRemoteUrls(string fileName)
        {
            var urls = new List<string>(2);
            if (!string.IsNullOrEmpty(_defaultHostServer))
            {
                urls.Add(BuildUrl(_defaultHostServer, fileName));
            }

            if (!string.IsNullOrEmpty(_fallbackHostServer) &&
                !string.Equals(_fallbackHostServer, _defaultHostServer, System.StringComparison.OrdinalIgnoreCase))
            {
                urls.Add(BuildUrl(_fallbackHostServer, fileName));
            }

            return urls;
        }

        private string BuildUrl(string server, string fileName)
        {
            var normalizedFile = string.IsNullOrEmpty(fileName) ? string.Empty : fileName.TrimStart('/');
            if (string.IsNullOrEmpty(_appVersion))
            {
                return $"{server}/{_platformFolder}/{normalizedFile}";
            }

            return $"{server}/{_platformFolder}/{_appVersion}/{normalizedFile}";
        }

        private static string TrimTrailingSlash(string url)
        {
            return string.IsNullOrWhiteSpace(url) ? string.Empty : url.Trim().TrimEnd('/');
        }

        private static string GetPlatformFolder()
        {
#if UNITY_EDITOR
            switch (EditorUserBuildSettings.activeBuildTarget)
            {
                case BuildTarget.Android:
                    return "Android";
                case BuildTarget.iOS:
                    return "IPhone";
                case BuildTarget.WebGL:
                    return "WebGL";
                default:
                    return "PC";
            }
#else
            switch (Application.platform)
            {
                case RuntimePlatform.Android:
                    return "Android";
                case RuntimePlatform.IPhonePlayer:
                    return "IPhone";
                case RuntimePlatform.WebGLPlayer:
                    return "WebGL";
                default:
                    return "PC";
            }
#endif
        }
    }
}
