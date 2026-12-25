using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 通用移动端挖孔屏/刘海屏/手势条安全区适配组件（监听屏幕尺寸与 Screen.safeArea 变化，缓存防每帧开销）。
    /// 支持全屏拉伸容器模式（默认）与靠边停靠节点内缩偏移模式。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private static bool s_hasPendingMode;
        private static bool s_pendingEdgeInsetMode;

        [SerializeField] private bool _edgeInsetMode;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_hasPendingMode = false;
            s_pendingEdgeInsetMode = false;
        }

        private RectTransform _rectTransform;
        private RectTransform _parentRect;
        private bool _basePosCaptured;
        private Vector2 _baseAnchoredPosition;
        private int _lastWidth = -1;
        private int _lastHeight = -1;
        private Rect _lastSafeArea;
        private Vector2 _lastParentSize = new Vector2(-1f, -1f);

        /// <summary>当前是否处于靠边停靠内缩模式。</summary>
        public bool EdgeInsetMode
        {
            get => _edgeInsetMode;
            set
            {
                if (_edgeInsetMode == value)
                {
                    return;
                }

                _edgeInsetMode = value;
                ForceApply();
            }
        }

        /// <summary>
        /// 幂等挂载并配置 SafeAreaFitter。
        /// </summary>
        public static SafeAreaFitter Attach(GameObject target, bool edgeInsetMode = false)
        {
            if (target == null)
            {
                return null;
            }

            SafeAreaFitter fitter = target.GetComponent<SafeAreaFitter>();
            if (fitter == null)
            {
                s_hasPendingMode = true;
                s_pendingEdgeInsetMode = edgeInsetMode;
                try
                {
                    fitter = target.AddComponent<SafeAreaFitter>();
                }
                finally
                {
                    s_hasPendingMode = false;
                }
            }
            else
            {
                fitter.EdgeInsetMode = edgeInsetMode;
            }

            return fitter;
        }

        private void Awake()
        {
            if (s_hasPendingMode)
            {
                _edgeInsetMode = s_pendingEdgeInsetMode;
                s_hasPendingMode = false;
            }

            EnsureRects();
            CaptureBasePositionIfNeeded();
            ApplyIfChanged(force: true);
        }

        private void OnEnable()
        {
            EnsureRects();
            CaptureBasePositionIfNeeded();
            ApplyIfChanged(force: true);
        }

        private void Update()
        {
            ApplyIfChanged(force: false);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled)
            {
                ApplyIfChanged(force: false);
            }
        }

        /// <summary>立即重新计算并应用安全区布局。</summary>
        public void ForceApply()
        {
            EnsureRects();
            CaptureBasePositionIfNeeded();
            ApplyIfChanged(force: true);
        }

        private void EnsureRects()
        {
            if (_rectTransform == null)
            {
                _rectTransform = GetComponent<RectTransform>();
            }

            if (_rectTransform != null && _parentRect == null)
            {
                _parentRect = _rectTransform.parent as RectTransform;
            }
        }

        private void CaptureBasePositionIfNeeded()
        {
            if (_basePosCaptured || _rectTransform == null)
            {
                return;
            }

            _baseAnchoredPosition = _rectTransform.anchoredPosition;
            _basePosCaptured = true;
        }

        private void ApplyIfChanged(bool force)
        {
            if (_rectTransform == null)
            {
                return;
            }

            int sw = Screen.width;
            int sh = Screen.height;
            Rect safe = Screen.safeArea;
            Vector2 parentSize = _parentRect != null ? _parentRect.rect.size : Vector2.zero;

            if (!force && sw == _lastWidth && sh == _lastHeight && safe == _lastSafeArea &&
                (!_edgeInsetMode || parentSize == _lastParentSize))
            {
                return;
            }

            if (sw <= 0 || sh <= 0)
            {
                return;
            }

            if (_edgeInsetMode && (parentSize.x <= 1f || parentSize.y <= 1f))
            {
                return;
            }

            _lastWidth = sw;
            _lastHeight = sh;
            _lastSafeArea = safe;
            _lastParentSize = parentSize;

            float leftNorm = Mathf.Clamp01(safe.xMin / sw);
            float rightNorm = Mathf.Clamp01(1f - safe.xMax / sw);
            float bottomNorm = Mathf.Clamp01(safe.yMin / sh);
            float topNorm = Mathf.Clamp01(1f - safe.yMax / sh);

            if (!_edgeInsetMode)
            {
                _rectTransform.anchorMin = new Vector2(leftNorm, bottomNorm);
                _rectTransform.anchorMax = new Vector2(1f - rightNorm, 1f - topNorm);
                _rectTransform.offsetMin = Vector2.zero;
                _rectTransform.offsetMax = Vector2.zero;
                return;
            }

            EnsureRects();
            CaptureBasePositionIfNeeded();

            Vector2 offset = Vector2.zero;
            if (_parentRect != null)
            {
                Rect parentRect = _parentRect.rect;
                float parentW = parentRect.width;
                float parentH = parentRect.height;

                if (parentW > 1f)
                {
                    if (_rectTransform.anchorMin.x <= 0.01f && _rectTransform.anchorMax.x <= 0.01f)
                    {
                        offset.x += leftNorm * parentW;
                    }
                    else if (_rectTransform.anchorMin.x >= 0.99f && _rectTransform.anchorMax.x >= 0.99f)
                    {
                        offset.x -= rightNorm * parentW;
                    }
                }

                if (parentH > 1f)
                {
                    if (_rectTransform.anchorMin.y <= 0.01f && _rectTransform.anchorMax.y <= 0.01f)
                    {
                        offset.y += bottomNorm * parentH;
                    }
                    else if (_rectTransform.anchorMin.y >= 0.99f && _rectTransform.anchorMax.y >= 0.99f)
                    {
                        offset.y -= topNorm * parentH;
                    }
                }
            }

            _rectTransform.anchoredPosition = _baseAnchoredPosition + offset;
        }
    }
}
