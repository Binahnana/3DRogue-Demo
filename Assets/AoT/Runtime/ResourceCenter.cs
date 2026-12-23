using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;

namespace Game.AoT
{
    /// <summary>
    /// 静态资源中心（替代 YooAsset 2.x 的默认包裹快捷入口，统一托管 MainPackage）。
    /// </summary>
    public static class ResourceCenter
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            MainPackage = null;
            MainPackageName = string.Empty;
        }

        /// <summary>
        /// 当前主资源包裹实例。
        /// </summary>
        public static ResourcePackage MainPackage { get; private set; }

        /// <summary>
        /// 当前主资源包裹名称。
        /// </summary>
        public static string MainPackageName { get; private set; }

        /// <summary>
        /// 设置主资源包裹（由热更新流程在清单加载完成后调用）。
        /// </summary>
        /// <param name="package">已初始化并加载清单的包裹实例。</param>
        internal static void SetMainPackage(ResourcePackage package)
        {
            MainPackage = package;
            MainPackageName = package != null ? package.PackageName : string.Empty;
        }

        /// <summary>
        /// 检查资源地址在主包裹中是否有效。
        /// </summary>
        /// <param name="location">资源地址。</param>
        /// <returns>若主包裹已就绪且地址有效则返回 true。</returns>
        public static bool IsLocationValid(string location)
        {
            if (MainPackage == null || string.IsNullOrEmpty(location))
            {
                return false;
            }

            return MainPackage.IsLocationValid(location);
        }

        /// <summary>
        /// 从主包裹异步加载资源。
        /// </summary>
        /// <typeparam name="T">资源类型。</typeparam>
        /// <param name="location">资源地址。</param>
        /// <returns>资源加载句柄。</returns>
        public static AssetHandle LoadAssetAsync<T>(string location) where T : UnityEngine.Object
        {
            EnsureMainPackageReady();
            return MainPackage.LoadAssetAsync<T>(location);
        }

        /// <summary>
        /// 从主包裹异步加载场景。
        /// </summary>
        /// <param name="location">场景资源地址。</param>
        /// <param name="mode">场景加载模式。</param>
        /// <returns>场景加载句柄。</returns>
        public static YooAsset.SceneHandle LoadSceneAsync(string location, LoadSceneMode mode = LoadSceneMode.Single)
        {
            EnsureMainPackageReady();
            return MainPackage.LoadSceneAsync(location, mode);
        }

        private static void EnsureMainPackageReady()
        {
            if (MainPackage == null)
            {
                throw new InvalidOperationException("[ResourceCenter] MainPackage 尚未初始化，请先完成 YooAssetUpdater 流程。");
            }
        }
    }
}
