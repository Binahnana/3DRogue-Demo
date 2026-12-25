using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HybridCLR;
using HybridCLR.Commands;
using HybridCLR.Settings;
using UnityEditor;
using UnityEditor.Build;
using UnityEditorInternal;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace Game.AoT.Editor
{
    [Serializable]
    internal class YooAssetBuiltinBuildInfo
    {
        public string buildTarget;
        public string packageName;
        public string packageVersion;
        public string manifestHash;
        public long hotUpdateDllUtcTicks;
        public string builtAtUtc;
    }

    /// <summary>
    /// HybridCLR 与 YooAsset 3.0.7 一键配置与热更 DLL 编译拷贝工具。
    /// </summary>
    public static class HotUpdateBuildTools
    {
        private const string HotUpdateAsmdefPath = "Assets/HotUpdate/HotUpdate.asmdef";
        private const string AotGenericRefRelativePath = "AoT/Generated/AOTGenericReferences.cs";
        private const string AotGenericRefAssetPath = "Assets/AoT/Generated/AOTGenericReferences.cs";
        private const string LinkXmlRelativePath = "HybridCLR/Generate/link.xml";

        internal const string DefaultPackageName = "DefaultPackage";
        internal const string HotUpdateDllDir = "Assets/HotUpdateDLL";
        private const string AotMetaDllDir = "Assets/HotUpdateDLL/AOT";
        internal const string StreamingAssetsYooDir = "Assets/StreamingAssets/yoo";
        internal const string BuiltinPackageBuildInfoPath = "Assets/StreamingAssets/yoo/DefaultPackage.buildinfo.json";
        private const string PrefabDir = "Assets/Resource/Prefab";
        private const string StartMenuScenePath = "Assets/Scenes/Startmenu.unity";
        private const string RunScenePath = "Assets/Scenes/Run.unity";
        private const string LegacySampleScenePath = "Assets/Scenes/SampleScene.unity";

        /// <summary>
        /// 标识当前是否正在执行一键发布资源准备流程（避免 HybridCLR 生成裁剪 AOT DLL 的临时 BuildPlayer 触发打包前校验死锁）。
        /// </summary>
        internal static bool IsPreparingReleaseAssets { get; private set; }

        /// <summary>
        /// 一键配置 HybridCLRSettings 与 YooAsset DefaultPackage 资源收集器。
        /// </summary>
        [MenuItem("Tools/HotUpdate/1. 配置 HybridCLR 与 YooAsset 收集器")]
        public static void SetupHotUpdateConfig()
        {
            try
            {
                ConfigureHybridClr();
                ConfigureYooAssetCollector();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[HotUpdateBuildTools] HybridCLR 与 YooAsset 收集器配置完成！");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[HotUpdateBuildTools] 配置失败: {ex}");
                throw;
            }
        }

        /// <summary>
        /// 编译当前平台热更 DLL 并拷贝为 .bytes 到 Assets/HotUpdateDLL。
        /// </summary>
        [MenuItem("Tools/HotUpdate/2. 编译热更 DLL 并拷贝到 HotUpdateDLL")]
        public static void CompileAndCopyHotUpdateDlls()
        {
            try
            {
                BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
                Debug.Log($"[HotUpdateBuildTools] 开始编译热更 DLL (BuildTarget={target})...");
                CompileDllCommand.CompileDllActiveBuildTarget();

                EnsureFolder(HotUpdateDllDir);
                EnsureFolder(AotMetaDllDir);

                // 拷贝热更新程序集 DLL -> Assets/HotUpdateDLL/<name>.dll.bytes
                string hotUpdateOutputDir = SettingsUtil.GetHotUpdateDllsOutputDirByTarget(target);
                int copiedHotUpdateCount = 0;
                foreach (string dllFile in SettingsUtil.HotUpdateAssemblyFilesExcludePreserved)
                {
                    string src = Path.Combine(hotUpdateOutputDir, dllFile);
                    if (!File.Exists(src))
                    {
                        Debug.LogWarning($"[HotUpdateBuildTools] 未找到热更 DLL 文件: {src}");
                        continue;
                    }

                    string dst = Path.Combine(HotUpdateDllDir, $"{dllFile}.bytes");
                    File.Copy(src, dst, true);
                    copiedHotUpdateCount++;
                    Debug.Log($"[HotUpdateBuildTools] 已拷贝热更 DLL: {src} -> {dst}");
                }

                if (copiedHotUpdateCount == 0)
                {
                    throw new InvalidOperationException(
                        $"[HotUpdateBuildTools] 未能拷贝任何热更 DLL（源目录: {hotUpdateOutputDir}），请检查 HybridCLRSettings 与编译输出。");
                }

                // 拷贝裁剪后的 AOT 补充元数据 DLL -> Assets/HotUpdateDLL/AOT/<aotDll>.bytes
                string strippedAotDir = SettingsUtil.GetAssembliesPostIl2CppStripDir(target);
                int copiedAotCount = 0;
                if (!Directory.Exists(strippedAotDir))
                {
                    string err =
                        $"[HotUpdateBuildTools] 未找到裁剪后 AOT DLL 目录 ({strippedAotDir})，请先执行 HybridCLR/Generate/All。";
                    Debug.LogError(err);
                    throw new DirectoryNotFoundException(err);
                }

                List<string> aotList = ResolvePatchedAotAssemblyList();
                var expectedAotBytesNames = new HashSet<string>(
                    aotList.Select(name => $"{name}.bytes"),
                    StringComparer.OrdinalIgnoreCase);

                CleanupStaleAotDllBytes(AotMetaDllDir, expectedAotBytesNames);

                if (aotList.Count > 0)
                {
                    var missingAotDlls = new List<string>();
                    foreach (string aotDll in aotList)
                    {
                        string src = Path.Combine(strippedAotDir, aotDll);
                        if (!File.Exists(src))
                        {
                            missingAotDlls.Add(src);
                            continue;
                        }

                        string dst = Path.Combine(AotMetaDllDir, $"{aotDll}.bytes");
                        File.Copy(src, dst, true);
                        copiedAotCount++;
                        Debug.Log($"[HotUpdateBuildTools] 已拷贝 AOT 元数据 DLL: {src} -> {dst}");
                    }

                    if (missingAotDlls.Count > 0)
                    {
                        string err =
                            $"[HotUpdateBuildTools] 缺少以下裁剪后 AOT DLL，请先执行 HybridCLR/Generate/All:\n{string.Join("\n", missingAotDlls)}";
                        Debug.LogError(err);
                        throw new FileNotFoundException(err);
                    }
                }
                else
                {
                    Debug.Log("[HotUpdateBuildTools] PatchedAOTAssemblyList 当前为空，未拷贝 AOT 元数据 DLL。");
                }

                AssetDatabase.Refresh();
                Debug.Log($"[HotUpdateBuildTools] 编译与拷贝完成！热更 DLL: {copiedHotUpdateCount} 个，AOT 元数据 DLL: {copiedAotCount} 个。");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[HotUpdateBuildTools] 编译或拷贝热更 DLL 失败: {ex}");
                throw;
            }
        }

        /// <summary>
        /// 使用 YooAsset 3.0.7 ScriptableBuildPipeline 构建 DefaultPackage 并拷贝至 StreamingAssets/yoo。
        /// </summary>
        [MenuItem("Tools/HotUpdate/3. 构建 YooAsset 内置资源包 (OfflinePlayMode)")]
        public static void BuildYooAssetOfflinePackage()
        {
            BuildYooAssetOfflinePackage("v1.0");
        }

        /// <summary>
        /// 使用指定版本号构建 YooAsset 内置资源包并拷贝至 StreamingAssets/yoo。
        /// </summary>
        public static void BuildYooAssetOfflinePackage(string packageVersion)
        {
            try
            {
                BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
                string version = string.IsNullOrWhiteSpace(packageVersion) ? "v1.0" : packageVersion;
                string buildOutputRoot = BundleBuilderHelper.GetDefaultBuildOutputRoot();
                string bundledFileRoot = BundleBuilderHelper.GetStreamingAssetsRoot();

                // 清理同名版本输出目录，避免 YooAsset TaskPrepare 报 [ErrorCode115]（保留 OutputCache 增量缓存）
                string existingVersionDir = Path.Combine(buildOutputRoot, target.ToString(), DefaultPackageName, version);
                if (Directory.Exists(existingVersionDir))
                {
                    Directory.Delete(existingVersionDir, true);
                    Debug.Log($"[HotUpdateBuildTools] 已清理旧版本输出目录以便重打: {existingVersionDir}");
                }

                var buildParameters = new ScriptableBuildParameters
                {
                    BuildOutputRoot = buildOutputRoot,
                    BundledFileRoot = bundledFileRoot,
                    BuildPipeline = EBuildPipeline.ScriptableBuildPipeline.ToString(),
                    BuildBundleType = (int)EBundleType.AssetBundle,
                    BuildTarget = target,
                    PackageName = DefaultPackageName,
                    PackageVersion = version,
                    PackageNote = "OfflinePlayMode Builtin Package",
                    ClearBuildCacheFiles = false,
                    UseAssetDependencyDB = true,
                    EnableAssetPathValidation = true,
                    EnableSharePackRule = true,
                    SingleReferencedPackAlone = false,
                    VerifyBuildingResult = true,
                    FileNameStyle = EFileNameStyle.HashName,
                    BundledCopyOption = EBundledCopyOption.ClearAndCopyAll,
                    BundledCopyParams = string.Empty,
                    CompressOption = ECompressOption.LZ4,
                    StripUnityVersion = false,
                    DisableWriteTypeTree = false,
                    IgnoreTypeTreeChanges = true,
                    ReplaceAssetPathWithAddress = false,
                    WriteLinkXML = true,
                    BuiltinShadersBundleName = "default_shaders"
                };

                Debug.Log($"[HotUpdateBuildTools] 开始构建 YooAsset 包: {DefaultPackageName} ({version}), Target={target}...");
                var pipeline = new YooAsset.Editor.ScriptableBuildPipeline();
                BuildResult result = pipeline.Run(buildParameters, true);
                if (!result.Success)
                {
                    string err = $"[HotUpdateBuildTools] YooAsset 构建失败: Task={result.FailedTask}, Error={result.ErrorInfo}\n{result.ErrorStack}";
                    Debug.LogError(err);
                    throw new Exception(err);
                }

                string manifestHash = string.Empty;
                string hashFilePath = Path.Combine(bundledFileRoot, DefaultPackageName, $"{DefaultPackageName}_{version}.hash");
                if (File.Exists(hashFilePath))
                {
                    manifestHash = File.ReadAllText(hashFilePath).Trim();
                }

                string hotUpdateDllBytesPath = Path.Combine(HotUpdateDllDir, "HotUpdate.dll.bytes");
                long hotUpdateDllUtcTicks = File.Exists(hotUpdateDllBytesPath)
                    ? File.GetLastWriteTimeUtc(hotUpdateDllBytesPath).Ticks
                    : 0L;

                var buildInfo = new YooAssetBuiltinBuildInfo
                {
                    buildTarget = target.ToString(),
                    packageName = DefaultPackageName,
                    packageVersion = version,
                    manifestHash = manifestHash,
                    hotUpdateDllUtcTicks = hotUpdateDllUtcTicks,
                    builtAtUtc = DateTime.UtcNow.ToString("O")
                };

                string buildInfoPath = Path.Combine(bundledFileRoot, $"{DefaultPackageName}.buildinfo.json");
                File.WriteAllText(buildInfoPath, JsonUtility.ToJson(buildInfo, true));

                AssetDatabase.Refresh();
                Debug.Log(
                    $"[HotUpdateBuildTools] YooAsset 内置包构建完成！" +
                    $"BuildTarget={target}, Version={version}, ManifestHash={manifestHash}, " +
                    $"输出目录={result.OutputPackageDirectory}, BuildInfo={buildInfoPath}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[HotUpdateBuildTools] 构建 YooAsset 内置包异常: {ex}");
                throw;
            }
        }

        /// <summary>
        /// 校验并应用 Android 平台推荐 PlayerSettings（横屏、包名、IL2CPP、ARM64、MinSDK 25）。
        /// </summary>
        [MenuItem("Tools/HotUpdate/4. 校验并应用 Android 平台推荐设置")]
        public static void ApplyRecommendedAndroidSettings()
        {
            const string androidPackageName = "com.Binahnana.TopDownShooterDemo";

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            NamedBuildTarget androidTarget = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(androidTarget, androidPackageName);
            PlayerSettings.SetScriptingBackend(androidTarget, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel25)
            {
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            }

            AssetDatabase.SaveAssets();
            Debug.Log(
                $"[HotUpdateBuildTools] Android 推荐设置已校验并保存：" +
                $"BundleId={PlayerSettings.GetApplicationIdentifier(androidTarget)}, " +
                $"Backend={PlayerSettings.GetScriptingBackend(androidTarget)}, " +
                $"Arch={PlayerSettings.Android.targetArchitectures}, " +
                $"MinSdk={PlayerSettings.Android.minSdkVersion}, " +
                $"Orientation={PlayerSettings.defaultInterfaceOrientation} (L={PlayerSettings.allowedAutorotateToLandscapeLeft}, R={PlayerSettings.allowedAutorotateToLandscapeRight}, P={PlayerSettings.allowedAutorotateToPortrait}).");
        }

        /// <summary>
        /// 一键准备当前目标平台的发布资源（HybridCLR Generate All -> 编译拷贝 DLL -> 构建 YooAsset 内置包）。
        /// </summary>
        [MenuItem("Tools/HotUpdate/5. 一键准备当前平台发布资源 (Generate -> 编译DLL -> 构建内置包)")]
        public static void PrepareCurrentPlatformReleaseAssets()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            Debug.Log($"[HotUpdateBuildTools] 开始一键准备当前平台发布资源 (BuildTarget={target})...");

            try
            {
                IsPreparingReleaseAssets = true;
                PrebuildCommand.GenerateAll();
                CompileAndCopyHotUpdateDlls();
                BuildYooAssetOfflinePackage("v1.0");
            }
            finally
            {
                IsPreparingReleaseAssets = false;
            }

            Debug.Log($"[HotUpdateBuildTools] 当前平台发布资源全部准备完成 (BuildTarget={target})！");
        }

        private static List<string> ResolvePatchedAotAssemblyList()
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(AotGenericRefAssetPath))
            {
                string content = File.ReadAllText(AotGenericRefAssetPath);
                int fieldIndex = content.IndexOf("PatchedAOTAssemblyList", StringComparison.Ordinal);
                if (fieldIndex >= 0)
                {
                    int openBrace = content.IndexOf('{', fieldIndex);
                    int closeBrace = openBrace >= 0 ? content.IndexOf('}', openBrace + 1) : -1;
                    if (openBrace >= 0 && closeBrace > openBrace)
                    {
                        string block = content.Substring(openBrace, closeBrace - openBrace + 1);
                        MatchCollection matches = Regex.Matches(block, "\"([^\"]+\\.dll)\"", RegexOptions.IgnoreCase);
                        foreach (Match match in matches)
                        {
                            string dllName = match.Groups[1].Value;
                            if (!string.IsNullOrWhiteSpace(dllName) && seen.Add(dllName))
                            {
                                result.Add(dllName);
                            }
                        }
                    }
                }
            }

            if (result.Count > 0)
            {
                Debug.Log($"[HotUpdateBuildTools] 已从 {AotGenericRefAssetPath} 解析到 {result.Count} 个 AOT 补充元数据 DLL。");
                return result;
            }

            var fallback = global::AOTGenericReferences.PatchedAOTAssemblyList;
            if (fallback != null)
            {
                foreach (string dllName in fallback)
                {
                    if (!string.IsNullOrWhiteSpace(dllName) && seen.Add(dllName))
                    {
                        result.Add(dllName);
                    }
                }
            }

            Debug.Log($"[HotUpdateBuildTools] 已回退至 AOTGenericReferences.PatchedAOTAssemblyList，共 {result.Count} 个 AOT 补充元数据 DLL。");
            return result;
        }

        private static void CleanupStaleAotDllBytes(string aotMetaDir, HashSet<string> expectedBytesNames)
        {
            if (!Directory.Exists(aotMetaDir))
            {
                return;
            }

            string[] existingFiles = Directory.GetFiles(aotMetaDir, "*.dll.bytes", SearchOption.TopDirectoryOnly);
            foreach (string filePath in existingFiles)
            {
                string fileName = Path.GetFileName(filePath);
                if (expectedBytesNames.Contains(fileName))
                {
                    continue;
                }

                File.Delete(filePath);
                string metaPath = filePath + ".meta";
                if (File.Exists(metaPath))
                {
                    File.Delete(metaPath);
                }

                Debug.Log($"[HotUpdateBuildTools] 已清理过期 AOT DLL 文件: {filePath}");
            }
        }

        private static void ConfigureHybridClr()
        {
            var hotUpdateAsmdef = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(HotUpdateAsmdefPath);
            if (hotUpdateAsmdef == null)
            {
                throw new FileNotFoundException($"未找到热更程序集定义文件: {HotUpdateAsmdefPath}");
            }

            var settings = HybridCLRSettings.instance;
            settings.enable = true;
            settings.hotUpdateAssemblyDefinitions = new[] { hotUpdateAsmdef };
            settings.outputAOTGenericReferenceFile = AotGenericRefRelativePath;
            settings.outputLinkFile = LinkXmlRelativePath;
            HybridCLRSettings.Save();

            Debug.Log("[HotUpdateBuildTools] HybridCLRSettings 已更新并保存。");
        }

        private static void ConfigureYooAssetCollector()
        {
            EnsureFolder(HotUpdateDllDir);
            EnsureFolder(AotMetaDllDir);

            // 若不存在 BundleCollectorSetting 资产，先触发默认创建并保存
            if (!BundleCollectorSettingData.HasSettingAsset())
            {
                var _ = BundleCollectorSettingData.Setting;
                BundleCollectorSettingData.SaveFile();
            }

            var setting = BundleCollectorSettingData.Setting;
            var package = setting.Packages.FirstOrDefault(p => p.PackageName == DefaultPackageName);
            if (package == null)
            {
                package = BundleCollectorSettingData.CreatePackage(DefaultPackageName);
            }

            package.EnableAddressable = true;
            package.AutoCollectShaders = true;
            package.IgnoreRuleName = nameof(NormalIgnoreRule);
            BundleCollectorSettingData.ModifyPackage(package);

            UpsertCollectorGroup(
                package,
                groupName: "HotUpdateDLL",
                collectPath: HotUpdateDllDir,
                packRuleName: nameof(PackDirectory),
                addressRuleName: nameof(AddressByFileName),
                collectorType: ECollectorType.MainAssetCollector);

            UpsertCollectorGroup(
                package,
                groupName: "Prefab",
                collectPath: PrefabDir,
                packRuleName: nameof(PackSeparately),
                addressRuleName: nameof(AddressByFileName),
                collectorType: ECollectorType.MainAssetCollector);

            RemoveStaleCollector(package, "Scene", LegacySampleScenePath);

            UpsertCollectorGroup(
                package,
                groupName: "Scene",
                collectPath: StartMenuScenePath,
                packRuleName: nameof(PackSeparately),
                addressRuleName: nameof(AddressByFileName),
                collectorType: ECollectorType.MainAssetCollector);

            UpsertCollectorGroup(
                package,
                groupName: "Scene",
                collectPath: RunScenePath,
                packRuleName: nameof(PackSeparately),
                addressRuleName: nameof(AddressByFileName),
                collectorType: ECollectorType.MainAssetCollector);

            BundleCollectorSettingData.FixFile();
            BundleCollectorSettingData.SaveFile();

            Debug.Log("[HotUpdateBuildTools] YooAsset BundleCollectorSetting 已配置并保存。");
        }

        private static void RemoveStaleCollector(BundleCollectorPackage package, string groupName, string stalePath)
        {
            var group = package.Groups.FirstOrDefault(g => g.GroupName == groupName);
            if (group == null || group.Collectors == null)
            {
                return;
            }

            int removed = group.Collectors.RemoveAll(c => c.CollectPath == stalePath);
            if (removed > 0)
            {
                BundleCollectorSettingData.ModifyGroup(package, group);
                Debug.Log($"[HotUpdateBuildTools] 已从分组 {groupName} 移除失效收集条目: {stalePath}");
            }
        }

        private static void UpsertCollectorGroup(
            BundleCollectorPackage package,
            string groupName,
            string collectPath,
            string packRuleName,
            string addressRuleName,
            ECollectorType collectorType)
        {
            var group = package.Groups.FirstOrDefault(g => g.GroupName == groupName);
            if (group == null)
            {
                group = BundleCollectorSettingData.CreateGroup(package, groupName);
            }

            group.ActiveRuleName = nameof(EnableGroup);

            string guid = AssetDatabase.AssetPathToGUID(collectPath);
            var collector = group.Collectors.FirstOrDefault(c => c.CollectPath == collectPath);
            if (collector == null)
            {
                collector = new BundleCollector
                {
                    CollectPath = collectPath,
                    CollectorGUID = guid,
                    CollectorType = collectorType,
                    AddressRuleName = addressRuleName,
                    PackRuleName = packRuleName,
                    FilterRuleName = nameof(CollectAll)
                };
                BundleCollectorSettingData.CreateCollector(group, collector);
            }
            else
            {
                collector.CollectorGUID = guid;
                collector.CollectorType = collectorType;
                collector.AddressRuleName = addressRuleName;
                collector.PackRuleName = packRuleName;
                collector.FilterRuleName = nameof(CollectAll);
                BundleCollectorSettingData.ModifyCollector(group, collector);
            }

            BundleCollectorSettingData.ModifyGroup(package, group);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string normalized = assetFolderPath.Replace('\\', '/').TrimEnd('/');
            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }

    /// <summary>
    /// 打包前防呆校验器：防止将错误平台或过期热更 DLL 的 YooAsset 内置资源包打入包体。
    /// </summary>
    public sealed class HotUpdatePreprocessBuildValidator : IPreprocessBuildWithReport
    {
        private const string PrepareAssetsMenuHint =
            "Tools/HotUpdate/5. 一键准备当前平台发布资源 (Generate -> 编译DLL -> 构建内置包)";

        public int callbackOrder => -100;

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            if (HotUpdateBuildTools.IsPreparingReleaseAssets)
            {
                return;
            }

            if ((report.summary.options & BuildOptions.IncludeTestAssemblies) != 0)
            {
                return;
            }

            string normalizedOutputPath = (report.summary.outputPath ?? string.Empty).Replace('\\', '/');
            if (normalizedOutputPath.IndexOf("Temp/HybridCLR/StrippedAOTDllsTempProj", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            string targetPlatform = report.summary.platform.ToString();
            string packageDir = Path.Combine(HotUpdateBuildTools.StreamingAssetsYooDir, HotUpdateBuildTools.DefaultPackageName);
            string versionFilePath = Path.Combine(packageDir, $"{HotUpdateBuildTools.DefaultPackageName}.version");

            if (!File.Exists(versionFilePath))
            {
                throw new BuildFailedException(
                    $"[HotUpdatePreprocessBuildValidator] 未找到内置资源包版本文件：{versionFilePath}。请先执行菜单「{PrepareAssetsMenuHint}」。");
            }

            string version = File.ReadAllText(versionFilePath).Trim();
            if (string.IsNullOrEmpty(version))
            {
                throw new BuildFailedException(
                    $"[HotUpdatePreprocessBuildValidator] 内置资源包版本号为空：{versionFilePath}。请先执行菜单「{PrepareAssetsMenuHint}」。");
            }

            string streamingHashPath = Path.Combine(packageDir, $"{HotUpdateBuildTools.DefaultPackageName}_{version}.hash");
            if (!File.Exists(streamingHashPath))
            {
                throw new BuildFailedException(
                    $"[HotUpdatePreprocessBuildValidator] 未找到内置资源包清单哈希文件：{streamingHashPath}。请先执行菜单「{PrepareAssetsMenuHint}」。");
            }

            string streamingHash = File.ReadAllText(streamingHashPath).Trim();

            if (File.Exists(HotUpdateBuildTools.BuiltinPackageBuildInfoPath))
            {
                string buildInfoJson = File.ReadAllText(HotUpdateBuildTools.BuiltinPackageBuildInfoPath);
                YooAssetBuiltinBuildInfo buildInfo = JsonUtility.FromJson<YooAssetBuiltinBuildInfo>(buildInfoJson);
                if (buildInfo == null)
                {
                    throw new BuildFailedException(
                        $"[HotUpdatePreprocessBuildValidator] 无法解析 {HotUpdateBuildTools.BuiltinPackageBuildInfoPath}，请先执行菜单「{PrepareAssetsMenuHint}」。");
                }

                if (!string.Equals(buildInfo.buildTarget, targetPlatform, StringComparison.Ordinal))
                {
                    throw new BuildFailedException(
                        $"[HotUpdatePreprocessBuildValidator] StreamingAssets 内置资源包平台为 {buildInfo.buildTarget}，与当前构建平台 {targetPlatform} 不一致，请先执行「{PrepareAssetsMenuHint}」。");
                }

                if (!string.Equals(buildInfo.packageVersion, version, StringComparison.Ordinal) ||
                    !string.Equals(buildInfo.manifestHash, streamingHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new BuildFailedException(
                        $"[HotUpdatePreprocessBuildValidator] StreamingAssets 内置资源包元信息与清单不一致" +
                        $"（buildinfo: v={buildInfo.packageVersion}, hash={buildInfo.manifestHash}; " +
                        $"StreamingAssets: v={version}, hash={streamingHash}），请先执行「{PrepareAssetsMenuHint}」。");
                }
            }
            else
            {
                string platformHashPath = Path.Combine(
                    "Bundles",
                    targetPlatform,
                    HotUpdateBuildTools.DefaultPackageName,
                    version,
                    $"{HotUpdateBuildTools.DefaultPackageName}_{version}.hash");

                if (!File.Exists(platformHashPath))
                {
                    throw new BuildFailedException(
                        $"[HotUpdatePreprocessBuildValidator] 缺少 {HotUpdateBuildTools.BuiltinPackageBuildInfoPath} 且未找到对应平台构建产物（{platformHashPath}），" +
                        $"疑似跨平台错包，请先执行「{PrepareAssetsMenuHint}」。");
                }

                string platformHash = File.ReadAllText(platformHashPath).Trim();
                if (!string.Equals(platformHash, streamingHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new BuildFailedException(
                        $"[HotUpdatePreprocessBuildValidator] StreamingAssets 内置资源包哈希 ({streamingHash}) 与平台 {targetPlatform} 最新构建哈希 ({platformHash}) 不一致，" +
                        $"请先执行「{PrepareAssetsMenuHint}」。");
                }
            }

            string hotUpdateDllBytesPath = Path.Combine(HotUpdateBuildTools.HotUpdateDllDir, "HotUpdate.dll.bytes");
            string manifestBytesPath = Path.Combine(packageDir, $"{HotUpdateBuildTools.DefaultPackageName}_{version}.bytes");
            if (File.Exists(hotUpdateDllBytesPath) && File.Exists(manifestBytesPath))
            {
                DateTime dllTimeUtc = File.GetLastWriteTimeUtc(hotUpdateDllBytesPath);
                DateTime manifestTimeUtc = File.GetLastWriteTimeUtc(manifestBytesPath);
                if ((dllTimeUtc - manifestTimeUtc).TotalSeconds > 2.0)
                {
                    throw new BuildFailedException(
                        $"[HotUpdatePreprocessBuildValidator] HotUpdate.dll.bytes ({dllTimeUtc:O}) 晚于 YooAsset 内置清单 {manifestBytesPath} ({manifestTimeUtc:O})，" +
                        $"热更 DLL 已更新但未重新构建 YooAsset 内置包，请先执行「{PrepareAssetsMenuHint}」。");
                }
            }
        }
    }
}
