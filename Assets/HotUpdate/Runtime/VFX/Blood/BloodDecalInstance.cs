using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Game.HotUpdate
{
    /// <summary>
    /// 单个池化血液贴花实例：封装 URP DecalProjector 并驱动扩散、停留与平滑淡出生命周期。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DecalProjector))]
    public sealed class BloodDecalInstance : MonoBehaviour
    {
        /// <summary>贴花生命周期结束回调（HybridCLR 安全自定义委托）。</summary>
        public delegate void DecalExpiredHandler(BloodDecalInstance instance);

        private enum LifecyclePhase
        {
            Inactive = 0,
            Expanding = 1,
            Holding = 2,
            FadingOut = 3
        }

        private DecalProjector _projector;
        private LifecyclePhase _phase = LifecyclePhase.Inactive;
        private Vector3 _targetSize;
        private float _initialScaleFactor = 1f;
        private float _expandDuration;
        private float _holdDuration;
        private float _fadeOutDuration;
        private float _fadeStartValue = 1f;
        private float _elapsedInPhase;
        private float _activationTime;
        private int _drawOrder;
        private bool _isPermanentHold;

        /// <summary>内部 URP DecalProjector 组件。</summary>
        public DecalProjector Projector
        {
            get
            {
                if (_projector == null)
                {
                    _projector = GetComponent<DecalProjector>();
                }

                return _projector;
            }
        }

        /// <summary>当前是否处于活跃显示状态。</summary>
        public bool IsActive => _phase != LifecyclePhase.Inactive && gameObject.activeSelf;

        /// <summary>当前贴花透明度系数（0~1）。</summary>
        public float CurrentFadeFactor => Projector != null ? Projector.fadeFactor : 0f;

        /// <summary>当前投影盒目标尺寸。</summary>
        public Vector3 TargetSize => _targetSize;

        /// <summary>当前投影盒实际尺寸。</summary>
        public Vector3 CurrentSize => Projector != null ? Projector.size : Vector3.zero;

        /// <summary>最近一次激活的游戏时间。</summary>
        public float ActivationTime => _activationTime;

        /// <summary>当前渲染排序层级。</summary>
        public int DrawOrder => _drawOrder;

        /// <summary>生命周期结束并请求归还对象池时触发。</summary>
        public event DecalExpiredHandler OnExpired;

        private void Awake()
        {
            if (_projector == null)
            {
                _projector = GetComponent<DecalProjector>();
            }
        }

        /// <summary>
        /// 激活并初始化本次血迹投射参数。
        /// </summary>
        public void Activate(
            Material material,
            Vector3 position,
            Quaternion rotation,
            Vector3 targetSize,
            float initialScaleFactor,
            float expandDuration,
            float holdDuration,
            float fadeOutDuration,
            int drawOrder)
        {
            DecalProjector projector = Projector;
            transform.SetPositionAndRotation(position, rotation);

            _targetSize = new Vector3(
                Mathf.Max(0.05f, targetSize.x),
                Mathf.Max(0.05f, targetSize.y),
                Mathf.Max(0.05f, targetSize.z));
            _initialScaleFactor = Mathf.Clamp(initialScaleFactor, 0.05f, 1f);
            _expandDuration = Mathf.Max(0f, expandDuration);
            _holdDuration = holdDuration;
            _isPermanentHold = holdDuration <= 0f;
            _fadeOutDuration = Mathf.Max(0.01f, fadeOutDuration);
            _fadeStartValue = 1f;
            _elapsedInPhase = 0f;
            _activationTime = Time.time;
            _drawOrder = drawOrder;

            if (projector != null)
            {
                projector.material = material;
                projector.drawDistance = 80f;
                projector.scaleMode = DecalScaleMode.InheritFromHierarchy;
                projector.fadeFactor = 1f;

                float startScale = _expandDuration > 0f && _initialScaleFactor < 0.999f ? _initialScaleFactor : 1f;
                ApplyProjectorSize(
                    _targetSize.x * startScale,
                    _targetSize.y * startScale,
                    _targetSize.z);
                projector.enabled = true;
            }

            if (_expandDuration > 0f && _initialScaleFactor < 0.999f)
            {
                _phase = LifecyclePhase.Expanding;
            }
            else
            {
                _phase = LifecyclePhase.Holding;
            }

            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 请求快速淡出回收（若已处于非活跃状态则忽略）。
        /// </summary>
        public void BeginFastFadeOut(float duration)
        {
            if (_phase == LifecyclePhase.Inactive)
            {
                return;
            }

            _fadeStartValue = Mathf.Max(0f, CurrentFadeFactor);
            _fadeOutDuration = Mathf.Max(0.01f, duration);
            _elapsedInPhase = 0f;
            _isPermanentHold = false;
            _phase = LifecyclePhase.FadingOut;

            if (_fadeStartValue <= 0.001f)
            {
                ExpireAndNotify();
            }
        }

        /// <summary>
        /// 立即归零并隐藏回池（不触发 OnExpired 回调）。
        /// </summary>
        public void DeactivateImmediate()
        {
            _phase = LifecyclePhase.Inactive;
            _elapsedInPhase = 0f;
            _isPermanentHold = false;

            if (_projector != null)
            {
                _projector.fadeFactor = 0f;
                _projector.enabled = false;
            }

            if (gameObject.activeSelf)
            {
                gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (_phase == LifecyclePhase.Inactive)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            switch (_phase)
            {
                case LifecyclePhase.Expanding:
                    UpdateExpanding(dt);
                    break;
                case LifecyclePhase.Holding:
                    UpdateHolding(dt);
                    break;
                case LifecyclePhase.FadingOut:
                    UpdateFadingOut(dt);
                    break;
            }
        }

        private void UpdateExpanding(float dt)
        {
            _elapsedInPhase += dt;
            float t = _expandDuration > 0f ? Mathf.Clamp01(_elapsedInPhase / _expandDuration) : 1f;
            float eased = EaseOutCubic(t);
            float scale = Mathf.Lerp(_initialScaleFactor, 1f, eased);
            ApplyProjectorSize(_targetSize.x * scale, _targetSize.y * scale, _targetSize.z);

            if (t >= 1f)
            {
                _elapsedInPhase = 0f;
                _phase = LifecyclePhase.Holding;
            }
        }

        private void UpdateHolding(float dt)
        {
            if (_isPermanentHold)
            {
                return;
            }

            _elapsedInPhase += dt;
            if (_elapsedInPhase >= _holdDuration)
            {
                _elapsedInPhase = 0f;
                _fadeStartValue = Mathf.Max(0f, CurrentFadeFactor);
                _phase = LifecyclePhase.FadingOut;
            }
        }

        private void UpdateFadingOut(float dt)
        {
            _elapsedInPhase += dt;
            float t = _fadeOutDuration > 0f ? Mathf.Clamp01(_elapsedInPhase / _fadeOutDuration) : 1f;
            float fade = Mathf.Lerp(_fadeStartValue, 0f, t);

            if (_projector != null)
            {
                _projector.fadeFactor = fade;
            }

            if (t >= 1f)
            {
                ExpireAndNotify();
            }
        }

        private void ExpireAndNotify()
        {
            DeactivateImmediate();
            OnExpired?.Invoke(this);
        }

        private void ApplyProjectorSize(float width, float height, float depth)
        {
            DecalProjector projector = Projector;
            if (projector == null)
            {
                return;
            }

            projector.size = new Vector3(width, height, depth);
            projector.pivot = new Vector3(0f, 0f, depth * 0.5f);
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }
    }
}
