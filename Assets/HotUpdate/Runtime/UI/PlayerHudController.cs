using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 局内常驻 HUD 控制器：管理左上角玩家血量/等级/经验条与右下角武器图标/子弹数/换弹进度条。
    /// 支持直开场景自动发现与 GameSession 显式绑定双入口。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerHudController : MonoBehaviour
    {
        private const float AutoFindInterval = 0.5f;
        private const string NormalAmmoColorHex = "#FFFFFF";
        private const string LowAmmoColorHex = "#F87171";
        private const string AmmoSlashColorHex = "#94A3B8";
        private static readonly Color SubStatusNormalColor = new Color(0.580f, 0.639f, 0.722f, 1f); // #94A3B8
        private static readonly Color SubStatusReloadColor = new Color(0.984f, 0.749f, 0.141f, 1f); // #FBBF24

        [Header("目标引用（留空时自动查找玩家）")]
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private PlayerHealth _playerHealth;
        [SerializeField] private PlayerExperience _playerExperience;
        [SerializeField] private PistolWeapon _pistolWeapon;

        [Header("左上角：血量与经验")]
        [SerializeField] private UnityEngine.UI.Image _healthFillImage;
        [SerializeField] private UnityEngine.UI.Image _healthDamageTrailImage;
        [SerializeField] private UnityEngine.UI.Image _healthShieldFillImage;
        [SerializeField] private TMPro.TMP_Text _healthValueText;
        [SerializeField] private UnityEngine.UI.Image _expFillImage;
        [SerializeField] private TMPro.TMP_Text _levelText;
        [SerializeField] private TMPro.TMP_Text _expValueText;

        [Header("右下角：武器与弹药")]
        [SerializeField] private UnityEngine.UI.Image _weaponIconImage;
        [SerializeField] private TMPro.TMP_Text _ammoText;
        [SerializeField] private TMPro.TMP_Text _ammoSubStatusText;
        [SerializeField] private GameObject _reloadBarRoot;
        [SerializeField] private UnityEngine.UI.Image _reloadFillImage;

        [Header("配色与动效参数")]
        [SerializeField] private Color _healthBarColor = Color.white;                                      // 保留绯红蜂窝预渲染贴图本色
        [SerializeField] private Color _healthLowColor = new Color(1.000f, 0.500f, 0.560f, 1f);          // 低血量警示闪烁
        [SerializeField] private Color _healthTrailColor = new Color(1.000f, 0.820f, 0.400f, 1f);        // #FFD166
        [SerializeField] private Color _healthShieldColor = new Color(0.100f, 0.680f, 1.000f, 0.72f);    // 护盾蓝色半透明遮罩
        [SerializeField, Range(0.05f, 0.6f)] private float _lowHealthThreshold = 0.30f;
        [SerializeField, Min(0.1f)] private float _healthFillLerpSpeed = 12f;
        [SerializeField, Min(0f)] private float _healthTrailDelay = 0.22f;
        [SerializeField, Min(0.1f)] private float _healthTrailLerpSpeed = 3.2f;
        [SerializeField, Min(0.1f)] private float _lowHealthPulseSpeed = 7.5f;
        [SerializeField, Min(0.1f)] private float _shieldFillLerpSpeed = 14f;
        [SerializeField, Min(0.1f)] private float _shieldPulseSpeed = 3.2f;
        [SerializeField, Range(0f, 0.3f)] private float _shieldPulseAlphaAmplitude = 0.10f;

        [SerializeField] private Color _expBarColor = Color.white;                                         // 保留青色斜纹预渲染贴图本色
        [SerializeField] private Color _expLevelUpFlashColor = new Color(1.000f, 0.900f, 0.380f, 1f);    // 升级亮金闪烁
        [SerializeField, Min(0.05f)] private float _levelUpFlashDuration = 0.45f;
        [SerializeField, Min(0)] private int _lowAmmoThreshold = 3;

        private PlayerController _boundPlayer;
        private PlayerHealth _boundHealth;
        private PlayerExperience _boundExperience;
        private PistolWeapon _boundWeapon;

        private float _nextFindTime;

        // 血条与经验条动画状态
        private float _targetHealthFill = 1f;
        private float _displayedHealthFill = 1f;
        private float _trailHealthFill = 1f;
        private float _trailDelayTimer;
        private float _targetShieldFill;
        private float _displayedShieldFill;
        private float _targetExpFill;
        private float _displayedExpFill;
        private float _levelUpFlashTimer;

        // 换弹状态
        private bool _isReloadingDisplayed;
        private float _reloadElapsed;

        // 文本缓存（仅变化时重生成字符串，保证 Update 零分配）
        private int _lastDisplayedHealth = int.MinValue;
        private int _lastDisplayedMaxHealth = int.MinValue;
        private int _lastDisplayedShield = int.MinValue;
        private int _lastDisplayedLevel = int.MinValue;
        private int _lastDisplayedExp = int.MinValue;
        private int _lastDisplayedExpToNext = int.MinValue;
        private bool _lastDisplayedMaxLevel;
        private int _lastDisplayedAmmo = int.MinValue;
        private int _lastDisplayedReserve = int.MinValue;
        private int _lastDisplayedMagSize = int.MinValue;
        private bool _lastDisplayedInfinite;
        private bool _lastDisplayedReloading;

        private string _displayedHealthPlainText = string.Empty;
        private string _displayedExpPlainText = string.Empty;
        private string _displayedLevelPlainText = string.Empty;
        private string _displayedAmmoPlainText = string.Empty;
        private string _displayedSubStatusPlainText = string.Empty;

        // 弹药面板双端自适应布局缓存
        private RectTransform _ammoPanelRect;
        private bool _ammoLayoutCaptured;
        private Vector2 _defaultAmmoAnchorMin;
        private Vector2 _defaultAmmoAnchorMax;
        private Vector2 _defaultAmmoPivot;
        private Vector2 _defaultAmmoAnchoredPos;
        private Vector3 _defaultAmmoLocalScale = Vector3.one;
        private bool _isAmmoLayoutTouch;

        /// <summary>当前绑定的玩家控制器。</summary>
        public PlayerController BoundPlayer => _boundPlayer;

        /// <summary>当前绑定的玩家生命组件。</summary>
        public PlayerHealth BoundHealth => _boundHealth;

        /// <summary>当前绑定的玩家经验组件。</summary>
        public PlayerExperience BoundExperience => _boundExperience;

        /// <summary>当前绑定的武器组件。</summary>
        public PistolWeapon BoundWeapon => _boundWeapon;

        /// <summary>当前展示的血量纯文本。</summary>
        public string DisplayedHealthText => _displayedHealthPlainText;

        /// <summary>当前展示的经验纯文本。</summary>
        public string DisplayedExpText => _displayedExpPlainText;

        /// <summary>当前展示的等级纯文本。</summary>
        public string DisplayedLevelText => _displayedLevelPlainText;

        /// <summary>当前展示的弹药纯文本（如 "12 / ∞" 或 "12 / 72"）。</summary>
        public string DisplayedAmmoPlainText => _displayedAmmoPlainText;

        /// <summary>当前展示的弹药副状态文本（如 "弹匣上限 12" 或 "换弹中..."）。</summary>
        public string DisplayedSubStatusText => _displayedSubStatusPlainText;

        /// <summary>HUD 当前是否处于换弹展示状态。</summary>
        public bool IsReloadingDisplayed => _isReloadingDisplayed;

        /// <summary>当前主血条填充值（0~1）。</summary>
        public float HealthFillAmount => _healthFillImage != null ? _healthFillImage.fillAmount : _displayedHealthFill;

        /// <summary>当前残影血条填充值（0~1）。</summary>
        public float HealthTrailFillAmount => _healthDamageTrailImage != null ? _healthDamageTrailImage.fillAmount : _trailHealthFill;

        /// <summary>当前护盾遮罩填充值（0~1）。</summary>
        public float ShieldFillAmount => _healthShieldFillImage != null ? _healthShieldFillImage.fillAmount : _displayedShieldFill;

        /// <summary>当前护盾遮罩目标填充值（0~1）。</summary>
        public float TargetShieldFillAmount => _targetShieldFill;

        /// <summary>当前护盾蓝色遮罩是否可见。</summary>
        public bool IsShieldOverlayVisible => _healthShieldFillImage != null && _healthShieldFillImage.enabled && _healthShieldFillImage.gameObject.activeInHierarchy && _displayedShieldFill > 0.0001f;

        /// <summary>当前经验条填充值（0~1）。</summary>
        public float ExpFillAmount => _expFillImage != null ? _expFillImage.fillAmount : _displayedExpFill;

        /// <summary>当前换弹条填充值（0~1）。</summary>
        public float ReloadFillAmount => _reloadFillImage != null ? _reloadFillImage.fillAmount : 0f;

        /// <summary>当前弹药面板 RectTransform 是否已迁至移动端右上安全区。</summary>
        public bool IsAmmoPanelInTouchLayout => _isAmmoLayoutTouch;

        /// <summary>当前绑定的弹药面板 RectTransform。</summary>
        public RectTransform AmmoPanelRect => _ammoPanelRect;

        private void Awake()
        {
            SafeAreaFitter.Attach(gameObject, edgeInsetMode: false);
            CaptureAmmoPanelLayoutIfNeeded();
            EnsureShieldOverlayImage();
            DisableAllRaycastTargets();
            EnsureRichTextEnabled();
            ApplyStaticColors();
            SetReloadBarVisible(false, 0f);
            ApplyControlSchemeLayout(ControlSchemeDetector.IsTouchControlsActive);
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
            CaptureAmmoPanelLayoutIfNeeded();
            ApplyControlSchemeLayout(ControlSchemeDetector.IsTouchControlsActive);

            if (_playerController != null || _playerHealth != null || _playerExperience != null || _pistolWeapon != null)
            {
                BindPlayer(_playerController, _playerHealth, _playerExperience, _pistolWeapon);
            }
            else if (_boundPlayer == null)
            {
                TryAutoFindPlayer();
            }
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            UnbindAll();
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            ApplyControlSchemeLayout(isTouchActive);
        }

        private void CaptureAmmoPanelLayoutIfNeeded()
        {
            if (_ammoLayoutCaptured)
            {
                return;
            }

            if (_ammoPanelRect == null)
            {
                Transform candidate = _ammoText != null ? _ammoText.transform : null;
                while (candidate != null)
                {
                    if (candidate.name == "BottomRightAmmoPanel")
                    {
                        _ammoPanelRect = candidate as RectTransform;
                        break;
                    }

                    if (candidate == transform)
                    {
                        break;
                    }

                    candidate = candidate.parent;
                }

                if (_ammoPanelRect == null)
                {
                    Transform found = transform.Find("BottomRightAmmoPanel");
                    if (found != null)
                    {
                        _ammoPanelRect = found as RectTransform;
                    }
                }
            }

            if (_ammoPanelRect != null)
            {
                _defaultAmmoAnchorMin = _ammoPanelRect.anchorMin;
                _defaultAmmoAnchorMax = _ammoPanelRect.anchorMax;
                _defaultAmmoPivot = _ammoPanelRect.pivot;
                _defaultAmmoAnchoredPos = _ammoPanelRect.anchoredPosition;
                _defaultAmmoLocalScale = _ammoPanelRect.localScale;
                _ammoLayoutCaptured = true;
            }
        }

        private void ApplyControlSchemeLayout(bool isTouchActive)
        {
            CaptureAmmoPanelLayoutIfNeeded();
            if (_ammoPanelRect == null || !_ammoLayoutCaptured)
            {
                _isAmmoLayoutTouch = isTouchActive;
                return;
            }

            _isAmmoLayoutTouch = isTouchActive;
            if (isTouchActive)
            {
                _ammoPanelRect.anchorMin = new Vector2(1f, 1f);
                _ammoPanelRect.anchorMax = new Vector2(1f, 1f);
                _ammoPanelRect.pivot = new Vector2(1f, 1f);
                _ammoPanelRect.anchoredPosition = new Vector2(-24f, -82f);
                _ammoPanelRect.localScale = new Vector3(0.86f, 0.86f, 1f);
            }
            else
            {
                _ammoPanelRect.anchorMin = _defaultAmmoAnchorMin;
                _ammoPanelRect.anchorMax = _defaultAmmoAnchorMax;
                _ammoPanelRect.pivot = _defaultAmmoPivot;
                _ammoPanelRect.anchoredPosition = _defaultAmmoAnchoredPos;
                _ammoPanelRect.localScale = _defaultAmmoLocalScale;
            }
        }

        private void Update()
        {
            if (NeedsAutoBind() && Time.unscaledTime >= _nextFindTime)
            {
                TryAutoFindPlayer();
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            UpdateHealthVisuals(dt);
            UpdateExpVisuals(dt);
            UpdateReloadVisuals(dt);
        }

        /// <summary>
        /// 绑定目标玩家及对应子组件（未传的子组件将自动在玩家对象上查找）。
        /// </summary>
        public void BindPlayer(
            PlayerController player,
            PlayerHealth health = null,
            PlayerExperience experience = null,
            PistolWeapon weapon = null)
        {
            if (player != null)
            {
                if (health == null) health = player.GetComponent<PlayerHealth>();
                if (experience == null) experience = player.GetComponent<PlayerExperience>();
                if (weapon == null) weapon = player.GetComponent<PistolWeapon>();
            }

            bool sameBinding =
                _boundPlayer == player &&
                _boundHealth == health &&
                _boundExperience == experience &&
                _boundWeapon == weapon;

            if (sameBinding && player != null)
            {
                RefreshAll(force: false, snapBars: false);
                return;
            }

            UnbindAll();

            _playerController = player;
            _playerHealth = health;
            _playerExperience = experience;
            _pistolWeapon = weapon;

            _boundPlayer = player;
            _boundHealth = health;
            _boundExperience = experience;
            _boundWeapon = weapon;

            if (_boundHealth != null)
            {
                _boundHealth.EnsureInitialized();
                _boundHealth.OnHealthChanged += HandleHealthChanged;
                _boundHealth.OnShieldChanged += HandleShieldChanged;
                _boundHealth.OnDied += HandlePlayerDied;
            }

            if (_boundExperience != null)
            {
                _boundExperience.EnsureInitialized();
                _boundExperience.OnExperienceChanged += HandleExperienceChanged;
                _boundExperience.OnLevelUp += HandleLevelUp;
            }

            if (_boundWeapon != null)
            {
                _boundWeapon.OnAmmoChanged += HandleAmmoChanged;
                _boundWeapon.OnReloadStarted += HandleReloadStarted;
                _boundWeapon.OnReloadCompleted += HandleReloadCompleted;
                _boundWeapon.OnReloadCanceled += HandleReloadCanceled;
            }

            EnsureRichTextEnabled();
            RefreshAll(force: true, snapBars: true);
        }

        /// <summary>
        /// 供自动化测试干净注入 UI 与目标引用。
        /// </summary>
        public void ConfigureForTesting(
            UnityEngine.UI.Image healthFillImage = null,
            UnityEngine.UI.Image healthDamageTrailImage = null,
            TMPro.TMP_Text healthValueText = null,
            UnityEngine.UI.Image expFillImage = null,
            TMPro.TMP_Text levelText = null,
            TMPro.TMP_Text expValueText = null,
            UnityEngine.UI.Image weaponIconImage = null,
            TMPro.TMP_Text ammoText = null,
            TMPro.TMP_Text ammoSubStatusText = null,
            GameObject reloadBarRoot = null,
            UnityEngine.UI.Image reloadFillImage = null,
            float? healthTrailDelay = null,
            float? healthFillLerpSpeed = null,
            float? healthTrailLerpSpeed = null,
            UnityEngine.UI.Image healthShieldFillImage = null)
        {
            if (healthFillImage != null) _healthFillImage = healthFillImage;
            if (healthDamageTrailImage != null) _healthDamageTrailImage = healthDamageTrailImage;
            if (healthShieldFillImage != null) _healthShieldFillImage = healthShieldFillImage;
            if (healthValueText != null) _healthValueText = healthValueText;
            if (expFillImage != null) _expFillImage = expFillImage;
            if (levelText != null) _levelText = levelText;
            if (expValueText != null) _expValueText = expValueText;
            if (weaponIconImage != null) _weaponIconImage = weaponIconImage;
            if (ammoText != null) _ammoText = ammoText;
            if (ammoSubStatusText != null) _ammoSubStatusText = ammoSubStatusText;
            if (reloadBarRoot != null) _reloadBarRoot = reloadBarRoot;
            if (reloadFillImage != null) _reloadFillImage = reloadFillImage;

            if (healthTrailDelay.HasValue) _healthTrailDelay = Mathf.Max(0f, healthTrailDelay.Value);
            if (healthFillLerpSpeed.HasValue) _healthFillLerpSpeed = Mathf.Max(0.1f, healthFillLerpSpeed.Value);
            if (healthTrailLerpSpeed.HasValue) _healthTrailLerpSpeed = Mathf.Max(0.1f, healthTrailLerpSpeed.Value);

            EnsureShieldOverlayImage();
            CaptureAmmoPanelLayoutIfNeeded();
            ApplyControlSchemeLayout(ControlSchemeDetector.IsTouchControlsActive);
            DisableAllRaycastTargets();
            EnsureRichTextEnabled();
            ApplyStaticColors();
            RefreshAll(force: true, snapBars: true);
        }

        /// <summary>格式化弹药纯文本。</summary>
        public static string FormatAmmoPlainText(int currentAmmo, int reserveAmmo, bool infiniteReserve)
        {
            int cur = Mathf.Max(0, currentAmmo);
            return infiniteReserve
                ? $"{cur} / ∞"
                : $"{cur} / {Mathf.Max(0, reserveAmmo)}";
        }

        /// <summary>格式化血量文本（无护盾为「当前 / 上限」，有护盾时将有效总血量显示为「当前+护盾 / 上限」）。</summary>
        public static string FormatHealthText(float currentHealth, float maxHealth, float currentShield = 0f)
        {
            int max = Mathf.Max(1, Mathf.RoundToInt(maxHealth));
            int cur = currentHealth <= 0f ? 0 : Mathf.Min(max, Mathf.CeilToInt(currentHealth));
            int shield = (currentHealth > 0f && currentShield > 0.0001f) ? Mathf.CeilToInt(currentShield) : 0;
            int total = cur + shield;
            return $"{total} / {max}";
        }

        /// <summary>格式化带富文本颜色的血量文本（有护盾时有效总血量数字显示为蓝色）。</summary>
        public static string FormatHealthRichText(float currentHealth, float maxHealth, float currentShield = 0f)
        {
            int max = Mathf.Max(1, Mathf.RoundToInt(maxHealth));
            int cur = currentHealth <= 0f ? 0 : Mathf.Min(max, Mathf.CeilToInt(currentHealth));
            int shield = (currentHealth > 0f && currentShield > 0.0001f) ? Mathf.CeilToInt(currentShield) : 0;
            if (shield > 0)
            {
                return $"<color=#5BC0FF>{cur + shield}</color> / {max}";
            }

            return $"{cur} / {max}";
        }

        /// <summary>格式化经验文本。</summary>
        public static string FormatExpText(int currentExp, int expToNextLevel, bool isMaxLevel)
        {
            return isMaxLevel
                ? "已满级"
                : $"{Mathf.Max(0, currentExp)} / {Mathf.Max(1, expToNextLevel)}";
        }

        /// <summary>格式化等级文本。</summary>
        public static string FormatLevelText(int level)
        {
            return $"等级 {Mathf.Max(1, level)}";
        }

        private bool NeedsAutoBind()
        {
            if (_boundPlayer == null)
            {
                return true;
            }

            return _boundHealth == null || _boundExperience == null || _boundWeapon == null;
        }

        private void TryAutoFindPlayer()
        {
            _nextFindTime = Time.unscaledTime + AutoFindInterval;
            PlayerController target = _boundPlayer != null ? _boundPlayer : FindFirstObjectByType<PlayerController>();
            if (target != null)
            {
                BindPlayer(target);
            }
        }

        private void UnbindAll()
        {
            if (_boundHealth != null)
            {
                _boundHealth.OnHealthChanged -= HandleHealthChanged;
                _boundHealth.OnShieldChanged -= HandleShieldChanged;
                _boundHealth.OnDied -= HandlePlayerDied;
                _boundHealth = null;
            }

            if (_boundExperience != null)
            {
                _boundExperience.OnExperienceChanged -= HandleExperienceChanged;
                _boundExperience.OnLevelUp -= HandleLevelUp;
                _boundExperience = null;
            }

            if (_boundWeapon != null)
            {
                _boundWeapon.OnAmmoChanged -= HandleAmmoChanged;
                _boundWeapon.OnReloadStarted -= HandleReloadStarted;
                _boundWeapon.OnReloadCompleted -= HandleReloadCompleted;
                _boundWeapon.OnReloadCanceled -= HandleReloadCanceled;
                _boundWeapon = null;
            }

            _boundPlayer = null;
        }

        private void HandleHealthChanged(float currentHealth, float maxHealth, float delta)
        {
            UpdateHealthState(currentHealth, maxHealth, delta, forceText: false, snapBars: false);
        }

        private void HandleShieldChanged(float currentShield, float maxShield, float delta)
        {
            if (_boundHealth == null)
            {
                return;
            }

            UpdateHealthState(_boundHealth.CurrentHealth, _boundHealth.MaxHealth, 0f, forceText: false, snapBars: false);
        }

        private void HandlePlayerDied(PlayerHealth health)
        {
            UpdateHealthState(0f, health != null ? health.MaxHealth : 100f, 0f, forceText: true, snapBars: false);
        }

        private void HandleExperienceChanged(int currentExp, int expToNextLevel, int currentLevel, int gainedExp)
        {
            bool isMax = _boundExperience != null && _boundExperience.IsMaxLevel;
            UpdateExperienceState(currentLevel, currentExp, expToNextLevel, isMax, forceText: false, snapBar: false);
        }

        private void HandleLevelUp(int newLevel, int pendingLevelUpCount)
        {
            _levelUpFlashTimer = _levelUpFlashDuration;
            if (_expFillImage != null)
            {
                _expFillImage.color = _expLevelUpFlashColor;
            }

            if (_boundExperience != null)
            {
                if (!_boundExperience.IsMaxLevel)
                {
                    _displayedExpFill = 0f;
                }

                UpdateExperienceState(
                    _boundExperience.CurrentLevel,
                    _boundExperience.CurrentExp,
                    _boundExperience.ExpToNextLevel,
                    _boundExperience.IsMaxLevel,
                    forceText: true,
                    snapBar: false);
            }
        }

        private void HandleAmmoChanged(int currentAmmo, int reserveAmmo)
        {
            if (_boundWeapon == null)
            {
                return;
            }

            UpdateAmmoState(
                currentAmmo,
                reserveAmmo,
                _boundWeapon.MagazineSize,
                _boundWeapon.InfiniteReserveAmmo,
                _boundWeapon.IsReloading,
                forceText: false);
        }

        private void HandleReloadStarted()
        {
            _isReloadingDisplayed = true;
            _reloadElapsed = 0f;
            SetReloadBarVisible(true, 0f);

            if (_boundWeapon != null)
            {
                UpdateAmmoState(
                    _boundWeapon.CurrentAmmo,
                    _boundWeapon.ReserveAmmo,
                    _boundWeapon.MagazineSize,
                    _boundWeapon.InfiniteReserveAmmo,
                    isReloading: true,
                    forceText: true);
            }
        }

        private void HandleReloadCompleted()
        {
            ClearReloadVisuals();
        }

        private void HandleReloadCanceled()
        {
            ClearReloadVisuals();
        }

        private void ClearReloadVisuals()
        {
            _isReloadingDisplayed = false;
            _reloadElapsed = 0f;
            SetReloadBarVisible(false, 0f);

            if (_boundWeapon != null)
            {
                UpdateAmmoState(
                    _boundWeapon.CurrentAmmo,
                    _boundWeapon.ReserveAmmo,
                    _boundWeapon.MagazineSize,
                    _boundWeapon.InfiniteReserveAmmo,
                    isReloading: false,
                    forceText: true);
            }
        }

        private void RefreshAll(bool force, bool snapBars)
        {
            if (_boundHealth != null)
            {
                _boundHealth.EnsureInitialized();
                UpdateHealthState(_boundHealth.CurrentHealth, _boundHealth.MaxHealth, 0f, force, snapBars);
            }

            if (_boundExperience != null)
            {
                _boundExperience.EnsureInitialized();
                UpdateExperienceState(
                    _boundExperience.CurrentLevel,
                    _boundExperience.CurrentExp,
                    _boundExperience.ExpToNextLevel,
                    _boundExperience.IsMaxLevel,
                    force,
                    snapBars);
            }

            if (_boundWeapon != null)
            {
                _isReloadingDisplayed = _boundWeapon.IsReloading;
                if (!_isReloadingDisplayed)
                {
                    _reloadElapsed = 0f;
                }

                SetReloadBarVisible(_isReloadingDisplayed, _isReloadingDisplayed ? Mathf.Clamp01(_reloadElapsed / Mathf.Max(0.05f, _boundWeapon.ReloadDuration)) : 0f);
                UpdateAmmoState(
                    _boundWeapon.CurrentAmmo,
                    _boundWeapon.ReserveAmmo,
                    _boundWeapon.MagazineSize,
                    _boundWeapon.InfiniteReserveAmmo,
                    _isReloadingDisplayed,
                    force);
            }
        }

        private void UpdateHealthState(float currentHealth, float maxHealth, float delta, bool forceText, bool snapBars)
        {
            float safeMax = Mathf.Max(1f, maxHealth);
            float normalized = Mathf.Clamp01(currentHealth / safeMax);
            float previousTarget = _targetHealthFill;
            _targetHealthFill = normalized;

            if (snapBars)
            {
                _displayedHealthFill = normalized;
                _trailHealthFill = normalized;
                _trailDelayTimer = 0f;
            }
            else if (delta < -0.0001f || normalized < previousTarget - 0.0001f)
            {
                if (_trailHealthFill < previousTarget)
                {
                    _trailHealthFill = previousTarget;
                }

                _trailDelayTimer = _healthTrailDelay;
            }
            else if (normalized > _trailHealthFill)
            {
                _trailHealthFill = normalized;
                _trailDelayTimer = 0f;
            }

            if (_healthFillImage != null)
            {
                _healthFillImage.fillAmount = _displayedHealthFill;
            }

            if (_healthDamageTrailImage != null)
            {
                _healthDamageTrailImage.fillAmount = _trailHealthFill;
            }

            float shieldRatio = 0f;
            if (currentHealth > 0f && _boundHealth != null && _boundHealth.CurrentShield > 0.0001f)
            {
                shieldRatio = Mathf.Clamp01(_boundHealth.CurrentShield / Mathf.Max(1f, _boundHealth.MaxShield));
            }

            _targetShieldFill = shieldRatio;
            if (snapBars)
            {
                _displayedShieldFill = shieldRatio;
            }

            if (_healthShieldFillImage != null)
            {
                _healthShieldFillImage.fillAmount = _displayedShieldFill;
                _healthShieldFillImage.enabled = _displayedShieldFill > 0.0001f || _targetShieldFill > 0.0001f;
            }

            int maxInt = Mathf.Max(1, Mathf.RoundToInt(safeMax));
            int curInt = currentHealth <= 0f ? 0 : Mathf.Min(maxInt, Mathf.CeilToInt(currentHealth));
            float rawShield = (currentHealth > 0f && _boundHealth != null) ? _boundHealth.CurrentShield : 0f;
            int shieldInt = rawShield > 0.0001f ? Mathf.CeilToInt(rawShield) : 0;

            if (forceText || curInt != _lastDisplayedHealth || maxInt != _lastDisplayedMaxHealth || shieldInt != _lastDisplayedShield)
            {
                _lastDisplayedHealth = curInt;
                _lastDisplayedMaxHealth = maxInt;
                _lastDisplayedShield = shieldInt;

                string plainHealth = FormatHealthText(currentHealth, safeMax, rawShield);
                _displayedHealthPlainText = plainHealth;
                if (_healthValueText != null)
                {
                    _healthValueText.richText = true;
                    _healthValueText.text = FormatHealthRichText(currentHealth, safeMax, rawShield);
                }
            }
        }

        private void UpdateExperienceState(int level, int currentExp, int expToNextLevel, bool isMaxLevel, bool forceText, bool snapBar)
        {
            _targetExpFill = isMaxLevel
                ? 1f
                : (expToNextLevel > 0 ? Mathf.Clamp01((float)currentExp / expToNextLevel) : 1f);

            if (snapBar)
            {
                _displayedExpFill = _targetExpFill;
            }

            if (_expFillImage != null)
            {
                _expFillImage.fillAmount = _displayedExpFill;
            }

            if (forceText || level != _lastDisplayedLevel)
            {
                _lastDisplayedLevel = level;
                _displayedLevelPlainText = FormatLevelText(level);
                if (_levelText != null)
                {
                    _levelText.text = _displayedLevelPlainText;
                }
            }

            if (forceText || currentExp != _lastDisplayedExp || expToNextLevel != _lastDisplayedExpToNext || isMaxLevel != _lastDisplayedMaxLevel)
            {
                _lastDisplayedExp = currentExp;
                _lastDisplayedExpToNext = expToNextLevel;
                _lastDisplayedMaxLevel = isMaxLevel;
                _displayedExpPlainText = FormatExpText(currentExp, expToNextLevel, isMaxLevel);
                if (_expValueText != null)
                {
                    _expValueText.text = _displayedExpPlainText;
                }
            }
        }

        private void UpdateAmmoState(
            int currentAmmo,
            int reserveAmmo,
            int magazineSize,
            bool infiniteReserve,
            bool isReloading,
            bool forceText)
        {
            int cur = Mathf.Max(0, currentAmmo);
            int res = Mathf.Max(0, reserveAmmo);
            int mag = Mathf.Max(1, magazineSize);

            if (forceText || cur != _lastDisplayedAmmo || res != _lastDisplayedReserve || infiniteReserve != _lastDisplayedInfinite)
            {
                _lastDisplayedAmmo = cur;
                _lastDisplayedReserve = res;
                _lastDisplayedInfinite = infiniteReserve;
                _displayedAmmoPlainText = FormatAmmoPlainText(cur, res, infiniteReserve);

                if (_ammoText != null)
                {
                    _ammoText.richText = true;
                    string countColor = cur <= _lowAmmoThreshold ? LowAmmoColorHex : NormalAmmoColorHex;
                    string tail = infiniteReserve ? "∞" : res.ToString();
                    _ammoText.text = $"<color={countColor}>{cur}</color> <size=72%><color={AmmoSlashColorHex}>/ {tail}</color></size>";
                }
            }

            if (forceText || mag != _lastDisplayedMagSize || isReloading != _lastDisplayedReloading)
            {
                _lastDisplayedMagSize = mag;
                _lastDisplayedReloading = isReloading;
                _displayedSubStatusPlainText = isReloading ? "换弹中..." : $"弹匣上限 {mag}";

                if (_ammoSubStatusText != null)
                {
                    _ammoSubStatusText.text = _displayedSubStatusPlainText;
                    _ammoSubStatusText.color = isReloading ? SubStatusReloadColor : SubStatusNormalColor;
                }
            }
        }

        private void UpdateHealthVisuals(float dt)
        {
            if (!Mathf.Approximately(_displayedHealthFill, _targetHealthFill))
            {
                _displayedHealthFill = Mathf.MoveTowards(_displayedHealthFill, _targetHealthFill, _healthFillLerpSpeed * dt);
                if (_healthFillImage != null)
                {
                    _healthFillImage.fillAmount = _displayedHealthFill;
                }
            }

            if (_trailHealthFill > _targetHealthFill)
            {
                if (_trailDelayTimer > 0f)
                {
                    _trailDelayTimer -= dt;
                }
                else
                {
                    _trailHealthFill = Mathf.MoveTowards(_trailHealthFill, _targetHealthFill, _healthTrailLerpSpeed * dt);
                    if (_healthDamageTrailImage != null)
                    {
                        _healthDamageTrailImage.fillAmount = _trailHealthFill;
                    }
                }
            }
            else if (_trailHealthFill < _targetHealthFill)
            {
                _trailHealthFill = _targetHealthFill;
                if (_healthDamageTrailImage != null)
                {
                    _healthDamageTrailImage.fillAmount = _trailHealthFill;
                }
            }

            if (_healthFillImage != null)
            {
                if (_targetHealthFill > 0f && _targetHealthFill <= _lowHealthThreshold)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * _lowHealthPulseSpeed);
                    _healthFillImage.color = Color.Lerp(_healthBarColor, _healthLowColor, pulse);
                }
                else
                {
                    _healthFillImage.color = _healthBarColor;
                }
            }

            if (!Mathf.Approximately(_displayedShieldFill, _targetShieldFill))
            {
                _displayedShieldFill = Mathf.MoveTowards(_displayedShieldFill, _targetShieldFill, _shieldFillLerpSpeed * dt);
                if (_healthShieldFillImage != null)
                {
                    _healthShieldFillImage.fillAmount = _displayedShieldFill;
                }
            }

            if (_healthShieldFillImage != null)
            {
                bool shouldShowShield = _displayedShieldFill > 0.0001f || _targetShieldFill > 0.0001f;
                if (_healthShieldFillImage.enabled != shouldShowShield)
                {
                    _healthShieldFillImage.enabled = shouldShowShield;
                }

                if (shouldShowShield)
                {
                    float alphaPulse = Mathf.Sin(Time.unscaledTime * _shieldPulseSpeed) * _shieldPulseAlphaAmplitude;
                    Color shieldColor = _healthShieldColor;
                    shieldColor.a = Mathf.Clamp01(_healthShieldColor.a + alphaPulse);
                    _healthShieldFillImage.color = shieldColor;
                }
            }
        }

        private void UpdateExpVisuals(float dt)
        {
            if (!Mathf.Approximately(_displayedExpFill, _targetExpFill))
            {
                float speed = _targetExpFill < _displayedExpFill ? 16f : 8f;
                _displayedExpFill = Mathf.MoveTowards(_displayedExpFill, _targetExpFill, speed * dt);
                if (_expFillImage != null)
                {
                    _expFillImage.fillAmount = _displayedExpFill;
                }
            }

            if (_levelUpFlashTimer > 0f)
            {
                _levelUpFlashTimer -= dt;
                if (_expFillImage != null)
                {
                    float t = _levelUpFlashDuration > 0f ? Mathf.Clamp01(_levelUpFlashTimer / _levelUpFlashDuration) : 0f;
                    _expFillImage.color = Color.Lerp(_expBarColor, _expLevelUpFlashColor, t);
                }
            }
        }

        private void UpdateReloadVisuals(float dt)
        {
            if (!_isReloadingDisplayed || _boundWeapon == null)
            {
                return;
            }

            if (!_boundWeapon.IsReloading)
            {
                ClearReloadVisuals();
                return;
            }

            _reloadElapsed += dt;
            float progress = Mathf.Clamp01(_reloadElapsed / Mathf.Max(0.05f, _boundWeapon.ReloadDuration));
            if (_reloadFillImage != null)
            {
                _reloadFillImage.fillAmount = progress;
            }
        }

        private void SetReloadBarVisible(bool visible, float fillAmount)
        {
            if (_reloadFillImage != null)
            {
                _reloadFillImage.fillAmount = Mathf.Clamp01(fillAmount);
            }

            if (_reloadBarRoot != null)
            {
                _reloadBarRoot.SetActive(visible);
            }
        }

        private void EnsureRichTextEnabled()
        {
            if (_healthValueText != null)
            {
                _healthValueText.richText = true;
            }

            if (_ammoText != null)
            {
                _ammoText.richText = true;
            }
        }

        private void EnsureShieldOverlayImage()
        {
            if (_healthShieldFillImage != null || _healthFillImage == null)
            {
                return;
            }

            Transform parent = _healthFillImage.transform.parent;
            if (parent == null)
            {
                return;
            }

            Transform existing = parent.Find("HealthShieldOverlay");
            if (existing != null)
            {
                _healthShieldFillImage = existing.GetComponent<UnityEngine.UI.Image>();
            }

            if (_healthShieldFillImage == null)
            {
                var go = new GameObject("HealthShieldOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
                go.layer = _healthFillImage.gameObject.layer;
                RectTransform rt = go.GetComponent<RectTransform>();
                RectTransform fillRt = _healthFillImage.rectTransform;
                rt.SetParent(parent, false);
                rt.anchorMin = fillRt.anchorMin;
                rt.anchorMax = fillRt.anchorMax;
                rt.anchoredPosition = fillRt.anchoredPosition;
                rt.sizeDelta = fillRt.sizeDelta;
                rt.pivot = fillRt.pivot;
                rt.localScale = Vector3.one;
                rt.SetSiblingIndex(_healthFillImage.transform.GetSiblingIndex() + 1);

                _healthShieldFillImage = go.GetComponent<UnityEngine.UI.Image>();
                _healthShieldFillImage.sprite = _healthFillImage.sprite;
                _healthShieldFillImage.type = UnityEngine.UI.Image.Type.Filled;
                _healthShieldFillImage.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
                _healthShieldFillImage.fillOrigin = (int)UnityEngine.UI.Image.OriginHorizontal.Left;
                _healthShieldFillImage.fillAmount = 0f;
                _healthShieldFillImage.raycastTarget = false;
                _healthShieldFillImage.enabled = false;
            }
        }

        private void ApplyStaticColors()
        {
            if (_healthFillImage != null) _healthFillImage.color = _healthBarColor;
            if (_healthDamageTrailImage != null) _healthDamageTrailImage.color = _healthTrailColor;
            if (_healthShieldFillImage != null) _healthShieldFillImage.color = _healthShieldColor;
            if (_expFillImage != null) _expFillImage.color = _expBarColor;
        }

        private void DisableAllRaycastTargets()
        {
            SetGraphicRaycastOff(_healthFillImage);
            SetGraphicRaycastOff(_healthDamageTrailImage);
            SetGraphicRaycastOff(_healthShieldFillImage);
            SetGraphicRaycastOff(_healthValueText);
            SetGraphicRaycastOff(_expFillImage);
            SetGraphicRaycastOff(_levelText);
            SetGraphicRaycastOff(_expValueText);
            SetGraphicRaycastOff(_weaponIconImage);
            SetGraphicRaycastOff(_ammoText);
            SetGraphicRaycastOff(_ammoSubStatusText);
            SetGraphicRaycastOff(_reloadFillImage);

            // 确保整个 HUD 根下所有 Image/TMP_Text 都不阻挡射线
            var graphics = GetComponentsInChildren<UnityEngine.UI.Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                {
                    graphics[i].raycastTarget = false;
                }
            }
        }

        private static void SetGraphicRaycastOff(UnityEngine.UI.Graphic graphic)
        {
            if (graphic != null)
            {
                graphic.raycastTarget = false;
            }
        }
    }
}
