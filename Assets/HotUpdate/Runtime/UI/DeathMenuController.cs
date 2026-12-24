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
        [SerializeField, Min(0f)] private float _victoryShowDelay = 1.15f;

        private PlayerHealth _playerHealth;
        private PlayerExperience _playerExperience;
        private PlayerInputHandler _inputHandler;
        private WaveSpawner _waveSpawner;
        private EnemySpawner _enemySpawner;
        private CrosshairCursorController _crosshairCursor;
        private PlayerUpgradeState _upgradeState;

        private Canvas _menuCanvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _modalRoot;
        private TMP_Text _titleText;
        private TMP_Text _subTitleText;
        private TMP_Text _survivalTimeText;
        private TMP_Text _waveText;
        private TMP_Text _levelText;
        private TMP_Text _killsText;
        private TMP_Text _buildSummaryText;

        private bool _hasBoundOnce;
        private int _killCount;
        private float _survivalSeconds;
        private bool _isCountingSurvival;
        private bool _isWaitingToShow;
        private float _showDelayTimer;
        private bool _isOpen;
        private bool _isVictory;
        private float _openElapsed;
        private bool _isSubscribedHealth;
        private bool _isSubscribedSpawner;
        private bool _isSubscribedWaveSpawner;

        /// <summary>结算菜单当前是否已打开。</summary>
        public bool IsOpen => _isOpen;

        /// <summary>当前结算状态是否为通关胜利。</summary>
        public bool IsVictory => _isVictory;

        /// <summary>本局准确存活时长（秒，与波次/刷怪计时取最大值）。</summary>
        public float SurvivalSeconds => GetAccurateSurvivalSeconds();

        /// <summary>本局准确击杀数（与刷怪器统计取最大值）。</summary>
        public int AccurateKillCount => GetAccurateKillCount();

        /// <summary>本局累计击杀数。</summary>
        public int KillCount => _killCount;

        /// <summary>绑定本局组件并开始统计存活时长与击杀（对同一局重复调用幂等，不会清零统计）。</summary>
        public void Bind(
            PlayerHealth playerHealth,
            PlayerExperience playerExperience,
            PlayerInputHandler inputHandler,
            WaveSpawner waveSpawner,
            EnemySpawner enemySpawner,
            CrosshairCursorController crosshairCursor,
            PlayerUpgradeState upgradeState = null)
        {
            bool sameSessionTargets = _hasBoundOnce &&
                                      _playerHealth == playerHealth &&
                                      _enemySpawner == enemySpawner &&
                                      _waveSpawner == waveSpawner &&
                                      _playerExperience == playerExperience;

            if (sameSessionTargets)
            {
                if (_inputHandler == null && inputHandler != null)
                {
                    _inputHandler = inputHandler;
                }

                if (_crosshairCursor == null && crosshairCursor != null)
                {
                    _crosshairCursor = crosshairCursor;
                }

                if (_upgradeState == null && upgradeState != null)
                {
                    _upgradeState = upgradeState;
                }
                else if (_upgradeState == null && _playerHealth != null)
                {
                    _upgradeState = _playerHealth.GetComponent<PlayerUpgradeState>();
                }

                SubscribeEvents();
                return;
            }

            UnsubscribeEvents();

            _playerHealth = playerHealth;
            _playerExperience = playerExperience;
            _inputHandler = inputHandler;
            _waveSpawner = waveSpawner;
            _enemySpawner = enemySpawner;
            _crosshairCursor = crosshairCursor;
            _upgradeState = upgradeState != null
                ? upgradeState
                : (_playerHealth != null ? _playerHealth.GetComponent<PlayerUpgradeState>() : null);

            _hasBoundOnce = true;
            _killCount = 0;
            _survivalSeconds = 0f;
            _isVictory = false;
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
            TMP_Text killsText,
            TMP_Text titleText = null,
            TMP_Text subTitleText = null,
            TMP_Text buildSummaryText = null)
        {
            _menuCanvas = menuCanvas;
            _canvasGroup = canvasGroup;
            _modalRoot = modalRoot;
            _survivalTimeText = survivalTimeText;
            _waveText = waveText;
            _levelText = levelText;
            _killsText = killsText;
            _titleText = titleText;
            _subTitleText = subTitleText;
            _buildSummaryText = buildSummaryText;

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

            if (_isOpen)
            {
                if (_crosshairCursor != null && _crosshairCursor.enabled)
                {
                    _crosshairCursor.enabled = false;
                    CrosshairCursorController.RestoreDefaultSystemCursor();
                }
                else if (!Cursor.visible || Cursor.lockState != CursorLockMode.None)
                {
                    CrosshairCursorController.RestoreDefaultSystemCursor();
                }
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

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && _isOpen)
            {
                if (_crosshairCursor != null && _crosshairCursor.enabled)
                {
                    _crosshairCursor.enabled = false;
                }

                CrosshairCursorController.RestoreDefaultSystemCursor();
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

            if (HotUpdateBootstrap.Instance != null && Game.AoT.ResourceCenter.IsLocationValid(HotUpdateEntry.GameplaySceneLocation))
            {
                HotUpdateBootstrap.Instance.EnterGameplayScene(HotUpdateEntry.GameplaySceneLocation);
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid())
            {
                SceneManager.LoadScene(active.buildIndex);
            }
        }

        /// <summary>返回主菜单场景。</summary>
        public void ReturnToMainMenu()
        {
            _isOpen = false;
            _isWaitingToShow = false;
            SetVisible(false);
            Time.timeScale = 1f;
            CrosshairCursorController.RestoreDefaultSystemCursor();

            if (HotUpdateBootstrap.Instance != null)
            {
                HotUpdateBootstrap.Instance.ReturnToStartMenu();
            }
            else
            {
                SceneManager.LoadScene(HotUpdateEntry.StartMenuSceneLocation, LoadSceneMode.Single);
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

            if (_waveSpawner != null && !_isSubscribedWaveSpawner)
            {
                _waveSpawner.OnBossDefeated += HandleBossDefeated;
                _isSubscribedWaveSpawner = true;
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

            if (_waveSpawner != null && _isSubscribedWaveSpawner)
            {
                _waveSpawner.OnBossDefeated -= HandleBossDefeated;
            }
            _isSubscribedWaveSpawner = false;
        }

        private void HandleEnemyKilled(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition)
        {
            _killCount++;
        }

        private void HandleBossDefeated(EnemySpawnTracker bossTracker, WaveConfig wave)
        {
            if (_isOpen || _isWaitingToShow || _isVictory)
            {
                return;
            }

            _isVictory = true;
            _isCountingSurvival = false;
            _isWaitingToShow = true;
            _showDelayTimer = _victoryShowDelay;
        }

        private void HandlePlayerDied(PlayerHealth health)
        {
            if (_isOpen || _isWaitingToShow || _isVictory)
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

            // 先关闭可能打开的 ESC/TAB 菜单与升级面板
            var utilityMenu = FindFirstObjectByType<HudUtilityMenuController>();
            if (utilityMenu != null && utilityMenu.IsOpen)
            {
                utilityMenu.CloseMenu();
            }

            var levelUpPanel = FindFirstObjectByType<LevelUpPanelController>();
            if (levelUpPanel != null && levelUpPanel.IsOpen)
            {
                levelUpPanel.Hide();
            }

            Time.timeScale = 0f;
            _waveSpawner?.SetPaused(true);
            _enemySpawner?.SetSpawningPaused(true);

            if (_inputHandler != null)
            {
                _inputHandler.InputEnabled = false;
            }

            if (_crosshairCursor == null)
            {
                _crosshairCursor = FindFirstObjectByType<CrosshairCursorController>();
            }

            if (_crosshairCursor != null)
            {
                _crosshairCursor.enabled = false;
            }

            CrosshairCursorController.RestoreDefaultSystemCursor();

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
            if (_titleText != null)
            {
                if (_isVictory)
                {
                    _titleText.text = "作战胜利";
                    _titleText.color = SciFiMenuStyle.AccentGold;
                }
                else
                {
                    _titleText.text = "已阵亡";
                    _titleText.color = SciFiMenuStyle.DangerColor;
                }
            }

            if (_subTitleText != null)
            {
                _subTitleText.text = _isVictory
                    ? "终焉战将已被清除，防线守卫成功！本局作战记录："
                    : "防线已失守，本局作战记录：";
            }

            int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(GetAccurateSurvivalSeconds()));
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
                _killsText.text = GetAccurateKillCount().ToString();
            }

            if (_buildSummaryText != null)
            {
                if (_upgradeState == null && _playerHealth != null)
                {
                    _upgradeState = _playerHealth.GetComponent<PlayerUpgradeState>();
                }

                int ownedKinds = 0;
                int ownedEvolutions = 0;
                int totalEvolutions = 0;
                var all = DefaultUpgradeTable.All;
                for (int i = 0; i < all.Count; i++)
                {
                    UpgradeDefinition def = all[i];
                    if (def == null)
                    {
                        continue;
                    }

                    bool hasUpgrade = _upgradeState != null && _upgradeState.GetStackCount(def.Id) > 0;
                    if (hasUpgrade)
                    {
                        ownedKinds++;
                    }

                    if (def.IsEvolution)
                    {
                        totalEvolutions++;
                        if (hasUpgrade)
                        {
                            ownedEvolutions++;
                        }
                    }
                }

                _buildSummaryText.text = $"词条 {ownedKinds} 项 · 觉醒 {ownedEvolutions}/{totalEvolutions}";
            }
        }

        private float GetAccurateSurvivalSeconds()
        {
            float waveElapsed = _waveSpawner != null ? _waveSpawner.ElapsedTime : 0f;
            float spawnerElapsed = _enemySpawner != null ? _enemySpawner.ElapsedSurvivalTime : 0f;
            return Mathf.Max(_survivalSeconds, Mathf.Max(waveElapsed, spawnerElapsed));
        }

        private int GetAccurateKillCount()
        {
            int spawnerKills = _enemySpawner != null ? _enemySpawner.TotalKilledCount : 0;
            int total = Mathf.Max(_killCount, spawnerKills);
            if (_isVictory &&
                _waveSpawner != null &&
                _waveSpawner.ActiveBossTracker != null &&
                !_waveSpawner.ActiveBossTracker.IsKilled)
            {
                total++;
            }

            return total;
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
