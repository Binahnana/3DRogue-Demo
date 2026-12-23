using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家受击屏幕边缘血雾闪红 HUD：监听玩家动作状态机 Hit / Dead 并驱动边缘暗角平滑闪现与淡出。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerDamageVignetteHUD : MonoBehaviour
    {
        private const float AutoFindInterval = 0.5f;

        private enum FlashPhase
        {
            Idle = 0,
            FadeIn = 1,
            Hold = 2,
            FadeOut = 3
        }

        [Header("UI 与目标引用")]
        [SerializeField] private UnityEngine.UI.Image _vignetteImage;
        [SerializeField] private PlayerController _playerController;

        [Header("闪红曲线参数")]
        [SerializeField, Range(0f, 1f)] private float _peakAlpha = 0.85f;
        [SerializeField, Range(0f, 1f)] private float _maxStackedAlpha = 0.95f;
        [SerializeField, Min(0.01f)] private float _fadeInDuration = 0.06f;
        [SerializeField, Min(0f)] private float _holdDuration = 0.08f;
        [SerializeField, Min(0.05f)] private float _fadeOutDuration = 0.85f;
        [SerializeField] private Color _tintColor = Color.white;

        private PlayerController _boundPlayer;
        private FlashPhase _phase = FlashPhase.Idle;
        private float _currentAlpha;
        private float _startAlpha;
        private float _targetAlpha;
        private float _phaseElapsed;
        private float _nextFindTime;

        /// <summary>当前边缘血雾透明度（0~1）。</summary>
        public float CurrentAlpha => _currentAlpha;

        /// <summary>当前血雾 UI 是否可见。</summary>
        public bool IsVisible => _vignetteImage != null && _vignetteImage.enabled && _currentAlpha > 0.001f;

        /// <summary>当前绑定的玩家控制器。</summary>
        public PlayerController BoundPlayer => _boundPlayer;

        private void Awake()
        {
            if (_vignetteImage == null)
            {
                _vignetteImage = GetComponent<UnityEngine.UI.Image>();
            }

            if (_vignetteImage != null)
            {
                _vignetteImage.raycastTarget = false;
            }

            ResetImmediate();
        }

        private void OnEnable()
        {
            if (_playerController != null)
            {
                BindPlayer(_playerController);
            }
            else if (_boundPlayer == null)
            {
                TryAutoFindPlayer();
            }
        }

        private void OnDisable()
        {
            UnbindPlayer();
        }

        private void Update()
        {
            if (_boundPlayer == null && Time.unscaledTime >= _nextFindTime)
            {
                TryAutoFindPlayer();
            }

            if (_phase == FlashPhase.Idle)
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
                case FlashPhase.FadeIn:
                    UpdateFadeIn(dt);
                    break;
                case FlashPhase.Hold:
                    UpdateHold(dt);
                    break;
                case FlashPhase.FadeOut:
                    UpdateFadeOut(dt);
                    break;
            }
        }

        /// <summary>
        /// 绑定目标玩家控制器并订阅其动作状态变化事件。
        /// </summary>
        public void BindPlayer(PlayerController player)
        {
            if (_boundPlayer == player)
            {
                return;
            }

            UnbindPlayer();
            _playerController = player;
            _boundPlayer = player;

            if (_boundPlayer != null)
            {
                _boundPlayer.OnActionStateChanged += HandlePlayerActionStateChanged;
            }
        }

        /// <summary>
        /// 手动触发一次屏幕边缘血雾闪红。
        /// </summary>
        public void TriggerDamageFlash(float intensity = 1f)
        {
            if (intensity <= 0f)
            {
                return;
            }

            float desired = _peakAlpha * intensity;
            float stacked = _currentAlpha > 0.01f ? _currentAlpha + _peakAlpha * 0.35f * intensity : desired;
            _targetAlpha = Mathf.Clamp(Mathf.Max(desired, stacked), 0f, _maxStackedAlpha);
            _startAlpha = _currentAlpha;
            _phaseElapsed = 0f;
            _phase = FlashPhase.FadeIn;

            ApplyVisualAlpha(_currentAlpha, forceEnable: true);
        }

        /// <summary>
        /// 立即重置血雾透明度并关闭 Image 渲染（避免多余 UI Overdraw）。
        /// </summary>
        public void ResetImmediate()
        {
            _phase = FlashPhase.Idle;
            _phaseElapsed = 0f;
            _startAlpha = 0f;
            _targetAlpha = 0f;
            _currentAlpha = 0f;
            ApplyVisualAlpha(0f, forceEnable: false);
        }

        /// <summary>
        /// 供自动化测试干净覆写 UI 引用与淡入淡出时长。
        /// </summary>
        public void ConfigureForTesting(
            UnityEngine.UI.Image vignetteImage = null,
            float? peakAlpha = null,
            float? maxStackedAlpha = null,
            float? fadeInDuration = null,
            float? holdDuration = null,
            float? fadeOutDuration = null)
        {
            if (vignetteImage != null)
            {
                _vignetteImage = vignetteImage;
                _vignetteImage.raycastTarget = false;
                ApplyVisualAlpha(_currentAlpha, _currentAlpha > 0.001f);
            }

            if (peakAlpha.HasValue) _peakAlpha = Mathf.Clamp01(peakAlpha.Value);
            if (maxStackedAlpha.HasValue) _maxStackedAlpha = Mathf.Clamp01(maxStackedAlpha.Value);
            if (fadeInDuration.HasValue) _fadeInDuration = Mathf.Max(0.01f, fadeInDuration.Value);
            if (holdDuration.HasValue) _holdDuration = Mathf.Max(0f, holdDuration.Value);
            if (fadeOutDuration.HasValue) _fadeOutDuration = Mathf.Max(0.05f, fadeOutDuration.Value);
        }

        private void UnbindPlayer()
        {
            if (_boundPlayer != null)
            {
                _boundPlayer.OnActionStateChanged -= HandlePlayerActionStateChanged;
                _boundPlayer = null;
            }
        }

        private void TryAutoFindPlayer()
        {
            _nextFindTime = Time.unscaledTime + AutoFindInterval;
            PlayerController found = FindFirstObjectByType<PlayerController>();
            if (found != null)
            {
                BindPlayer(found);
            }
        }

        private void HandlePlayerActionStateChanged(
            PlayerActionStateId previousState,
            PlayerActionStateId currentState)
        {
            if (currentState == PlayerActionStateId.Hit)
            {
                TriggerDamageFlash(1f);
            }
            else if (currentState == PlayerActionStateId.Dead)
            {
                TriggerDamageFlash(1.15f);
            }
        }

        private void UpdateFadeIn(float dt)
        {
            _phaseElapsed += dt;
            float t = _fadeInDuration > 0f ? Mathf.Clamp01(_phaseElapsed / _fadeInDuration) : 1f;
            float alpha = Mathf.Lerp(_startAlpha, _targetAlpha, t);
            ApplyVisualAlpha(alpha, forceEnable: true);

            if (t >= 1f)
            {
                _phaseElapsed = 0f;
                _phase = _holdDuration > 0f ? FlashPhase.Hold : FlashPhase.FadeOut;
                _startAlpha = _currentAlpha;
            }
        }

        private void UpdateHold(float dt)
        {
            _phaseElapsed += dt;
            if (_phaseElapsed >= _holdDuration)
            {
                _phaseElapsed = 0f;
                _startAlpha = _currentAlpha;
                _phase = FlashPhase.FadeOut;
            }
        }

        private void UpdateFadeOut(float dt)
        {
            _phaseElapsed += dt;
            float t = _fadeOutDuration > 0f ? Mathf.Clamp01(_phaseElapsed / _fadeOutDuration) : 1f;
            float inv = 1f - t;
            float alpha = _startAlpha * (inv * inv);

            if (t >= 1f || alpha <= 0.001f)
            {
                ResetImmediate();
            }
            else
            {
                ApplyVisualAlpha(alpha, forceEnable: true);
            }
        }

        private void ApplyVisualAlpha(float alpha, bool forceEnable)
        {
            _currentAlpha = Mathf.Clamp01(alpha);
            if (_vignetteImage == null)
            {
                return;
            }

            Color c = _tintColor;
            c.a = _currentAlpha;
            _vignetteImage.color = c;
            _vignetteImage.enabled = forceEnable || _currentAlpha > 0.001f;
        }
    }
}
