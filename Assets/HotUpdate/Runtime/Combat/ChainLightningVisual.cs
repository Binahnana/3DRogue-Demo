using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 轻量级程序化连锁电弧视觉效果：无外部资产依赖，自动衰减销毁。
    /// </summary>
    public sealed class ChainLightningVisual : MonoBehaviour
    {
        private const int SegmentPointCount = 5;
        private const float StartWidthBase = 0.11f;
        private const float EndWidthBase = 0.05f;

        private static readonly Color ArcColor = new Color(0.32f, 0.90f, 1.0f, 1.0f);
        private static Material s_sharedMaterial;

        private LineRenderer _lineRenderer;
        private float _elapsed;
        private float _duration = 0.14f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            if (s_sharedMaterial != null)
            {
                Destroy(s_sharedMaterial);
                s_sharedMaterial = null;
            }
        }

        /// <summary>
        /// 在起止两点之间生成一条短暂的电青色折线电弧。
        /// </summary>
        public static ChainLightningVisual SpawnArc(Vector3 startPos, Vector3 endPos, float duration = 0.14f)
        {
            var go = new GameObject("ChainLightningArc");
            var visual = go.AddComponent<ChainLightningVisual>();
            visual.Initialize(startPos, endPos, Mathf.Max(0.03f, duration));
            return visual;
        }

        private void Initialize(Vector3 startPos, Vector3 endPos, float duration)
        {
            _duration = duration;
            _elapsed = 0f;

            _lineRenderer = gameObject.AddComponent<LineRenderer>();
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.positionCount = SegmentPointCount;
            _lineRenderer.startWidth = StartWidthBase;
            _lineRenderer.endWidth = EndWidthBase;
            _lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _lineRenderer.receiveShadows = false;
            _lineRenderer.numCapVertices = 2;
            _lineRenderer.numCornerVertices = 2;
            Material arcMaterial = GetOrCreateMaterial();
            if (arcMaterial != null)
            {
                _lineRenderer.sharedMaterial = arcMaterial;
            }
            _lineRenderer.startColor = ArcColor;
            _lineRenderer.endColor = ArcColor;

            Vector3 delta = endPos - startPos;
            float dist = delta.magnitude;
            Vector3 right = Vector3.Cross(Vector3.up, dist > 0.001f ? delta / dist : Vector3.forward);
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.right;
            }
            right.Normalize();

            float jitterScale = Mathf.Clamp(dist * 0.10f, 0.08f, 0.35f);

            _lineRenderer.SetPosition(0, startPos);
            for (int i = 1; i < SegmentPointCount - 1; i++)
            {
                float t = (float)i / (SegmentPointCount - 1);
                Vector3 point = Vector3.Lerp(startPos, endPos, t);
                float sideOffset = Random.Range(-jitterScale, jitterScale);
                float vertOffset = Random.Range(-jitterScale * 0.45f, jitterScale * 0.45f);
                point += right * sideOffset + Vector3.up * vertOffset;
                _lineRenderer.SetPosition(i, point);
            }
            _lineRenderer.SetPosition(SegmentPointCount - 1, endPos);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
                return;
            }

            if (_lineRenderer != null)
            {
                float remainRatio = Mathf.Clamp01(1f - _elapsed / _duration);
                _lineRenderer.startWidth = StartWidthBase * remainRatio;
                _lineRenderer.endWidth = EndWidthBase * remainRatio;
            }
        }

        private static Material GetOrCreateMaterial()
        {
            if (s_sharedMaterial != null)
            {
                return s_sharedMaterial;
            }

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

            s_sharedMaterial = new Material(shader)
            {
                name = "Mat_ChainLightningArc_Runtime",
                hideFlags = HideFlags.HideAndDontSave,
                color = ArcColor
            };

            if (s_sharedMaterial.HasProperty("_BaseColor"))
            {
                s_sharedMaterial.SetColor("_BaseColor", ArcColor);
            }

            return s_sharedMaterial;
        }
    }
}
