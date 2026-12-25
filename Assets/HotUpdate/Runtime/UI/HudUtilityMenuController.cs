using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 右上角常驻「构筑/合成 / 游戏设置」按钮与 TAB/ESC 菜单控制器：
    /// 打开时安全暂停游戏、波次、输入并恢复系统鼠标；关闭时还原状态。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HudUtilityMenuController : MonoBehaviour
    {
        public const int TabSynergy = 0;
        public const int TabSettings = 1;
        public const int TabBuild = 2;

        internal const float SynergyCardHeight = 104f;
        internal const float SynergyCardSpacing = 12f;
        private const float BuildRowHeight = 86f;
        private const float BuildRowSpacing = 10f;
        private const string MasterVolumePrefsKey = "GameSettings.MasterVolume";

        /// <summary>单条觉醒合成说明卡片的 UI 引用。</summary>
        public sealed class SynergyRowView
        {
            public int EvolutionId;
            public int OriginalOrder;
            public RectTransform CardRect;
            public TMP_Text TitleText;
            public TMP_Text RequirementText;
            public TMP_Text StatusText;
            public TMP_Text DescriptionText;
            public Image BorderImage;
        }

        private sealed class BuildOwnedRowView
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image AccentBar;
            public Image Background;
            public TMP_Text TitleText;
            public TMP_Text StackBadgeText;
            public TMP_Text DescriptionText;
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
        private GameObject _buildTabRoot;
        private GameObject _synergyTabRoot;
        private GameObject _settingsTabRoot;
        private Image _buildTabBtnBg;
        private Image _synergyTabBtnBg;
        private Image _settingsTabBtnBg;
        private TMP_Text _buildStatsText;
        private TMP_Text _buildSummaryText;
        private TMP_Text _buildEmptyHintText;
        private RectTransform _buildListContent;
        private ScrollRect _buildScrollRect;
        private TMP_Text _synergyTipText;
        private ScrollRect _synergyScrollRect;
        private TMP_FontAsset _fontAsset;
        private Slider _volumeSlider;
        private TMP_Text _volumeValueText;
        private Slider _sfxVolumeSlider;
        private TMP_Text _sfxVolumeValueText;
        private Image _fullscreenBtnBg;
        private Image _windowedBtnBg;
        private TMP_Text _resolutionValueText;
        private Image _applyResolutionBtnBg;
        private TMP_Text _synergyQuickLabel;
        private TMP_Text _settingsQuickLabel;
        private TMP_Text _closeBtnLabel;
        private GameObject _displayModeRow;
        private GameObject _resolutionRow;
        private RectTransform _controlModeRowRect;
        private Image _controlAutoBtnBg;
        private Image _controlTouchBtnBg;
        private Image _controlDesktopBtnBg;
        private RectTransform _controlsCardRect;
        private TMP_Text _controlsBodyText;
        private readonly List<Vector2Int> _availableResolutions = new List<Vector2Int>();
        private int _selectedResolutionIndex;
        private SynergyRowView[] _synergyRows;

        private readonly List<BuildOwnedRowView> _buildRowPool = new List<BuildOwnedRowView>(16);
        private readonly List<UpgradeDefinition> _ownedScratch = new List<UpgradeDefinition>(32);
        private readonly List<int> _ownedStacksScratch = new List<int>(32);
        private readonly List<int> _synergyPriorityScratch = new List<int>(16);
        private readonly List<int> _synergyOrderScratch = new List<int>(16);
        private readonly StringBuilder _statsBuilder = new StringBuilder(384);

        private bool _isOpen;
        private bool _openedDuringLevelUp;
        private int _activeTab = TabBuild;
        private bool _didPauseTimeScale;
        private float _previousTimeScale = 1f;
        private bool _previousInputEnabled = true;
        private bool _previousCrosshairEnabled = true;

        private static readonly Color ActiveTabBg = new Color(0.984f, 0.784f, 0.259f, 1f);     // 鎏金高亮选中
        private static readonly Color InactiveTabBg = new Color(0.240f, 0.200f, 0.155f, 0.82f); // 暗铁未选中
        private static readonly Color EvolvedBorder = new Color(0.965f, 0.365f, 0.435f, 1f);   // #F65D6F
        private static readonly Color ReadyBorder = new Color(0.753f, 0.518f, 0.988f, 1f);     // #C084FC
        private static readonly Color ProgressBorder = new Color(0.220f, 0.820f, 1.000f, 0.88f);
        private static readonly Color LockedBorder = new Color(0.55f, 0.72f, 0.78f, 0.65f);
        private static readonly Color CommonAccent = new Color(0.494f, 0.788f, 0.839f, 1f);
        private static readonly Color RareAccent = new Color(0.220f, 0.820f, 1.000f, 1f);
        private static readonly Color EpicAccent = new Color(0.753f, 0.518f, 0.988f, 1f);      // #C084FC
        private static readonly Color LegendaryAccent = new Color(0.984f, 0.784f, 0.259f, 1f); // #FBC842
        private static readonly Color MythicAccent = new Color(0.965f, 0.365f, 0.435f, 1f);    // #F65D6F
        private static readonly Color DisplayActiveTint = new Color(1.18f, 1.24f, 1.26f, 1f);
        private static readonly Color DisplayInactiveTint = new Color(0.62f, 0.72f, 0.76f, 0.78f);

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

        private const string DesktopControlsGuide =
            "WASD       ：移动走位              鼠标左键：瞄准并射击\nSpace/Shift：战术冲刺（无敌穿怪脱困）\nR          ：主动换弹/刷新选卡      1 / 2 / 3：升级快速选卡\nTAB        ：当前构筑/合成          ESC：游戏设置（均自动暂停）";

        private const string TouchControlsGuide =
            "左摇杆     ：移动走位（自由落指，多点触控独立响应）\n右摇杆     ：轻推仅转向瞄准 · 推过阈值自动连续射击\n冲刺按钮   ：位于右摇杆左侧（无敌穿怪脱困）\n换弹按钮   ：位于右摇杆左上方 · 右上角打开构筑与设置";

        private void Awake()
        {
            GameAudioSettings.LoadAndApplyAudio();
            GameAudioSettings.BuildAvailableResolutions(_availableResolutions);
            GameAudioSettings.ApplySavedDisplaySettingsOnBoot();
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
            RefreshControlSchemeTexts();
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            RefreshControlSchemeTexts();
            RefreshControlModeButtons();
            if (_isOpen && _activeTab == TabSynergy)
            {
                RefreshSynergyRows();
            }
        }

        private void Update()
        {
            if (_isOpen)
            {
                EnsureMenuCursorVisible();
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || IsDeathMenuActive())
            {
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                if (_isOpen)
                {
                    if (_activeTab == TabBuild)
                    {
                        CloseMenu();
                    }
                    else
                    {
                        SwitchTab(TabBuild);
                    }
                    return;
                }

                OpenMenu(TabBuild);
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

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && _isOpen)
            {
                EnsureMenuCursorVisible();
                CrosshairCursorController.RestoreDefaultSystemCursor();
            }
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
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

            if (_isOpen)
            {
                if (_activeTab == TabSynergy)
                {
                    RefreshSynergyRows();
                }
                else if (_activeTab == TabBuild)
                {
                    RefreshBuildTab();
                }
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
            SynergyRowView[] synergyRows,
            GameObject buildTabRoot = null,
            Image buildTabBtnBg = null,
            TMP_Text buildStatsText = null,
            TMP_Text buildSummaryText = null,
            TMP_Text buildEmptyHintText = null,
            RectTransform buildListContent = null,
            ScrollRect buildScrollRect = null,
            TMP_Text synergyTipText = null,
            ScrollRect synergyScrollRect = null,
            TMP_FontAsset fontAsset = null,
            Slider sfxVolumeSlider = null,
            TMP_Text sfxVolumeValueText = null,
            Image fullscreenBtnBg = null,
            Image windowedBtnBg = null,
            TMP_Text resolutionValueText = null,
            Image applyResolutionBtnBg = null,
            TMP_Text synergyQuickLabel = null,
            TMP_Text settingsQuickLabel = null,
            TMP_Text closeBtnLabel = null,
            GameObject displayModeRow = null,
            GameObject resolutionRow = null,
            RectTransform controlModeRowRect = null,
            Image controlAutoBtnBg = null,
            Image controlTouchBtnBg = null,
            Image controlDesktopBtnBg = null,
            RectTransform controlsCardRect = null,
            TMP_Text controlsBodyText = null)
        {
            _menuCanvas = menuCanvas;
            _menuCanvasGroup = menuCanvasGroup;
            _synergyTabRoot = synergyTabRoot;
            _settingsTabRoot = settingsTabRoot;
            _synergyTabBtnBg = synergyTabBtnBg;
            _settingsTabBtnBg = settingsTabBtnBg;
            _volumeSlider = volumeSlider;
            _volumeValueText = volumeValueText;
            _sfxVolumeSlider = sfxVolumeSlider;
            _sfxVolumeValueText = sfxVolumeValueText;
            _fullscreenBtnBg = fullscreenBtnBg;
            _windowedBtnBg = windowedBtnBg;
            _resolutionValueText = resolutionValueText;
            _applyResolutionBtnBg = applyResolutionBtnBg;
            _synergyQuickLabel = synergyQuickLabel;
            _settingsQuickLabel = settingsQuickLabel;
            _closeBtnLabel = closeBtnLabel;
            _displayModeRow = displayModeRow;
            _resolutionRow = resolutionRow;
            _controlModeRowRect = controlModeRowRect;
            _controlAutoBtnBg = controlAutoBtnBg;
            _controlTouchBtnBg = controlTouchBtnBg;
            _controlDesktopBtnBg = controlDesktopBtnBg;
            _controlsCardRect = controlsCardRect;
            _controlsBodyText = controlsBodyText;
            _synergyRows = synergyRows;
            _buildTabRoot = buildTabRoot;
            _buildTabBtnBg = buildTabBtnBg;
            _buildStatsText = buildStatsText;
            _buildSummaryText = buildSummaryText;
            _buildEmptyHintText = buildEmptyHintText;
            _buildListContent = buildListContent;
            _buildScrollRect = buildScrollRect;
            _synergyTipText = synergyTipText;
            _synergyScrollRect = synergyScrollRect;
            _fontAsset = fontAsset != null ? fontAsset : (TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null);

            RefreshControlSchemeTexts();
            RefreshSettingsTab();

            SetMenuVisible(false);
        }

        /// <summary>打开指定标签页的菜单（如果升级面板或结算面板正在显示则忽略）。</summary>
        public void OpenMenu(int tabIndex)
        {
            if (IsDeathMenuActive())
            {
                return;
            }

            bool wasClosed = !_isOpen;
            bool duringLevelUp = _levelUpFlow != null && _levelUpFlow.IsSelectionActive;
            _isOpen = true;

            if (wasClosed)
            {
                _openedDuringLevelUp = duringLevelUp;
                if (!duringLevelUp)
                {
                    EnterPausedState();
                }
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

            bool wasDuringLevelUp = _openedDuringLevelUp;
            _openedDuringLevelUp = false;
            _isOpen = false;
            SetMenuVisible(false);
            if (!wasDuringLevelUp)
            {
                ExitPausedState();
            }
        }

        /// <summary>切换当前标签页（0=合成说明，1=游戏设置，2=当前构筑）。</summary>
        public void SwitchTab(int tabIndex)
        {
            if (tabIndex == TabBuild && _buildTabRoot != null)
            {
                _activeTab = TabBuild;
            }
            else if (tabIndex == TabSynergy)
            {
                _activeTab = TabSynergy;
            }
            else
            {
                _activeTab = TabSettings;
            }

            if (_buildTabRoot != null)
            {
                _buildTabRoot.SetActive(_activeTab == TabBuild);
            }

            if (_synergyTabRoot != null)
            {
                _synergyTabRoot.SetActive(_activeTab == TabSynergy);
            }

            if (_settingsTabRoot != null)
            {
                _settingsTabRoot.SetActive(_activeTab == TabSettings);
            }

            if (_buildTabBtnBg != null)
            {
                _buildTabBtnBg.color = _activeTab == TabBuild ? ActiveTabBg : InactiveTabBg;
            }

            if (_synergyTabBtnBg != null)
            {
                _synergyTabBtnBg.color = _activeTab == TabSynergy ? ActiveTabBg : InactiveTabBg;
            }

            if (_settingsTabBtnBg != null)
            {
                _settingsTabBtnBg.color = _activeTab == TabSettings ? ActiveTabBg : InactiveTabBg;
            }

            if (_activeTab == TabBuild)
            {
                RefreshBuildTab();
            }
            else if (_activeTab == TabSynergy)
            {
                RefreshSynergyRows();
            }
            else if (_activeTab == TabSettings)
            {
                RefreshSettingsTab();
            }
        }

        /// <summary>处理主音量滑条变化。</summary>
        public void OnVolumeChanged(float value)
        {
            GameAudioSettings.MasterVolume = value;
            UpdateVolumeLabel(GameAudioSettings.MasterVolume);
        }

        /// <summary>处理音效音量滑条变化（影响枪声、换弹、空仓、受击/死亡语音与 UI 音效）。</summary>
        public void OnSfxVolumeChanged(float value)
        {
            GameAudioSettings.SfxVolume = value;
            UpdateSfxVolumeLabel(GameAudioSettings.SfxVolume);
        }

        /// <summary>切换全屏/窗口模式并沿用当前选中的分辨率。</summary>
        public void SetFullscreenMode(bool fullscreen)
        {
            Vector2Int res = GetCurrentSelectedOrScreenResolution();
            GameAudioSettings.ApplyDisplaySettings(res.x, res.y, fullscreen);
            RefreshDisplayButtons(fullscreen);
            RefreshResolutionControls();
        }

        /// <summary>步进切换待应用的分辨率选项。</summary>
        public void StepResolution(int delta)
        {
            if (_availableResolutions.Count == 0)
            {
                GameAudioSettings.BuildAvailableResolutions(_availableResolutions);
            }

            int count = _availableResolutions.Count;
            _selectedResolutionIndex = ((_selectedResolutionIndex + delta) % count + count) % count;
            RefreshResolutionControls();
        }

        /// <summary>立即应用并保存当前选中的分辨率。</summary>
        public void ApplySelectedResolution()
        {
            Vector2Int res = GetCurrentSelectedOrScreenResolution();
            GameAudioSettings.ApplyDisplaySettings(res.x, res.y, Screen.fullScreen);
            RefreshResolutionControls();
        }

        private Vector2Int GetCurrentSelectedOrScreenResolution()
        {
            if (_availableResolutions.Count == 0)
            {
                GameAudioSettings.BuildAvailableResolutions(_availableResolutions);
                _selectedResolutionIndex = GameAudioSettings.FindClosestResolutionIndex(_availableResolutions, Screen.width, Screen.height);
            }

            int idx = Mathf.Clamp(_selectedResolutionIndex, 0, _availableResolutions.Count - 1);
            return _availableResolutions[idx];
        }

        /// <summary>切换操作方式偏好（0=自动，1=触控摇杆，2=键鼠）。</summary>
        public void SetControlModePreference(int mode)
        {
            ControlSchemeDetector.Preference = mode;
            RefreshControlModeButtons();
            RefreshControlSchemeTexts();
        }

        private void RefreshControlModeButtons()
        {
            int pref = ControlSchemeDetector.Preference;
            if (_controlAutoBtnBg != null)
            {
                _controlAutoBtnBg.color = pref == ControlSchemeDetector.ModeAuto ? DisplayActiveTint : DisplayInactiveTint;
            }

            if (_controlTouchBtnBg != null)
            {
                _controlTouchBtnBg.color = pref == ControlSchemeDetector.ModeTouch ? DisplayActiveTint : DisplayInactiveTint;
            }

            if (_controlDesktopBtnBg != null)
            {
                _controlDesktopBtnBg.color = pref == ControlSchemeDetector.ModeDesktop ? DisplayActiveTint : DisplayInactiveTint;
            }
        }

        private void RefreshControlSchemeTexts()
        {
            bool isTouch = ControlSchemeDetector.IsTouchControlsActive;
            if (_synergyQuickLabel != null)
            {
                _synergyQuickLabel.text = isTouch ? "构筑 / 合成" : "构筑/合成 [TAB]";
            }

            if (_settingsQuickLabel != null)
            {
                _settingsQuickLabel.text = isTouch ? "设置" : "设置 [ESC]";
            }

            if (_closeBtnLabel != null)
            {
                _closeBtnLabel.text = isTouch ? "关闭" : "关闭 [ESC]";
            }

            if (_controlsBodyText != null)
            {
                _controlsBodyText.text = isTouch ? TouchControlsGuide : DesktopControlsGuide;
            }
        }

        private void RefreshSettingsTab()
        {
            float vol = GameAudioSettings.MasterVolume;
            if (_volumeSlider != null)
            {
                _volumeSlider.SetValueWithoutNotify(vol);
            }
            UpdateVolumeLabel(vol);

            float sfxVol = GameAudioSettings.SfxVolume;
            if (_sfxVolumeSlider != null)
            {
                _sfxVolumeSlider.SetValueWithoutNotify(sfxVol);
            }
            UpdateSfxVolumeLabel(sfxVol);

            bool isMobilePlatform = ControlSchemeDetector.IsMobilePlatform;
            if (_controlModeRowRect != null)
            {
                _controlModeRowRect.gameObject.SetActive(!isMobilePlatform);
            }

            if (_displayModeRow != null)
            {
                _displayModeRow.SetActive(!isMobilePlatform);
            }

            if (_resolutionRow != null)
            {
                _resolutionRow.SetActive(!isMobilePlatform);
            }

            if (_controlsCardRect != null)
            {
                _controlsCardRect.anchoredPosition = new Vector2(0f, isMobilePlatform ? -150f : -294f);
                _controlsCardRect.sizeDelta = new Vector2(0f, isMobilePlatform ? 220f : 146f);
            }

            if (_availableResolutions.Count == 0)
            {
                GameAudioSettings.BuildAvailableResolutions(_availableResolutions);
            }

            _selectedResolutionIndex = GameAudioSettings.FindClosestResolutionIndex(_availableResolutions, Screen.width, Screen.height);
            RefreshControlModeButtons();
            RefreshControlSchemeTexts();
            RefreshDisplayButtons(Screen.fullScreen);
            RefreshResolutionControls();
        }

        private void UpdateSfxVolumeLabel(float volume)
        {
            if (_sfxVolumeValueText != null)
            {
                _sfxVolumeValueText.text = $"{Mathf.RoundToInt(Mathf.Clamp01(volume) * 100f)}%";
            }
        }

        private void RefreshDisplayButtons(bool isFullscreen)
        {
            if (_fullscreenBtnBg != null)
            {
                _fullscreenBtnBg.color = isFullscreen ? DisplayActiveTint : DisplayInactiveTint;
            }

            if (_windowedBtnBg != null)
            {
                _windowedBtnBg.color = isFullscreen ? DisplayInactiveTint : DisplayActiveTint;
            }
        }

        private void RefreshResolutionControls()
        {
            Vector2Int selected = GetCurrentSelectedOrScreenResolution();
            if (_resolutionValueText != null)
            {
                _resolutionValueText.text = $"{selected.x} × {selected.y}";
            }

            bool isPendingChange = selected.x != Screen.width || selected.y != Screen.height;
            if (_applyResolutionBtnBg != null)
            {
                _applyResolutionBtnBg.color = isPendingChange ? DisplayActiveTint : DisplayInactiveTint;
            }
        }

        /// <summary>重新开始当前关卡。</summary>
        public void RestartGame()
        {
            CloseMenu();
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
            SetMenuVisible(false);
            _didPauseTimeScale = false;
            Time.timeScale = 1f;
            if (_crosshairCursor != null)
            {
                _crosshairCursor.enabled = false;
            }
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

        private void RefreshBuildTab()
        {
            PlayerHealth health = _upgradeState != null ? _upgradeState.BoundPlayerHealth : null;
            PlayerExperience exp = _upgradeState != null ? _upgradeState.BoundPlayerExperience : null;
            PistolWeapon weapon = _upgradeState != null ? _upgradeState.BoundPistolWeapon : null;
            PlayerController player = _upgradeState != null ? _upgradeState.BoundPlayerController : null;

            if (_upgradeState != null)
            {
                if (health == null) health = _upgradeState.GetComponent<PlayerHealth>();
                if (exp == null) exp = _upgradeState.GetComponent<PlayerExperience>();
                if (weapon == null) weapon = _upgradeState.GetComponent<PistolWeapon>();
                if (player == null) player = _upgradeState.GetComponent<PlayerController>();
            }

            if (_buildStatsText != null)
            {
                _statsBuilder.Clear();

                if (health != null)
                {
                    int curHp = health.CurrentHealth <= 0f ? 0 : Mathf.CeilToInt(health.CurrentHealth);
                    int maxHp = Mathf.Max(1, Mathf.RoundToInt(health.MaxHealth));
                    int shield = health.CurrentShield > 0.0001f ? Mathf.CeilToInt(health.CurrentShield) : 0;
                    _statsBuilder.Append("<color=#7EC9D6>生命值</color>  ").Append(curHp).Append(" / ").Append(maxHp);
                    if (shield > 0)
                    {
                        _statsBuilder.Append("  <color=#38BDF8>(+").Append(shield).Append(")</color>");
                    }
                    _statsBuilder.Append('\n');
                }
                else
                {
                    _statsBuilder.Append("<color=#7EC9D6>生命值</color>  --\n");
                }

                int level = exp != null ? exp.CurrentLevel : 1;
                float expMul = exp != null ? exp.ExpGainMultiplier : 1f;
                _statsBuilder.Append("<color=#7EC9D6>等级经验</color>  Lv.").Append(level)
                    .Append("  (经验 ×").Append(expMul.ToString("F2")).Append(")\n");

                if (weapon != null)
                {
                    _statsBuilder.Append("<color=#7EC9D6>单发伤害</color>  ").Append(Mathf.RoundToInt(weapon.Damage));
                    if (weapon.EliteDamageMultiplier > 1.001f)
                    {
                        _statsBuilder.Append("  <color=#FBC842>对精英 ×").Append(weapon.EliteDamageMultiplier.ToString("F2")).Append("</color>");
                    }
                    _statsBuilder.Append('\n');

                    float fireRate = weapon.FireInterval > 0.0001f ? (1f / weapon.FireInterval) : 0f;
                    _statsBuilder.Append("<color=#7EC9D6>射速弹匣</color>  ").Append(fireRate.ToString("F1"))
                        .Append(" 发/秒  ·  弹匣 ").Append(weapon.MagazineSize).Append(" 发\n");

                    _statsBuilder.Append("<color=#7EC9D6>换弹耗时</color>  ").Append(weapon.ReloadDuration.ToString("F2")).Append(" 秒");
                    if (_upgradeState != null && _upgradeState.GetStackCount(UpgradeId.SteadfastReload) > 0)
                    {
                        _statsBuilder.Append("  <color=#4ADE80>霸体换弹</color>");
                    }
                    _statsBuilder.Append('\n');

                    _statsBuilder.Append("<color=#7EC9D6>弹道特性</color>  散射 ").Append(weapon.MultishotCount)
                        .Append(" 发  ·  穿透 +").Append(weapon.BulletPierceCount).Append('\n');
                }

                float moveSpeed = player != null ? player.CurrentMoveSpeed : 0f;
                int drPct = _upgradeState != null ? Mathf.RoundToInt(_upgradeState.CurrentDamageReductionRatio * 100f) : 0;
                _statsBuilder.Append("<color=#7EC9D6>移动速度</color>  ").Append(moveSpeed.ToString("F1")).Append(" m/s\n");
                _statsBuilder.Append("<color=#7EC9D6>常驻减伤</color>  ").Append(drPct).Append("%\n");

                if (_upgradeState != null && _upgradeState.CurrentCritChance > 0.0001f)
                {
                    int critPct = Mathf.RoundToInt(_upgradeState.CurrentCritChance * 100f);
                    int critMulPct = Mathf.RoundToInt(_upgradeState.CurrentCritMultiplier * 100f);
                    _statsBuilder.Append("<color=#7EC9D6>暴击属性</color>  ").Append(critPct)
                        .Append("%  ·  暴伤 ").Append(critMulPct).Append("%\n");
                }

                if (player != null)
                {
                    _statsBuilder.Append("<color=#7EC9D6>冲刺冷却</color>  ")
                        .Append(player.DashCooldownDuration.ToString("F1")).Append(" 秒\n");
                }

                int burnLv = _upgradeState != null ? _upgradeState.GetStackCount(UpgradeId.IncendiaryRounds) : 0;
                int poisonLv = _upgradeState != null ? _upgradeState.GetStackCount(UpgradeId.VenomRounds) : 0;
                int slowLv = _upgradeState != null ? _upgradeState.GetStackCount(UpgradeId.HollowPointRounds) : 0;
                _statsBuilder.Append("<color=#7EC9D6>异常流派</color>\n")
                    .Append("<color=#FB923C>灼烧 Lv.").Append(burnLv).Append("</color> · ")
                    .Append("<color=#4ADE80>剧毒 Lv.").Append(poisonLv).Append("</color> · ")
                    .Append("<color=#38BDF8>减速 Lv.").Append(slowLv).Append("</color>");

                _buildStatsText.text = _statsBuilder.ToString();
            }

            // 收集并排序已获取词条
            _ownedScratch.Clear();
            _ownedStacksScratch.Clear();
            int totalEvolutionCount = 0;
            IReadOnlyList<UpgradeDefinition> all = DefaultUpgradeTable.All;

            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition def = all[i];
                if (def == null)
                {
                    continue;
                }

                if (def.IsEvolution)
                {
                    totalEvolutionCount++;
                }

                int stack = _upgradeState != null ? _upgradeState.GetStackCount(def.Id) : 0;
                if (stack > 0)
                {
                    _ownedScratch.Add(def);
                    _ownedStacksScratch.Add(stack);
                }
            }

            // 插入排序：稀有度降序 -> 层数降序 -> ID 升序（零 GC）
            for (int i = 1; i < _ownedScratch.Count; i++)
            {
                UpgradeDefinition keyDef = _ownedScratch[i];
                int keyStack = _ownedStacksScratch[i];
                int j = i - 1;
                while (j >= 0 && CompareOwnedOrder(keyDef, keyStack, _ownedScratch[j], _ownedStacksScratch[j]) < 0)
                {
                    _ownedScratch[j + 1] = _ownedScratch[j];
                    _ownedStacksScratch[j + 1] = _ownedStacksScratch[j];
                    j--;
                }
                _ownedScratch[j + 1] = keyDef;
                _ownedStacksScratch[j + 1] = keyStack;
            }

            if (_buildSummaryText != null)
            {
                int kindCount = _upgradeState != null ? _upgradeState.GetOwnedUpgradeKindCount() : 0;
                int totalStacks = _upgradeState != null ? _upgradeState.GetTotalUpgradeStackCount() : 0;
                int ownedEvoCount = _upgradeState != null ? _upgradeState.GetOwnedEvolutionCount() : 0;
                _buildSummaryText.text =
                    $"已获取词条 <color=#B5F6FF>{kindCount}</color> 项  ·  累计 <color=#4ADE80>{totalStacks}</color> 层  ·  神话觉醒 <color=#F65D6F>{ownedEvoCount} / {totalEvolutionCount}</color>";
            }

            int ownedCount = _ownedScratch.Count;
            if (_buildEmptyHintText != null)
            {
                _buildEmptyHintText.gameObject.SetActive(ownedCount == 0);
            }

            if (_buildListContent == null)
            {
                return;
            }

            EnsureBuildRowPoolSize(ownedCount);

            for (int i = 0; i < _buildRowPool.Count; i++)
            {
                BuildOwnedRowView row = _buildRowPool[i];
                if (i >= ownedCount)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                UpgradeDefinition def = _ownedScratch[i];
                int stack = _ownedStacksScratch[i];
                Color accent = GetRarityAccentColor(def.Rarity);

                row.Root.SetActive(true);
                row.Rect.anchoredPosition = new Vector2(0f, -i * (BuildRowHeight + BuildRowSpacing));
                row.AccentBar.color = accent;
                row.Background.color = def.IsEvolution
                    ? new Color(0.24f, 0.11f, 0.16f, 0.90f)
                    : new Color(0.11f, 0.25f, 0.30f, 0.85f);

                string rarityName = DefaultUpgradeTable.GetRarityName(def.Rarity);
                string categoryName = DefaultUpgradeTable.GetCategoryName(def.Category);
                row.TitleText.text = $"{def.Title}  <size=15><color=#7EC9D6>[{categoryName} · {rarityName}]</color></size>";
                row.TitleText.color = def.IsEvolution ? MythicAccent : SciFiMenuStyle.TitleColor;

                if (def.IsEvolution)
                {
                    row.StackBadgeText.text = "<color=#F65D6F>已觉醒</color>";
                }
                else if (def.MaxStacks > 0)
                {
                    string colorHex = stack >= def.MaxStacks ? "#FBC842" : "#4ADE80";
                    row.StackBadgeText.text = $"<color={colorHex}>Lv.{stack} / {def.MaxStacks}</color>";
                }
                else
                {
                    row.StackBadgeText.text = $"<color=#4ADE80>×{stack}</color>";
                }

                row.DescriptionText.text = def.Description.Replace("\n", "  ");
            }

            float contentHeight = ownedCount > 0
                ? ownedCount * BuildRowHeight + (ownedCount - 1) * BuildRowSpacing + 8f
                : 0f;
            _buildListContent.sizeDelta = new Vector2(0f, contentHeight);

            if (_buildScrollRect != null)
            {
                _buildScrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private static int CompareOwnedOrder(UpgradeDefinition a, int stackA, UpgradeDefinition b, int stackB)
        {
            if (a.Rarity != b.Rarity)
            {
                return b.Rarity.CompareTo(a.Rarity);
            }

            if (stackA != stackB)
            {
                return stackB.CompareTo(stackA);
            }

            return a.Id.CompareTo(b.Id);
        }

        private static Color GetRarityAccentColor(int rarity)
        {
            switch (rarity)
            {
                case UpgradeRarity.Rare:
                    return RareAccent;
                case UpgradeRarity.Epic:
                    return EpicAccent;
                case UpgradeRarity.Legendary:
                    return LegendaryAccent;
                case UpgradeRarity.Mythic:
                    return MythicAccent;
                default:
                    return CommonAccent;
            }
        }

        private void EnsureBuildRowPoolSize(int requiredCount)
        {
            while (_buildRowPool.Count < requiredCount)
            {
                _buildRowPool.Add(CreateBuildOwnedRow(_buildRowPool.Count));
            }
        }

        private BuildOwnedRowView CreateBuildOwnedRow(int index)
        {
            GameObject cardGo = new GameObject($"BuildOwnedRow_{index}", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(_buildListContent, false);
            RectTransform rt = cardGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, BuildRowHeight);

            Image bg = cardGo.GetComponent<Image>();
            bg.sprite = SciFiMenuStyle.CardSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.11f, 0.25f, 0.30f, 0.85f);
            bg.raycastTarget = false;

            GameObject barGo = new GameObject("RarityBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(cardGo.transform, false);
            RectTransform barRt = barGo.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(0f, 1f);
            barRt.pivot = new Vector2(0f, 0.5f);
            barRt.anchoredPosition = new Vector2(6f, 0f);
            barRt.sizeDelta = new Vector2(5f, -16f);
            Image accentBar = barGo.GetComponent<Image>();
            accentBar.raycastTarget = false;

            TMP_Text title = CreatePooledText("Title", cardGo.transform, 20f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            RectTransform titleRt = title.rectTransform;
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0f, 1f);
            titleRt.anchoredPosition = new Vector2(20f, -8f);
            titleRt.sizeDelta = new Vector2(-152f, 28f);

            TMP_Text stackBadge = CreatePooledText("StackBadge", cardGo.transform, 17f, FontStyles.Bold, SciFiMenuStyle.AccentGold, TextAlignmentOptions.MidlineRight);
            RectTransform badgeRt = stackBadge.rectTransform;
            badgeRt.anchorMin = new Vector2(1f, 1f);
            badgeRt.anchorMax = new Vector2(1f, 1f);
            badgeRt.pivot = new Vector2(1f, 1f);
            badgeRt.anchoredPosition = new Vector2(-16f, -8f);
            badgeRt.sizeDelta = new Vector2(110f, 28f);

            TMP_Text desc = CreatePooledText("Desc", cardGo.transform, 16f, FontStyles.Normal, SciFiMenuStyle.BodyColor, TextAlignmentOptions.MidlineLeft);
            desc.textWrappingMode = TextWrappingModes.Normal;
            RectTransform descRt = desc.rectTransform;
            descRt.anchorMin = new Vector2(0f, 0f);
            descRt.anchorMax = new Vector2(1f, 0f);
            descRt.pivot = new Vector2(0.5f, 0f);
            descRt.anchoredPosition = new Vector2(2f, 7f);
            descRt.sizeDelta = new Vector2(-36f, 38f);

            return new BuildOwnedRowView
            {
                Root = cardGo,
                Rect = rt,
                AccentBar = accentBar,
                Background = bg,
                TitleText = title,
                StackBadgeText = stackBadge,
                DescriptionText = desc
            };
        }

        private TMP_Text CreatePooledText(
            string name,
            Transform parent,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            TMP_FontAsset font = _fontAsset != null ? _fontAsset : (TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null);
            if (font != null)
            {
                tmp.font = font;
            }
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableAutoSizing = false;
            tmp.raycastTarget = false;
            tmp.richText = true;
            return tmp;
        }

        private void RefreshSynergyRows()
        {
            if (_synergyRows == null)
            {
                return;
            }

            _synergyPriorityScratch.Clear();
            _synergyOrderScratch.Clear();
            int evolvedCount = 0;
            int readyCount = 0;

            float elapsedSeconds = _waveSpawner != null
                ? _waveSpawner.ElapsedTime
                : (_enemySpawner != null ? _enemySpawner.ElapsedSurvivalTime : -1f);
            bool mythicUnlocked = elapsedSeconds < 0f || UpgradeRoller.IsMythicUnlocked(elapsedSeconds);

            for (int i = 0; i < _synergyRows.Length; i++)
            {
                SynergyRowView row = _synergyRows[i];
                int priority = 3;

                if (row != null)
                {
                    UpgradeDefinition def = DefaultUpgradeTable.FindById(row.EvolutionId);
                    if (def != null)
                    {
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

                        if (evoStack > 0)
                        {
                            priority = 1;
                            evolvedCount++;
                            if (row.StatusText != null) row.StatusText.text = "<color=#F43F5E>已激活</color>";
                            if (row.BorderImage != null) row.BorderImage.color = EvolvedBorder;
                        }
                        else if (met1 && met2)
                        {
                            priority = 0;
                            readyCount++;
                            if (row.StatusText != null)
                            {
                                row.StatusText.text = mythicUnlocked
                                    ? "<color=#FBBF24>升级池已解锁</color>"
                                    : "<color=#FBBF24>前置齐备 · 05:00解锁</color>";
                            }
                            if (row.BorderImage != null) row.BorderImage.color = ReadyBorder;
                        }
                        else if (s1 > 0 || s2 > 0)
                        {
                            priority = 2;
                            if (row.StatusText != null) row.StatusText.text = "<color=#38D1FF>构筑进行中</color>";
                            if (row.BorderImage != null) row.BorderImage.color = ProgressBorder;
                        }
                        else
                        {
                            priority = 3;
                            if (row.StatusText != null) row.StatusText.text = "<color=#64748B>未解锁</color>";
                            if (row.BorderImage != null) row.BorderImage.color = LockedBorder;
                        }
                    }
                }

                _synergyPriorityScratch.Add(priority);
                _synergyOrderScratch.Add(i);
            }

            // 插入排序：优先级升序（0 可解锁 -> 1 已激活 -> 2 进行中 -> 3 未解锁），同级保持原表顺序
            for (int i = 1; i < _synergyOrderScratch.Count; i++)
            {
                int keyIdx = _synergyOrderScratch[i];
                int keyPriority = _synergyPriorityScratch[keyIdx];
                int keyOriginal = _synergyRows[keyIdx] != null ? _synergyRows[keyIdx].OriginalOrder : keyIdx;
                int j = i - 1;

                while (j >= 0)
                {
                    int cmpIdx = _synergyOrderScratch[j];
                    int cmpPriority = _synergyPriorityScratch[cmpIdx];
                    int cmpOriginal = _synergyRows[cmpIdx] != null ? _synergyRows[cmpIdx].OriginalOrder : cmpIdx;

                    if (keyPriority < cmpPriority || (keyPriority == cmpPriority && keyOriginal < cmpOriginal))
                    {
                        _synergyOrderScratch[j + 1] = cmpIdx;
                        j--;
                    }
                    else
                    {
                        break;
                    }
                }

                _synergyOrderScratch[j + 1] = keyIdx;
            }

            for (int pos = 0; pos < _synergyOrderScratch.Count; pos++)
            {
                SynergyRowView row = _synergyRows[_synergyOrderScratch[pos]];
                if (row != null && row.CardRect != null)
                {
                    row.CardRect.anchoredPosition = new Vector2(0f, -pos * (SynergyCardHeight + SynergyCardSpacing));
                }
            }

            if (_synergyTipText != null)
            {
                string scrollHint = ControlSchemeDetector.IsTouchControlsActive
                    ? "上下滑动列表查看全部"
                    : "滚轮或拖动右侧滚动条查看全部";

                if (mythicUnlocked)
                {
                    _synergyTipText.text =
                        $"共 {_synergyRows.Length} 套神话觉醒（已激活 <color=#F65D6F>{evolvedCount}</color> · 可解锁 <color=#C084FC>{readyCount}</color> · 神话池已开放）  ·  {scrollHint}";
                }
                else
                {
                    int remainTotal = Mathf.Max(0, Mathf.CeilToInt(UpgradeRoller.MythicUnlockSeconds - elapsedSeconds));
                    int rMin = remainTotal / 60;
                    int rSec = remainTotal % 60;
                    _synergyTipText.text =
                        $"共 {_synergyRows.Length} 套神话觉醒（满 05:00 解锁入池，剩余 <color=#FBBF24>{rMin:00}:{rSec:00}</color> · 已齐备 <color=#C084FC>{readyCount}</color>）  ·  {scrollHint}";
                }
            }

            if (_synergyScrollRect != null)
            {
                _synergyScrollRect.verticalNormalizedPosition = 1f;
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

        private void EnsureMenuCursorVisible()
        {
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

            if (_crosshairCursor == null)
            {
                _crosshairCursor = FindFirstObjectByType<CrosshairCursorController>();
            }

            if (_crosshairCursor != null)
            {
                _previousCrosshairEnabled = _crosshairCursor.enabled;
                _crosshairCursor.enabled = false;
            }

            CrosshairCursorController.RestoreDefaultSystemCursor();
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

            if (!IsDeathMenuActive() &&
                (_levelUpFlow == null || !_levelUpFlow.IsSelectionActive) &&
                _crosshairCursor != null &&
                _crosshairCursor.gameObject.activeInHierarchy)
            {
                _crosshairCursor.enabled = _previousCrosshairEnabled;
            }
        }
    }
}
