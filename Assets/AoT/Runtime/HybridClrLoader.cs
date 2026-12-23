using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using YooAsset;
#if !UNITY_EDITOR
using HybridCLR;
#endif

namespace Game.AoT
{
    /// <summary>
    /// 负责 HybridCLR AOT 泛型元数据补充、热更新程序集加载以及反射调用热更入口。
    /// </summary>
    public sealed class HybridClrLoader
    {
        /// <summary>
        /// 是否成功加载并调用热更入口。
        /// </summary>
        public bool Succeeded { get; private set; }

        /// <summary>
        /// 最近一次错误信息。
        /// </summary>
        public string LastError { get; private set; }

        /// <summary>
        /// 已加载的热更新程序集实例。
        /// </summary>
        public Assembly HotUpdateAssembly { get; private set; }

        /// <summary>
        /// 加载热更新程序集并调用指定入口方法。
        /// </summary>
        /// <param name="config">热更新配置。</param>
        /// <param name="onStatusChanged">状态变更回调。</param>
        public IEnumerator LoadAndStart(HotUpdateConfig config, Action<string> onStatusChanged = null)
        {
            Succeeded = false;
            LastError = null;
            HotUpdateAssembly = null;

            if (config == null)
            {
                Fail("HotUpdateConfig 不能为空。");
                yield break;
            }

#if UNITY_EDITOR
            onStatusChanged?.Invoke("正在加载热更新程序集 (Editor)...");
            HotUpdateAssembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, config.HotUpdateAssemblyName, StringComparison.Ordinal));
            if (HotUpdateAssembly == null)
            {
                Fail($"Editor 模式下未在 AppDomain 中找到程序集: {config.HotUpdateAssemblyName}");
                yield break;
            }
#else
            var package = ResourceCenter.MainPackage;
            if (package == null)
            {
                Fail("ResourceCenter.MainPackage 未就绪，无法加载热更新 DLL。");
                yield break;
            }

            // 1. 补充 AOT 泛型元数据
            var aotDlls = CollectAotMetadataList(config);
            if (aotDlls.Count > 0)
            {
                onStatusChanged?.Invoke("正在补充 AOT 泛型元数据...");
                foreach (var dllName in aotDlls)
                {
                    if (!package.IsLocationValid(dllName))
                    {
                        Debug.LogWarning($"[HybridClrLoader] 未在 YooAsset 中找到 AOT 元数据 DLL，已跳过: {dllName}");
                        continue;
                    }

                    var metaHandle = package.LoadAssetAsync<TextAsset>(dllName);
                    yield return metaHandle;
                    if (metaHandle.Status != EOperationStatus.Succeeded)
                    {
                        string msg = metaHandle.Error;
                        metaHandle.Release();
                        Fail($"加载 AOT 元数据 DLL 失败 ({dllName}): {msg}");
                        yield break;
                    }

                    var textAsset = metaHandle.GetAssetObject<TextAsset>();
                    if (textAsset == null)
                    {
                        metaHandle.Release();
                        Fail($"AOT 元数据资源不是有效 TextAsset: {dllName}");
                        yield break;
                    }

                    var errorCode = RuntimeApi.LoadMetadataForAOTAssembly(
                        textAsset.bytes,
                        HomologousImageMode.SuperSet);
                    metaHandle.Release();

                    if (errorCode != LoadImageErrorCode.OK &&
                        errorCode != LoadImageErrorCode.HOMOLOGOUS_ASSEMBLY_HAS_LOADED)
                    {
                        Fail($"补充 AOT 元数据失败 ({dllName}): {errorCode}");
                        yield break;
                    }

                    Debug.Log($"[HybridClrLoader] 已补充 AOT 元数据: {dllName} ({errorCode})");
                }
            }

            // 2. 加载热更 DLL（若重试时已加载则直接复用，避免重复加载同一程序集）
            onStatusChanged?.Invoke("正在加载热更新代码...");
            HotUpdateAssembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, config.HotUpdateAssemblyName, StringComparison.Ordinal));
            if (HotUpdateAssembly == null)
            {
                if (!package.IsLocationValid(config.HotUpdateDllLocation))
                {
                    Fail($"未在 YooAsset 中找到热更 DLL 资源地址: {config.HotUpdateDllLocation}");
                    yield break;
                }

                var dllHandle = package.LoadAssetAsync<TextAsset>(config.HotUpdateDllLocation);
                yield return dllHandle;
                if (dllHandle.Status != EOperationStatus.Succeeded)
                {
                    string msg = dllHandle.Error;
                    dllHandle.Release();
                    Fail($"加载热更 DLL 失败 ({config.HotUpdateDllLocation}): {msg}");
                    yield break;
                }

                var dllAsset = dllHandle.GetAssetObject<TextAsset>();
                if (dllAsset == null)
                {
                    dllHandle.Release();
                    Fail($"热更 DLL 资源不是有效 TextAsset: {config.HotUpdateDllLocation}");
                    yield break;
                }

                try
                {
                    HotUpdateAssembly = Assembly.Load(dllAsset.bytes);
                }
                catch (Exception ex)
                {
                    dllHandle.Release();
                    Fail($"Assembly.Load 失败: {ex}");
                    yield break;
                }

                dllHandle.Release();
            }
#endif

            // 3. 反射调用入口静态方法
            onStatusChanged?.Invoke("正在启动热更新逻辑...");
            Type entryType = HotUpdateAssembly.GetType(config.EntryTypeName);
            if (entryType == null)
            {
                Fail($"在程序集 {HotUpdateAssembly.GetName().Name} 中未找到入口类型: {config.EntryTypeName}");
                yield break;
            }

            MethodInfo entryMethod = entryType.GetMethod(
                config.EntryMethodName,
                BindingFlags.Public | BindingFlags.Static);
            if (entryMethod == null)
            {
                Fail($"在类型 {config.EntryTypeName} 中未找到公共静态入口方法: {config.EntryMethodName}");
                yield break;
            }

            try
            {
                entryMethod.Invoke(null, null);
            }
            catch (Exception ex)
            {
                Fail($"调用热更入口 {config.EntryTypeName}.{config.EntryMethodName} 异常: {ex}");
                yield break;
            }

            Succeeded = true;
            yield return null;
        }

        private static List<string> CollectAotMetadataList(HotUpdateConfig config)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();

            if (global::AOTGenericReferences.PatchedAOTAssemblyList != null)
            {
                foreach (var dll in global::AOTGenericReferences.PatchedAOTAssemblyList)
                {
                    if (!string.IsNullOrWhiteSpace(dll) && set.Add(dll))
                    {
                        result.Add(dll);
                    }
                }
            }

            if (config.ExtraAotMetaDlls != null)
            {
                foreach (var dll in config.ExtraAotMetaDlls)
                {
                    if (!string.IsNullOrWhiteSpace(dll) && set.Add(dll))
                    {
                        result.Add(dll);
                    }
                }
            }

            return result;
        }

        private void Fail(string error)
        {
            LastError = error;
            Succeeded = false;
            Debug.LogError($"[HybridClrLoader] {error}");
        }
    }
}
