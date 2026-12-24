using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家前方 50° 战术照明锥组件：
    /// 管理挂于玩家根节点下的独立灯光容器 PlayerVisionLightRig（不含任何 Renderer 或 Collider），
    /// 包含主 50° 阴影聚光灯、近脚衔接补光聚光灯与可选贴身点光（默认关闭以避免角色自发光过曝）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerVisionLight : MonoBehaviour
    {
        public const string LightRigObjectName = "PlayerVisionLightRig";
        public const string ForwardSpotLightName = "ForwardConeSpotLight";
        public const string NearFillSpotLightName = "NearConeFillSpotLight";
        public const string PersonalFillLightName = "PersonalFillPointLight";

        /// <summary>世界场景/地面/掩体/敌人所在的 URP Rendering Layer 掩码（Bit 0: Default）。</summary>
        public const uint WorldRenderingLayerMask = 1u << 0;

        /// <summary>玩家本体/护甲/武器所在的 URP Rendering Layer 掩码（Bit 1: Light Layer 1）。</summary>
        public const uint PlayerRenderingLayerMask = 1u << 1;

        private const string PlayerLayerName = "Player";

        [Header("引用")]
        [SerializeField] private Transform _lightRig;
        [SerializeField] private Light _forwardSpotLight;
        [SerializeField] private Light _nearFillSpotLight;
        [SerializeField] private Light _personalFillLight;

        [Header("照明锥参数")]
        [SerializeField, Range(10f, 120f)] private float _coneAngle = 50f;
        [SerializeField, Range(5f, 110f)] private float _forwardInnerSpotAngle = 18f;
        [SerializeField, Range(5f, 110f)] private float _nearInnerSpotAngle = 10f;
        [SerializeField] private Color _coneColor = new Color(1.0f, 0.965f, 0.87f);
        [SerializeField] private Color _personalFillColor = new Color(0.76f, 0.86f, 1.0f);

        [Header("主 50° 聚光灯")]
        [SerializeField] private Vector3 _forwardLocalPosition = new Vector3(0f, 1.95f, -0.20f);
        [SerializeField] private Vector3 _forwardLocalEulerAngles = new Vector3(20f, 0f, 0f);
        [SerializeField, Min(0.5f)] private float _forwardRange = 25f;
        [SerializeField, Min(0f)] private float _forwardIntensity = 128f;
        [SerializeField, Range(0f, 1f)] private float _forwardShadowStrength = 0.85f;
        [SerializeField, Range(0f, 2f)] private float _forwardShadowBias = 0.05f;
        [SerializeField, Range(0f, 3f)] private float _forwardShadowNormalBias = 0.4f;
        [SerializeField, Range(0.1f, 10f)] private float _forwardShadowNearPlane = 0.2f;

        [Header("近脚 50° 衔接补光（URP Rendering Layer 硬件隔离玩家）")]
        [SerializeField] private Vector3 _nearLocalPosition = new Vector3(0f, 1.50f, -0.20f);
        [SerializeField] private Vector3 _nearLocalEulerAngles = new Vector3(35f, 0f, 0f);
        [SerializeField, Min(0.5f)] private float _nearRange = 9.5f;
        [SerializeField, Min(0f)] private float _nearIntensity = 22f;

        [Header("贴身柔和可读性补光（默认关闭，防角色自发光）")]
        [SerializeField] private Vector3 _personalLocalPosition = new Vector3(0f, 1.85f, 0f);
        [SerializeField, Min(0.1f)] private float _personalRange = 3.8f;
        [SerializeField, Min(0f)] private float _personalIntensity = 0f;

        [Header("死亡亮度衰减")]
        [SerializeField, Range(0f, 1f)] private float _deadIntensityFactor = 0.25f;
        [SerializeField, Min(0.1f)] private float _intensityLerpSpeed = 6f;

        private PlayerController _playerController;
        private float _currentIntensityFactor = 1f;

        /// <summary>当前照明锥张角（度）。</summary>
        public float ConeAngle => _coneAngle;

        /// <summary>主前方 50° 阴影聚光灯。</summary>
        public Light ForwardSpotLight => _forwardSpotLight;

        /// <summary>近脚衔接补光聚光灯。</summary>
        public Light NearFillSpotLight => _nearFillSpotLight;

        /// <summary>贴身柔和可读性点光。</summary>
        public Light PersonalFillLight => _personalFillLight;

        /// <summary>灯光容器 Transform。</summary>
        public Transform LightRigTransform => _lightRig;

        /// <summary>当前动态亮度倍率（存活 1.0，死亡平滑降至 0.25）。</summary>
        public float CurrentIntensityFactor => _currentIntensityFactor;

        private void Awake()
        {
            _playerController = GetComponent<PlayerController>();
            EnsureLightRig();
            ApplyPlayerRenderingLayerRecursive();
            _currentIntensityFactor = (_playerController != null && _playerController.IsDead) ? _deadIntensityFactor : 1f;
            ApplyLightSettings();
            SyncRigHorizontalRotation();
        }

        private void OnEnable()
        {
            if (_playerController == null)
            {
                _playerController = GetComponent<PlayerController>();
            }

            EnsureLightRig();
            ApplyPlayerRenderingLayerRecursive();
            _currentIntensityFactor = (_playerController != null && _playerController.IsDead) ? _deadIntensityFactor : 1f;
            ApplyLightSettings();
            SyncRigHorizontalRotation();
        }

        private void OnValidate()
        {
            _coneAngle = Mathf.Clamp(_coneAngle, 10f, 120f);
            _forwardInnerSpotAngle = Mathf.Clamp(_forwardInnerSpotAngle, 5f, _coneAngle);
            _nearInnerSpotAngle = Mathf.Clamp(_nearInnerSpotAngle, 5f, _coneAngle);

            if (_lightRig != null || _forwardSpotLight != null || _nearFillSpotLight != null || _personalFillLight != null)
            {
                ApplyLightSettings();
            }
        }

        private void LateUpdate()
        {
            if (_lightRig == null)
            {
                EnsureLightRig();
            }

            SyncRigHorizontalRotation();

            if (_playerController == null)
            {
                _playerController = GetComponent<PlayerController>();
            }

            float targetFactor = (_playerController != null && _playerController.IsDead) ? _deadIntensityFactor : 1f;
            if (!Mathf.Approximately(_currentIntensityFactor, targetFactor))
            {
                float step = 1f - Mathf.Exp(-_intensityLerpSpeed * Time.unscaledDeltaTime);
                _currentIntensityFactor = Mathf.Lerp(_currentIntensityFactor, targetFactor, step);
                if (Mathf.Abs(_currentIntensityFactor - targetFactor) < 0.001f)
                {
                    _currentIntensityFactor = targetFactor;
                }

                ApplyDynamicIntensity();
            }
        }

        /// <summary>幂等初始化灯光容器、三盏子灯、URP Rendering Layer 隔离并应用参数与朝向。</summary>
        public void EnsureInitialized()
        {
            if (_playerController == null)
            {
                _playerController = GetComponent<PlayerController>();
            }

            EnsureLightRig();
            ApplyPlayerRenderingLayerRecursive();
            _currentIntensityFactor = (_playerController != null && _playerController.IsDead) ? _deadIntensityFactor : 1f;
            ApplyLightSettings();
            SyncRigHorizontalRotation();
        }

        /// <summary>重新将当前序列化参数同步至三盏灯光及玩家渲染层。</summary>
        public void RefreshLightSettings()
        {
            ApplyPlayerRenderingLayerRecursive();
            ApplyLightSettings();
        }

        private void ApplyPlayerRenderingLayerRecursive()
        {
            SetRenderingLayerExcludingUiAndParticles(transform, PlayerRenderingLayerMask);
        }

        private static void SetRenderingLayerExcludingUiAndParticles(Transform node, uint renderingLayerMask)
        {
            if (node == null)
            {
                return;
            }

            // 遇到 UI Canvas、Graphic 或粒子系统子树时停止递归，避免干扰 UI 与特效。
            if (node.GetComponent<Canvas>() != null ||
                node.GetComponent<Graphic>() != null ||
                node.GetComponent<ParticleSystem>() != null)
            {
                return;
            }

            Renderer renderer = node.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.renderingLayerMask = renderingLayerMask;
            }

            int childCount = node.childCount;
            for (int i = 0; i < childCount; i++)
            {
                SetRenderingLayerExcludingUiAndParticles(node.GetChild(i), renderingLayerMask);
            }
        }

        private static void ConfigureWorldOnlyRenderingLayers(Light lightComp)
        {
            if (lightComp == null)
            {
                return;
            }

            UniversalAdditionalLightData uld = lightComp.GetComponent<UniversalAdditionalLightData>();
            if (uld == null)
            {
                uld = lightComp.gameObject.AddComponent<UniversalAdditionalLightData>();
            }

            uld.renderingLayers = (RenderingLayerMask)WorldRenderingLayerMask;
            uld.customShadowLayers = true;
            uld.shadowRenderingLayers = (RenderingLayerMask)WorldRenderingLayerMask;
        }

        private void EnsureLightRig()
        {
            if (_lightRig == null)
            {
                Transform existingRig = transform.Find(LightRigObjectName);
                if (existingRig != null)
                {
                    _lightRig = existingRig;
                }
                else
                {
                    var rigGo = new GameObject(LightRigObjectName);
                    _lightRig = rigGo.transform;
                    _lightRig.SetParent(transform, false);
                    _lightRig.localPosition = Vector3.zero;
                    _lightRig.localRotation = Quaternion.identity;
                    _lightRig.localScale = Vector3.one;
                }
            }

            if (_forwardSpotLight == null)
            {
                _forwardSpotLight = FindOrCreateLight(_lightRig, ForwardSpotLightName);
            }

            if (_nearFillSpotLight == null)
            {
                _nearFillSpotLight = FindOrCreateLight(_lightRig, NearFillSpotLightName);
            }

            if (_personalFillLight == null)
            {
                _personalFillLight = FindOrCreateLight(_lightRig, PersonalFillLightName);
            }
        }

        private static Light FindOrCreateLight(Transform parent, string childName)
        {
            Transform child = parent.Find(childName);
            if (child == null)
            {
                var go = new GameObject(childName);
                child = go.transform;
                child.SetParent(parent, false);
            }

            Light lightComp = child.GetComponent<Light>();
            if (lightComp == null)
            {
                lightComp = child.gameObject.AddComponent<Light>();
            }

            return lightComp;
        }

        private void ApplyLightSettings()
        {
            int playerLayer = LayerMask.NameToLayer(PlayerLayerName);
            int forwardCullingMask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;

            if (_lightRig != null)
            {
                _lightRig.localPosition = Vector3.zero;
                _lightRig.localScale = Vector3.one;
            }

            if (_forwardSpotLight != null)
            {
                Transform t = _forwardSpotLight.transform;
                t.localPosition = _forwardLocalPosition;
                t.localEulerAngles = _forwardLocalEulerAngles;
                t.localScale = Vector3.one;

                _forwardSpotLight.type = LightType.Spot;
                _forwardSpotLight.spotAngle = _coneAngle;
                _forwardSpotLight.innerSpotAngle = Mathf.Clamp(_forwardInnerSpotAngle, 0f, _coneAngle);
                _forwardSpotLight.range = _forwardRange;
                _forwardSpotLight.color = _coneColor;
                _forwardSpotLight.shadows = LightShadows.Soft;
                _forwardSpotLight.shadowStrength = _forwardShadowStrength;
                _forwardSpotLight.shadowBias = _forwardShadowBias;
                _forwardSpotLight.shadowNormalBias = _forwardShadowNormalBias;
                _forwardSpotLight.shadowNearPlane = _forwardShadowNearPlane;
                _forwardSpotLight.cullingMask = forwardCullingMask;
                ConfigureWorldOnlyRenderingLayers(_forwardSpotLight);
            }

            if (_nearFillSpotLight != null)
            {
                Transform t = _nearFillSpotLight.transform;
                t.localPosition = _nearLocalPosition;
                t.localEulerAngles = _nearLocalEulerAngles;
                t.localScale = Vector3.one;

                _nearFillSpotLight.type = LightType.Spot;
                _nearFillSpotLight.spotAngle = _coneAngle;
                _nearFillSpotLight.innerSpotAngle = Mathf.Clamp(_nearInnerSpotAngle, 0f, _coneAngle);
                _nearFillSpotLight.range = _nearRange;
                _nearFillSpotLight.color = _coneColor;
                _nearFillSpotLight.shadows = LightShadows.None;
                _nearFillSpotLight.cullingMask = forwardCullingMask;
                ConfigureWorldOnlyRenderingLayers(_nearFillSpotLight);
            }

            if (_personalFillLight != null)
            {
                Transform t = _personalFillLight.transform;
                t.localPosition = _personalLocalPosition;
                t.localRotation = Quaternion.identity;
                t.localScale = Vector3.one;

                _personalFillLight.type = LightType.Point;
                _personalFillLight.range = _personalRange;
                _personalFillLight.intensity = _personalIntensity;
                _personalFillLight.color = _personalFillColor;
                _personalFillLight.shadows = LightShadows.None;
                _personalFillLight.cullingMask = ~0;
                _personalFillLight.enabled = _personalIntensity > 0.001f;
            }

            ApplyDynamicIntensity();
        }

        private void ApplyDynamicIntensity()
        {
            if (_forwardSpotLight != null)
            {
                _forwardSpotLight.intensity = _forwardIntensity * _currentIntensityFactor;
            }

            if (_nearFillSpotLight != null)
            {
                _nearFillSpotLight.intensity = _nearIntensity * _currentIntensityFactor;
            }
        }

        private void SyncRigHorizontalRotation()
        {
            if (_lightRig == null)
            {
                return;
            }

            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.0001f)
            {
                flatForward = Vector3.forward;
            }
            else
            {
                flatForward.Normalize();
            }

            _lightRig.position = transform.position;
            _lightRig.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
        }
    }
}
