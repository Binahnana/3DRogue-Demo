using UnityEngine;
using UnityEngine.Rendering;

namespace Game.HotUpdate
{
    /// <summary>
    /// 零外部资源依赖的程序化 HDR 枪口焰视觉组件：
    /// 使用 4 张交叉双面星芒网格 + 64×64 程序化加法贴图（Blend One One）与 MaterialPropertyBlock 驱动，
    /// 挂载在独立世界根级容器（Default 层），免疫手机端附加光限额挤占与玩家 Rendering Layer 隔离。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MuzzleFlashVisual : MonoBehaviour
    {
        private const string RuntimeObjectName = "MuzzleFlashVisual_Runtime";
        private const int TextureSize = 64;
        private const int FlashRenderQueue = 3020;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static readonly Color PeakHdrColor = new Color(3.0f, 1.95f, 0.78f, 1f);

        private static Mesh s_sharedFlashMesh;
        private static Texture2D s_sharedFlashTexture;
        private static Material s_sharedFlashMaterial;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private MaterialPropertyBlock _propertyBlock;

        private Transform _anchor;
        private Vector3 _fireDirection = Vector3.forward;
        private float _rollAngle;
        private float _widthScale = 1f;
        private float _lengthScale = 1f;
        private float _duration = 0.065f;
        private float _elapsed;
        private bool _isPlaying;

        /// <summary>共享程序化枪口焰网格。</summary>
        public static Mesh SharedFlashMesh => s_sharedFlashMesh;

        /// <summary>共享程序化枪口焰加法材质。</summary>
        public static Material SharedFlashMaterial => s_sharedFlashMaterial;

        /// <summary>共享程序化枪口焰星芒贴图。</summary>
        public static Texture2D SharedFlashTexture => s_sharedFlashTexture;

        /// <summary>枪口焰当前是否正在播放。</summary>
        public bool IsPlaying => _isPlaying;

        /// <summary>枪口焰网格渲染器引用。</summary>
        public MeshRenderer FlashRenderer => _meshRenderer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticAssets()
        {
            if (s_sharedFlashMaterial != null)
            {
                DestroyObjectSafe(s_sharedFlashMaterial);
                s_sharedFlashMaterial = null;
            }

            if (s_sharedFlashTexture != null)
            {
                DestroyObjectSafe(s_sharedFlashTexture);
                s_sharedFlashTexture = null;
            }

            s_sharedFlashMesh = null;
        }

        /// <summary>
        /// 在世界根级创建独立的程序化枪口焰实例（不挂在玩家子树下）。
        /// </summary>
        public static MuzzleFlashVisual Create(Transform initialAnchor = null)
        {
            EnsureSharedAssets();

            var go = new GameObject(RuntimeObjectName)
            {
                layer = 0
            };

            if (initialAnchor != null)
            {
                go.transform.position = initialAnchor.position;
            }

            var visual = go.AddComponent<MuzzleFlashVisual>();
            visual.InitializeComponents(initialAnchor);
            go.SetActive(false);
            return visual;
        }

        private void InitializeComponents(Transform initialAnchor)
        {
            _anchor = initialAnchor;
            _propertyBlock = new MaterialPropertyBlock();

            _meshFilter = gameObject.AddComponent<MeshFilter>();
            _meshFilter.sharedMesh = s_sharedFlashMesh;

            _meshRenderer = gameObject.AddComponent<MeshRenderer>();
            _meshRenderer.sharedMaterial = s_sharedFlashMaterial;
            _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>
        /// 触发一次枪口焰闪光动画。
        /// </summary>
        public void Play(Transform anchor, Vector3 fireDirection, float duration = 0.065f)
        {
            EnsureSharedAssets();

            if (_meshFilter != null && _meshFilter.sharedMesh != s_sharedFlashMesh)
            {
                _meshFilter.sharedMesh = s_sharedFlashMesh;
            }

            if (_meshRenderer != null && _meshRenderer.sharedMaterial != s_sharedFlashMaterial)
            {
                _meshRenderer.sharedMaterial = s_sharedFlashMaterial;
            }

            if (_propertyBlock == null)
            {
                _propertyBlock = new MaterialPropertyBlock();
            }

            _anchor = anchor;

            Vector3 flatDir = new Vector3(fireDirection.x, 0f, fireDirection.z);
            if (flatDir.sqrMagnitude < 0.0001f && anchor != null)
            {
                flatDir = new Vector3(anchor.forward.x, 0f, anchor.forward.z);
            }

            _fireDirection = flatDir.sqrMagnitude >= 0.0001f ? flatDir.normalized : Vector3.forward;
            _rollAngle = Random.Range(-22f, 22f);
            _widthScale = Random.Range(0.90f, 1.16f);
            _lengthScale = Random.Range(0.90f, 1.24f);
            _duration = Mathf.Max(0.03f, duration);
            _elapsed = 0f;
            _isPlaying = true;

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            ApplyTransformAndVisual(0.80f, 1.0f);
        }

        /// <summary>
        /// 立即停止并隐藏枪口焰。
        /// </summary>
        public void StopImmediate()
        {
            _isPlaying = false;
            _elapsed = 0f;

            if (this == null)
            {
                return;
            }

            GameObject go = gameObject;
            if (go != null && go.activeSelf)
            {
                go.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            if (!_isPlaying)
            {
                return;
            }

            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                StopImmediate();
                return;
            }

            float t = Mathf.Clamp01(_elapsed / _duration);
            float scalePhase;
            float intensity;
            if (t < 0.25f)
            {
                scalePhase = Mathf.Lerp(0.80f, 1.12f, t / 0.25f);
                intensity = 1.0f;
            }
            else
            {
                float k = (t - 0.25f) / 0.75f;
                scalePhase = Mathf.Lerp(1.12f, 0.35f, k);
                intensity = (1f - k) * (1f - k);
            }

            ApplyTransformAndVisual(scalePhase, intensity);
        }

        private void ApplyTransformAndVisual(float scalePhase, float intensity)
        {
            if (_anchor != null)
            {
                transform.position = _anchor.position + _fireDirection * 0.03f;
                transform.rotation = Quaternion.LookRotation(_fireDirection, Vector3.up) * Quaternion.Euler(0f, 0f, _rollAngle);
            }

            float xyScale = scalePhase * _widthScale;
            float zScale = scalePhase * _lengthScale;
            transform.localScale = new Vector3(xyScale, xyScale, zScale);

            if (_meshRenderer != null)
            {
                if (_propertyBlock == null)
                {
                    _propertyBlock = new MaterialPropertyBlock();
                }

                Color hdrColor = new Color(
                    PeakHdrColor.r * intensity,
                    PeakHdrColor.g * intensity,
                    PeakHdrColor.b * intensity,
                    1f);

                _propertyBlock.SetColor(BaseColorId, hdrColor);
                _propertyBlock.SetColor(ColorId, hdrColor);
                _meshRenderer.SetPropertyBlock(_propertyBlock);
            }
        }

        private static void EnsureSharedAssets()
        {
            if (s_sharedFlashMesh == null)
            {
                s_sharedFlashMesh = CreateFlashMesh();
            }

            if (s_sharedFlashTexture == null)
            {
                s_sharedFlashTexture = CreateFlashTexture();
            }

            if (s_sharedFlashMaterial == null)
            {
                s_sharedFlashMaterial = CreateFlashMaterial();
            }
        }

        private static Mesh CreateFlashMesh()
        {
            var vertices = new Vector3[16];
            var normals = new Vector3[16];
            var uvs = new Vector2[16];
            var triangles = new int[24];

            // 1. 主水平星芒片（XZ 平面，俯视角最清晰）
            WriteQuad(vertices, normals, uvs, triangles, 0, halfWidth: 0.28f, zMin: -0.03f, zMax: 0.62f, yOffset: 0f, rollDegrees: 0f);
            // 2. 斜交火焰片 A（绕 Z 轴 +55°）
            WriteQuad(vertices, normals, uvs, triangles, 1, halfWidth: 0.24f, zMin: -0.03f, zMax: 0.56f, yOffset: 0f, rollDegrees: 55f);
            // 3. 斜交火焰片 B（绕 Z 轴 -55°）
            WriteQuad(vertices, normals, uvs, triangles, 2, halfWidth: 0.24f, zMin: -0.03f, zMax: 0.56f, yOffset: 0f, rollDegrees: -55f);
            // 4. 枪口根部水平爆心片（微抬 +0.005 避免共面 Z-fighting）
            WriteQuad(vertices, normals, uvs, triangles, 3, halfWidth: 0.22f, zMin: -0.06f, zMax: 0.30f, yOffset: 0.005f, rollDegrees: 0f);

            var mesh = new Mesh
            {
                name = "MuzzleFlash_SharedMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void WriteQuad(
            Vector3[] vertices,
            Vector3[] normals,
            Vector2[] uvs,
            int[] triangles,
            int quadIndex,
            float halfWidth,
            float zMin,
            float zMax,
            float yOffset,
            float rollDegrees)
        {
            Quaternion rot = Quaternion.Euler(0f, 0f, rollDegrees);
            int vBase = quadIndex * 4;
            int tBase = quadIndex * 6;

            vertices[vBase + 0] = rot * new Vector3(-halfWidth, yOffset, zMin);
            vertices[vBase + 1] = rot * new Vector3(halfWidth, yOffset, zMin);
            vertices[vBase + 2] = rot * new Vector3(halfWidth, yOffset, zMax);
            vertices[vBase + 3] = rot * new Vector3(-halfWidth, yOffset, zMax);

            Vector3 normal = rot * Vector3.up;
            normals[vBase + 0] = normal;
            normals[vBase + 1] = normal;
            normals[vBase + 2] = normal;
            normals[vBase + 3] = normal;

            uvs[vBase + 0] = new Vector2(0f, 0f);
            uvs[vBase + 1] = new Vector2(1f, 0f);
            uvs[vBase + 2] = new Vector2(1f, 1f);
            uvs[vBase + 3] = new Vector2(0f, 1f);

            triangles[tBase + 0] = vBase + 0;
            triangles[tBase + 1] = vBase + 3;
            triangles[tBase + 2] = vBase + 2;
            triangles[tBase + 3] = vBase + 0;
            triangles[tBase + 4] = vBase + 2;
            triangles[tBase + 5] = vBase + 1;
        }

        private static Texture2D CreateFlashTexture()
        {
            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, mipChain: false)
            {
                name = "MuzzleFlash_SharedTex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[TextureSize * TextureSize];
            Color outerRed = new Color(0.95f, 0.24f, 0.04f, 1f);
            Color midOrange = new Color(1.0f, 0.56f, 0.14f, 1f);
            Color innerWhiteYellow = new Color(1.0f, 0.96f, 0.85f, 1f);

            for (int y = 0; y < TextureSize; y++)
            {
                float v = (y + 0.5f) / TextureSize;
                for (int x = 0; x < TextureSize; x++)
                {
                    int distEdge = Mathf.Min(Mathf.Min(x, TextureSize - 1 - x), Mathf.Min(y, TextureSize - 1 - y));
                    float edgeMask;
                    if (distEdge < 2)
                    {
                        edgeMask = 0f;
                    }
                    else if (distEdge == 2)
                    {
                        edgeMask = 0.5f;
                    }
                    else if (distEdge == 3)
                    {
                        edgeMask = 0.85f;
                    }
                    else
                    {
                        edgeMask = 1f;
                    }

                    if (edgeMask <= 0f)
                    {
                        pixels[y * TextureSize + x] = new Color(0f, 0f, 0f, 0f);
                        continue;
                    }

                    float u = (x + 0.5f) / TextureSize;
                    float dx = u - 0.5f;
                    float absX = Mathf.Abs(dx);

                    // 前喷主火舌：v ∈ [0.06, 0.96]，根部饱满、向前平滑尖锐收束并带轻度锯齿轮廓
                    float tongue = 0f;
                    if (v >= 0.06f && v <= 0.96f)
                    {
                        float t = (v - 0.06f) / 0.90f;
                        float rootRamp = Mathf.SmoothStep(0f, 1f, t / 0.14f);
                        float tipTaper = Mathf.Pow(Mathf.Max(0f, 1f - t), 1.45f);
                        float jag = 1f + 0.18f * Mathf.Sin(v * 34f) + 0.10f * Mathf.Cos(v * 61f + 0.8f);
                        float halfW = (0.030f + 0.195f * rootRamp * tipTaper) * jag;

                        float lateral = 1f - Mathf.SmoothStep(0f, 1f, absX / Mathf.Max(0.001f, halfW));
                        float axial = Mathf.SmoothStep(0.06f, 0.12f, v) * Mathf.Pow(Mathf.Clamp01((0.96f - v) / 0.90f), 0.68f);
                        float centerSpike = (1f - Mathf.SmoothStep(0f, 1f, absX / Mathf.Max(0.001f, 0.045f * (1f - t * 0.72f)))) * axial;
                        tongue = Mathf.Clamp01(lateral * axial * 0.92f + centerSpike * 0.55f);
                    }

                    // 两侧对称泄气羽片：v ∈ [0.10, 0.34]，向 u -> 0.06 / 0.94 伸出两条短尖火焰星芒
                    float sidePlume = 0f;
                    if (v >= 0.10f && v <= 0.34f && absX <= 0.44f)
                    {
                        float sideT = Mathf.Clamp01((absX - 0.04f) / 0.40f);
                        float vCenter = 0.20f + Mathf.Max(0f, absX - 0.06f) * 0.16f;
                        float sideJag = 1f + 0.15f * Mathf.Sin(absX * 48f);
                        float sideHalfH = (0.010f + 0.056f * Mathf.Pow(1f - sideT, 1.30f)) * sideJag;

                        float vert = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(v - vCenter) / Mathf.Max(0.001f, sideHalfH));
                        float horiz = Mathf.Pow(1f - sideT, 0.65f);
                        float vWindow = Mathf.SmoothStep(0.10f, 0.14f, v) * Mathf.SmoothStep(0.34f, 0.28f, v);
                        sidePlume = Mathf.Clamp01(vert * horiz * vWindow * 0.95f);
                    }

                    // 枪口白炽核心：(0.5, 0.17) 径向高亮白黄中心与柔和外晕
                    float dCoreX = dx / 0.135f;
                    float dCoreY = (v - 0.17f) / 0.125f;
                    float dCore = Mathf.Sqrt(dCoreX * dCoreX + dCoreY * dCoreY);
                    float coreGlow = Mathf.Pow(Mathf.Clamp01(1f - dCore), 1.9f);

                    float dHaloX = dx / 0.25f;
                    float dHaloY = (v - 0.21f) / 0.22f;
                    float dHalo = Mathf.Sqrt(dHaloX * dHaloX + dHaloY * dHaloY);
                    float halo = Mathf.Pow(Mathf.Clamp01(1f - dHalo), 2.3f) * 0.42f;

                    float energy = Mathf.Clamp01(Mathf.Max(tongue, sidePlume) + halo + coreGlow * 0.85f) * edgeMask;
                    if (energy <= 0.001f)
                    {
                        pixels[y * TextureSize + x] = new Color(0f, 0f, 0f, 0f);
                        continue;
                    }

                    // 外焰炽红 -> 中段金橙 -> 中心白黄
                    Color flameColor;
                    if (energy < 0.45f)
                    {
                        flameColor = Color.Lerp(outerRed, midOrange, energy / 0.45f);
                    }
                    else
                    {
                        flameColor = Color.Lerp(midOrange, innerWhiteYellow, (energy - 0.45f) / 0.55f);
                    }

                    float coreBoost = coreGlow * 0.45f * edgeMask;
                    float r = Mathf.Clamp01(flameColor.r * energy + innerWhiteYellow.r * coreBoost);
                    float g = Mathf.Clamp01(flameColor.g * energy + innerWhiteYellow.g * coreBoost);
                    float b = Mathf.Clamp01(flameColor.b * energy + innerWhiteYellow.b * coreBoost);
                    pixels[y * TextureSize + x] = new Color(r, g, b, energy);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Material CreateFlashMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader)
            {
                name = "MuzzleFlash_SharedAdditiveMat",
                hideFlags = HideFlags.HideAndDontSave
            };

            if (mat.HasProperty(BaseMapId))
            {
                mat.SetTexture(BaseMapId, s_sharedFlashTexture);
            }

            if (mat.HasProperty(MainTexId))
            {
                mat.SetTexture(MainTexId, s_sharedFlashTexture);
            }

            if (mat.HasProperty(BaseColorId))
            {
                mat.SetColor(BaseColorId, Color.white);
            }

            if (mat.HasProperty(ColorId))
            {
                mat.SetColor(ColorId, Color.white);
            }

            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
            }

            if (mat.HasProperty("_Blend"))
            {
                mat.SetFloat("_Blend", 2f);
            }

            if (mat.HasProperty("_AlphaClip"))
            {
                mat.SetFloat("_AlphaClip", 0f);
            }

            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            }

            if (mat.HasProperty("_DstBlend"))
            {
                mat.SetFloat("_DstBlend", (float)BlendMode.One);
            }

            if (mat.HasProperty("_SrcBlendAlpha"))
            {
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            }

            if (mat.HasProperty("_DstBlendAlpha"))
            {
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            }

            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetFloat("_ZWrite", 0f);
            }

            if (mat.HasProperty("_Cull"))
            {
                mat.SetFloat("_Cull", (float)CullMode.Off);
            }

            mat.renderQueue = FlashRenderQueue;
            return mat;
        }

        private static void DestroyObjectSafe(Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}
