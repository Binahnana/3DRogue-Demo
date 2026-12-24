using System.Collections;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    /// <summary>
    /// 夜景氛围、路灯扩充与玩家前方 50° 战术照明锥回归测试。
    /// </summary>
    public sealed class NightLightingAndVisionConePlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Resource/Prefab/Player.prefab";
        private const string RunScenePath = "Assets/Scenes/Run.unity";
        private const string ProfilePath = "Assets/Settings/SampleSceneProfile.asset";

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator PlayerPrefab_HasVisionLightRig_WithExpectedFiftyDegreeSpotLights_AndNoRenderers()
        {
#if UNITY_EDITOR
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"未找到预制体: {PlayerPrefabPath}");

            var vision = prefab.GetComponent<PlayerVisionLight>();
            Assert.IsNotNull(vision, "Player.prefab 应预挂 PlayerVisionLight 组件。");
            Assert.IsNotNull(vision.LightRigTransform, "PlayerVisionLight 应已序列化 LightRigTransform。");

            Light fwd = vision.ForwardSpotLight;
            Light near = vision.NearFillSpotLight;
            Light personal = vision.PersonalFillLight;

            Assert.IsNotNull(fwd, "应存在 ForwardConeSpotLight。");
            Assert.AreEqual(LightType.Spot, fwd.type);
            Assert.AreEqual(50f, fwd.spotAngle, 0.5f);
            Assert.AreNotEqual(LightShadows.None, fwd.shadows, "主 50° 照明锥应开启阴影。");

            int playerLayer = LayerMask.NameToLayer("Player");
            Assert.GreaterOrEqual(playerLayer, 0, "TagManager 中应配置 Player 层。");
            Assert.AreEqual(0, fwd.cullingMask & (1 << playerLayer), "主 50° 照明锥应排除 Player 层以防自阴影瑕疵。");

            Assert.IsNotNull(near, "应存在 NearConeFillSpotLight。");
            Assert.AreEqual(LightType.Spot, near.type);
            Assert.AreEqual(50f, near.spotAngle, 0.5f);
            Assert.AreEqual(0, near.cullingMask & (1 << playerLayer), "近脚补光聚光灯也应排除 Player 层以防角色头肩过曝。");

            Assert.IsNotNull(personal, "应存在 PersonalFillPointLight。");
            Assert.AreEqual(LightType.Point, personal.type);
            Assert.IsTrue(!personal.enabled || personal.intensity <= 0.001f, "贴身点光默认应关闭以防角色自发光与脚底蓝晕。");

            Assert.AreEqual(0, vision.LightRigTransform.GetComponentsInChildren<Renderer>(true).Length,
                "PlayerVisionLightRig 下不应包含任何 Renderer。");

            // 验证 URP Rendering Layers 硬件隔离：玩家视觉 Renderer 位于 Bit 1 (2)，两盏 50° 聚光灯仅照射 Bit 0 (1)
            Renderer[] playerRenderers = prefab.GetComponentsInChildren<Renderer>(true);
            Assert.Greater(playerRenderers.Length, 0, "Player.prefab 应包含视觉 Renderer。");
            foreach (Renderer r in playerRenderers)
            {
                if (r.GetComponentInParent<Canvas>(true) != null || r.GetComponent<ParticleSystemRenderer>() != null)
                {
                    continue;
                }

                Assert.AreEqual(PlayerVisionLight.PlayerRenderingLayerMask, r.renderingLayerMask,
                    $"玩家视觉网格 {r.name} 的 renderingLayerMask 应设为 2 (Light Layer 1) 以彻底隔离自身照明锥。");
            }

            var fwdUld = fwd.GetComponent<UniversalAdditionalLightData>();
            Assert.IsNotNull(fwdUld, "ForwardConeSpotLight 应挂载 UniversalAdditionalLightData。");
            Assert.AreEqual(PlayerVisionLight.WorldRenderingLayerMask, (uint)fwdUld.renderingLayers,
                "ForwardConeSpotLight 的 URP renderingLayers 应仅包含 Default (1)。");
            Assert.IsTrue(fwdUld.customShadowLayers, "ForwardConeSpotLight 应启用 customShadowLayers。");
            Assert.AreEqual(PlayerVisionLight.WorldRenderingLayerMask, (uint)fwdUld.shadowRenderingLayers,
                "ForwardConeSpotLight 的 shadowRenderingLayers 应仅包含 Default (1)。");

            var nearUld = near.GetComponent<UniversalAdditionalLightData>();
            Assert.IsNotNull(nearUld, "NearConeFillSpotLight 应挂载 UniversalAdditionalLightData。");
            Assert.AreEqual(PlayerVisionLight.WorldRenderingLayerMask, (uint)nearUld.renderingLayers,
                "NearConeFillSpotLight 的 URP renderingLayers 应仅包含 Default (1)。");
            Assert.IsTrue(nearUld.customShadowLayers, "NearConeFillSpotLight 应启用 customShadowLayers。");
            Assert.AreEqual(PlayerVisionLight.WorldRenderingLayerMask, (uint)nearUld.shadowRenderingLayers,
                "NearConeFillSpotLight 的 shadowRenderingLayers 应仅包含 Default (1)。");
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerVisionLight_TracksHorizontalRotation_AndDimsOnDeathThenRestoresOnRevive()
        {
            var playerGo = new GameObject("TestVisionPlayer");
            try
            {
                var cc = playerGo.AddComponent<CharacterController>();
                cc.height = 1.8f;
                cc.radius = 0.35f;
                cc.center = new Vector3(0f, 0.9f, 0f);

                var input = playerGo.AddComponent<PlayerInputHandler>();
                input.enabled = false;

                var playerCtrl = playerGo.AddComponent<PlayerController>();
                var vision = playerGo.GetComponent<PlayerVisionLight>();
                Assert.IsNotNull(vision, "PlayerController.Awake 应自动兜底挂载 PlayerVisionLight。");
                vision.EnsureInitialized();

                float[] angles = { 0f, 90f, -135f };
                foreach (float angle in angles)
                {
                    playerGo.transform.rotation = Quaternion.Euler(0f, angle, 0f);
                    yield return null;
                    yield return null;

                    Vector3 expectedFwd = playerGo.transform.forward;
                    expectedFwd.y = 0f;
                    Vector3 rigFwd = vision.LightRigTransform.forward;
                    rigFwd.y = 0f;

                    float deltaAngle = Vector3.Angle(expectedFwd.normalized, rigFwd.normalized);
                    Assert.Less(deltaAngle, 1.0f, $"玩家朝向 {angle}° 时，灯光容器水平朝向误差应 < 1°（实际 {deltaAngle:F2}°）。");
                }

                // 死亡后亮度因子平滑降至约 0.25
                playerCtrl.SetDead(true);
                float elapsed = 0f;
                while (elapsed < 1.2f && vision.CurrentIntensityFactor > 0.28f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }

                Assert.AreEqual(0.25f, vision.CurrentIntensityFactor, 0.05f, "死亡后照明强度因子应平滑降至约 0.25。");

                // 复活后亮度因子平滑恢复至 1.0
                playerCtrl.SetDead(false);
                elapsed = 0f;
                while (elapsed < 1.5f && vision.CurrentIntensityFactor < 0.97f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }

                Assert.AreEqual(1.0f, vision.CurrentIntensityFactor, 0.05f, "复活后照明强度因子应平滑恢复至 1.0。");
            }
            finally
            {
                Object.Destroy(playerGo);
            }
        }

        [UnityTest]
        public IEnumerator RunScene_HasTwelveLamps_NightLighting_PostProcessingProfile_AndValidNavMesh()
        {
#if UNITY_EDITOR
            AsyncOperation op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                RunScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(op);
            while (!op.isDone)
            {
                yield return null;
            }

            yield return null;

            GameObject decor = GameObject.Find("Map/Decor_TreesAndLamps");
            Assert.IsNotNull(decor, "Run.unity 应包含 Map/Decor_TreesAndLamps。");

            int lampCount = 0;
            foreach (Transform child in decor.transform)
            {
                if (!child.name.StartsWith("Lamp_"))
                {
                    continue;
                }

                lampCount++;
                Light lt = child.GetComponentInChildren<Light>(true);
                Assert.IsNotNull(lt, $"路灯 {child.name} 应包含 PointLight。");
                Assert.AreEqual(LightType.Point, lt.type, $"路灯 {child.name} 灯光类型应为 Point。");
                Assert.IsTrue(lt.gameObject.activeInHierarchy && lt.enabled, $"路灯 {child.name} 灯光应处于激活状态。");
                Assert.GreaterOrEqual(lt.color.b, lt.color.r, $"路灯 {child.name} 应为白光/冷白光而非暖黄光。");
                Assert.GreaterOrEqual(lt.color.g, lt.color.r, $"路灯 {child.name} 应为白光/冷白光而非暖黄光。");
                Assert.GreaterOrEqual(lt.color.r, 0.85f, $"路灯 {child.name} 应为高亮干净白光。");
                var lampUld = lt.GetComponent<UniversalAdditionalLightData>();
                Assert.IsNotNull(lampUld, $"路灯 {child.name} 应挂载 UniversalAdditionalLightData。");
                uint lampMask = (uint)lampUld.renderingLayers;
                Assert.AreEqual(3u, lampMask & 3u, $"路灯 {child.name} 的 renderingLayers 应同时包含位 0 和位 1 (3)。");
            }

            Assert.AreEqual(12, lampCount, "Run.unity 应恰好包含 12 盏 Lamp_* 路灯（原有 8 盏 + 新增 4 盏主干道路灯）。");

            GameObject dirGo = GameObject.Find("Directional Light");
            Assert.IsNotNull(dirGo, "Run.unity 应包含 Directional Light。");
            Light dirLight = dirGo.GetComponent<Light>();
            Assert.IsNotNull(dirLight);
            Assert.LessOrEqual(dirLight.intensity, 0.45f, $"夜景月光 Directional Light 强度应 <= 0.45（实际 {dirLight.intensity:F2}）。");
            var dirUld = dirLight.GetComponent<UniversalAdditionalLightData>();
            Assert.IsNotNull(dirUld, "Directional Light 应挂载 UniversalAdditionalLightData。");
            Assert.AreEqual(3u, ((uint)dirUld.renderingLayers) & 3u, "Directional Light 的 renderingLayers 应同时包含位 0 和位 1 (3)。");

            float ambientLuma = 0.2126f * RenderSettings.ambientSkyColor.r
                + 0.7152f * RenderSettings.ambientSkyColor.g
                + 0.0722f * RenderSettings.ambientSkyColor.b;
            Assert.Less(ambientLuma, 0.25f, $"夜景环境天光亮度应显著低于白天（实际 {ambientLuma:F3}）。");

            var profile = UnityEditor.AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            Assert.IsNotNull(profile, $"未找到后处理配置: {ProfilePath}");

            Assert.IsTrue(profile.TryGet<Tonemapping>(out var tm) && tm.active && tm.mode.value == TonemappingMode.ACES,
                "SampleSceneProfile 应启用 ACES Tonemapping。");
            Assert.IsTrue(profile.TryGet<ColorAdjustments>(out var ca) && ca.active,
                "SampleSceneProfile 应启用 ColorAdjustments。");
            Assert.IsTrue(profile.TryGet<Bloom>(out var bl) && bl.active,
                "SampleSceneProfile 应启用 Bloom。");

            Assert.IsTrue(NavMesh.SamplePosition(Vector3.zero, out _, 1.0f, NavMesh.AllAreas),
                "Run.unity 原点处应能成功采样到 NavMesh。");
#else
            yield return null;
#endif
        }
    }
}
