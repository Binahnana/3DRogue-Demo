using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.HotUpdate
{
    /// <summary>
    /// 死亡结算菜单控制器：监听 PlayerHealth.OnDied 与击杀统计，延迟展示统一科幻切角死亡面板并暂停游戏。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DeathMenuController : MonoBehaviour
    {
        [Header("显示延迟（unscaled）")]
        [SerializeField, Min(0f)] private float _showDelay = 0.85f;

        private PlayerHealth _playerHealth;
        private PlayerExperience _playerExperience;
        private PlayerInputHandler _inputHandler;
        private WaveSpawner _waveSpawner;
        private EnemySpawner _enemySpawner;
        private CrosshairCursorController _crosshairCursor;

        private Canvas _menuCanvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _modalRoot;
        private TMP_Text _survivalTimeText;
        private TMP_Text _waveText;
        private TMP_Text _levelText;
        private TMP_Text _killsText;

        private int _killCount;
        private float _survivalSeconds;
        private bool _isCountingSurvival;
        private bool _isWaitingToShow;
        private float _showDelayTimer;
        private bool _isOpen;
        private float _openElapsed;
        private bool _isSubscribedHealth;
        private bool _isSubscribedSpawner;

        /// <summary>死亡菜单当前是否已打开。</summary>
        public bool IsOpen => _isOpen;

        /// <summary>本局累计击杀数。</summary>
        public int KillCount => _killCount;

        /// <summary>绑定本局组件并开始统计存活时长与击杀。</summary>
        public void Bind(
            PlayerHealth playerHealth,
            PlayerExperience playerExperience,
            PlayerInputHandler inputHandler,
            WaveSpawner waveSpawner,
            EnemySpawner enemySpawner,
            CrosshairCursorController crosshairCursor)
        {
            UnsubscribeEvents();

            _playerHealth = playerHealth;
            _playerExperience = playerExperience;
            _inputHandler = inputHandler;
            _waveSpawner = waveSpawner;
            _enemySpawner = enemySpawner;
            _crosshairCursor = crosshairCursor;

            _killCount = 0;
            _survivalSeconds = 0f;
            _isCountingSurvival = playerHealth != null && playerHealth.IsAlive;
            _isWaitingToShow = false;
            _isOpen = false;
            SetVisible(false);

            SubscribeEvents();
        }

        /// <summary>由运行时工厂注入 UI 节点引用。</summary>
        public void InitializeViews(
            Canvas menuCanvas,
            CanvasGroup canvasGroup,
            RectTransform modalRoot,
            TMP_Text survivalTimeText,
            TMP_Text waveText,
            TMP_Text levelText,
            TMP_Text killsText)
        {
            _menuCanvas = menuCanvas;
            _canvasGroup = canvasGroup;
            _modalRoot = modalRoot;
            _survivalTimeText = survivalTimeText;
            _waveText = waveText;
            _levelText = levelText;
            _killsText = killsText;

            SetVisible(false);
        }

        private void Update()
        {
            if (_isCountingSurvival && !_isOpen && !_isWaitingToShow)
            {
                _survivalSeconds += Time.deltaTime;
            }

            if (_isWaitingToShow)
            {
                _showDelayTimer -= Time.unscaledDeltaTime;
                if (_showDelayTimer <= 0f)
                {
                    _isWaitingToShow = false;
                    OpenDeathMenu();
                }
                return;
            }

            if (_isOpen && _openElapsed < 0.25f)
            {
                _openElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_openElapsed / 0.20f);
                float eased = 1f - (1f - t) * (1f - t);
                if (_canvasGroup != null)
                {
                    _canvasGroup.alpha = eased;
                }

                if (_modalRoot != null)
                {
                    float s = Mathf.Lerp(0.93f, 1f, eased);
                    _modalRoot.localScale = new Vector3(s, s, 1f);
                }
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (_isOpen)
            {
                Time.timeScale = 1f;
            }
        }

        /// <summary>重新开始当前关卡。</summary>
        public void RestartGame()
        {
            _isOpen = false;
            _isWaitingToShow = false;
            SetVisible(false);
            Time.timeScale = 1f;

            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid())
            {
                SceneManager.LoadScene(active.buildIndex);
            }
        }

        /// <summary>退出游戏。</summary>
        public void QuitGame()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void SubscribeEvents()
        {
            if (_playerHealth != null && !_isSubscribedHealth)
            {
                _playerHealth.OnDied += HandlePlayerDied;
                _isSubscribedHealth = true;
            }

            if (_enemySpawner != null && !_isSubscribedSpawner)
            {
                _enemySpawner.OnEnemyKilled += HandleEnemyKilled;
                _isSubscribedSpawner = true;
            }
        }

        private void UnsubscribeEvents()
        {
            if (_playerHealth != null && _isSubscribedHealth)
            {
                _playerHealth.OnDied -= HandlePlayerDied;
            }
            _isSubscribedHealth = false;

            if (_enemySpawner != null && _isSubscribedSpawner)
            {
                _enemySpawner.OnEnemyKilled -= HandleEnemyKilled;
            }
            _isSubscribedSpawner = false;
        }

        private void HandleEnemyKilled(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition)
        {
            _killCount++;
        }

        private void HandlePlayerDied(PlayerHealth health)
        {
            if (_isOpen || _isWaitingToShow)
            {
                return;
            }

            _isCountingSurvival = false;
            _isWaitingToShow = true;
            _showDelayTimer = _showDelay;
        }

        private void OpenDeathMenu()
        {
            _isOpen = true;
            _openElapsed = 0f;

            // 先关闭可能打开的 ESC/TAB 菜单
            var utilityMenu = FindFirstObjectByType<HudUtilityMenuController>();
            if (utilityMenu != null && utilityMenu.IsOpen)
            {
                utilityMenu.CloseMenu();
            }

            Time.timeScale = 0f;
            _waveSpawner?.SetPaused(true);
            _enemySpawner?.SetSpawningPaused(true);

            if (_inputHandler != null)
            {
                _inputHandler.InputEnabled = false;
            }

            if (_crosshairCursor != null)
            {
                _crosshairCursor.enabled = false;
            }
            else
            {
                Cursor.visible = true;
            }

            RefreshStats();
            SetVisible(true);

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
            }

            if (_modalRoot != null)
            {
                _modalRoot.localScale = new Vector3(0.93f, 0.93f, 1f);
            }
        }

        private void RefreshStats()
        {
            int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(_survivalSeconds));
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            if (_survivalTimeText != null)
            {
                _survivalTimeText.text = $"{mins:00}:{secs:00}";
            }

            int wave = _waveSpawner != null ? Mathf.Max(1, _waveSpawner.CurrentWaveIndex) : 1;
            if (_waveText != null)
            {
                _waveText.text = $"第 {wave} 波";
            }

            int level = _playerExperience != null ? _playerExperience.CurrentLevel : 1;
            if (_levelText != null)
            {
                _levelText.text = $"Lv.{level}";
            }

            if (_killsText != null)
            {
                _killsText.text = _killCount.ToString();
            }
        }

        private void SetVisible(bool visible)
        {
            if (_menuCanvas != null)
            {
                _menuCanvas.enabled = visible;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = visible ? 1f : 0f;
                _canvasGroup.interactable = visible;
                _canvasGroup.blocksRaycasts = visible;
            }
        }
    }
}
