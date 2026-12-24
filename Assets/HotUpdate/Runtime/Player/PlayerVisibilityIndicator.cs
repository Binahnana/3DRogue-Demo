using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家可读性增强指示器：
    /// 1. 自动将玩家本体与非 UI/非粒子视觉子节点归入 Player 层以触发 URP 遮挡透视轮廓；
    /// 2. 在独立世界根容器中绘制顶层脚底定位环、朝向箭头与冲刺扩散残环（绝不污染玩家子节点 Renderer）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerVisibilityIndicator : MonoBehaviour
    {
        private const string PlayerLayerName = "Player";
        private const string OverlayShaderName = "Game/URP/TacticalOverlay";
        private const int RingSegments = 36;
        private const float OuterRingRadius = 0.68f;
        private const float OuterRingInnerRatio = 0.84f;
        private const float InnerDiscRadius = 0.52f;
        private const float GroundOffsetY = 0.025f;
        private const float ArrowDistance = 0.86f;
        private const float DashPulseDuration = 0.26f;

        private const int OverlayBaseQueue = 3150;
        private const int OverlayAccentQueue = 3155;

        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        private static readonly int ZTestPropertyId = Shader.PropertyToID("_ZTest");

        private static readonly Color ReadyRingColor = new Color(0.55f, 0.98f, 1.0f, 0.74f);
        private static readonly Color CoolingRingColor = new Color(0.22f, 0.72f, 0.85f, 0.46f);
        private static readonly Color DashingRingColor = new Color(0.92f, 1.0f, 1.0f, 0.98f);
        private static readonly Color InnerDiscColor = new Color(0.25f, 0.88f, 1.0f, 0.07f);
        private static readonly Color ArrowReadyColor = new Color(0.75f, 1.0f, 1.0f, 0.94f);
        private static readonly Color ArrowCoolingColor = new Color(0.32f, 0.78f, 0.92f, 0.56f);
        private static readonly Color DashPulseColor = new Color(0.86f, 0.99f, 1.0f, 0.95f);

        private static Mesh s_ringMesh;
        private static Mesh s_discMesh;
        private static Mesh s_arrowMesh;
        private static Material s_overlayBaseMaterial;
        private static Material s_overlayAccentMaterial;
        private static bool s_baseUsesBaseColor;
        private static bool s_baseUsesColor;

        private PlayerController _playerController;
        private bool _subscribedDash;
        private int _appliedPlayerLayer = -1;

        private GameObject _visualRoot;
        private Transform _outerRingTransform;
        private MeshRenderer _outerRingRenderer;
        private MaterialPropertyBlock _outerRingBlock;

        private Transform _innerDiscTransform;
        private MeshRenderer _innerDiscRenderer;
        private MaterialPropertyBlock _innerDiscBlock;

        private Transform _arrowTransform;
        private MeshRenderer _arrowRenderer;
        private MaterialPropertyBlock _arrowBlock;

        private Transform _dashPulseTransform;
        private MeshRenderer _dashPulseRenderer;
        private MaterialPropertyBlock _dashPulseBlock;

        private bool _dashPulsePlaying;
        private float _dashPulseElapsed;
        private Vector3 _dashPulseOrigin;
        private float _lastDashReadyFactor = -1f;
        private bool _lastWasDashing;

        /// <summary>指示器当前是否可见。</summary>
        public bool IsVisible => _visualRoot != null && _visualRoot.activeSelf;

        /// <summary>独立世界容器对象。</summary>
        public GameObject VisualRoot => _visualRoot;

        /// <summary>顶层脚底定位环使用的材质渲染队列。</summary>
        public int OverlayRenderQueue => s_overlayBaseMaterial != null ? s_overlayBaseMaterial.renderQueue : -1;

        /// <summary>实际应用到玩家视觉层级上的 Layer 索引（未配置 Player 层时为 -1）。</summary>
        public int AppliedPlayerLayer => _appliedPlayerLayer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_overlayBaseMaterial != null)
            {
                Destroy(s_overlayBaseMaterial);
                s_overlayBaseMaterial = null;
            }

            if (s_overlayAccentMaterial != null)
            {
                Destroy(s_overlayAccentMaterial);
                s_overlayAccentMaterial = null;
            }

            s_ringMesh = null;
            s_discMesh = null;
            s_arrowMesh = null;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            SubscribeDash();
            SyncVisibilityAndTransform(forceColor: true);
        }

        private void OnDisable()
        {
            UnsubscribeDash();
            if (_visualRoot != null && _visualRoot.activeSelf)
            {
                _visualRoot.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            UnsubscribeDash();
            if (_visualRoot != null)
            {
                Destroy(_visualRoot);
                _visualRoot = null;
            }
        }

        private void LateUpdate()
        {
            SyncVisibilityAndTransform(forceColor: false);
            UpdateDashPulse(Time.deltaTime);
        }

        /// <summary>幂等初始化层级、独立世界容器与共享资源。</summary>
        public void EnsureInitialized()
        {
            if (_playerController == null)
            {
                _playerController = GetComponent<PlayerController>();
            }

            ApplyPlayerLayerRecursive();
            EnsureSharedAssets();
            EnsureVisualContainer();
            SubscribeDash();
        }

        private void ApplyPlayerLayerRecursive()
        {
            int layer = LayerMask.NameToLayer(PlayerLayerName);
            if (layer < 0)
            {
                _appliedPlayerLayer = -1;
                return;
            }

            _appliedPlayerLayer = layer;
            SetLayerExcludingUiAndParticles(transform, layer);
        }

        private static void SetLayerExcludingUiAndParticles(Transform node, int layer)
        {
            if (node == null)
            {
                return;
            }

            // 遇到 UI Canvas 或粒子系统子树时停止递归，避免干扰 UI 射线或特效剔除。
            if (node.GetComponent<Canvas>() != null ||
                node.GetComponent<Graphic>() != null ||
                node.GetComponent<ParticleSystem>() != null)
            {
                return;
            }

            node.gameObject.layer = layer;
            int childCount = node.childCount;
            for (int i = 0; i < childCount; i++)
            {
                SetLayerExcludingUiAndParticles(node.GetChild(i), layer);
            }
        }

        private void EnsureVisualContainer()
        {
            if (_visualRoot != null)
            {
                return;
            }

            _visualRoot = new GameObject($"PlayerVisibilityVisual_{gameObject.name}");
            _visualRoot.transform.SetParent(null, false);

            CreatePart("FootOuterRing", s_ringMesh, s_overlayBaseMaterial, out _outerRingTransform, out _outerRingRenderer, out _outerRingBlock);
            CreatePart("FootInnerDisc", s_discMesh, s_overlayBaseMaterial, out _innerDiscTransform, out _innerDiscRenderer, out _innerDiscBlock);
            CreatePart("AimArrow", s_arrowMesh, s_overlayAccentMaterial, out _arrowTransform, out _arrowRenderer, out _arrowBlock);
            CreatePart("DashPulseRing", s_ringMesh, s_overlayAccentMaterial, out _dashPulseTransform, out _dashPulseRenderer, out _dashPulseBlock);

            _outerRingTransform.localScale = new Vector3(OuterRingRadius, 1f, OuterRingRadius);
            _innerDiscTransform.localScale = new Vector3(InnerDiscRadius, 1f, InnerDiscRadius);
            _dashPulseTransform.gameObject.SetActive(false);

            ApplyColor(_innerDiscRenderer, _innerDiscBlock, InnerDiscColor);
            _lastDashReadyFactor = -1f;
        }

        private void CreatePart(
            string partName,
            Mesh mesh,
            Material material,
            out Transform partTransform,
            out MeshRenderer partRenderer,
            out MaterialPropertyBlock propertyBlock)
        {
            var go = new GameObject(partName);
            partTransform = go.transform;
            partTransform.SetParent(_visualRoot.transform, false);

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            partRenderer = go.AddComponent<MeshRenderer>();
            partRenderer.sharedMaterial = material;
            partRenderer.shadowCastingMode = ShadowCastingMode.Off;
            partRenderer.receiveShadows = false;
            partRenderer.lightProbeUsage = LightProbeUsage.Off;
            partRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            partRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

            propertyBlock = new MaterialPropertyBlock();
        }

        private void SubscribeDash()
        {
            if (_playerController == null || _subscribedDash)
            {
                return;
            }

            _playerController.OnDashed += HandlePlayerDashed;
            _subscribedDash = true;
        }

        private void UnsubscribeDash()
        {
            if (_playerController != null && _subscribedDash)
            {
                _playerController.OnDashed -= HandlePlayerDashed;
            }

            _subscribedDash = false;
        }

        private void HandlePlayerDashed(Vector3 dashDirection)
        {
            if (_dashPulseTransform == null)
            {
                return;
            }

            _dashPulseOrigin = transform.position;
            _dashPulseElapsed = 0f;
            _dashPulsePlaying = true;
            _dashPulseTransform.gameObject.SetActive(true);
            _dashPulseTransform.SetPositionAndRotation(
                new Vector3(_dashPulseOrigin.x, _dashPulseOrigin.y + GroundOffsetY + 0.015f, _dashPulseOrigin.z),
                Quaternion.identity);
            _dashPulseTransform.localScale = new Vector3(OuterRingRadius * 1.15f, 1f, OuterRingRadius * 1.15f);
            ApplyColor(_dashPulseRenderer, _dashPulseBlock, DashPulseColor);
        }

        private void SyncVisibilityAndTransform(bool forceColor)
        {
            if (_visualRoot == null)
            {
                return;
            }

            bool shouldShow = isActiveAndEnabled && (_playerController == null || !_playerController.IsDead);
            if (_visualRoot.activeSelf != shouldShow)
            {
                _visualRoot.SetActive(shouldShow);
            }

            if (!shouldShow)
            {
                _dashPulsePlaying = false;
                if (_dashPulseTransform != null && _dashPulseTransform.gameObject.activeSelf)
                {
                    _dashPulseTransform.gameObject.SetActive(false);
                }

                return;
            }

            Vector3 pos = transform.position;
            Vector3 ringPos = new Vector3(pos.x, pos.y + GroundOffsetY, pos.z);
            _outerRingTransform.SetPositionAndRotation(ringPos, Quaternion.identity);
            _innerDiscTransform.SetPositionAndRotation(new Vector3(pos.x, pos.y + GroundOffsetY - 0.005f, pos.z), Quaternion.identity);

            Vector3 aimDir = _playerController != null ? _playerController.AimDirectionXZ : transform.forward;
            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 0.0001f)
            {
                aimDir = Vector3.forward;
            }
            else
            {
                aimDir.Normalize();
            }

            Vector3 arrowPos = ringPos + aimDir * ArrowDistance;
            arrowPos.y = pos.y + GroundOffsetY + 0.01f;
            _arrowTransform.SetPositionAndRotation(arrowPos, Quaternion.LookRotation(aimDir, Vector3.up));

            bool isDashing = _playerController != null && _playerController.IsDashing;
            float readyFactor = _playerController != null ? _playerController.DashReadyNormalized : 1f;
            if (forceColor || isDashing != _lastWasDashing || Mathf.Abs(readyFactor - _lastDashReadyFactor) > 0.02f)
            {
                _lastWasDashing = isDashing;
                _lastDashReadyFactor = readyFactor;

                bool isReady = readyFactor >= 0.999f;
                Color ringCol = isDashing
                    ? DashingRingColor
                    : (isReady ? ReadyRingColor : Color.Lerp(CoolingRingColor, ReadyRingColor, readyFactor * 0.45f));
                Color arrowCol = isDashing || isReady ? ArrowReadyColor : ArrowCoolingColor;

                ApplyColor(_outerRingRenderer, _outerRingBlock, ringCol);
                ApplyColor(_arrowRenderer, _arrowBlock, arrowCol);
            }
        }

        private void UpdateDashPulse(float dt)
        {
            if (!_dashPulsePlaying || _dashPulseTransform == null || dt <= 0f)
            {
                return;
            }

            _dashPulseElapsed += dt;
            float t = Mathf.Clamp01(_dashPulseElapsed / DashPulseDuration);
            float radius = Mathf.Lerp(OuterRingRadius * 1.1f, OuterRingRadius * 2.55f, t);

            _dashPulseTransform.position = new Vector3(_dashPulseOrigin.x, _dashPulseOrigin.y + GroundOffsetY + 0.015f, _dashPulseOrigin.z);
            _dashPulseTransform.localScale = new Vector3(radius, 1f, radius);

            Color c = DashPulseColor;
            c.a = DashPulseColor.a * (1f - t);
            ApplyColor(_dashPulseRenderer, _dashPulseBlock, c);

            if (t >= 1f)
            {
                _dashPulsePlaying = false;
                _dashPulseTransform.gameObject.SetActive(false);
            }
        }

        private static void ApplyColor(MeshRenderer renderer, MaterialPropertyBlock block, Color color)
        {
            if (renderer == null || block == null)
            {
                return;
            }

            if (s_baseUsesBaseColor)
            {
                block.SetColor(BaseColorPropertyId, color);
            }

            if (s_baseUsesColor)
            {
                block.SetColor(ColorPropertyId, color);
            }

            renderer.SetPropertyBlock(block);
        }

        private static void EnsureSharedAssets()
        {
            if (s_ringMesh == null)
            {
                s_ringMesh = BuildRingMesh(RingSegments, OuterRingInnerRatio);
            }

            if (s_discMesh == null)
            {
                s_discMesh = BuildDiscMesh(RingSegments);
            }

            if (s_arrowMesh == null)
            {
                s_arrowMesh = BuildArrowMesh();
            }

            if (s_overlayBaseMaterial == null)
            {
                s_overlayBaseMaterial = CreateOverlayMaterial("Mat_PlayerVisibility_Base", OverlayBaseQueue);
                s_baseUsesBaseColor = s_overlayBaseMaterial.HasProperty(BaseColorPropertyId);
                s_baseUsesColor = s_overlayBaseMaterial.HasProperty(ColorPropertyId);
            }

            if (s_overlayAccentMaterial == null)
            {
                s_overlayAccentMaterial = CreateOverlayMaterial("Mat_PlayerVisibility_Accent", OverlayAccentQueue);
            }
        }

        private static Material CreateOverlayMaterial(string matName, int renderQueue)
        {
            Shader shader = Shader.Find(OverlayShaderName);
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };

            if (mat.HasProperty(ZTestPropertyId))
            {
                mat.SetFloat(ZTestPropertyId, (float)CompareFunction.LessEqual);
            }

            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
            }

            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetFloat("_ZWrite", 0f);
            }

            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            }

            if (mat.HasProperty("_DstBlend"))
            {
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_Cull"))
            {
                mat.SetFloat("_Cull", (float)CullMode.Off);
            }

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = renderQueue;
            return mat;
        }

        private static Mesh BuildRingMesh(int segments, float innerRatio)
        {
            var mesh = new Mesh
            {
                name = "PlayerVisibility_RingMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            var vertices = new Vector3[segments * 2];
            var normals = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            float step = (Mathf.PI * 2f) / segments;

            for (int i = 0; i < segments; i++)
            {
                float angle = step * i;
                float s = Mathf.Sin(angle);
                float c = Mathf.Cos(angle);

                int outerIdx = i * 2;
                int innerIdx = outerIdx + 1;
                vertices[outerIdx] = new Vector3(s, 0f, c);
                vertices[innerIdx] = new Vector3(s * innerRatio, 0f, c * innerRatio);
                normals[outerIdx] = Vector3.up;
                normals[innerIdx] = Vector3.up;

                int nextOuter = ((i + 1) % segments) * 2;
                int nextInner = nextOuter + 1;
                int triIdx = i * 6;
                triangles[triIdx] = innerIdx;
                triangles[triIdx + 1] = outerIdx;
                triangles[triIdx + 2] = nextOuter;
                triangles[triIdx + 3] = innerIdx;
                triangles[triIdx + 4] = nextOuter;
                triangles[triIdx + 5] = nextInner;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildDiscMesh(int segments)
        {
            var mesh = new Mesh
            {
                name = "PlayerVisibility_DiscMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            var vertices = new Vector3[segments + 1];
            var normals = new Vector3[segments + 1];
            var triangles = new int[segments * 3];
            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;

            float step = (Mathf.PI * 2f) / segments;
            for (int i = 0; i < segments; i++)
            {
                float angle = step * i;
                vertices[i + 1] = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                normals[i + 1] = Vector3.up;

                int next = (i + 1) % segments;
                int triIdx = i * 3;
                triangles[triIdx] = 0;
                triangles[triIdx + 1] = i + 1;
                triangles[triIdx + 2] = next + 1;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildArrowMesh()
        {
            var mesh = new Mesh
            {
                name = "PlayerVisibility_ArrowMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0.24f),
                new Vector3(-0.18f, 0f, -0.10f),
                new Vector3(0.18f, 0f, -0.10f)
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
