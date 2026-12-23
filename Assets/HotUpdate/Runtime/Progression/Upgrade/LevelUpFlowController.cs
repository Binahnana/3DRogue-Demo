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

        private readonly UpgradeDefinition[] _currentChoices = new UpgradeDefinition[DefaultChoiceCount];
        private readonly int[] _currentStacks = new int[DefaultChoiceCount];

        private int _activeChoiceCount;
        private int _pendingIndexInBatch;
        private int _pendingTotalInBatch;
        private bool _isSelectionActive;
        private bool _didPauseTimeScale;
        private float _previousTimeScale = 1f;
        private bool _previousInputEnabled = true;
        private bool _previousCrosshairEnabled = true;
        private bool _isBound;

        /// <summary>当前是否正处于选卡暂停流程中。</summary>
        public bool IsSelectionActive => _isSelectionActive;

        /// <summary>
        /// 绑定本局相关组件并订阅升级/死亡事件。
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
            UnbindEvents();

            _playerExperience = experience;
            _playerHealth = health;
            _upgradeState = upgradeState;
            _inputHandler = inputHandler != null ? inputHandler : (experience != null ? experience.GetComponent<PlayerInputHandler>() : null);
            _waveSpawner = waveSpawner != null ? waveSpawner : FindFirstObjectByType<WaveSpawner>();
            _enemySpawner = enemySpawner != null ? enemySpawner : FindFirstObjectByType<EnemySpawner>();
            _crosshairCursor = crosshairCursor != null ? crosshairCursor : FindFirstObjectByType<CrosshairCursorController>();
            _panelController = panelController != null ? panelController : FindFirstObjectByType<LevelUpPanelController>();

            BindEvents();
            _isBound = true;

            TryBeginNextSelection();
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
            }
        }

        private void HandleLevelUp(int newLevel, int pendingLevelUpCount)
        {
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
                _panelController = FindFirstObjectByType<LevelUpPanelController>();
                if (_panelController != null)
                {
                    _panelController.OnCardSelected -= HandleCardSelected;
                    _panelController.OnCardSelected += HandleCardSelected;
                }
            }

            if (_panelController == null)
            {
                Debug.LogWarning("[LevelUpFlowController] 场景中未找到 LevelUpPanelController，待选升级暂挂队列。");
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
                _currentStacks);

            OnUpgradePanelOpened?.Invoke();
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

            if (_playerExperience != null &&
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
                        _currentStacks);
                    return;
                }
            }

            CloseAndResume();
        }

        private void RollCurrentBatch()
        {
            int currentLevel = _playerExperience != null ? _playerExperience.CurrentLevel : 1;
            _activeChoiceCount = UpgradeRoller.RollChoices(
                DefaultUpgradeTable.All,
                _upgradeState,
                _playerHealth,
                currentLevel,
                _currentChoices,
                DefaultChoiceCount);

            for (int i = 0; i < _activeChoiceCount; i++)
            {
                _currentStacks[i] = _upgradeState != null && _currentChoices[i] != null
                    ? _upgradeState.GetStackCount(_currentChoices[i].Id)
                    : 0;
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

            if (_crosshairCursor != null)
            {
                _previousCrosshairEnabled = _crosshairCursor.enabled;
                // 禁用准星控制器会自动触发 OnDisable() 恢复系统鼠标指针。
                _crosshairCursor.enabled = false;
            }
            else
            {
                Cursor.visible = true;
            }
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

            if (_crosshairCursor != null)
            {
                _crosshairCursor.enabled = _previousCrosshairEnabled;
            }

            OnUpgradePanelClosed?.Invoke();
        }
    }
}
