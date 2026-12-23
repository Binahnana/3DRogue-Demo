using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 右上角常驻「合成说明 / 游戏设置」按钮与 ESC 菜单控制器：
    /// 打开时安全暂停游戏、波次、输入并恢复系统鼠标；关闭时还原状态。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HudUtilityMenuController : MonoBehaviour
    {
        public const int TabSynergy = 0;
        public const int TabSettings = 1;
        private const string MasterVolumePrefsKey = "GameSettings.MasterVolume";

        /// <summary>单条觉醒合成说明卡片的 UI 引用。</summary>
        public sealed class SynergyRowView
        {
            public int EvolutionId;
            public TMP_Text TitleText;
            public TMP_Text RequirementText;
            public TMP_Text StatusText;
            public TMP_Text DescriptionText;
            public Image BorderImage;
        }

        [Header("关联系统引用")]
        [SerializeField] private PlayerUpgradeState _upgradeState;
        [SerializeField] private LevelUpFlowController _levelUpFlow;
        [SerializeField] private PlayerInputHandler _inputHandler;
        [SerializeField] private WaveSpawner _waveSpawner;
        [SerializeField] private EnemySpawner _enemySpawner;
        [SerializeField] private CrosshairCursorController _crosshairCursor;

        private Canvas _menuCanvas;
        private CanvasGroup _menuCanvasGroup;
        private GameObject _synergyTabRoot;
        private GameObject _settingsTabRoot;
        private Image _synergyTabBtnBg;
        private Image _settingsTabBtnBg;
        private Slider _volumeSlider;
        private TMP_Text _volumeValueText;
        private SynergyRowView[] _synergyRows;

        private bool _isOpen;
        private int _activeTab = TabSynergy;
        private bool _didPauseTimeScale;
        private float _previousTimeScale = 1f;
        private bool _previousInputEnabled = true;
        private bool _previousCrosshairEnabled = true;

        private static readonly Color ActiveTabBg = Color.white;
        private static readonly Color InactiveTabBg = new Color(0.62f, 0.72f, 0.76f, 0.78f);
        private static readonly Color EvolvedBorder = new Color(0.965f, 0.365f, 0.435f, 1f);   // #F65D6F
        private static readonly Color ReadyBorder = new Color(0.984f, 0.784f, 0.259f, 1f);     // #FBC842
        private static readonly Color LockedBorder = new Color(0.55f, 0.72f, 0.78f, 0.65f);

        private DeathMenuController _deathMenu;

        /// <summary>当前菜单是否处于打开状态。</summary>
        public bool IsOpen => _isOpen;

        private bool IsDeathMenuActive()
        {
            if (_deathMenu == null)
            {
                _deathMenu = FindFirstObjectByType<DeathMenuController>();
            }
            return _deathMenu != null && _deathMenu.IsOpen;
        }

        private void Awake()
        {
            float savedVolume = PlayerPrefs.GetFloat(MasterVolumePrefsKey, 1f);
            AudioListener.volume = Mathf.Clamp01(savedVolume);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || IsDeathMenuActive())
            {
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                if (_isOpen)
                {
                    if (_activeTab == TabSynergy)
                    {
                        CloseMenu();
                    }
                    else
                    {
                        SwitchTab(TabSynergy);
                    }
                    return;
                }

                if (_levelUpFlow != null && _levelUpFlow.IsSelectionActive)
                {
                    return;
                }

                OpenMenu(TabSynergy);
                return;
            }

            if (!keyboard.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            if (_isOpen)
            {
                CloseMenu();
                return;
            }

            // 正在升级三选一时不抢占 ESC，避免双重暂停状态冲突。
            if (_levelUpFlow != null && _levelUpFlow.IsSelectionActive)
            {
                return;
            }

            OpenMenu(TabSettings);
        }

        private void OnDisable()
        {
            if (_isOpen)
            {
                CloseMenu();
            }
        }

        private void OnDestroy()
        {
            if (_isOpen)
            {
                CloseMenu();
            }
        }

        /// <summary>
        /// 绑定玩法组件引用。
        /// </summary>
        public void Bind(
            PlayerUpgradeState upgradeState,
            LevelUpFlowController levelUpFlow,
            PlayerInputHandler inputHandler,
            WaveSpawner waveSpawner,
            EnemySpawner enemySpawner,
            CrosshairCursorController crosshairCursor)
        {
            _upgradeState = upgradeState;
            _levelUpFlow = levelUpFlow;
            _inputHandler = inputHandler;
            _waveSpawner = waveSpawner;
            _enemySpawner = enemySpawner;
            _crosshairCursor = crosshairCursor;

            if (_isOpen && _activeTab == TabSynergy)
            {
                RefreshSynergyRows();
            }
        }

        /// <summary>
        /// 由运行时工厂注入构建好的 UI 节点引用。
        /// </summary>
        public void InitializeViews(
            Canvas menuCanvas,
            CanvasGroup menuCanvasGroup,
            GameObject synergyTabRoot,
            GameObject settingsTabRoot,
            Image synergyTabBtnBg,
            Image settingsTabBtnBg,
            Slider volumeSlider,
            TMP_Text volumeValueText,
            SynergyRowView[] synergyRows)
        {
            _menuCanvas = menuCanvas;
            _menuCanvasGroup = menuCanvasGroup;
            _synergyTabRoot = synergyTabRoot;
            _settingsTabRoot = settingsTabRoot;
            _synergyTabBtnBg = synergyTabBtnBg;
            _settingsTabBtnBg = settingsTabBtnBg;
            _volumeSlider = volumeSlider;
            _volumeValueText = volumeValueText;
            _synergyRows = synergyRows;

            if (_volumeSlider != null)
            {
                float vol = Mathf.Clamp01(AudioListener.volume);
                _volumeSlider.SetValueWithoutNotify(vol);
                UpdateVolumeLabel(vol);
            }

            SetMenuVisible(false);
        }

        /// <summary>打开指定标签页的菜单（如果升级面板正在显示则忽略）。</summary>
        public void OpenMenu(int tabIndex)
        {
            if (_levelUpFlow != null && _levelUpFlow.IsSelectionActive)
            {
                return;
            }

            bool wasClosed = !_isOpen;
            _isOpen = true;

            if (wasClosed)
            {
                EnterPausedState();
            }

            SetMenuVisible(true);
            SwitchTab(tabIndex);
        }

        /// <summary>关闭菜单并恢复游戏。</summary>
        public void CloseMenu()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            SetMenuVisible(false);
            ExitPausedState();
        }

        /// <summary>切换当前标签页（0=合成说明，1=游戏设置）。</summary>
        public void SwitchTab(int tabIndex)
        {
            _activeTab = tabIndex == TabSynergy ? TabSynergy : TabSettings;

            if (_synergyTabRoot != null)
            {
                _synergyTabRoot.SetActive(_activeTab == TabSynergy);
            }

            if (_settingsTabRoot != null)
            {
                _settingsTabRoot.SetActive(_activeTab == TabSettings);
            }

            if (_synergyTabBtnBg != null)
            {
                _synergyTabBtnBg.color = _activeTab == TabSynergy ? ActiveTabBg : InactiveTabBg;
            }

            if (_settingsTabBtnBg != null)
            {
                _settingsTabBtnBg.color = _activeTab == TabSettings ? ActiveTabBg : InactiveTabBg;
            }

            if (_activeTab == TabSynergy)
            {
                RefreshSynergyRows();
            }
        }

        /// <summary>处理主音量滑条变化。</summary>
        public void OnVolumeChanged(float value)
        {
            float clamped = Mathf.Clamp01(value);
            AudioListener.volume = clamped;
            PlayerPrefs.SetFloat(MasterVolumePrefsKey, clamped);
            UpdateVolumeLabel(clamped);
        }

        /// <summary>重新开始当前关卡。</summary>
        public void RestartGame()
        {
            CloseMenu();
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

        private void RefreshSynergyRows()
        {
            if (_synergyRows == null)
            {
                return;
            }

            for (int i = 0; i < _synergyRows.Length; i++)
            {
                SynergyRowView row = _synergyRows[i];
                if (row == null)
                {
                    continue;
                }

                UpgradeDefinition def = DefaultUpgradeTable.FindById(row.EvolutionId);
                if (def == null)
                {
                    continue;
                }

                UpgradeDefinition req1 = DefaultUpgradeTable.FindById(def.RequiredUpgradeId);
                UpgradeDefinition req2 = DefaultUpgradeTable.FindById(def.RequiredUpgradeId2);

                int s1 = _upgradeState != null ? _upgradeState.GetStackCount(def.RequiredUpgradeId) : 0;
                int s2 = _upgradeState != null ? _upgradeState.GetStackCount(def.RequiredUpgradeId2) : 0;
                int evoStack = _upgradeState != null ? _upgradeState.GetStackCount(def.Id) : 0;

                bool met1 = s1 >= def.RequiredMinStack;
                bool met2 = s2 >= def.RequiredMinStack2;

                string name1 = req1 != null ? req1.Title : $"词条#{def.RequiredUpgradeId}";
                string name2 = req2 != null ? req2.Title : $"词条#{def.RequiredUpgradeId2}";

                string color1 = met1 ? "#4ADE80" : "#94A3B8";
                string color2 = met2 ? "#4ADE80" : "#94A3B8";

                if (row.RequirementText != null)
                {
                    row.RequirementText.text =
                        $"<color={color1}>{name1} {Mathf.Min(s1, def.RequiredMinStack)}/{def.RequiredMinStack}</color>" +
                        $"  +  " +
                        $"<color={color2}>{name2} {Mathf.Min(s2, def.RequiredMinStack2)}/{def.RequiredMinStack2}</color>";
                }

                if (row.StatusText != null)
                {
                    if (evoStack > 0)
                    {
                        row.StatusText.text = "<color=#F43F5E>已激活</color>";
                    }
                    else if (met1 && met2)
                    {
                        row.StatusText.text = "<color=#FBBF24>升级池已解锁</color>";
                    }
                    else
                    {
                        row.StatusText.text = "<color=#64748B>未解锁</color>";
                    }
                }

                if (row.BorderImage != null)
                {
                    row.BorderImage.color = evoStack > 0 ? EvolvedBorder : (met1 && met2 ? ReadyBorder : LockedBorder);
                }
            }
        }

        private void UpdateVolumeLabel(float volume)
        {
            if (_volumeValueText != null)
            {
                _volumeValueText.text = $"{Mathf.RoundToInt(volume * 100f)}%";
            }
        }

        private void SetMenuVisible(bool visible)
        {
            if (_menuCanvas != null)
            {
                _menuCanvas.enabled = visible;
            }

            if (_menuCanvasGroup != null)
            {
                _menuCanvasGroup.alpha = visible ? 1f : 0f;
                _menuCanvasGroup.interactable = visible;
                _menuCanvasGroup.blocksRaycasts = visible;
            }
        }

        private void EnterPausedState()
        {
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
                _crosshairCursor.enabled = false;
            }
            else
            {
                Cursor.visible = true;
            }
        }

        private void ExitPausedState()
        {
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

            if (_crosshairCursor != null && _crosshairCursor.gameObject.activeInHierarchy)
            {
                _crosshairCursor.enabled = _previousCrosshairEnabled;
            }
        }
    }
}
