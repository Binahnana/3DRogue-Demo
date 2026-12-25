using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 顶部波次信息栏、关底 Boss 专属顶部血条、切波/警告横幅与开局键位指引条控制器。
    /// 采用值缓存实现 Update 零 GC 文本更新，并严格使用自定义委托保持 HybridCLR 安全。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaveHudController : MonoBehaviour
    {
        private const float AutoFindInterval = 0.5f;
        private const float FillWriteEpsilon = 0.0005f;
        private const float SnapEpsilon = 0.0005f;

        private const float BossFillLerpSpeed = 12f;
        private const float BossTrailDelay = 0.22f;
        private const float BossTrailLerpSpeed = 3.2f;
        private const float BossPhaseTwoThreshold = 0.5f;

        private const float BannerFadeInDuration = 0.25f;
        private const float BannerFadeOutDuration = 0.50f;
        private const float WaveBannerHoldDuration = 2.05f;
        private const float BossBannerHoldDuration = 3.20f;

        private const float OnboardingMinDuration = 4.5f;
        private const float OnboardingMaxDuration = 12.0f;
        private const float OnboardingFadeDuration = 1.0f;
        private const float OnboardingMoveDistSq = 1.5f * 1.5f;

        private const string ObjectiveWave1 = "目标：抵御 6 波尸潮，第 7 波击败关底 Boss";
        private const string ObjectiveMidWaves = "精英已出没 · 击败第 7 波关底 Boss 获胜";
        private const string ObjectiveBossWave = "终焉目标：击败关底 Boss 赢得本局胜利";
        private const string DefaultBossName = "终焉战将 · 博尔欣";

        private static readonly Color WaveNormalFillColor = SciFiMenuStyle.AccentCyan;
        private static readonly Color WaveBossFillColor = new Color(0.94f, 0.19f, 0.26f, 1f);
        private static readonly Color WaveTitleNormalColor = SciFiMenuStyle.TitleColor;
        private static readonly Color WaveTitleBossColor = new Color(1.0f, 0.72f, 0.34f, 1f);
        private static readonly Color BannerNormalBgColor = new Color(0.14f, 0.32f, 0.38f, 0.92f);
        private static readonly Color BannerBossBgColor = new Color(0.50f, 0.10f, 0.14f, 0.94f);
        private static readonly Color BossPhaseOneColor = SciFiMenuStyle.AccentCyan;
        private static readonly Color BossPhaseTwoColor = SciFiMenuStyle.AccentGold;
        private static readonly Color CountdownBgNormalColor = new Color(0.03f, 0.10f, 0.14f, 0.82f);
        private static readonly Color CountdownBgUrgentColor = new Color(0.24f, 0.12f, 0.04f, 0.88f);
        private static readonly Color CountdownBgBossColor = new Color(0.28f, 0.05f, 0.07f, 0.90f);
        private static readonly Color CountdownTextNormalColor = SciFiMenuStyle.TitleColor;
        private static readonly Color CountdownTextUrgentColor = SciFiMenuStyle.AccentGold;
        private static readonly Color CountdownTextBossUrgentColor = SciFiMenuStyle.DangerColor;
        private const int CountdownUrgentSeconds = 10;
        private const float CountdownPulseSpeed = 6.5f;
        private const float CountdownPulseAmplitude = 0.05f;

        // 绑定引用
        private WaveSpawner _waveSpawner;
        private EnemySpawner _enemySpawner;
        private Transform _playerTransform;
        private PlayerController _playerController;
        private PistolWeapon _weapon;

        private bool _subscribedWaveSpawner;
        private bool _subscribedEnemySpawner;
        private bool _subscribedWeapon;

        // Boss 状态追踪
        private EnemySpawnTracker _boundBossTracker;
        private ZombieController _boundBossZombie;
        private BossSkillController _boundBossSkill;
        private bool _subscribedBossZombie;
        private bool _subscribedBossSkill;
        private float _bossTargetFill = 1f;
        private float _bossDisplayedFill = 1f;
        private float _bossTrailFill = 1f;
        private float _bossLastWrittenFill = -1f;
        private float _bossLastWrittenTrail = -1f;
        private float _bossTrailDelayTimer;
        private int _lastBossHpInt = int.MinValue;
        private int _lastBossMaxHpInt = int.MinValue;
        private int _lastBossPhaseState = -1; // 0 = phase I, 1 = phase II

        // 顶部波次面板视图
        private TMP_Text _waveTitleText;
        private TMP_Text _timerText;
        private TMP_Text _killCountText;
        private TMP_Text _countdownText;
        private Image _countdownBgImage;
        private Image _waveProgressFill;
        private TMP_Text _objectiveText;

        // Boss 顶部专属血条视图
        private GameObject _bossHealthBarRoot;
        private TMP_Text _bossNameText;
        private TMP_Text _bossPhaseText;
        private TMP_Text _bossHpValueText;
        private Image _bossTrailFillImage;
        private Image _bossHealthFill;

        // 切波 / Boss 警告横幅视图
        private GameObject _waveBannerRoot;
        private CanvasGroup _waveBannerGroup;
        private Image _waveBannerBg;
        private TMP_Text _bannerTitleText;
        private TMP_Text _bannerSubText;

        private bool _bannerActive;
        private float _bannerElapsed;
        private float _bannerHoldDuration;

        private const string DesktopOnboardingHintText = "WASD 移动  ·  Space/Shift 冲刺  ·  鼠标左键 射击  ·  R 换弹  ·  TAB 构筑  ·  ESC 设置";
        private const string TouchOnboardingHintText = "左摇杆 移动走位  ·  右摇杆 瞄准并自动射击  ·  右侧按钮 冲刺 / 换弹  ·  右上角 构筑与设置";

        // 开局新手键位指引条视图
        private GameObject _onboardingHintRoot;
        private CanvasGroup _onboardingHintGroup;
        private TMP_Text _onboardingHintText;
        private RectTransform _onboardingHintRect;
        private bool _onboardingCapturedStart;
        private Vector3 _onboardingStartPos;
        private float _onboardingElapsed;
        private bool _onboardingMoved;
        private bool _onboardingFired;
        private bool _onboardingFading;
        private float _onboardingFadeElapsed;
        private bool _onboardingDone;

        // 缓存状态（避免每帧分配字符串）
        private float _nextFindTime;
        private int _lastWaveIndex = int.MinValue;
        private bool _lastWaveIsBoss;
        private int _lastElapsedSecond = int.MinValue;
        private int _lastCountdownSecond = int.MinValue;
        private int _lastCountdownMode = -1; // 0 = next wave, 1 = next is boss, 2 = boss active, 3 = victory
        private int _lastCountdownUrgency = -1;
        private bool _countdownPulseActive;
        private float _countdownPulsePhase;
        private int _lastKillCount = int.MinValue;
        private float _lastWrittenProgressFill = -1f;

        // 左下角冲刺状态槽视图与缓存
        private GameObject _dashSlotRoot;
        private TMP_Text _dashStatusText;
        private Image _dashFillImage;
        private int _lastDashState = -1; // 0=cooling, 1=ready, 2=dashing
        private int _lastDashTenths = int.MinValue;
        private float _lastDashFill = -1f;

        private static readonly Color DashReadyColor = SciFiMenuStyle.AccentCyan;
        private static readonly Color DashCoolingColor = new Color(0.26f, 0.56f, 0.68f, 0.90f);
        private static readonly Color DashActiveColor = new Color(0.90f, 1.0f, 1.0f, 1f);

        /// <summary>当前顶部显示的波次标题文本。</summary>
        public string CurrentWaveDisplayText => _waveTitleText != null ? _waveTitleText.text : string.Empty;

        /// <summary>当前顶部显示的下一波刷新倒计时文本。</summary>
        public string NextWaveCountdownDisplayText => _countdownText != null ? _countdownText.text : string.Empty;

        /// <summary>当前顶部显示的击杀统计文本。</summary>
        public string KillCountDisplayText => _killCountText != null ? _killCountText.text : string.Empty;

        /// <summary>当前左下角冲刺状态槽文本。</summary>
        public string DashStatusDisplayText => _dashStatusText != null ? _dashStatusText.text : string.Empty;

        /// <summary>顶部 Boss 专属血条当前是否可见。</summary>
        public bool IsBossBarVisible => _bossHealthBarRoot != null && _bossHealthBarRoot.activeSelf;

        /// <summary>顶部 Boss 血条显示的阶段文本。</summary>
        public string BossPhaseDisplayText => _bossPhaseText != null ? _bossPhaseText.text : string.Empty;

        /// <summary>顶部 Boss 血条显示的血量数值文本。</summary>
        public string BossHpDisplayText => _bossHpValueText != null ? _bossHpValueText.text : string.Empty;

        /// <summary>切波 / Boss 警告横幅当前是否可见。</summary>
        public bool IsWaveBannerVisible => _waveBannerRoot != null && _waveBannerRoot.activeSelf;

        /// <summary>开局底部键位指引条当前是否可见。</summary>
        public bool IsOnboardingHintVisible => _onboardingHintRoot != null && _onboardingHintRoot.activeSelf;

        /// <summary>当前 Boss 主血条显示填充比例（0~1）。</summary>
        public float DisplayedBossHealthFill => _bossHealthFill != null ? _bossHealthFill.fillAmount : _bossDisplayedFill;

        /// <summary>左下角 PC 冲刺状态槽当前是否可见。</summary>
        public bool IsDashStatusSlotVisible => _dashSlotRoot != null && _dashSlotRoot.activeSelf;

        /// <summary>当前开局指引条文案。</summary>
        public string OnboardingHintDisplayText => _onboardingHintText != null ? _onboardingHintText.text : string.Empty;

        /// <summary>由运行时工厂注入所有 UI 节点引用。</summary>
        public void InitializeViews(
            TMP_Text waveTitleText,
            TMP_Text timerText,
            TMP_Text killCountText,
            Image waveProgressFill,
            TMP_Text objectiveText,
            GameObject bossHealthBarRoot,
            TMP_Text bossNameText,
            TMP_Text bossPhaseText,
            TMP_Text bossHpValueText,
            Image bossTrailFill,
            Image bossHealthFill,
            GameObject waveBannerRoot,
            CanvasGroup waveBannerGroup,
            Image waveBannerBg,
            TMP_Text bannerTitleText,
            TMP_Text bannerSubText,
            GameObject onboardingHintRoot,
            CanvasGroup onboardingHintGroup,
            TMP_Text nextWaveCountdownText = null,
            Image countdownBgImage = null,
            TMP_Text dashStatusText = null,
            Image dashFillImage = null,
            GameObject dashSlotRoot = null,
            TMP_Text onboardingHintText = null)
        {
            _waveTitleText = waveTitleText;
            _timerText = timerText;
            _killCountText = killCountText;
            _countdownText = nextWaveCountdownText;
            _countdownBgImage = countdownBgImage;
            _dashSlotRoot = dashSlotRoot != null ? dashSlotRoot : (dashStatusText != null && dashStatusText.transform.parent != null ? dashStatusText.transform.parent.gameObject : null);
            _dashStatusText = dashStatusText;
            _dashFillImage = dashFillImage;
            _waveProgressFill = waveProgressFill;
            _objectiveText = objectiveText;

            _bossHealthBarRoot = bossHealthBarRoot;
            _bossNameText = bossNameText;
            _bossPhaseText = bossPhaseText;
            _bossHpValueText = bossHpValueText;
            _bossTrailFillImage = bossTrailFill;
            _bossHealthFill = bossHealthFill;

            _waveBannerRoot = waveBannerRoot;
            _waveBannerGroup = waveBannerGroup;
            _waveBannerBg = waveBannerBg;
            _bannerTitleText = bannerTitleText;
            _bannerSubText = bannerSubText;

            _onboardingHintRoot = onboardingHintRoot;
            _onboardingHintGroup = onboardingHintGroup;
            _onboardingHintRect = onboardingHintRoot != null ? onboardingHintRoot.GetComponent<RectTransform>() : null;
            _onboardingHintText = onboardingHintText != null ? onboardingHintText : (onboardingHintRoot != null ? onboardingHintRoot.GetComponentInChildren<TMP_Text>(true) : null);

            if (_bossNameText != null)
            {
                _bossNameText.text = DefaultBossName;
            }

            SetBossBarVisible(false);
            HideBannerImmediate();
            if (_onboardingHintRoot != null)
            {
                _onboardingHintRoot.SetActive(!_onboardingDone);
            }

            if (_onboardingHintGroup != null)
            {
                _onboardingHintGroup.alpha = _onboardingDone ? 0f : 1f;
            }

            ApplyControlSchemeLayout(ControlSchemeDetector.IsTouchControlsActive);
            RefreshWavePanel(force: true);
            RefreshKillCount(force: true);
            UpdateDashStatus(force: true);
        }

        /// <summary>
        /// 幂等绑定波次导演、刷怪器与玩家组件。
        /// </summary>
        public void Bind(
            WaveSpawner waveSpawner,
            EnemySpawner enemySpawner,
            Transform playerTransform = null,
            PlayerController playerController = null,
            PistolWeapon weapon = null)
        {
            if (_waveSpawner != waveSpawner)
            {
                UnsubscribeWaveSpawner();
                _waveSpawner = waveSpawner;
            }

            if (_enemySpawner != enemySpawner)
            {
                UnsubscribeEnemySpawner();
                _enemySpawner = enemySpawner;
            }

            if (_playerTransform != playerTransform)
            {
                _playerTransform = playerTransform;
                _onboardingCapturedStart = false;
                if (_playerTransform != null)
                {
                    _onboardingStartPos = _playerTransform.position;
                    _onboardingCapturedStart = true;
                }
            }
            else if (_playerTransform != null && !_onboardingCapturedStart)
            {
                _onboardingStartPos = _playerTransform.position;
                _onboardingCapturedStart = true;
            }

            if (playerController != null)
            {
                _playerController = playerController;
            }
            else if (_playerTransform != null && _playerController == null)
            {
                _playerController = _playerTransform.GetComponent<PlayerController>();
            }

            PistolWeapon resolvedWeapon = weapon != null
                ? weapon
                : (_playerTransform != null ? _playerTransform.GetComponent<PistolWeapon>() : _weapon);
            if (_weapon != resolvedWeapon)
            {
                UnsubscribeWeapon();
                _weapon = resolvedWeapon;
            }

            SubscribeWaveSpawner();
            SubscribeEnemySpawner();
            SubscribeWeapon();

            RefreshWavePanel(force: true);
            RefreshKillCount(force: true);

            if (_waveSpawner != null && _waveSpawner.ActiveBossTracker != null && !_waveSpawner.IsBossDefeated)
            {
                BindBoss(_waveSpawner.ActiveBossTracker);
            }
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
            ApplyControlSchemeLayout(ControlSchemeDetector.IsTouchControlsActive);
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            ApplyControlSchemeLayout(isTouchActive);
        }

        private void ApplyControlSchemeLayout(bool isTouchActive)
        {
            if (_dashSlotRoot != null)
            {
                _dashSlotRoot.SetActive(!isTouchActive);
            }

            if (_onboardingHintText != null)
            {
                _onboardingHintText.text = isTouchActive ? TouchOnboardingHintText : DesktopOnboardingHintText;
            }

            if (_onboardingHintRect != null)
            {
                _onboardingHintRect.anchoredPosition = new Vector2(0f, isTouchActive ? 26f : 24f);
                _onboardingHintRect.sizeDelta = new Vector2(isTouchActive ? 740f : 960f, 44f);
            }
        }

        private void Start()
        {
            TryAutoResolveMissingReferences();
            ApplyControlSchemeLayout(ControlSchemeDetector.IsTouchControlsActive);
            RefreshWavePanel(force: true);
            RefreshKillCount(force: true);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if ((_waveSpawner == null || _enemySpawner == null || _playerTransform == null) &&
                Time.unscaledTime >= _nextFindTime)
            {
                _nextFindTime = Time.unscaledTime + AutoFindInterval;
                TryAutoResolveMissingReferences();
            }

            RefreshWavePanel(force: false);
            RefreshKillCount(force: false);
            UpdateDashStatus(force: false);
            UpdateCountdownPulse(dt);
            UpdateBossBar(dt);
            UpdateBanner(dt);
            UpdateOnboardingHint(dt);
        }

        private void OnDestroy()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            UnsubscribeWaveSpawner();
            UnsubscribeEnemySpawner();
            UnsubscribeWeapon();
            UnsubscribeBossZombie();
        }

        private void TryAutoResolveMissingReferences()
        {
            WaveSpawner waveSpawner = _waveSpawner != null ? _waveSpawner : FindFirstObjectByType<WaveSpawner>();
            EnemySpawner enemySpawner = _enemySpawner != null ? _enemySpawner : FindFirstObjectByType<EnemySpawner>();
            PlayerController playerController = _playerController != null ? _playerController : FindFirstObjectByType<PlayerController>();
            Transform playerTransform = _playerTransform != null
                ? _playerTransform
                : (playerController != null ? playerController.transform : null);
            PistolWeapon weapon = _weapon != null
                ? _weapon
                : (playerTransform != null ? playerTransform.GetComponent<PistolWeapon>() : null);

            if (waveSpawner != _waveSpawner ||
                enemySpawner != _enemySpawner ||
                playerTransform != _playerTransform ||
                playerController != _playerController ||
                weapon != _weapon)
            {
                Bind(waveSpawner, enemySpawner, playerTransform, playerController, weapon);
            }
        }

        private void SubscribeWaveSpawner()
        {
            if (_waveSpawner == null || _subscribedWaveSpawner)
            {
                return;
            }

            _waveSpawner.OnWaveChanged += HandleWaveChanged;
            _waveSpawner.OnBossSpawned += HandleBossSpawned;
            _waveSpawner.OnBossDefeated += HandleBossDefeated;
            _subscribedWaveSpawner = true;
        }

        private void UnsubscribeWaveSpawner()
        {
            if (_waveSpawner != null && _subscribedWaveSpawner)
            {
                _waveSpawner.OnWaveChanged -= HandleWaveChanged;
                _waveSpawner.OnBossSpawned -= HandleBossSpawned;
                _waveSpawner.OnBossDefeated -= HandleBossDefeated;
            }

            _subscribedWaveSpawner = false;
        }

        private void SubscribeEnemySpawner()
        {
            if (_enemySpawner == null || _subscribedEnemySpawner)
            {
                return;
            }

            _enemySpawner.OnEnemyKilled += HandleEnemyKilled;
            _subscribedEnemySpawner = true;
        }

        private void UnsubscribeEnemySpawner()
        {
            if (_enemySpawner != null && _subscribedEnemySpawner)
            {
                _enemySpawner.OnEnemyKilled -= HandleEnemyKilled;
            }

            _subscribedEnemySpawner = false;
        }

        private void SubscribeWeapon()
        {
            if (_weapon == null || _subscribedWeapon)
            {
                return;
            }

            _weapon.OnFired += HandleWeaponFired;
            _subscribedWeapon = true;
        }

        private void UnsubscribeWeapon()
        {
            if (_weapon != null && _subscribedWeapon)
            {
                _weapon.OnFired -= HandleWeaponFired;
            }

            _subscribedWeapon = false;
        }

        private void UnsubscribeBossZombie()
        {
            if (_boundBossZombie != null && _subscribedBossZombie)
            {
                _boundBossZombie.OnDamaged -= HandleBossDamaged;
                _boundBossZombie.OnDied -= HandleBossDied;
                _boundBossZombie.OnReset -= HandleBossReset;
            }

            if (_boundBossSkill != null && _subscribedBossSkill)
            {
                _boundBossSkill.OnPhaseChanged -= HandleBossPhaseChanged;
            }

            _subscribedBossZombie = false;
            _subscribedBossSkill = false;
            _boundBossZombie = null;
            _boundBossSkill = null;
            _boundBossTracker = null;
        }

        private void HandleEnemyKilled(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition)
        {
            RefreshKillCount(force: false);
        }

        private void HandleWeaponFired()
        {
            _onboardingFired = true;
        }

        private void HandleWaveChanged(int waveIndex, WaveConfig wave)
        {
            RefreshWavePanel(force: true);
            if (wave == null)
            {
                return;
            }

            string title = $"第 {wave.waveIndex} 波 · {wave.waveName}";
            string sub;
            bool isBossWave = wave.isBossWave;
            if (isBossWave)
            {
                sub = "终焉战将即将现身！";
            }
            else if (wave.waveIndex <= 1)
            {
                sub = "尸潮即将来袭";
            }
            else
            {
                sub = "注意：精英感染者与尸潮强度提升！";
            }

            ShowBanner(title, sub, WaveBannerHoldDuration, isBossWave);
        }

        private void HandleBossSpawned(EnemySpawnTracker bossTracker, WaveConfig wave)
        {
            BindBoss(bossTracker);
            ShowBanner("【高危预警】关底 Boss 降临", "终焉战将 · 博尔欣 —— 击败它赢得胜利！", BossBannerHoldDuration, isBossAlert: true);
        }

        private void HandleBossDefeated(EnemySpawnTracker bossTracker, WaveConfig wave)
        {
            UnsubscribeBossZombie();
            SetBossBarVisible(false);
            RefreshWavePanel(force: true);
            RefreshKillCount(force: true);
        }

        private void HandleBossPhaseChanged(BossSkillController controller, int newPhase)
        {
            if (controller != _boundBossSkill || newPhase < 2)
            {
                return;
            }

            ShowBanner("【狂暴阶段 II】终焉战将已狂暴", "移速大幅提升 · 冲锋与裂地弹幕强化！", 2.4f, isBossAlert: true);
        }

        private void BindBoss(EnemySpawnTracker bossTracker)
        {
            if (bossTracker == null)
            {
                return;
            }

            if (_boundBossTracker == bossTracker && _subscribedBossZombie)
            {
                TrySubscribeBossSkill(bossTracker);
                SuppressBossWorldHealthBar(bossTracker);
                SetBossBarVisible(true);
                return;
            }

            UnsubscribeBossZombie();
            _boundBossTracker = bossTracker;
            _boundBossZombie = bossTracker.GetComponent<ZombieController>();

            SuppressBossWorldHealthBar(bossTracker);
            TrySubscribeBossSkill(bossTracker);

            if (_bossNameText != null)
            {
                _bossNameText.text = DefaultBossName;
            }

            if (_boundBossZombie != null)
            {
                _boundBossZombie.OnDamaged += HandleBossDamaged;
                _boundBossZombie.OnDied += HandleBossDied;
                _boundBossZombie.OnReset += HandleBossReset;
                _subscribedBossZombie = true;

                SnapBossHealth(_boundBossZombie);
                SetBossBarVisible(_boundBossZombie.IsAlive);
            }
            else
            {
                SetBossBarVisible(false);
            }
        }

        private void TrySubscribeBossSkill(EnemySpawnTracker bossTracker)
        {
            if (bossTracker == null || _subscribedBossSkill)
            {
                return;
            }

            _boundBossSkill = bossTracker.GetComponent<BossSkillController>();
            if (_boundBossSkill != null)
            {
                _boundBossSkill.OnPhaseChanged += HandleBossPhaseChanged;
                _subscribedBossSkill = true;
            }
        }

        private static void SuppressBossWorldHealthBar(EnemySpawnTracker bossTracker)
        {
            if (bossTracker == null)
            {
                return;
            }

            EnemyWorldHealthBar worldBar = bossTracker.GetComponentInChildren<EnemyWorldHealthBar>(true);
            if (worldBar != null)
            {
                worldBar.SetSuppressedByHud(true);
            }
        }

        private void HandleBossDamaged(ZombieController zombie, float damage, float currentHealth, float maxHealth)
        {
            if (zombie != _boundBossZombie)
            {
                return;
            }

            float newNormalized = maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
            if (newNormalized < _bossTrailFill - FillWriteEpsilon)
            {
                _bossTrailDelayTimer = BossTrailDelay;
            }

            _bossTargetFill = newNormalized;
            UpdateBossText(currentHealth, maxHealth, newNormalized, force: false);

            if (currentHealth <= 0f)
            {
                SetBossBarVisible(false);
            }
        }

        private void HandleBossDied(ZombieController zombie)
        {
            if (zombie != _boundBossZombie)
            {
                return;
            }

            _bossTargetFill = 0f;
            UpdateBossText(0f, zombie.MaxHealth, 0f, force: false);
            UnsubscribeBossZombie();
            SetBossBarVisible(false);
        }

        private void HandleBossReset(ZombieController zombie)
        {
            if (zombie != _boundBossZombie)
            {
                return;
            }

            SnapBossHealth(zombie);
            SetBossBarVisible(zombie.IsAlive);
        }

        private void SnapBossHealth(ZombieController boss)
        {
            float normalized = boss.IsDead ? 0f : boss.NormalizedHealth;
            _bossTargetFill = normalized;
            _bossDisplayedFill = normalized;
            _bossTrailFill = normalized;
            _bossTrailDelayTimer = 0f;
            ApplyBossFillAmounts(force: true);
            UpdateBossText(boss.CurrentHealth, boss.MaxHealth, normalized, force: true);
        }

        private void UpdateBossBar(float dt)
        {
            if (!IsBossBarVisible)
            {
                return;
            }

            if (_boundBossZombie == null || _boundBossZombie.IsDead)
            {
                SetBossBarVisible(false);
                return;
            }

            if (Mathf.Abs(_bossDisplayedFill - _bossTargetFill) > SnapEpsilon)
            {
                float t = 1f - Mathf.Exp(-BossFillLerpSpeed * dt);
                _bossDisplayedFill = Mathf.Lerp(_bossDisplayedFill, _bossTargetFill, t);
                if (Mathf.Abs(_bossDisplayedFill - _bossTargetFill) <= SnapEpsilon)
                {
                    _bossDisplayedFill = _bossTargetFill;
                }
            }
            else
            {
                _bossDisplayedFill = _bossTargetFill;
            }

            if (_bossTrailFill < _bossDisplayedFill)
            {
                _bossTrailFill = _bossDisplayedFill;
                _bossTrailDelayTimer = 0f;
            }
            else if (_bossTrailFill > _bossDisplayedFill)
            {
                if (_bossTrailDelayTimer > 0f)
                {
                    _bossTrailDelayTimer = Mathf.Max(0f, _bossTrailDelayTimer - dt);
                }
                else
                {
                    float trailT = 1f - Mathf.Exp(-BossTrailLerpSpeed * dt);
                    _bossTrailFill = Mathf.Lerp(_bossTrailFill, _bossDisplayedFill, trailT);
                    if (_bossTrailFill - _bossDisplayedFill <= SnapEpsilon)
                    {
                        _bossTrailFill = _bossDisplayedFill;
                    }
                }
            }

            ApplyBossFillAmounts(force: false);
        }

        private void ApplyBossFillAmounts(bool force)
        {
            if (_bossHealthFill != null && (force || Mathf.Abs(_bossLastWrittenFill - _bossDisplayedFill) > FillWriteEpsilon))
            {
                _bossHealthFill.fillAmount = _bossDisplayedFill;
                _bossLastWrittenFill = _bossDisplayedFill;
            }

            if (_bossTrailFillImage != null && (force || Mathf.Abs(_bossLastWrittenTrail - _bossTrailFill) > FillWriteEpsilon))
            {
                _bossTrailFillImage.fillAmount = _bossTrailFill;
                _bossLastWrittenTrail = _bossTrailFill;
            }
        }

        private void UpdateBossText(float currentHealth, float maxHealth, float normalized, bool force)
        {
            int curInt = currentHealth <= 0f ? 0 : Mathf.CeilToInt(currentHealth);
            int maxInt = Mathf.Max(1, Mathf.RoundToInt(maxHealth));

            if (_bossHpValueText != null && (force || curInt != _lastBossHpInt || maxInt != _lastBossMaxHpInt))
            {
                _lastBossHpInt = curInt;
                _lastBossMaxHpInt = maxInt;
                _bossHpValueText.text = $"{curInt} / {maxInt}";
            }

            int phaseState = normalized <= BossPhaseTwoThreshold ? 1 : 0;
            if (_bossPhaseText != null && (force || phaseState != _lastBossPhaseState))
            {
                _lastBossPhaseState = phaseState;
                if (phaseState == 1)
                {
                    _bossPhaseText.text = "狂暴阶段 II";
                    _bossPhaseText.color = BossPhaseTwoColor;
                }
                else
                {
                    _bossPhaseText.text = "阶段 I";
                    _bossPhaseText.color = BossPhaseOneColor;
                }
            }
        }

        private void SetBossBarVisible(bool visible)
        {
            if (_bossHealthBarRoot != null && _bossHealthBarRoot.activeSelf != visible)
            {
                _bossHealthBarRoot.SetActive(visible);
            }
        }

        private void RefreshWavePanel(bool force)
        {
            WaveConfig wave = GetCurrentDisplayWave(out float elapsed, out WaveConfig nextWave);
            int waveIndex = wave != null ? wave.waveIndex : 1;
            string waveName = wave != null && !string.IsNullOrEmpty(wave.waveName) ? wave.waveName : "初潮热身";
            bool isBossWave = wave != null && wave.isBossWave;

            if (force || waveIndex != _lastWaveIndex || isBossWave != _lastWaveIsBoss)
            {
                _lastWaveIndex = waveIndex;
                _lastWaveIsBoss = isBossWave;

                if (_waveTitleText != null)
                {
                    _waveTitleText.text = $"第 {waveIndex} 波 · {waveName}";
                    _waveTitleText.color = isBossWave ? WaveTitleBossColor : WaveTitleNormalColor;
                }

                if (_objectiveText != null)
                {
                    if (isBossWave)
                    {
                        _objectiveText.text = ObjectiveBossWave;
                    }
                    else if (waveIndex <= 1)
                    {
                        _objectiveText.text = ObjectiveWave1;
                    }
                    else
                    {
                        _objectiveText.text = ObjectiveMidWaves;
                    }
                }

                if (_waveProgressFill != null)
                {
                    _waveProgressFill.color = isBossWave ? WaveBossFillColor : WaveNormalFillColor;
                }
            }

            // 存活计时文本（按整秒缓存避免每帧拼串）
            int elapsedSec = Mathf.Max(0, Mathf.FloorToInt(elapsed));
            if (_timerText != null && (force || elapsedSec != _lastElapsedSecond))
            {
                _lastElapsedSecond = elapsedSec;
                int eMin = elapsedSec / 60;
                int eSec = elapsedSec % 60;
                _timerText.text = $"存活 {eMin:00}:{eSec:00}";
            }

            // 独立醒目倒计时条带（按整秒与状态缓存）
            bool isVictory = _waveSpawner != null && _waveSpawner.IsBossDefeated;
            int countdownMode;
            int countdownSec;
            if (isVictory)
            {
                countdownMode = 3;
                countdownSec = 0;
            }
            else if (isBossWave)
            {
                countdownMode = 2;
                countdownSec = 0;
            }
            else if (nextWave != null && nextWave.isBossWave)
            {
                countdownMode = 1;
                countdownSec = Mathf.Max(0, Mathf.CeilToInt(wave.endTime - elapsed));
            }
            else if (wave != null)
            {
                countdownMode = 0;
                countdownSec = Mathf.Max(0, Mathf.CeilToInt(wave.endTime - elapsed));
            }
            else
            {
                countdownMode = 0;
                countdownSec = 60;
            }

            bool isUrgent = (countdownMode == 0 || countdownMode == 1) && countdownSec <= CountdownUrgentSeconds;
            int urgencyKey = countdownMode * 2 + (isUrgent ? 1 : 0);

            if (force || countdownSec != _lastCountdownSecond || countdownMode != _lastCountdownMode)
            {
                _lastCountdownSecond = countdownSec;
                _lastCountdownMode = countdownMode;

                if (_countdownText != null)
                {
                    if (countdownMode == 3)
                    {
                        _countdownText.text = "防线守卫成功 · 作战胜利";
                    }
                    else if (countdownMode == 2)
                    {
                        _countdownText.text = "终焉决战 · 击败关底 Boss";
                    }
                    else if (countdownMode == 1)
                    {
                        int cMin = countdownSec / 60;
                        int cSec = countdownSec % 60;
                        _countdownText.text = $"关底 Boss 降临倒计时  {cMin:00}:{cSec:00}";
                    }
                    else
                    {
                        int cMin = countdownSec / 60;
                        int cSec = countdownSec % 60;
                        _countdownText.text = $"下一波怪物刷新倒计时  {cMin:00}:{cSec:00}";
                    }
                }
            }

            if (force || urgencyKey != _lastCountdownUrgency)
            {
                _lastCountdownUrgency = urgencyKey;
                _countdownPulseActive = isUrgent;
                if (!isUrgent)
                {
                    _countdownPulsePhase = 0f;
                    if (_countdownText != null && _countdownText.rectTransform.localScale != Vector3.one)
                    {
                        _countdownText.rectTransform.localScale = Vector3.one;
                    }
                }

                Color textColor;
                Color bgColor;
                if (countdownMode == 3)
                {
                    textColor = SciFiMenuStyle.AccentGold;
                    bgColor = CountdownBgNormalColor;
                }
                else if (countdownMode == 2)
                {
                    textColor = CountdownTextBossUrgentColor;
                    bgColor = CountdownBgBossColor;
                }
                else if (countdownMode == 1)
                {
                    textColor = isUrgent ? CountdownTextBossUrgentColor : SciFiMenuStyle.AccentGold;
                    bgColor = isUrgent ? CountdownBgBossColor : CountdownBgUrgentColor;
                }
                else
                {
                    textColor = isUrgent ? CountdownTextUrgentColor : CountdownTextNormalColor;
                    bgColor = isUrgent ? CountdownBgUrgentColor : CountdownBgNormalColor;
                }

                if (_countdownText != null)
                {
                    _countdownText.color = textColor;
                }

                if (_countdownBgImage != null)
                {
                    _countdownBgImage.color = bgColor;
                }
            }

            // 进度条填充
            float progress = 0f;
            if (isVictory || isBossWave)
            {
                progress = 1f;
            }
            else if (wave != null)
            {
                float duration = Mathf.Max(0.01f, wave.endTime - wave.startTime);
                progress = Mathf.Clamp01((elapsed - wave.startTime) / duration);
            }

            if (_waveProgressFill != null && (force || Mathf.Abs(_lastWrittenProgressFill - progress) > FillWriteEpsilon))
            {
                _waveProgressFill.fillAmount = progress;
                _lastWrittenProgressFill = progress;
            }
        }

        private void UpdateCountdownPulse(float dt)
        {
            if (_countdownText == null)
            {
                return;
            }

            RectTransform rt = _countdownText.rectTransform;
            if (!_countdownPulseActive)
            {
                if (rt.localScale != Vector3.one)
                {
                    rt.localScale = Vector3.one;
                }

                return;
            }

            _countdownPulsePhase += dt * CountdownPulseSpeed;
            float scale = 1f + CountdownPulseAmplitude * (0.5f + 0.5f * Mathf.Sin(_countdownPulsePhase));
            rt.localScale = new Vector3(scale, scale, 1f);
        }

        private WaveConfig GetCurrentDisplayWave(out float elapsed, out WaveConfig nextWave)
        {
            nextWave = null;
            elapsed = _waveSpawner != null
                ? _waveSpawner.ElapsedTime
                : (_enemySpawner != null ? _enemySpawner.ElapsedSurvivalTime : 0f);

            if (_waveSpawner == null)
            {
                return null;
            }

            WaveConfig current = _waveSpawner.CurrentWave;
            var waves = _waveSpawner.Waves;
            if (current == null && waves != null && waves.Count > 0)
            {
                current = waves[0];
            }

            if (current != null && waves != null)
            {
                for (int i = 0; i < waves.Count; i++)
                {
                    if (waves[i] != null && waves[i].waveIndex == current.waveIndex + 1)
                    {
                        nextWave = waves[i];
                        break;
                    }
                }
            }

            return current;
        }

        private int GetAccurateKillCount()
        {
            int kills = _enemySpawner != null ? _enemySpawner.TotalKilledCount : 0;
            if (_waveSpawner != null &&
                _waveSpawner.IsBossDefeated &&
                _waveSpawner.ActiveBossTracker != null &&
                !_waveSpawner.ActiveBossTracker.IsKilled)
            {
                kills++;
            }

            return kills;
        }

        private void RefreshKillCount(bool force)
        {
            int kills = GetAccurateKillCount();
            if (_killCountText != null && (force || kills != _lastKillCount))
            {
                _lastKillCount = kills;
                _killCountText.text = $"击杀 {kills}";
            }
        }

        private void UpdateDashStatus(bool force)
        {
            if (_dashStatusText == null && _dashFillImage == null)
            {
                return;
            }

            bool isDashing = _playerController != null && _playerController.IsDashing;
            float remaining = _playerController != null ? _playerController.DashCooldownRemaining : 0f;
            float fill = _playerController != null ? _playerController.DashReadyNormalized : 1f;

            int dashState = isDashing ? 2 : (remaining > 0.05f ? 0 : 1);
            int tenths = dashState == 0 ? Mathf.CeilToInt(remaining * 10f) : -1;

            if (_dashStatusText != null && (force || dashState != _lastDashState || tenths != _lastDashTenths))
            {
                _lastDashState = dashState;
                _lastDashTenths = tenths;
                if (dashState == 2)
                {
                    _dashStatusText.text = "冲刺中...";
                    _dashStatusText.color = DashActiveColor;
                }
                else if (dashState == 1)
                {
                    _dashStatusText.text = "冲刺 [SPACE] 就绪";
                    _dashStatusText.color = SciFiMenuStyle.TitleColor;
                }
                else
                {
                    int sec = tenths / 10;
                    int frac = tenths % 10;
                    _dashStatusText.text = $"冲刺冷却 {sec}.{frac}s";
                    _dashStatusText.color = SciFiMenuStyle.LabelColor;
                }
            }

            if (_dashFillImage != null)
            {
                float targetFill = dashState == 0 ? Mathf.Clamp01(fill) : 1f;
                if (force || Mathf.Abs(targetFill - _lastDashFill) > FillWriteEpsilon)
                {
                    _lastDashFill = targetFill;
                    _dashFillImage.fillAmount = targetFill;
                }

                Color fillCol = dashState == 2 ? DashActiveColor : (dashState == 1 ? DashReadyColor : DashCoolingColor);
                if (force || _dashFillImage.color != fillCol)
                {
                    _dashFillImage.color = fillCol;
                }
            }
        }

        private void ShowBanner(string title, string sub, float holdDuration, bool isBossAlert)
        {
            if (_waveBannerRoot == null || _waveBannerGroup == null)
            {
                return;
            }

            if (_bannerTitleText != null)
            {
                _bannerTitleText.text = title;
                _bannerTitleText.color = isBossAlert ? SciFiMenuStyle.AccentGold : SciFiMenuStyle.TitleColor;
            }

            if (_bannerSubText != null)
            {
                _bannerSubText.text = sub;
                _bannerSubText.color = isBossAlert ? new Color(1f, 0.86f, 0.86f, 1f) : SciFiMenuStyle.BodyColor;
            }

            if (_waveBannerBg != null)
            {
                _waveBannerBg.color = isBossAlert ? BannerBossBgColor : BannerNormalBgColor;
            }

            _bannerActive = true;
            _bannerElapsed = 0f;
            _bannerHoldDuration = Mathf.Max(0.1f, holdDuration);
            _waveBannerGroup.alpha = 0f;
            _waveBannerRoot.SetActive(true);
        }

        private void UpdateBanner(float dt)
        {
            if (!_bannerActive || _waveBannerGroup == null || _waveBannerRoot == null)
            {
                return;
            }

            _bannerElapsed += dt;
            float fadeOutStart = BannerFadeInDuration + _bannerHoldDuration;
            float totalDuration = fadeOutStart + BannerFadeOutDuration;

            if (_bannerElapsed < BannerFadeInDuration)
            {
                _waveBannerGroup.alpha = Mathf.Clamp01(_bannerElapsed / BannerFadeInDuration);
            }
            else if (_bannerElapsed < fadeOutStart)
            {
                _waveBannerGroup.alpha = 1f;
            }
            else if (_bannerElapsed < totalDuration)
            {
                float t = (_bannerElapsed - fadeOutStart) / BannerFadeOutDuration;
                _waveBannerGroup.alpha = Mathf.Clamp01(1f - t);
            }
            else
            {
                HideBannerImmediate();
            }
        }

        private void HideBannerImmediate()
        {
            _bannerActive = false;
            _bannerElapsed = 0f;
            if (_waveBannerGroup != null)
            {
                _waveBannerGroup.alpha = 0f;
            }

            if (_waveBannerRoot != null && _waveBannerRoot.activeSelf)
            {
                _waveBannerRoot.SetActive(false);
            }
        }

        private void UpdateOnboardingHint(float dt)
        {
            if (_onboardingDone || _onboardingHintRoot == null || _onboardingHintGroup == null)
            {
                return;
            }

            if (_playerTransform != null)
            {
                if (!_onboardingCapturedStart)
                {
                    _onboardingStartPos = _playerTransform.position;
                    _onboardingCapturedStart = true;
                }
                else if (!_onboardingMoved)
                {
                    float dx = _playerTransform.position.x - _onboardingStartPos.x;
                    float dz = _playerTransform.position.z - _onboardingStartPos.z;
                    if (dx * dx + dz * dz >= OnboardingMoveDistSq)
                    {
                        _onboardingMoved = true;
                    }
                }
            }

            if (!_onboardingFading)
            {
                _onboardingElapsed += dt;
                bool completedActions = _onboardingElapsed >= OnboardingMinDuration && _onboardingMoved && _onboardingFired;
                bool timedOut = _onboardingElapsed >= OnboardingMaxDuration;
                if (completedActions || timedOut)
                {
                    _onboardingFading = true;
                    _onboardingFadeElapsed = 0f;
                }

                return;
            }

            _onboardingFadeElapsed += dt;
            float alpha = Mathf.Clamp01(1f - _onboardingFadeElapsed / OnboardingFadeDuration);
            _onboardingHintGroup.alpha = alpha;

            if (_onboardingFadeElapsed >= OnboardingFadeDuration)
            {
                _onboardingDone = true;
                _onboardingHintRoot.SetActive(false);
            }
        }
    }
}
