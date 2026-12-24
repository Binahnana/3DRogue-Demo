using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.HotUpdate
{
    /// <summary>
    /// Boss 地面预警、冲击波扩散环与狂暴能量弹的运行时零资源可视化与对象池组件。
    /// 必须挂载在独立的场景根级物体上，绝不作为 Boss 预制体子节点（避免污染 Boss 渲染器计数）。
    /// </summary>
    public sealed class BossTelegraphVisual : MonoBehaviour
    {
        private const int CircleSegments = 32;
        private const float RingInnerRatio = 0.84f;
        private const float GroundBaseOffsetY = 0.06f;
        private const float GroundFillOffsetY = 0.075f;
        private const float OverlayBorderOffsetY = 0.085f;
        private const float OverlayFrontOffsetY = 0.095f;
        private const float LaneBorderThickness = 0.14f;
        private const float FrontLineThickness = 0.24f;
        private const int ShockwavePoolSize = 3;
        private const string TacticalOverlayShaderName = "Game/URP/TacticalOverlay";
        private const int GroundRenderQueue = 3050;
        private const int OverlayRenderQueue = 3100;
        private const int OrbRenderQueue = 3120;

        private const float OrbDiameter = 0.42f;
        private const float OrbPlayerHitRadius = 0.75f;
        private const float OrbObstacleCastRadius = 0.20f;

        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        private static readonly int ZTestPropertyId = Shader.PropertyToID("_ZTest");

        private static readonly Color ChargeLaneBgColor = new Color(0.55f, 0.06f, 0.06f, 0.34f);
        private static readonly Color ChargeLaneFillColor = new Color(1.00f, 0.16f, 0.12f, 0.58f);
        private static readonly Color ChargeLaneBorderOverlayColor = new Color(1.00f, 0.28f, 0.14f, 0.88f);
        private static readonly Color ChargeLaneFillOverlayColor = new Color(1.00f, 0.22f, 0.12f, 0.15f);
        private static readonly Color ChargeLaneFrontLineOverlayColor = new Color(1.00f, 0.62f, 0.18f, 0.90f);
        private static readonly Color SlamBorderColor = new Color(1.00f, 0.18f, 0.12f, 0.82f);
        private static readonly Color SlamFillColor = new Color(0.88f, 0.08f, 0.08f, 0.40f);
        private static readonly Color SlamBorderOverlayColor = new Color(1.00f, 0.24f, 0.14f, 0.88f);
        private static readonly Color SlamFillRingOverlayColor = new Color(1.00f, 0.58f, 0.16f, 0.88f);
        private static readonly Color SlamFillDiscOverlayColor = new Color(1.00f, 0.16f, 0.12f, 0.16f);
        private static readonly Color ShockwaveBurstColor = new Color(1.00f, 0.34f, 0.14f, 0.92f);
        private static readonly Color OrbCoreColor = new Color(1.00f, 0.18f, 0.12f, 0.96f);

        private static Mesh s_laneMesh;
        private static Mesh s_discMesh;
        private static Mesh s_ringMesh;
        private static Mesh s_thinRingMesh;
        private static Mesh s_orbMesh;
        private static Material s_groundMaterial;
        private static Material s_overlayMaterial;
        private static Material s_orbMaterial;
        private static bool s_materialUsesBaseColor;
        private static bool s_materialUsesColor;

        private static Transform s_orbPoolContainer;
        private static readonly Stack<BossShockOrb> s_pooledOrbs = new Stack<BossShockOrb>(32);
        private static readonly List<BossShockOrb> s_activeOrbs = new List<BossShockOrb>(32);

        private sealed class BurstRingInstance
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock PropertyBlock;
            public Vector3 Center;
            public float MaxRadius;
            public float Duration;
            public float Elapsed;
            public bool IsPlaying;
        }

        private Transform _chargeBgTransform;
        private MeshRenderer _chargeBgRenderer;
        private MaterialPropertyBlock _chargeBgBlock;

        private Transform _chargeFillTransform;
        private MeshRenderer _chargeFillRenderer;
        private MaterialPropertyBlock _chargeFillBlock;

        private Transform _slamBorderTransform;
        private MeshRenderer _slamBorderRenderer;
        private MaterialPropertyBlock _slamBorderBlock;

        private Transform _slamFillTransform;
        private MeshRenderer _slamFillRenderer;
        private MaterialPropertyBlock _slamFillBlock;

        private GameObject _chargeBorderOverlayRoot;
        private Transform _chargeBorderLeft;
        private Transform _chargeBorderRight;
        private Transform _chargeBorderBack;
        private Transform _chargeBorderFront;
        private MeshRenderer[] _chargeBorderOverlayRenderers;
        private MaterialPropertyBlock _chargeBorderOverlayBlock;

        private Transform _chargeFillOverlayTransform;
        private MeshRenderer _chargeFillOverlayRenderer;
        private MaterialPropertyBlock _chargeFillOverlayBlock;

        private Transform _chargeFrontLineOverlayTransform;
        private MeshRenderer _chargeFrontLineOverlayRenderer;
        private MaterialPropertyBlock _chargeFrontLineOverlayBlock;

        private Transform _slamBorderOverlayTransform;
        private MeshRenderer _slamBorderOverlayRenderer;
        private MaterialPropertyBlock _slamBorderOverlayBlock;

        private Transform _slamFillRingOverlayTransform;
        private MeshRenderer _slamFillRingOverlayRenderer;
        private MaterialPropertyBlock _slamFillRingOverlayBlock;

        private Transform _slamFillDiscOverlayTransform;
        private MeshRenderer _slamFillDiscOverlayRenderer;
        private MaterialPropertyBlock _slamFillDiscOverlayBlock;

        private BurstRingInstance[] _burstRings;
        private bool _initialized;

        /// <summary>当前活跃的 Boss 能量弹数量。</summary>
        public static int ActiveOrbCount => s_activeOrbs.Count;

        /// <summary>是否已成功构建透视顶层预警（ZTest Always 且渲染队列 >= 3100）。</summary>
        public bool HasOverlayTelegraphLayer =>
            _chargeBorderOverlayRoot != null &&
            _chargeFrontLineOverlayRenderer != null &&
            _slamBorderOverlayRenderer != null &&
            _slamFillRingOverlayRenderer != null &&
            s_overlayMaterial != null &&
            s_overlayMaterial.renderQueue >= OverlayRenderQueue &&
            s_overlayMaterial.HasProperty(ZTestPropertyId) &&
            Mathf.RoundToInt(s_overlayMaterial.GetFloat(ZTestPropertyId)) == (int)CompareFunction.Always;

        /// <summary>直线冲锋预警通道当前是否可见。</summary>
        public bool IsChargeLaneVisible => _chargeBgRenderer != null && _chargeBgRenderer.gameObject.activeSelf;

        /// <summary>圆形震地预警圈当前是否可见。</summary>
        public bool IsSlamCircleVisible => _slamBorderRenderer != null && _slamBorderRenderer.gameObject.activeSelf;

        /// <summary>当前是否有爆发扩散冲击波环正在播放。</summary>
        public bool IsAnyBurstActive
        {
            get
            {
                if (_burstRings == null)
                {
                    return false;
                }

                for (int i = 0; i < _burstRings.Length; i++)
                {
                    if (_burstRings[i] != null && _burstRings[i].IsPlaying)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_orbPoolContainer = null;
            s_pooledOrbs.Clear();
            s_activeOrbs.Clear();
            if (s_groundMaterial != null) { Destroy(s_groundMaterial); s_groundMaterial = null; }
            if (s_overlayMaterial != null) { Destroy(s_overlayMaterial); s_overlayMaterial = null; }
            if (s_orbMaterial != null) { Destroy(s_orbMaterial); s_orbMaterial = null; }
            s_laneMesh = null;
            s_discMesh = null;
            s_ringMesh = null;
            s_thinRingMesh = null;
            s_orbMesh = null;
        }

        private void Awake()
        {
            EnsureInitialized();
            HideAllImmediate();
        }

        private void Update()
        {
            if (_burstRings == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            for (int i = 0; i < _burstRings.Length; i++)
            {
                BurstRingInstance ring = _burstRings[i];
                if (ring == null || !ring.IsPlaying)
                {
                    continue;
                }

                ring.Elapsed += dt;
                float t = ring.Duration > 0.0001f ? Mathf.Clamp01(ring.Elapsed / ring.Duration) : 1f;
                float radius = Mathf.Lerp(ring.MaxRadius * 0.2f, ring.MaxRadius * 1.1f, t);

                ring.Transform.position = new Vector3(ring.Center.x, ring.Center.y + GroundFillOffsetY, ring.Center.z);
                ring.Transform.localScale = new Vector3(radius, 1f, radius);

                Color c = ShockwaveBurstColor;
                c.a = ShockwaveBurstColor.a * (1f - t);
                ApplyColor(ring.Renderer, ring.PropertyBlock, c);

                if (t >= 1f)
                {
                    ring.IsPlaying = false;
                    ring.Transform.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// 在独立场景根级创建并返回一个 <see cref="BossTelegraphVisual"/> 实例。
        /// </summary>
        public static BossTelegraphVisual CreateWorldInstance(string objectName = "BossTelegraphVisual")
        {
            var go = new GameObject(string.IsNullOrEmpty(objectName) ? "BossTelegraphVisual" : objectName);
            go.transform.SetParent(null, false);
            var visual = go.AddComponent<BossTelegraphVisual>();
            visual.EnsureInitialized();
            visual.HideAllImmediate();
            return visual;
        }

        /// <summary>
        /// 显示或更新直线冲锋地面预警通道（从起点沿方向展开）。
        /// </summary>
        public void ShowChargeLane(Vector3 origin, Vector3 directionXZ, float width, float length, float fillProgress)
        {
            EnsureInitialized();

            Vector3 flatDir = new Vector3(directionXZ.x, 0f, directionXZ.z);
            if (flatDir.sqrMagnitude < 0.0001f)
            {
                flatDir = Vector3.forward;
            }
            else
            {
                flatDir.Normalize();
            }

            float safeWidth = Mathf.Max(0.2f, width);
            float safeLength = Mathf.Max(0.5f, length);
            float clampedFill = Mathf.Clamp01(fillProgress);
            float fillLength = Mathf.Max(0.05f, safeLength * clampedFill);
            Quaternion rotation = Quaternion.LookRotation(flatDir, Vector3.up);

            _chargeBgTransform.gameObject.SetActive(true);
            _chargeBgTransform.SetPositionAndRotation(
                new Vector3(origin.x, origin.y + GroundBaseOffsetY, origin.z),
                rotation);
            _chargeBgTransform.localScale = new Vector3(safeWidth, 1f, safeLength);
            ApplyColor(_chargeBgRenderer, _chargeBgBlock, ChargeLaneBgColor);

            _chargeFillTransform.gameObject.SetActive(true);
            _chargeFillTransform.SetPositionAndRotation(
                new Vector3(origin.x, origin.y + GroundFillOffsetY, origin.z),
                rotation);
            _chargeFillTransform.localScale = new Vector3(safeWidth, 1f, fillLength);
            ApplyColor(_chargeFillRenderer, _chargeFillBlock, ChargeLaneFillColor);

            // 透视顶层外框（穿透小怪与状态球保持清晰边界）
            _chargeBorderOverlayRoot.SetActive(true);
            _chargeBorderOverlayRoot.transform.SetPositionAndRotation(
                new Vector3(origin.x, origin.y + OverlayBorderOffsetY, origin.z),
                rotation);
            float halfW = safeWidth * 0.5f;
            float sideX = Mathf.Max(0.05f, halfW - LaneBorderThickness * 0.5f);
            _chargeBorderLeft.localPosition = new Vector3(-sideX, 0f, 0f);
            _chargeBorderLeft.localScale = new Vector3(LaneBorderThickness, 1f, safeLength);
            _chargeBorderRight.localPosition = new Vector3(sideX, 0f, 0f);
            _chargeBorderRight.localScale = new Vector3(LaneBorderThickness, 1f, safeLength);
            _chargeBorderBack.localPosition = new Vector3(0f, 0f, 0f);
            _chargeBorderBack.localScale = new Vector3(safeWidth, 1f, LaneBorderThickness);
            _chargeBorderFront.localPosition = new Vector3(0f, 0f, Mathf.Max(0f, safeLength - LaneBorderThickness));
            _chargeBorderFront.localScale = new Vector3(safeWidth, 1f, LaneBorderThickness);
            for (int i = 0; i < _chargeBorderOverlayRenderers.Length; i++)
            {
                ApplyColor(_chargeBorderOverlayRenderers[i], _chargeBorderOverlayBlock, ChargeLaneBorderOverlayColor);
            }

            // 透视轻填充 + 蓄力推进高亮前缘
            _chargeFillOverlayTransform.gameObject.SetActive(true);
            _chargeFillOverlayTransform.SetPositionAndRotation(
                new Vector3(origin.x, origin.y + OverlayBorderOffsetY, origin.z),
                rotation);
            _chargeFillOverlayTransform.localScale = new Vector3(safeWidth, 1f, fillLength);
            ApplyColor(_chargeFillOverlayRenderer, _chargeFillOverlayBlock, ChargeLaneFillOverlayColor);

            _chargeFrontLineOverlayTransform.gameObject.SetActive(true);
            float frontZ = Mathf.Clamp(fillLength - FrontLineThickness * 0.5f, 0f, safeLength);
            _chargeFrontLineOverlayTransform.SetPositionAndRotation(
                new Vector3(origin.x, origin.y + OverlayFrontOffsetY, origin.z) + flatDir * frontZ,
                rotation);
            _chargeFrontLineOverlayTransform.localScale = new Vector3(safeWidth, 1f, FrontLineThickness);
            ApplyColor(_chargeFrontLineOverlayRenderer, _chargeFrontLineOverlayBlock, ChargeLaneFrontLineOverlayColor);

            // 互斥隐藏圆形预警（含透视层）
            SetSlamObjectsActive(false);
        }

        /// <summary>
        /// 显示或更新圆形裂地冲击波地面预警圈。
        /// </summary>
        public void ShowSlamCircle(Vector3 center, float radius, float fillProgress)
        {
            EnsureInitialized();

            float safeRadius = Mathf.Max(0.3f, radius);
            float clampedFill = Mathf.Clamp01(fillProgress);
            float fillRadius = Mathf.Max(0.05f, safeRadius * clampedFill);

            _slamBorderTransform.gameObject.SetActive(true);
            _slamBorderTransform.SetPositionAndRotation(
                new Vector3(center.x, center.y + GroundBaseOffsetY, center.z),
                Quaternion.identity);
            _slamBorderTransform.localScale = new Vector3(safeRadius, 1f, safeRadius);
            ApplyColor(_slamBorderRenderer, _slamBorderBlock, SlamBorderColor);

            _slamFillTransform.gameObject.SetActive(true);
            _slamFillTransform.SetPositionAndRotation(
                new Vector3(center.x, center.y + GroundFillOffsetY, center.z),
                Quaternion.identity);
            _slamFillTransform.localScale = new Vector3(fillRadius, 1f, fillRadius);
            ApplyColor(_slamFillRenderer, _slamFillBlock, SlamFillColor);

            // 透视顶层外环 + 蓄力内环 + 轻透视危险圆盘
            _slamBorderOverlayTransform.gameObject.SetActive(true);
            _slamBorderOverlayTransform.SetPositionAndRotation(
                new Vector3(center.x, center.y + OverlayBorderOffsetY, center.z),
                Quaternion.identity);
            _slamBorderOverlayTransform.localScale = new Vector3(safeRadius, 1f, safeRadius);
            ApplyColor(_slamBorderOverlayRenderer, _slamBorderOverlayBlock, SlamBorderOverlayColor);

            _slamFillRingOverlayTransform.gameObject.SetActive(true);
            _slamFillRingOverlayTransform.SetPositionAndRotation(
                new Vector3(center.x, center.y + OverlayFrontOffsetY, center.z),
                Quaternion.identity);
            _slamFillRingOverlayTransform.localScale = new Vector3(fillRadius, 1f, fillRadius);
            ApplyColor(_slamFillRingOverlayRenderer, _slamFillRingOverlayBlock, SlamFillRingOverlayColor);

            _slamFillDiscOverlayTransform.gameObject.SetActive(true);
            _slamFillDiscOverlayTransform.SetPositionAndRotation(
                new Vector3(center.x, center.y + OverlayBorderOffsetY, center.z),
                Quaternion.identity);
            _slamFillDiscOverlayTransform.localScale = new Vector3(fillRadius, 1f, fillRadius);
            ApplyColor(_slamFillDiscOverlayRenderer, _slamFillDiscOverlayBlock, SlamFillDiscOverlayColor);

            // 互斥隐藏冲锋预警（含透视层）
            SetChargeObjectsActive(false);
        }

        /// <summary>
        /// 播放一次从中心快速扩散并淡出的高亮冲击波环。
        /// </summary>
        public void PlayShockwaveBurst(Vector3 center, float maxRadius, float duration = 0.35f)
        {
            EnsureInitialized();

            BurstRingInstance selected = null;
            float maxElapsed = -1f;
            for (int i = 0; i < _burstRings.Length; i++)
            {
                BurstRingInstance candidate = _burstRings[i];
                if (!candidate.IsPlaying)
                {
                    selected = candidate;
                    break;
                }

                if (candidate.Elapsed > maxElapsed)
                {
                    maxElapsed = candidate.Elapsed;
                    selected = candidate;
                }
            }

            if (selected == null)
            {
                return;
            }

            float safeRadius = Mathf.Max(0.5f, maxRadius);
            float safeDuration = Mathf.Max(0.05f, duration);
            float startRadius = safeRadius * 0.2f;

            selected.Center = center;
            selected.MaxRadius = safeRadius;
            selected.Duration = safeDuration;
            selected.Elapsed = 0f;
            selected.IsPlaying = true;

            selected.Transform.gameObject.SetActive(true);
            selected.Transform.SetPositionAndRotation(
                new Vector3(center.x, center.y + GroundFillOffsetY, center.z),
                Quaternion.identity);
            selected.Transform.localScale = new Vector3(startRadius, 1f, startRadius);
            ApplyColor(selected.Renderer, selected.PropertyBlock, ShockwaveBurstColor);
        }

        /// <summary>
        /// 立即隐藏冲锋通道与震地圆圈预警（不影响正在播完的爆发扩散环）。
        /// </summary>
        public void HideTelegraphs()
        {
            if (!_initialized)
            {
                return;
            }

            SetChargeObjectsActive(false);
            SetSlamObjectsActive(false);
        }

        private void SetChargeObjectsActive(bool active)
        {
            if (_chargeBgTransform != null && _chargeBgTransform.gameObject.activeSelf != active)
                _chargeBgTransform.gameObject.SetActive(active);
            if (_chargeFillTransform != null && _chargeFillTransform.gameObject.activeSelf != active)
                _chargeFillTransform.gameObject.SetActive(active);
            if (_chargeBorderOverlayRoot != null && _chargeBorderOverlayRoot.activeSelf != active)
                _chargeBorderOverlayRoot.SetActive(active);
            if (_chargeFillOverlayTransform != null && _chargeFillOverlayTransform.gameObject.activeSelf != active)
                _chargeFillOverlayTransform.gameObject.SetActive(active);
            if (_chargeFrontLineOverlayTransform != null && _chargeFrontLineOverlayTransform.gameObject.activeSelf != active)
                _chargeFrontLineOverlayTransform.gameObject.SetActive(active);
        }

        private void SetSlamObjectsActive(bool active)
        {
            if (_slamBorderTransform != null && _slamBorderTransform.gameObject.activeSelf != active)
                _slamBorderTransform.gameObject.SetActive(active);
            if (_slamFillTransform != null && _slamFillTransform.gameObject.activeSelf != active)
                _slamFillTransform.gameObject.SetActive(active);
            if (_slamBorderOverlayTransform != null && _slamBorderOverlayTransform.gameObject.activeSelf != active)
                _slamBorderOverlayTransform.gameObject.SetActive(active);
            if (_slamFillRingOverlayTransform != null && _slamFillRingOverlayTransform.gameObject.activeSelf != active)
                _slamFillRingOverlayTransform.gameObject.SetActive(active);
            if (_slamFillDiscOverlayTransform != null && _slamFillDiscOverlayTransform.gameObject.activeSelf != active)
                _slamFillDiscOverlayTransform.gameObject.SetActive(active);
        }

        /// <summary>
        /// 立即隐藏全部地面预警与正在播放的爆发扩散环。
        /// </summary>
        public void HideAllImmediate()
        {
            HideTelegraphs();
            if (_burstRings == null)
            {
                return;
            }

            for (int i = 0; i < _burstRings.Length; i++)
            {
                BurstRingInstance ring = _burstRings[i];
                if (ring != null)
                {
                    ring.IsPlaying = false;
                    ring.Elapsed = 0f;
                    if (ring.Transform != null)
                    {
                        ring.Transform.gameObject.SetActive(false);
                    }
                }
            }
        }

        /// <summary>
        /// 从指定位置向水平面发射环形均匀分布的狂暴能量弹（对象池复用，挂于独立世界容器下）。
        /// </summary>
        public static void SpawnRadialOrbs(
            Vector3 origin,
            int count,
            float speed,
            float maxRange,
            float damage,
            GameObject instigator,
            Transform playerTarget)
        {
            if (count <= 0 || speed <= 0f || maxRange <= 0f)
            {
                return;
            }

            EnsureSharedAssets();
            EnsureOrbPoolContainer();

            float angleStep = (Mathf.PI * 2f) / count;
            for (int i = 0; i < count; i++)
            {
                float angle = angleStep * i;
                Vector3 dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                BossShockOrb orb = GetOrCreateOrb();
                orb.Launch(origin, dir, speed, maxRange, damage, instigator, playerTarget);
            }
        }

        /// <summary>
        /// 一键回收场上全部残留的狂暴能量弹（Boss 死亡、回池或销毁时调用）。
        /// </summary>
        public static void DespawnAllOrbs()
        {
            for (int i = s_activeOrbs.Count - 1; i >= 0; i--)
            {
                BossShockOrb orb = s_activeOrbs[i];
                if (orb != null)
                {
                    orb.ReturnToPoolInternal();
                }
            }

            s_activeOrbs.Clear();
        }

        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            EnsureSharedAssets();

            CreateVisualPart("ChargeLaneBg", s_laneMesh, s_groundMaterial, transform, out _chargeBgTransform, out _chargeBgRenderer, out _chargeBgBlock);
            CreateVisualPart("ChargeLaneFill", s_laneMesh, s_groundMaterial, transform, out _chargeFillTransform, out _chargeFillRenderer, out _chargeFillBlock);
            CreateVisualPart("SlamCircleBorder", s_ringMesh, s_groundMaterial, transform, out _slamBorderTransform, out _slamBorderRenderer, out _slamBorderBlock);
            CreateVisualPart("SlamCircleFill", s_discMesh, s_groundMaterial, transform, out _slamFillTransform, out _slamFillRenderer, out _slamFillBlock);

            // 透视顶层冲锋外框（4 条恒定物理宽度边缘条）
            _chargeBorderOverlayRoot = new GameObject("ChargeLaneBorderOverlay");
            _chargeBorderOverlayRoot.transform.SetParent(transform, false);
            _chargeBorderOverlayBlock = new MaterialPropertyBlock();
            CreateVisualPart("BorderLeft", s_laneMesh, s_overlayMaterial, _chargeBorderOverlayRoot.transform, out _chargeBorderLeft, out MeshRenderer leftR, out _);
            CreateVisualPart("BorderRight", s_laneMesh, s_overlayMaterial, _chargeBorderOverlayRoot.transform, out _chargeBorderRight, out MeshRenderer rightR, out _);
            CreateVisualPart("BorderBack", s_laneMesh, s_overlayMaterial, _chargeBorderOverlayRoot.transform, out _chargeBorderBack, out MeshRenderer backR, out _);
            CreateVisualPart("BorderFront", s_laneMesh, s_overlayMaterial, _chargeBorderOverlayRoot.transform, out _chargeBorderFront, out MeshRenderer frontR, out _);
            _chargeBorderLeft.gameObject.SetActive(true);
            _chargeBorderRight.gameObject.SetActive(true);
            _chargeBorderBack.gameObject.SetActive(true);
            _chargeBorderFront.gameObject.SetActive(true);
            _chargeBorderOverlayRenderers = new[] { leftR, rightR, backR, frontR };
            _chargeBorderOverlayRoot.SetActive(false);

            CreateVisualPart("ChargeLaneFillOverlay", s_laneMesh, s_overlayMaterial, transform, out _chargeFillOverlayTransform, out _chargeFillOverlayRenderer, out _chargeFillOverlayBlock);
            CreateVisualPart("ChargeLaneFrontLineOverlay", s_laneMesh, s_overlayMaterial, transform, out _chargeFrontLineOverlayTransform, out _chargeFrontLineOverlayRenderer, out _chargeFrontLineOverlayBlock);
            CreateVisualPart("SlamBorderOverlay", s_thinRingMesh, s_overlayMaterial, transform, out _slamBorderOverlayTransform, out _slamBorderOverlayRenderer, out _slamBorderOverlayBlock);
            CreateVisualPart("SlamFillRingOverlay", s_thinRingMesh, s_overlayMaterial, transform, out _slamFillRingOverlayTransform, out _slamFillRingOverlayRenderer, out _slamFillRingOverlayBlock);
            CreateVisualPart("SlamFillDiscOverlay", s_discMesh, s_overlayMaterial, transform, out _slamFillDiscOverlayTransform, out _slamFillDiscOverlayRenderer, out _slamFillDiscOverlayBlock);

            _burstRings = new BurstRingInstance[ShockwavePoolSize];
            for (int i = 0; i < ShockwavePoolSize; i++)
            {
                CreateVisualPart($"ShockwaveBurst_{i}", s_ringMesh, s_overlayMaterial, transform, out Transform tf, out MeshRenderer mr, out MaterialPropertyBlock mpb);
                tf.gameObject.SetActive(false);
                _burstRings[i] = new BurstRingInstance
                {
                    Transform = tf,
                    Renderer = mr,
                    PropertyBlock = mpb,
                    IsPlaying = false
                };
            }
        }

        private void CreateVisualPart(
            string partName,
            Mesh mesh,
            Material material,
            Transform parent,
            out Transform partTransform,
            out MeshRenderer partRenderer,
            out MaterialPropertyBlock propertyBlock)
        {
            var go = new GameObject(partName);
            partTransform = go.transform;
            partTransform.SetParent(parent, false);

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            partRenderer = go.AddComponent<MeshRenderer>();
            partRenderer.sharedMaterial = material;
            ConfigureRendererNoLighting(partRenderer);

            propertyBlock = new MaterialPropertyBlock();
            go.SetActive(false);
        }

        private static void ConfigureRendererNoLighting(MeshRenderer renderer)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private static void ApplyColor(MeshRenderer renderer, MaterialPropertyBlock block, Color color)
        {
            if (renderer == null || block == null)
            {
                return;
            }

            if (s_materialUsesBaseColor)
            {
                block.SetColor(BaseColorPropertyId, color);
            }

            if (s_materialUsesColor)
            {
                block.SetColor(ColorPropertyId, color);
            }

            renderer.SetPropertyBlock(block);
        }

        private static void EnsureSharedAssets()
        {
            if (s_laneMesh == null)
            {
                s_laneMesh = BuildLaneMesh();
            }

            if (s_discMesh == null)
            {
                s_discMesh = BuildDiscMesh(CircleSegments);
            }

            if (s_ringMesh == null)
            {
                s_ringMesh = BuildRingMesh(CircleSegments, RingInnerRatio);
            }

            if (s_thinRingMesh == null)
            {
                s_thinRingMesh = BuildRingMesh(CircleSegments, 0.90f);
            }

            if (s_orbMesh == null)
            {
                s_orbMesh = BuildSphereMesh(OrbDiameter * 0.5f, 10, 14);
            }

            if (s_groundMaterial == null)
            {
                s_groundMaterial = CreateTacticalMaterial("Mat_BossTelegraph_Ground", CompareFunction.LessEqual, GroundRenderQueue);
                s_materialUsesBaseColor = s_groundMaterial.HasProperty(BaseColorPropertyId);
                s_materialUsesColor = s_groundMaterial.HasProperty(ColorPropertyId);
            }

            if (s_overlayMaterial == null)
            {
                s_overlayMaterial = CreateTacticalMaterial("Mat_BossTelegraph_Overlay", CompareFunction.Always, OverlayRenderQueue);
                s_materialUsesBaseColor |= s_overlayMaterial.HasProperty(BaseColorPropertyId);
                s_materialUsesColor |= s_overlayMaterial.HasProperty(ColorPropertyId);
            }

            if (s_orbMaterial == null)
            {
                s_orbMaterial = CreateTacticalMaterial("Mat_BossTelegraph_Orb", CompareFunction.LessEqual, OrbRenderQueue);
            }
        }

        private static Material CreateTacticalMaterial(string matName, CompareFunction zTest, int renderQueue)
        {
            Shader shader = Shader.Find(TacticalOverlayShaderName);
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };

            if (mat.HasProperty(ZTestPropertyId))
            {
                mat.SetFloat(ZTestPropertyId, (float)zTest);
            }

            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
            }

            if (mat.HasProperty("_Blend"))
            {
                mat.SetFloat("_Blend", 0f);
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

            if (mat.HasProperty("_SrcBlendAlpha"))
            {
                mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            }

            if (mat.HasProperty("_DstBlendAlpha"))
            {
                mat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_AlphaClip"))
            {
                mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_ALPHATEST_ON");
            }

            if (mat.HasProperty("_Cull"))
            {
                mat.SetFloat("_Cull", (float)CullMode.Off);
            }

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = renderQueue;
            return mat;
        }

        private static Mesh BuildLaneMesh()
        {
            var mesh = new Mesh
            {
                name = "BossTelegraph_LaneMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, 0f),
                new Vector3(-0.5f, 0f, 1f),
                new Vector3(0.5f, 0f, 1f),
                new Vector3(0.5f, 0f, 0f)
            };
            mesh.normals = new[]
            {
                Vector3.up, Vector3.up, Vector3.up, Vector3.up
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildDiscMesh(int segments)
        {
            var mesh = new Mesh
            {
                name = "BossTelegraph_DiscMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            var vertices = new Vector3[segments + 1];
            var normals = new Vector3[segments + 1];
            var uv = new Vector2[segments + 1];
            var triangles = new int[segments * 3];

            vertices[0] = Vector3.zero;
            normals[0] = Vector3.up;
            uv[0] = new Vector2(0.5f, 0.5f);

            float step = (Mathf.PI * 2f) / segments;
            for (int i = 0; i < segments; i++)
            {
                float angle = step * i;
                float s = Mathf.Sin(angle);
                float c = Mathf.Cos(angle);
                vertices[i + 1] = new Vector3(s, 0f, c);
                normals[i + 1] = Vector3.up;
                uv[i + 1] = new Vector2(0.5f + s * 0.5f, 0.5f + c * 0.5f);

                int next = (i + 1) % segments;
                int triIdx = i * 3;
                triangles[triIdx] = 0;
                triangles[triIdx + 1] = i + 1;
                triangles[triIdx + 2] = next + 1;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildRingMesh(int segments, float innerRatio)
        {
            var mesh = new Mesh
            {
                name = "BossTelegraph_RingMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            int vertCount = segments * 2;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uv = new Vector2[vertCount];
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

                float u = (float)i / segments;
                uv[outerIdx] = new Vector2(u, 1f);
                uv[innerIdx] = new Vector2(u, 0f);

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
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildSphereMesh(float radius, int latSegments, int lonSegments)
        {
            var mesh = new Mesh
            {
                name = "BossShockOrb_SphereMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            int vertCount = (latSegments + 1) * (lonSegments + 1);
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uv = new Vector2[vertCount];
            var triangles = new int[latSegments * lonSegments * 6];

            int v = 0;
            for (int lat = 0; lat <= latSegments; lat++)
            {
                float vCoord = (float)lat / latSegments;
                float phi = vCoord * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int lon = 0; lon <= lonSegments; lon++)
                {
                    float uCoord = (float)lon / lonSegments;
                    float theta = uCoord * Mathf.PI * 2f;
                    float x = sinPhi * Mathf.Cos(theta);
                    float y = cosPhi;
                    float z = sinPhi * Mathf.Sin(theta);

                    var normal = new Vector3(x, y, z);
                    normals[v] = normal;
                    vertices[v] = normal * radius;
                    uv[v] = new Vector2(uCoord, vCoord);
                    v++;
                }
            }

            int stride = lonSegments + 1;
            int t = 0;
            for (int lat = 0; lat < latSegments; lat++)
            {
                for (int lon = 0; lon < lonSegments; lon++)
                {
                    int a = lat * stride + lon;
                    int b = a + stride;
                    int c = b + 1;
                    int d = a + 1;

                    triangles[t++] = a;
                    triangles[t++] = d;
                    triangles[t++] = b;
                    triangles[t++] = b;
                    triangles[t++] = d;
                    triangles[t++] = c;
                }
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void EnsureOrbPoolContainer()
        {
            if (s_orbPoolContainer != null)
            {
                return;
            }

            var containerGo = new GameObject("BossProjectilePool");
            containerGo.transform.SetParent(null, false);
            s_orbPoolContainer = containerGo.transform;
        }

        private static BossShockOrb GetOrCreateOrb()
        {
            BossShockOrb orb = null;
            while (s_pooledOrbs.Count > 0 && orb == null)
            {
                orb = s_pooledOrbs.Pop();
            }

            if (orb == null)
            {
                var orbGo = new GameObject("BossShockOrb");
                orbGo.transform.SetParent(s_orbPoolContainer, false);

                var filter = orbGo.AddComponent<MeshFilter>();
                filter.sharedMesh = s_orbMesh;

                var renderer = orbGo.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = s_orbMaterial;
                ConfigureRendererNoLighting(renderer);

                orb = orbGo.AddComponent<BossShockOrb>();
                orb.InitializeVisual(renderer);
            }

            return orb;
        }

        private static void RegisterActiveOrb(BossShockOrb orb)
        {
            if (orb != null && !s_activeOrbs.Contains(orb))
            {
                s_activeOrbs.Add(orb);
            }
        }

        private static void ReleaseOrbToPool(BossShockOrb orb)
        {
            s_activeOrbs.Remove(orb);
            if (orb != null && !s_pooledOrbs.Contains(orb))
            {
                s_pooledOrbs.Push(orb);
            }
        }

        /// <summary>
        /// Boss 狂暴二阶段发射的无碰撞体轻量能量弹：沿水平方向飞行，
        /// 命中非触发环境墙体或存活玩家后自动回收到独立世界对象池。
        /// </summary>
        public sealed class BossShockOrb : MonoBehaviour
        {
            private static readonly RaycastHit[] HitBuffer = new RaycastHit[12];

            private MeshRenderer _renderer;
            private MaterialPropertyBlock _propertyBlock;
            private Vector3 _directionXZ;
            private float _speed;
            private float _maxRange;
            private float _traveled;
            private float _damage;
            private GameObject _instigator;
            private Transform _playerTarget;
            private PlayerController _playerController;
            private IDamageable _playerDamageable;
            private bool _isActive;

            internal void InitializeVisual(MeshRenderer renderer)
            {
                _renderer = renderer;
                _propertyBlock = new MaterialPropertyBlock();
                ApplyColor(_renderer, _propertyBlock, OrbCoreColor);
            }

            internal void Launch(
                Vector3 origin,
                Vector3 directionXZ,
                float speed,
                float maxRange,
                float damage,
                GameObject instigator,
                Transform playerTarget)
            {
                Vector3 flatDir = new Vector3(directionXZ.x, 0f, directionXZ.z);
                _directionXZ = flatDir.sqrMagnitude > 0.0001f ? flatDir.normalized : Vector3.forward;
                _speed = Mathf.Max(0.1f, speed);
                _maxRange = Mathf.Max(0.5f, maxRange);
                _traveled = 0f;
                _damage = Mathf.Max(0f, damage);
                _instigator = instigator;
                CacheTarget(playerTarget);

                transform.SetPositionAndRotation(origin, Quaternion.LookRotation(_directionXZ, Vector3.up));
                ApplyColor(_renderer, _propertyBlock, OrbCoreColor);
                _isActive = true;
                gameObject.SetActive(true);
                RegisterActiveOrb(this);
            }

            internal void ReturnToPoolInternal()
            {
                _isActive = false;
                _instigator = null;
                _playerTarget = null;
                _playerController = null;
                _playerDamageable = null;
                gameObject.SetActive(false);
                if (!s_pooledOrbs.Contains(this))
                {
                    s_pooledOrbs.Push(this);
                }
            }

            private void Update()
            {
                if (!_isActive)
                {
                    return;
                }

                float dt = Time.deltaTime;
                if (dt <= 0f)
                {
                    return;
                }

                float remaining = _maxRange - _traveled;
                if (remaining <= 0.0001f)
                {
                    Recycle();
                    return;
                }

                float step = Mathf.Min(_speed * dt, remaining);
                Vector3 currentPos = transform.position;

                // 轻量化环境障碍检测：忽略 Trigger、敌人与玩家自身
                if (HitsEnvironmentObstacle(currentPos, step))
                {
                    Recycle();
                    return;
                }

                Vector3 nextPos = currentPos + _directionXZ * step;
                transform.position = nextPos;
                _traveled += step;

                if (TryHitPlayer(currentPos, nextPos))
                {
                    Recycle();
                    return;
                }

                if (_traveled >= _maxRange - 0.0001f)
                {
                    Recycle();
                }
            }

            private bool HitsEnvironmentObstacle(Vector3 origin, float distance)
            {
                int count = Physics.SphereCastNonAlloc(
                    origin,
                    OrbObstacleCastRadius,
                    _directionXZ,
                    HitBuffer,
                    distance,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < count; i++)
                {
                    Collider col = HitBuffer[i].collider;
                    if (col == null || col.isTrigger)
                    {
                        continue;
                    }

                    if (_instigator != null && col.transform.IsChildOf(_instigator.transform))
                    {
                        continue;
                    }

                    if (_playerTarget != null && col.transform.IsChildOf(_playerTarget))
                    {
                        continue;
                    }

                    if (col.GetComponentInParent<ZombieController>() != null)
                    {
                        continue;
                    }

                    if (col.GetComponentInParent<PlayerController>() != null ||
                        col.GetComponentInParent<PlayerHealth>() != null)
                    {
                        continue;
                    }

                    return true;
                }

                return false;
            }

            private bool TryHitPlayer(Vector3 prevPos, Vector3 nextPos)
            {
                if (_playerTarget == null || !_playerTarget.gameObject.activeInHierarchy)
                {
                    return false;
                }

                if (_playerController != null && _playerController.IsDead)
                {
                    return false;
                }

                if (_playerDamageable != null && !_playerDamageable.IsAlive)
                {
                    return false;
                }

                float sqrDist = PointToSegmentSqrDistanceXZ(_playerTarget.position, prevPos, nextPos);
                if (sqrDist > OrbPlayerHitRadius * OrbPlayerHitRadius)
                {
                    return false;
                }

                if (_playerDamageable != null && _playerDamageable.IsAlive)
                {
                    Vector3 hitPoint = new Vector3(_playerTarget.position.x, nextPos.y, _playerTarget.position.z);
                    var info = new DamageInfo(_damage, hitPoint, _directionXZ, -_directionXZ, _instigator);
                    _playerDamageable.TakeDamage(in info);
                }

                return true;
            }

            private void CacheTarget(Transform target)
            {
                _playerTarget = target;
                if (target == null)
                {
                    _playerController = null;
                    _playerDamageable = null;
                    return;
                }

                _playerController = target.GetComponent<PlayerController>();
                if (_playerController == null)
                {
                    _playerController = target.GetComponentInParent<PlayerController>();
                }

                _playerDamageable = target.GetComponent<IDamageable>();
                if (_playerDamageable == null)
                {
                    _playerDamageable = target.GetComponentInParent<IDamageable>();
                }
            }

            private void Recycle()
            {
                _isActive = false;
                _instigator = null;
                _playerTarget = null;
                _playerController = null;
                _playerDamageable = null;
                gameObject.SetActive(false);
                ReleaseOrbToPool(this);
            }

            private void OnDestroy()
            {
                s_activeOrbs.Remove(this);
            }

            private static float PointToSegmentSqrDistanceXZ(Vector3 point, Vector3 a, Vector3 b)
            {
                float ax = a.x;
                float az = a.z;
                float bx = b.x;
                float bz = b.z;
                float abx = bx - ax;
                float abz = bz - az;
                float apx = point.x - ax;
                float apz = point.z - az;
                float abSqr = abx * abx + abz * abz;
                if (abSqr < 0.000001f)
                {
                    return apx * apx + apz * apz;
                }

                float t = Mathf.Clamp01((apx * abx + apz * abz) / abSqr);
                float cx = ax + abx * t;
                float cz = az + abz * t;
                float dx = point.x - cx;
                float dz = point.z - cz;
                return dx * dx + dz * dz;
            }
        }
    }
}
