using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 局内背景音乐控制器：在 Run 场景启动时淡入常规战斗 BGM（normal.mp3），
    /// 并在关底 Boss 登场 / 被击败时与 Boss 战 BGM（BossBattle.mp3）平滑交叉淡入淡出。
    /// 自动跟随 AudioListener.volume 全局音量设置。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RunBgmController : MonoBehaviour
    {
        [Header("BGM 音频剪辑")]
        [SerializeField] private AudioClip _normalBgmClip;
        [SerializeField] private AudioClip _bossBgmClip;

        [Header("波次事件源（留空时自动查找）")]
        [SerializeField] private WaveSpawner _waveSpawner;

        [Header("音量与交叉淡入淡出参数")]
        [SerializeField, Range(0f, 1f)] private float _targetVolume = 0.26f;
        [SerializeField, Min(0.05f)] private float _fadeDuration = 1.2f;

        private AudioSource _primarySource;
        private AudioSource _secondarySource;
        private AudioSource _activeSource;
        private AudioSource _fadingOutSource;
        private float _fadeElapsed;
        private float _fadeOutStartVolume;
        private bool _isFading;
        private bool _isPlayingBoss;
        private bool _subscribed;

        private void Awake()
        {
            _primarySource = CreateBgmSource("BgmSource_A");
            _secondarySource = CreateBgmSource("BgmSource_B");
            _activeSource = _primarySource;
            _fadingOutSource = _secondarySource;
        }

        private void Start()
        {
            EnsureSubscribed();
            PlayClip(_normalBgmClip, isBoss: false);
        }

        private void OnEnable()
        {
            EnsureSubscribed();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (!_isFading)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _fadeElapsed += dt;
            float t = _fadeDuration > 0f ? Mathf.Clamp01(_fadeElapsed / _fadeDuration) : 1f;
            float eased = t * t * (3f - 2f * t);

            if (_activeSource != null && _activeSource.clip != null)
            {
                _activeSource.volume = Mathf.Lerp(0f, _targetVolume, eased);
            }

            if (_fadingOutSource != null)
            {
                _fadingOutSource.volume = Mathf.Lerp(_fadeOutStartVolume, 0f, eased);
            }

            if (t >= 1f)
            {
                _isFading = false;
                if (_fadingOutSource != null)
                {
                    _fadingOutSource.Stop();
                    _fadingOutSource.volume = 0f;
                }

                if (_activeSource != null && _activeSource.clip != null)
                {
                    _activeSource.volume = _targetVolume;
                }
            }
        }

        private AudioSource CreateBgmSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        private void EnsureSubscribed()
        {
            if (_subscribed)
            {
                return;
            }

            if (_waveSpawner == null)
            {
                _waveSpawner = FindFirstObjectByType<WaveSpawner>();
            }

            if (_waveSpawner == null)
            {
                return;
            }

            _waveSpawner.OnBossSpawned -= HandleBossSpawned;
            _waveSpawner.OnBossSpawned += HandleBossSpawned;
            _waveSpawner.OnBossDefeated -= HandleBossDefeated;
            _waveSpawner.OnBossDefeated += HandleBossDefeated;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed || _waveSpawner == null)
            {
                _subscribed = false;
                return;
            }

            _waveSpawner.OnBossSpawned -= HandleBossSpawned;
            _waveSpawner.OnBossDefeated -= HandleBossDefeated;
            _subscribed = false;
        }

        private void HandleBossSpawned(EnemySpawnTracker bossTracker, WaveConfig wave)
        {
            if (_bossBgmClip != null && !_isPlayingBoss)
            {
                PlayClip(_bossBgmClip, isBoss: true);
            }
        }

        private void HandleBossDefeated(EnemySpawnTracker bossTracker, WaveConfig wave)
        {
            if (_normalBgmClip != null && _isPlayingBoss)
            {
                PlayClip(_normalBgmClip, isBoss: false);
            }
        }

        private void PlayClip(AudioClip clip, bool isBoss)
        {
            if (clip == null)
            {
                return;
            }

            _isPlayingBoss = isBoss;

            // 交换主/淡出通道以实现平滑交叉过渡
            AudioSource prevActive = _activeSource;
            AudioSource nextActive = prevActive == _primarySource ? _secondarySource : _primarySource;

            _fadingOutSource = prevActive;
            _fadeOutStartVolume = prevActive != null && prevActive.isPlaying ? prevActive.volume : 0f;

            _activeSource = nextActive;
            if (_activeSource != null)
            {
                _activeSource.clip = clip;
                _activeSource.volume = 0f;
                _activeSource.Play();
            }

            _fadeElapsed = 0f;
            _isFading = true;
        }
    }
}
