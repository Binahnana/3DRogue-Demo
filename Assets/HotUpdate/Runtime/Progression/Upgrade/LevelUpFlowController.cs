using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 肉鸽升级流程协调器：监听升级队列、安全暂停波次/时间/输入/准星、抽卡并驱动 LevelUpPanelController。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LevelUpFlowController : MonoBehaviour
    {
        public const int DefaultChoiceCount = 3;

        /// <summary>升级面板打开回调委托。</summary>
        public delegate void UpgradePanelEventHandler();

        /// <summary>词条应用成功回调委托。</summary>
        public delegate void UpgradeAppliedHandler(UpgradeDefinition definition, int newStackCount);

        public event UpgradePanelEventHandler OnUpgradePanelOpened;
        public event UpgradePanelEventHandler OnUpgradePanelClosed;
        public event UpgradeAppliedHandler OnUpgradeApplied;

        [Header("核心引用（支持 GameSession 显式注入）")]
        [SerializeField] private PlayerExperience _playerExperience;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private PlayerUpgradeState _upgradeState;
        [SerializeField] private PlayerInputHandler _inputHandler;
        [SerializeField] private WaveSpawner _waveSpawner;
        [SerializeField] private EnemySpawner _enemySpawner;
        [SerializeField] private CrosshairCursorController _crosshairCursor;
        [SerializeField] private LevelUpPanelController _panelController;

        [Header("刷新机制参数")]
        [SerializeField, Min(0)] private int _initialRerollCharges = 3;
        [SerializeField, Min(0)] private int _rerollPerWaveBonus = 1;

        private readonly UpgradeDefinition[] _currentChoices = new UpgradeDefinition[DefaultChoiceCount];
        private readonly UpgradeDefinition[] _previousChoices = new UpgradeDefinition[DefaultChoiceCount];
        private readonly int[] _currentStacks = new int[DefaultChoiceCount];
        private readonly string[] _currentSynergyCues = new string[DefaultChoiceCount];

        private int _activeChoiceCount;
        private int _pendingIndexInBatch;
        private int _pendingTotalInBatch;
        private int _rerollCharges;
        private bool _rerollInitialized;
        private int _lastRewardedWaveIndex = 1;
        private bool _isSelectionActive;
        private bool _didPauseTimeScale;
        private float _previousTimeScale = 1f;
        private bool _previousInputEnabled = true;
        private bool _previousCrosshairEnabled = true;
        private bool _isBound;

        /// <summary>当前是否正处于选卡暂停流程中。</summary>
        public bool IsSelectionActive => _isSelectionActive;

        /// <summary>当前剩余的免费刷新次数。</summary>
        public int RerollCharges => _rerollCharges;

        /// <summary>
        /// 绑定本局相关组件并订阅升级/死亡/波次事件（同玩家重复调用幂等，不重置刷新次数）。
        /// </summary>
        public void Bind(
            PlayerExperience experience,
            PlayerHealth health,
            PlayerUpgradeState upgradeState,
            PlayerInputHandler inputHandler = null,
            WaveSpawner waveSpawner = null,
            EnemySpawner enemySpawner = null,
            CrosshairCursorController crosshairCursor = null,
            LevelUpPanelController panelController = null)
        {
            bool samePlayer = _isBound && _playerExperience == experience && _upgradeState == upgradeState;

            UnbindEvents();

            _playerExperience = experience;
            _playerHealth = health;
            _upgradeState = upgradeState;
            _inputHandler = inputHandler != null ? inputHandler : (experience != null ? experience.GetComponent<PlayerInputHandler>() : null);
            _waveSpawner = waveSpawner != null ? waveSpawner : FindFirstObjectByType<WaveSpawner>();
            _enemySpawner = enemySpawner != null ? enemySpawner : FindFirstObjectByType<EnemySpawner>();
            _crosshairCursor = crosshairCursor != null ? crosshairCursor : FindFirstObjectByType<CrosshairCursorController>();
            _panelController = panelController != null ? panelController : FindFirstObjectByType<LevelUpPanelController>();

            if (!samePlayer || !_rerollInitialized)
            {
                _rerollCharges = Mathf.Max(0, _initialRerollCharges);
                _rerollInitialized = true;
                _lastRewardedWaveIndex = _waveSpawner != null && _waveSpawner.CurrentWaveIndex > 0
                    ? _waveSpawner.CurrentWaveIndex
                    : 1;
            }

            BindEvents();
            _isBound = true;

            TryBeginNextSelection();
        }

        private void Update()
        {
            if (!_isSelectionActive)
            {
                return;
            }

            if (_crosshairCursor != null && _crosshairCursor.enabled)
            {
                _crosshairCursor.enabled = false;
                CrosshairCursorController.RestoreDefaultSystemCursor();
                return;
            }

            if (!Cursor.visible || Cursor.lockState != CursorLockMode.None)
            {
                CrosshairCursorController.RestoreDefaultSystemCursor();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && _isSelectionActive)
            {
                if (_crosshairCursor != null && _crosshairCursor.enabled)
                {
                    _crosshairCursor.enabled = false;
                }

                CrosshairCursorController.RestoreDefaultSystemCursor();
            }
        }

        private void OnEnable()
        {
            if (_isBound)
            {
                BindEvents();
            }
        }

        private void OnDisable()
        {
            UnbindEvents();
            if (_isSelectionActive)
            {
                CloseAndResume();
            }
        }

        private void OnDestroy()
        {
            UnbindEvents();
            if (_isSelectionActive)
            {
                CloseAndResume();
            }
        }

        private void BindEvents()
        {
            if (_playerExperience != null)
            {
                _playerExperience.OnLevelUp -= HandleLevelUp;
                _playerExperience.OnLevelUp += HandleLevelUp;
            }

            if (_playerHealth != null)
            {
                _playerHealth.OnDied -= HandlePlayerDied;
                _playerHealth.OnDied += HandlePlayerDied;
            }

            if (_panelController != null)
            {
                _panelController.OnCardSelected -= HandleCardSelected;
                _panelController.OnCardSelected += HandleCardSelected;
                _panelController.OnRerollRequested -= HandleRerollRequested;
                _panelController.OnRerollRequested += HandleRerollRequested;
            }

            if (_waveSpawner != null)
            {
                _waveSpawner.OnWaveChanged -= HandleWaveChanged;
                _waveSpawner.OnWaveChanged += HandleWaveChanged;
                _waveSpawner.OnBossDefeated -= HandleBossDefeated;
                _waveSpawner.OnBossDefeated += HandleBossDefeated;
            }
        }

        private void UnbindEvents()
        {
            if (_playerExperience != null)
            {
                _playerExperience.OnLevelUp -= HandleLevelUp;
            }

            if (_playerHealth != null)
            {
                _playerHealth.OnDied -= HandlePlayerDied;
            }

            if (_panelController != null)
            {
                _panelController.OnCardSelected -= HandleCardSelected;
                _panelController.OnRerollRequested -= HandleRerollRequested;
            }

            if (_waveSpawner != null)
            {
                _waveSpawner.OnWaveChanged -= HandleWaveChanged;
                _waveSpawner.OnBossDefeated -= HandleBossDefeated;
            }
        }

        private void HandleWaveChanged(int waveIndex, WaveConfig wave)
        {
            if (waveIndex > _lastRewardedWaveIndex)
            {
                _lastRewardedWaveIndex = waveIndex;
                _rerollCharges += Mathf.Max(0, _rerollPerWaveBonus);
            }
        }

        private void HandleBossDefeated(EnemySpawnTracker bossTracker, WaveConfig wave)
        {
            if (_isSelectionActive)
            {
                CloseAndResume();
            }
        }

        private void HandleLevelUp(int newLevel, int pendingLevelUpCount)
        {
            if (_waveSpawner != null && _waveSpawner.IsBossDefeated)
            {
                return;
            }

            if (_playerHealth != null && !_playerHealth.IsAlive)
            {
                return;
            }

            if (_isSelectionActive)
            {
                // 连升多级时仅更新待选总数，等玩家当前选完后无缝刷新下一轮。
                _pendingTotalInBatch = Mathf.Max(_pendingTotalInBatch, _pendingIndexInBatch - 1 + pendingLevelUpCount);
                return;
            }

            TryBeginNextSelection();
        }

        private void HandlePlayerDied(PlayerHealth health)
        {
            if (_isSelectionActive)
            {
                CloseAndResume();
            }
        }

        private void TryBeginNextSelection()
        {
            if (_waveSpawner != null && _waveSpawner.IsBossDefeated)
            {
                return;
            }

            if (_playerExperience == null || _upgradeState == null)
            {
                return;
            }

            if (_playerExperience.PendingLevelUpCount <= 0)
            {
                return;
            }

            if (_playerHealth != null && !_playerHealth.IsAlive)
            {
                return;
            }

            if (_panelController == null)
            {
                _panelController = LevelUpPanelFactory.CreateOrFind();
                if (_panelController != null)
                {
                    _panelController.OnCardSelected -= HandleCardSelected;
                    _panelController.OnCardSelected += HandleCardSelected;
                    _panelController.OnRerollRequested -= HandleRerollRequested;
                    _panelController.OnRerollRequested += HandleRerollRequested;
                }
            }

            if (_panelController == null)
            {
                Debug.LogWarning("[LevelUpFlowController] 无法创建或找到 LevelUpPanelController，待选升级暂挂队列。");
                return;
            }

            RollCurrentBatch();
            if (_activeChoiceCount <= 0)
            {
                _playerExperience.ConsumePendingLevelUp();
                return;
            }

            _pendingIndexInBatch = 1;
            _pendingTotalInBatch = _playerExperience.PendingLevelUpCount;

            EnterPausedSelectionState();
            _panelController.Show(
                _currentChoices,
                _activeChoiceCount,
                _playerExperience.CurrentLevel,
                _pendingIndexInBatch,
                _pendingTotalInBatch,
                _currentStacks,
                _rerollCharges,
                _currentSynergyCues);

            OnUpgradePanelOpened?.Invoke();
        }

        /// <summary>尝试消耗 1 次刷新次数重抽当前候选升级卡（自动去重上一轮卡片）。</summary>
        public bool TryRerollCurrentChoices()
        {
            if (!_isSelectionActive || _rerollCharges <= 0 || _panelController == null)
            {
                return false;
            }

            int prevCount = _activeChoiceCount;
            for (int i = 0; i < _previousChoices.Length; i++)
            {
                _previousChoices[i] = i < prevCount ? _currentChoices[i] : null;
            }

            _rerollCharges--;
            RollCurrentBatch(_previousChoices, prevCount);
            if (_activeChoiceCount <= 0)
            {
                RollCurrentBatch(null, 0);
            }

            if (_activeChoiceCount > 0)
            {
                int currentLevel = _playerExperience != null ? _playerExperience.CurrentLevel : 1;
                _panelController.RefreshChoices(
                    _currentChoices,
                    _activeChoiceCount,
                    currentLevel,
                    _pendingIndexInBatch,
                    _pendingTotalInBatch,
                    _currentStacks,
                    _rerollCharges,
                    _currentSynergyCues);
            }

            return true;
        }

        private void HandleRerollRequested()
        {
            TryRerollCurrentChoices();
        }

        private void HandleCardSelected(int cardIndex)
        {
            if (!_isSelectionActive || cardIndex < 0 || cardIndex >= _activeChoiceCount)
            {
                return;
            }

            UpgradeDefinition chosen = _currentChoices[cardIndex];
            if (chosen != null && _upgradeState != null && _upgradeState.ApplyUpgrade(chosen.Id))
            {
                int newStack = _upgradeState.GetStackCount(chosen.Id);
                OnUpgradeApplied?.Invoke(chosen, newStack);
            }

            if (_playerExperience != null)
            {
                _playerExperience.ConsumePendingLevelUp();
            }

            if ((_waveSpawner == null || !_waveSpawner.IsBossDefeated) &&
                _playerExperience != null &&
                _playerExperience.PendingLevelUpCount > 0 &&
                (_playerHealth == null || _playerHealth.IsAlive))
            {
                RollCurrentBatch();
                if (_activeChoiceCount > 0)
                {
                    _pendingIndexInBatch++;
                    _pendingTotalInBatch = Mathf.Max(_pendingTotalInBatch, _pendingIndexInBatch - 1 + _playerExperience.PendingLevelUpCount);
                    _panelController.RefreshChoices(
                        _currentChoices,
                        _activeChoiceCount,
                        _playerExperience.CurrentLevel,
                        _pendingIndexInBatch,
                        _pendingTotalInBatch,
                        _currentStacks,
                        _rerollCharges,
                        _currentSynergyCues);
                    return;
                }
            }

            CloseAndResume();
        }

        private void RollCurrentBatch(UpgradeDefinition[] excludedPrevious = null, int excludedCount = 0)
        {
            int currentLevel = _playerExperience != null ? _playerExperience.CurrentLevel : 1;
            int currentWaveIndex = _waveSpawner != null ? _waveSpawner.CurrentWaveIndex : 0;
            float elapsedSeconds = _waveSpawner != null
                ? _waveSpawner.ElapsedTime
                : (_enemySpawner != null ? _enemySpawner.ElapsedSurvivalTime : -1f);
            _activeChoiceCount = UpgradeRoller.RollChoices(
                DefaultUpgradeTable.All,
                _upgradeState,
                _playerHealth,
                currentLevel,
                _currentChoices,
                DefaultChoiceCount,
                excludedPrevious,
                excludedCount,
                currentWaveIndex,
                elapsedSeconds);

            for (int i = 0; i < _currentStacks.Length; i++)
            {
                if (i < _activeChoiceCount && _currentChoices[i] != null)
                {
                    int id = _currentChoices[i].Id;
                    _currentStacks[i] = _upgradeState != null ? _upgradeState.GetStackCount(id) : 0;
                    _currentSynergyCues[i] = DefaultUpgradeTable.BuildEvolutionCueText(id, _upgradeState, elapsedSeconds);
                }
                else
                {
                    _currentStacks[i] = 0;
                    _currentSynergyCues[i] = string.Empty;
                }
            }
        }

        private void EnterPausedSelectionState()
        {
            _isSelectionActive = true;

            if (!_didPauseTimeScale)
            {
                _previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                _didPauseTimeScale = true;
            }

            if (_waveSpawner != null)
            {
                _waveSpawner.SetPaused(true);
            }

            if (_enemySpawner != null)
            {
                _enemySpawner.SetSpawningPaused(true);
            }

            if (_inputHandler != null)
            {
                _previousInputEnabled = _inputHandler.InputEnabled;
                _inputHandler.InputEnabled = false;
            }

            if (_crosshairCursor == null)
            {
                _crosshairCursor = FindFirstObjectByType<CrosshairCursorController>();
            }

            if (_crosshairCursor != null)
            {
                _previousCrosshairEnabled = _crosshairCursor.enabled;
                // 禁用准星控制器会自动触发 OnDisable() 恢复系统鼠标指针。
                _crosshairCursor.enabled = false;
            }

            CrosshairCursorController.RestoreDefaultSystemCursor();
        }

        private void CloseAndResume()
        {
            _isSelectionActive = false;

            if (_panelController != null)
            {
                _panelController.Hide();
            }

            if (_didPauseTimeScale)
            {
                Time.timeScale = _previousTimeScale;
                _didPauseTimeScale = false;
            }

            if (_waveSpawner != null)
            {
                _waveSpawner.SetPaused(false);
            }

            if (_enemySpawner != null)
            {
                _enemySpawner.SetSpawningPaused(false);
            }

            if (_inputHandler != null)
            {
                _inputHandler.InputEnabled = _previousInputEnabled;
            }

            DeathMenuController deathMenu = FindFirstObjectByType<DeathMenuController>();
            HudUtilityMenuController utilityMenu = FindFirstObjectByType<HudUtilityMenuController>();
            bool otherMenuOpen = (deathMenu != null && deathMenu.IsOpen) ||
                                 (utilityMenu != null && utilityMenu.IsOpen);

            if (!otherMenuOpen &&
                _crosshairCursor != null &&
                _crosshairCursor.gameObject.activeInHierarchy)
            {
                _crosshairCursor.enabled = _previousCrosshairEnabled;
            }

            OnUpgradePanelClosed?.Invoke();
        }
    }
}
