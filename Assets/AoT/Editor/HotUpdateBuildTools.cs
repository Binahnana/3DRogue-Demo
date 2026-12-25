using System;
using System.IO;
using System.Linq;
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
    /// <summary>
    /// HybridCLR 与 YooAsset 3.0.7 一键配置与热更 DLL 编译拷贝工具。
    /// </summary>
    public static class HotUpdateBuildTools
    {
        private const string HotUpdateAsmdefPath = "Assets/HotUpdate/HotUpdate.asmdef";
        private const string AotGenericRefRelativePath = "AoT/Generated/AOTGenericReferences.cs";
        private const string LinkXmlRelativePath = "HybridCLR/Generate/link.xml";

        private const string DefaultPackageName = "DefaultPackage";
        private const string HotUpdateDllDir = "Assets/HotUpdateDLL";
        private const string AotMetaDllDir = "Assets/HotUpdateDLL/AOT";
        private const string PrefabDir = "Assets/Resource/Prefab";
        private const string StartMenuScenePath = "Assets/Scenes/Startmenu.unity";
        private const string RunScenePath = "Assets/Scenes/Run.unity";
        private const string LegacySampleScenePath = "Assets/Scenes/SampleScene.unity";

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

                // 拷贝裁剪后的 AOT 补充元数据 DLL -> Assets/HotUpdateDLL/AOT/<aotDll>.bytes
                string strippedAotDir = SettingsUtil.GetAssembliesPostIl2CppStripDir(target);
                int copiedAotCount = 0;
                if (!Directory.Exists(strippedAotDir))
                {
                    Debug.LogWarning(
                        $"[HotUpdateBuildTools] 未找到裁剪后 AOT DLL 目录 ({strippedAotDir})，请先执行一次 HybridCLR/Generate/All。");
                }
                else
                {
                    var aotList = global::AOTGenericReferences.PatchedAOTAssemblyList;
                    if (aotList != null && aotList.Count > 0)
                    {
                        foreach (string aotDll in aotList)
                        {
                            string src = Path.Combine(strippedAotDir, aotDll);
                            if (!File.Exists(src))
                            {
                                Debug.LogWarning($"[HotUpdateBuildTools] 未找到裁剪后 AOT DLL: {src}");
                                continue;
                            }

                            string dst = Path.Combine(AotMetaDllDir, $"{aotDll}.bytes");
                            File.Copy(src, dst, true);
                            copiedAotCount++;
                            Debug.Log($"[HotUpdateBuildTools] 已拷贝 AOT 元数据 DLL: {src} -> {dst}");
                        }
                    }
                    else
                    {
                        Debug.Log("[HotUpdateBuildTools] AOTGenericReferences.PatchedAOTAssemblyList 当前为空，未拷贝 AOT 元数据 DLL。");
                    }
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

                AssetDatabase.Refresh();
                Debug.Log($"[HotUpdateBuildTools] YooAsset 内置包构建完成！输出目录: {result.OutputPackageDirectory}");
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
}
