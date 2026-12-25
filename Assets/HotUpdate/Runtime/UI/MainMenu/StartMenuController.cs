using System.Collections;
using System.Collections.Generic;
using Game.AoT;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 主菜单核心控制器：驱动背景视差、火星微粒、金色菱形光标导航、BGM 淡入淡出、觉醒图鉴与设置弹窗及切场过渡。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartMenuController : MonoBehaviour
    {
        public const int ItemStartGame = 0;
        public const int ItemCodex = 1;
        public const int ItemSettings = 2;
        public const int ItemQuit = 3;

        private const string MasterVolumePrefsKey = "GameSettings.MasterVolume";
        private const string ResolutionWidthPrefsKey = "GameSettings.ResolutionWidth";
        private const string ResolutionHeightPrefsKey = "GameSettings.ResolutionHeight";
        private const string FullscreenPrefsKey = "GameSettings.Fullscreen";
        private const string DesktopFooterHintText = "W / S 或 鼠标选择  ·  ENTER 确认";
        private const string TouchFooterHintText = "轻触左侧选项即可进入";
        private const int EmberCount = 24;
        private const float BaseBgScale = 1.045f;
        private const float ParallaxMaxX = 14f;
        private const float ParallaxMaxY = 8f;
        private const float IndicatorHeightRatio = 0.5f;

        private struct EmberParticle
        {
            public RectTransform Rect;
            public Image Image;
            public Vector2 BaseNormalizedPos;
            public float Phase;
            public float SpeedY;
            public float SwayAmp;
            public float SwayFreq;
            public float BaseAlpha;
            public float Size;
            public Color Tint;
        }

        [Header("背景与氛围")]
        [SerializeField] private RectTransform _backgroundMotionRoot;
        [SerializeField] private Image _leftVignetteImage;
        [SerializeField] private Image _verticalVignetteImage;
        [SerializeField] private Image _emblemHaloImage;
        [SerializeField] private Image _topDividerImage;
        [SerializeField] private Image _bottomDividerImage;
        [SerializeField] private RectTransform _emberContainer;

        [Header("菜单列与交互")]
        [SerializeField] private CanvasGroup _menuColumnGroup;
        [SerializeField] private RectTransform _selectionIndicator;
        [SerializeField] private Image _selectionIndicatorImage;
        [SerializeField] private StartMenuItemView[] _menuItems;
        [SerializeField] private RectTransform _subModalHost;
        [SerializeField] private CanvasGroup _fadeOverlayGroup;
        [SerializeField] private TMP_Text _loadingHintText;
        [SerializeField] private TMP_Text _footerHintText;

        [Header("音频")]
        [SerializeField] private AudioSource _bgmSource;
        [SerializeField] private AudioSource _sfxSource;
        [SerializeField] private AudioClip _bgmClip;
        [SerializeField] private AudioClip _hoverSfx;
        [SerializeField] private AudioClip _confirmSfx;
        [SerializeField] private AudioClip _cancelSfx;

        [Header("场景配置")]
        [SerializeField] private string _gameplaySceneName = "Run";
        [SerializeField, Range(0f, 1f)] private float _bgmTargetVolume = 0.24f;

        private EmberParticle[] _embers;
        private int _selectedIndex;
        private bool _isTransitioning;
        private float _indicatorCurrentY;
        private Vector2 _currentParallax;
        private Coroutine _transitionCoroutine;

        // 懒创建的弹窗引用
        private GameObject _codexModalRoot;
        private TMP_Text _codexCloseBtnText;
        private int _codexEvolutionEntryCount;
        private GameObject _settingsModalRoot;
        private Slider _settingsVolumeSlider;
        private TMP_Text _settingsVolumeValueText;
        private Slider _settingsSfxVolumeSlider;
        private TMP_Text _settingsSfxVolumeValueText;
        private Image _fullscreenBtnBg;
        private Image _windowedBtnBg;
        private TMP_Text _resolutionValueText;
        private Button _applyResolutionBtn;
        private Image _applyResolutionBtnBg;
        private GameObject _settingsControlModeRow;
        private GameObject _settingsDisplayModeRow;
        private GameObject _settingsResolutionRow;
        private Image _controlAutoBtnBg;
        private Image _controlTouchBtnBg;
        private Image _controlDesktopBtnBg;
        private RectTransform _settingsControlsCardRect;
        private TMP_Text _settingsControlsBodyText;
        private readonly List<Vector2Int> _availableResolutions = new List<Vector2Int>();
        private int _selectedResolutionIndex;

        private static readonly Color GoldEmberColor = new Color(1.00f, 0.72f, 0.30f, 1f);
        private static readonly Color CyanDustColor = new Color(0.55f, 0.88f, 0.96f, 1f);
        private static readonly Color DisplayActiveTint = new Color(1.18f, 1.24f, 1.26f, 1f);
        private static readonly Color DisplayInactiveTint = new Color(0.62f, 0.72f, 0.76f, 0.78f);

        /// <summary>当前选中项索引。</summary>
        public int SelectedIndex => _selectedIndex;

        /// <summary>菜单项总数。</summary>
        public int ItemCount => _menuItems != null ? _menuItems.Length : 0;

        /// <summary>是否正在执行切场过渡。</summary>
        public bool IsTransitioning => _isTransitioning;

        /// <summary>觉醒图鉴弹窗是否打开。</summary>
        public bool IsCodexModalOpen => _codexModalRoot != null && _codexModalRoot.activeSelf;

        /// <summary>游戏设置弹窗是否打开。</summary>
        public bool IsSettingsModalOpen => _settingsModalRoot != null && _settingsModalRoot.activeSelf;

        /// <summary>觉醒图鉴当前加载的觉醒条目数。</summary>
        public int CodexEvolutionEntryCount => _codexEvolutionEntryCount;

        /// <summary>目标玩法场景名。</summary>
        public string GameplaySceneName => _gameplaySceneName;

        private void Awake()
        {
            ControlSchemeDetector.ApplyMobileRuntimeSettings();
            Time.timeScale = 1f;
            CrosshairCursorController.RestoreDefaultSystemCursor();

            float savedVolume = PlayerPrefs.GetFloat(MasterVolumePrefsKey, 1f);
            AudioListener.volume = Mathf.Clamp01(savedVolume);
            BuildAvailableResolutions();
            ApplySavedDisplaySettings();

            ResolveFooterHintFallback();
            AttachSafeAreaFitters();
            RefreshControlSchemeTexts();

            ApplyProceduralVisualAssets();
            InitializeMenuItems();
            CreateEmberParticles();

            if (_fadeOverlayGroup != null)
            {
                _fadeOverlayGroup.alpha = 1f;
                _fadeOverlayGroup.interactable = false;
                _fadeOverlayGroup.blocksRaycasts = true;
            }

            if (_loadingHintText != null)
            {
                _loadingHintText.gameObject.SetActive(false);
            }

            if (_menuColumnGroup != null)
            {
                _menuColumnGroup.alpha = 0f;
            }
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
            ResolveFooterHintFallback();
            RefreshControlSchemeTexts();

            if (Application.isPlaying)
            {
                CrosshairCursorController.RestoreDefaultSystemCursor();
            }
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            RefreshControlSchemeTexts();
            RefreshControlModeControls();
        }

        private void ResolveFooterHintFallback()
        {
            if (_footerHintText != null)
            {
                return;
            }

            TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] != null && texts[i].name == "FooterHintText")
                {
                    _footerHintText = texts[i];
                    return;
                }
            }
        }

        private void AttachSafeAreaFitters()
        {
            if (_menuColumnGroup != null)
            {
                SafeAreaFitter.Attach(_menuColumnGroup.gameObject, edgeInsetMode: true);
            }

            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i] != null && transforms[i].name == "CornerMeta")
                {
                    SafeAreaFitter.Attach(transforms[i].gameObject, edgeInsetMode: true);
                    break;
                }
            }
        }

        private void RefreshControlSchemeTexts()
        {
            bool isTouch = ControlSchemeDetector.IsTouchControlsActive;
            if (_footerHintText != null)
            {
                _footerHintText.text = isTouch ? TouchFooterHintText : DesktopFooterHintText;
            }

            if (_codexCloseBtnText != null)
            {
                _codexCloseBtnText.text = isTouch ? "关闭" : "关闭 [ESC]";
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (Application.isPlaying && hasFocus)
            {
                CrosshairCursorController.RestoreDefaultSystemCursor();
            }
        }

        private void Start()
        {
            SelectIndex(0, playSfx: false);
            SnapSelectionVisualsToCurrent();
            StartCoroutine(IntroSequenceRoutine());
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float t = Time.unscaledTime;

            UpdateBackgroundMotion(dt, t);
            UpdateEmbers(dt, t);
            UpdateSelectionVisuals(dt, t);

            if (!_isTransitioning)
            {
                HandleKeyboardInput();
            }
        }

        private void OnDestroy()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            if (_transitionCoroutine != null)
            {
                StopCoroutine(_transitionCoroutine);
                _transitionCoroutine = null;
            }
        }

        /// <summary>
        /// 处理鼠标悬停在指定菜单项上的事件。
        /// </summary>
        public void HandlePointerHover(int index)
        {
            if (_isTransitioning || IsCodexModalOpen || IsSettingsModalOpen)
            {
                return;
            }

            if (index != _selectedIndex)
            {
                SelectIndex(index, playSfx: true);
            }
        }

        /// <summary>
        /// 选中指定菜单项（循环归一化索引）。
        /// </summary>
        public void SelectIndex(int index, bool playSfx = true)
        {
            int count = ItemCount;
            if (count <= 0)
            {
                return;
            }

            int wrapped = ((index % count) + count) % count;
            bool changed = wrapped != _selectedIndex;
            _selectedIndex = wrapped;

            if (playSfx && changed)
            {
                PlaySfx(_hoverSfx, 0.55f);
            }
        }

        /// <summary>
        /// 激活指定索引对应的菜单功能。
        /// </summary>
        public void ActivateItem(int index)
        {
            if (_isTransitioning || IsCodexModalOpen || IsSettingsModalOpen)
            {
                return;
            }

            if (index < 0 || index >= ItemCount)
            {
                return;
            }

            _selectedIndex = index;

            switch (index)
            {
                case ItemStartGame:
                    StartGame();
                    break;
                case ItemCodex:
                    PlaySfx(_confirmSfx, 0.65f);
                    OpenCodexModal();
                    break;
                case ItemSettings:
                    PlaySfx(_confirmSfx, 0.65f);
                    OpenSettingsModal();
                    break;
                case ItemQuit:
                    PlaySfx(_cancelSfx, 0.65f);
                    QuitGame();
                    break;
            }
        }

        /// <summary>
        /// 开始作战：淡入黑幕与提示、淡出 BGM，然后切入玩法场景。
        /// </summary>
        public void StartGame()
        {
            if (_isTransitioning)
            {
                return;
            }

            CloseActiveModal(playSfx: false);
            _isTransitioning = true;
            PlaySfx(_confirmSfx, 0.72f);

            if (_transitionCoroutine != null)
            {
                StopCoroutine(_transitionCoroutine);
            }

            _transitionCoroutine = StartCoroutine(TransitionToGameplayRoutine());
        }

        /// <summary>
        /// 打开觉醒图鉴弹窗（展示全部 9 套神话觉醒合成配方）。
        /// </summary>
        public void OpenCodexModal()
        {
            if (_isTransitioning)
            {
                return;
            }

            if (_settingsModalRoot != null && _settingsModalRoot.activeSelf)
            {
                _settingsModalRoot.SetActive(false);
            }

            EnsureCodexModalCreated();
            RefreshControlSchemeTexts();
            if (_codexModalRoot != null)
            {
                _codexModalRoot.SetActive(true);
            }
        }

        /// <summary>
        /// 打开游戏设置弹窗（主音量、显示模式与操作说明）。
        /// </summary>
        public void OpenSettingsModal()
        {
            if (_isTransitioning)
            {
                return;
            }

            if (_codexModalRoot != null && _codexModalRoot.activeSelf)
            {
                _codexModalRoot.SetActive(false);
            }

            EnsureSettingsModalCreated();
            if (_settingsModalRoot != null)
            {
                RefreshSettingsModalState();
                _settingsModalRoot.SetActive(true);
            }
        }

        /// <summary>
        /// 关闭当前打开的子弹窗。
        /// </summary>
        public void CloseActiveModal()
        {
            CloseActiveModal(playSfx: true);
        }

        private void CloseActiveModal(bool playSfx)
        {
            bool closedAny = false;
            if (_codexModalRoot != null && _codexModalRoot.activeSelf)
            {
                _codexModalRoot.SetActive(false);
                closedAny = true;
            }

            if (_settingsModalRoot != null && _settingsModalRoot.activeSelf)
            {
                _settingsModalRoot.SetActive(false);
                closedAny = true;
            }

            if (closedAny && playSfx)
            {
                PlaySfx(_cancelSfx, 0.55f);
            }
        }

        /// <summary>
        /// 退出游戏。
        /// </summary>
        public void QuitGame()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ApplyProceduralVisualAssets()
        {
            if (_leftVignetteImage != null)
            {
                _leftVignetteImage.sprite = StartMenuVisualAssets.LeftVignetteSprite;
                _leftVignetteImage.type = Image.Type.Simple;
                _leftVignetteImage.color = Color.white;
                _leftVignetteImage.raycastTarget = false;
            }

            if (_verticalVignetteImage != null)
            {
                _verticalVignetteImage.sprite = StartMenuVisualAssets.TopBottomVignetteSprite;
                _verticalVignetteImage.type = Image.Type.Simple;
                _verticalVignetteImage.color = Color.white;
                _verticalVignetteImage.raycastTarget = false;
            }

            if (_emblemHaloImage != null)
            {
                _emblemHaloImage.sprite = StartMenuVisualAssets.EmblemHaloSprite;
                _emblemHaloImage.type = Image.Type.Simple;
                _emblemHaloImage.color = Color.white;
                _emblemHaloImage.raycastTarget = false;
            }

            if (_topDividerImage != null)
            {
                _topDividerImage.sprite = StartMenuVisualAssets.OrnamentalRuleSprite;
                _topDividerImage.type = Image.Type.Simple;
                _topDividerImage.color = Color.white;
                _topDividerImage.raycastTarget = false;
            }

            if (_bottomDividerImage != null)
            {
                _bottomDividerImage.sprite = StartMenuVisualAssets.OrnamentalRuleSprite;
                _bottomDividerImage.type = Image.Type.Simple;
                _bottomDividerImage.color = Color.white;
                _bottomDividerImage.raycastTarget = false;
            }

            if (_selectionIndicatorImage != null)
            {
                _selectionIndicatorImage.sprite = StartMenuVisualAssets.DiamondGlowSprite;
                _selectionIndicatorImage.type = Image.Type.Simple;
                _selectionIndicatorImage.color = Color.white;
                _selectionIndicatorImage.raycastTarget = false;
            }
        }

        private void InitializeMenuItems()
        {
            if (_menuItems == null)
            {
                return;
            }

            for (int i = 0; i < _menuItems.Length; i++)
            {
                if (_menuItems[i] != null)
                {
                    _menuItems[i].Initialize(this, i);
                }
            }
        }

        private void CreateEmberParticles()
        {
            if (_emberContainer == null)
            {
                return;
            }

            _embers = new EmberParticle[EmberCount];
            Sprite emberSprite = StartMenuVisualAssets.EmberGlowSprite;

            for (int i = 0; i < EmberCount; i++)
            {
                // 使用确定性分布 + 轻度随机，避免冷启动扎堆
                bool isWarmEmber = (i % 4) != 3; // 75% 暖金橙火星, 25% 微弱冰青尘埃
                float normX = ((i * 0.37f) + Random.Range(0f, 0.25f)) % 1f;
                float normY = ((i * 0.53f) + Random.Range(0f, 0.35f)) % 1f;
                float size = isWarmEmber ? Random.Range(4f, 9f) : Random.Range(3f, 6.5f);

                GameObject go = new GameObject($"Ember_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_emberContainer, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(size, size);

                Image img = go.GetComponent<Image>();
                img.sprite = emberSprite;
                img.raycastTarget = false;

                Color tint = isWarmEmber ? GoldEmberColor : CyanDustColor;
                float baseAlpha = isWarmEmber ? Random.Range(0.26f, 0.62f) : Random.Range(0.14f, 0.30f);
                img.color = new Color(tint.r, tint.g, tint.b, baseAlpha);

                _embers[i] = new EmberParticle
                {
                    Rect = rt,
                    Image = img,
                    BaseNormalizedPos = new Vector2(normX, normY),
                    Phase = Random.Range(0f, Mathf.PI * 2f),
                    SpeedY = isWarmEmber ? Random.Range(0.018f, 0.042f) : Random.Range(0.010f, 0.022f),
                    SwayAmp = Random.Range(10f, 26f),
                    SwayFreq = Random.Range(0.45f, 1.1f),
                    BaseAlpha = baseAlpha,
                    Size = size,
                    Tint = tint
                };
            }
        }

        private IEnumerator IntroSequenceRoutine()
        {
            if (_bgmSource != null && _bgmClip != null)
            {
                _bgmSource.clip = _bgmClip;
                _bgmSource.loop = true;
                _bgmSource.volume = 0f;
                _bgmSource.Play();
            }

            const float duration = 0.45f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - (1f - t) * (1f - t);

                if (_fadeOverlayGroup != null)
                {
                    _fadeOverlayGroup.alpha = 1f - eased;
                }

                if (_menuColumnGroup != null)
                {
                    _menuColumnGroup.alpha = eased;
                }

                if (_bgmSource != null && _bgmClip != null)
                {
                    _bgmSource.volume = Mathf.Lerp(0f, _bgmTargetVolume, eased);
                }

                yield return null;
            }

            if (_fadeOverlayGroup != null)
            {
                _fadeOverlayGroup.alpha = 0f;
                _fadeOverlayGroup.blocksRaycasts = false;
                _fadeOverlayGroup.interactable = false;
            }

            if (_menuColumnGroup != null)
            {
                _menuColumnGroup.alpha = 1f;
            }

            if (_bgmSource != null && _bgmClip != null)
            {
                _bgmSource.volume = _bgmTargetVolume;
            }
        }

        private IEnumerator TransitionToGameplayRoutine()
        {
            if (_fadeOverlayGroup != null)
            {
                _fadeOverlayGroup.blocksRaycasts = true;
                _fadeOverlayGroup.interactable = true;
            }

            if (_loadingHintText != null)
            {
                _loadingHintText.text = "正在部署防线...";
                _loadingHintText.gameObject.SetActive(true);
            }

            float startBgmVol = _bgmSource != null ? _bgmSource.volume : 0f;
            const float fadeDuration = 0.35f;
            float elapsed = 0f;

            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeDuration);
                float eased = t * t;

                if (_fadeOverlayGroup != null)
                {
                    _fadeOverlayGroup.alpha = eased;
                }

                if (_bgmSource != null)
                {
                    _bgmSource.volume = Mathf.Lerp(startBgmVol, 0f, eased);
                }

                yield return null;
            }

            if (_fadeOverlayGroup != null)
            {
                _fadeOverlayGroup.alpha = 1f;
            }

            if (_bgmSource != null)
            {
                _bgmSource.Stop();
            }

            if (HotUpdateBootstrap.Instance != null && ResourceCenter.IsLocationValid(_gameplaySceneName))
            {
                HotUpdateBootstrap.Instance.EnterGameplayScene(_gameplaySceneName);
            }
            else
            {
                SceneManager.LoadSceneAsync(_gameplaySceneName, LoadSceneMode.Single);
            }

            _transitionCoroutine = null;
        }

        private void UpdateBackgroundMotion(float dt, float t)
        {
            if (_backgroundMotionRoot == null)
            {
                return;
            }

            Vector2 targetParallax = Vector2.zero;
            Mouse mouse = Mouse.current;
            if (mouse != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 screenPos = mouse.position.ReadValue();
                float nx = Mathf.Clamp((screenPos.x / Screen.width) * 2f - 1f, -1f, 1f);
                float ny = Mathf.Clamp((screenPos.y / Screen.height) * 2f - 1f, -1f, 1f);
                targetParallax.x = -nx * ParallaxMaxX;
                targetParallax.y = -ny * ParallaxMaxY;
            }

            float lerpFactor = 1f - Mathf.Exp(-5.5f * dt);
            _currentParallax = Vector2.Lerp(_currentParallax, targetParallax, lerpFactor);
            _backgroundMotionRoot.anchoredPosition = _currentParallax;

            float scale = BaseBgScale + Mathf.Sin(t * 0.35f) * 0.008f;
            _backgroundMotionRoot.localScale = new Vector3(scale, scale, 1f);
        }

        private void UpdateEmbers(float dt, float t)
        {
            if (_embers == null || _emberContainer == null)
            {
                return;
            }

            Rect rect = _emberContainer.rect;
            float width = rect.width > 1f ? rect.width : 1920f;
            float height = rect.height > 1f ? rect.height : 1080f;

            for (int i = 0; i < _embers.Length; i++)
            {
                ref EmberParticle p = ref _embers[i];
                if (p.Rect == null)
                {
                    continue;
                }

                float ny = p.BaseNormalizedPos.y + p.SpeedY * dt;
                if (ny > 1.05f)
                {
                    ny -= 1.10f;
                }
                p.BaseNormalizedPos.y = ny;

                float x = (p.BaseNormalizedPos.x - 0.5f) * width + Mathf.Sin(t * p.SwayFreq + p.Phase) * p.SwayAmp;
                float y = (ny - 0.5f) * height;
                p.Rect.anchoredPosition = new Vector2(x, y);

                float edgeFade = Mathf.Clamp01(Mathf.Min(ny, 1f - ny) * 6f);
                float flicker = 0.72f + 0.28f * Mathf.Sin(t * 2.1f + p.Phase * 1.7f);
                p.Image.color = new Color(p.Tint.r, p.Tint.g, p.Tint.b, p.BaseAlpha * edgeFade * flicker);
            }
        }

        private void UpdateSelectionVisuals(float dt, float t)
        {
            float targetY = GetItemCenterY(_selectedIndex);
            float lerpFactor = 1f - Mathf.Exp(-14f * dt);
            _indicatorCurrentY = Mathf.Lerp(_indicatorCurrentY, targetY, lerpFactor);

            if (_selectionIndicator != null)
            {
                Vector2 indPos = _selectionIndicator.anchoredPosition;
                indPos.y = _indicatorCurrentY;
                _selectionIndicator.anchoredPosition = indPos;

                float pulse = 1.0f + Mathf.Sin(t * 3.2f) * 0.06f;
                _selectionIndicator.localScale = new Vector3(pulse, pulse, 1f);
            }

            if (_menuItems != null)
            {
                for (int i = 0; i < _menuItems.Length; i++)
                {
                    StartMenuItemView view = _menuItems[i];
                    if (view == null)
                    {
                        continue;
                    }

                    float targetFocus = i == _selectedIndex ? 1f : 0f;
                    float nextFocus = Mathf.Lerp(view.CurrentFocus, targetFocus, lerpFactor);
                    if (Mathf.Abs(nextFocus - targetFocus) < 0.002f)
                    {
                        nextFocus = targetFocus;
                    }
                    view.SetVisualFocus(nextFocus);
                }
            }
        }

        private void SnapSelectionVisualsToCurrent()
        {
            _indicatorCurrentY = GetItemCenterY(_selectedIndex);
            if (_selectionIndicator != null)
            {
                Vector2 pos = _selectionIndicator.anchoredPosition;
                pos.y = _indicatorCurrentY;
                _selectionIndicator.anchoredPosition = pos;
                _selectionIndicator.localScale = Vector3.one;
            }

            if (_menuItems != null)
            {
                for (int i = 0; i < _menuItems.Length; i++)
                {
                    if (_menuItems[i] != null)
                    {
                        _menuItems[i].SetVisualFocus(i == _selectedIndex ? 1f : 0f);
                    }
                }
            }
        }

        private float GetItemCenterY(int index)
        {
            if (_menuItems == null || index < 0 || index >= _menuItems.Length || _menuItems[index] == null)
            {
                return -34f;
            }

            RectTransform rt = _menuItems[index].transform as RectTransform;
            if (rt == null)
            {
                return -34f;
            }

            return rt.anchoredPosition.y - rt.rect.height * IndicatorHeightRatio;
        }

        private void HandleKeyboardInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (IsCodexModalOpen || IsSettingsModalOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    CloseActiveModal(playSfx: true);
                }
                return;
            }

            if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)
            {
                SelectIndex(_selectedIndex - 1, playSfx: true);
            }
            else if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)
            {
                SelectIndex(_selectedIndex + 1, playSfx: true);
            }
            else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            {
                ActivateItem(_selectedIndex);
            }
        }

        private void PlaySfx(AudioClip clip, float volumeScale)
        {
            if (_sfxSource == null || clip == null)
            {
                return;
            }

            _sfxSource.PlayOneShot(clip, volumeScale * GameAudioSettings.SfxVolume);
        }

        #region 懒创建子弹窗（觉醒图鉴 / 游戏设置）

        private void EnsureCodexModalCreated()
        {
            if (_codexModalRoot != null || _subModalHost == null)
            {
                return;
            }

            TMP_FontAsset font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;

            _codexModalRoot = new GameObject("CodexModalOverlay", typeof(RectTransform));
            _codexModalRoot.transform.SetParent(_subModalHost, false);
            StretchFull(_codexModalRoot.GetComponent<RectTransform>());

            // 空白遮罩点击关闭
            GameObject backdropGo = new GameObject("DimmerBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            backdropGo.transform.SetParent(_codexModalRoot.transform, false);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.GetComponent<Image>();
            backdropImg.color = SciFiMenuStyle.BackdropColor;
            backdropImg.raycastTarget = true;
            Button backdropBtn = backdropGo.GetComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(CloseActiveModal);

            // 居中切角主面板
            GameObject modalGo = new GameObject("CodexPanel", typeof(RectTransform), typeof(Image));
            modalGo.transform.SetParent(_codexModalRoot.transform, false);
            RectTransform modalRt = modalGo.GetComponent<RectTransform>();
            SetAnchoredRect(modalRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 700f));
            Image modalBg = modalGo.GetComponent<Image>();
            SciFiMenuStyle.ApplyPanelStyle(modalBg);
            modalBg.raycastTarget = true;

            TMP_Text title = CreateText("TitleText", modalGo.transform, font, "觉醒图鉴", 36f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(-64f, 48f));

            string closeLabel = ControlSchemeDetector.IsTouchControlsActive ? "关闭" : "关闭 [ESC]";
            Button closeBtn = CreateButton("CloseBtn", modalGo.transform, font, closeLabel, 19f, SciFiMenuStyle.LabelColor, out _);
            SetAnchoredRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-32f, -26f), new Vector2(156f, 44f));
            closeBtn.onClick.AddListener(CloseActiveModal);
            _codexCloseBtnText = closeBtn.GetComponentInChildren<TMP_Text>(true);

            CreateBar("HeaderDivider", modalGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(-64f, 1.5f), new Color(0.482f, 0.914f, 0.969f, 0.25f));

            TMP_Text overviewText = CreateText(
                "OverviewText",
                modalGo.transform,
                font,
                "10 分钟 7 波尸潮防守  ·  击败第 7 波终焉战将 Boss 获胜  ·  满 05:00 且集齐双前置词条可解锁神话觉醒",
                19f,
                FontStyles.Normal,
                SciFiMenuStyle.AccentGold,
                TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(overviewText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -98f), new Vector2(-64f, 34f));

            var evolutions = new List<UpgradeDefinition>(10);
            IReadOnlyList<UpgradeDefinition> all = DefaultUpgradeTable.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].IsEvolution)
                {
                    evolutions.Add(all[i]);
                }
            }

            _codexEvolutionEntryCount = evolutions.Count;

            const float cardHeight = 104f;
            const float spacing = 12f;
            float contentHeight = evolutions.Count > 0
                ? evolutions.Count * cardHeight + (evolutions.Count - 1) * spacing + 8f
                : 0f;

            GameObject viewportGo = new GameObject("CodexScrollViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            viewportGo.transform.SetParent(modalGo.transform, false);
            RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = new Vector2(32f, 30f);
            viewportRt.offsetMax = new Vector2(-54f, -142f);
            Image viewportBg = viewportGo.GetComponent<Image>();
            viewportBg.color = new Color(0f, 0f, 0f, 0.001f);
            viewportBg.raycastTarget = true;

            GameObject contentGo = new GameObject("CodexScrollContent", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            RectTransform contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, contentHeight);

            Scrollbar scrollbar = CreateVerticalScrollbar("CodexScrollbar", modalGo.transform, -32f, 30f, -142f);

            ScrollRect scrollRect = viewportGo.GetComponent<ScrollRect>();
            scrollRect.viewport = viewportRt;
            scrollRect.content = contentRt;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            scrollRect.verticalScrollbarSpacing = 6f;

            for (int i = 0; i < evolutions.Count; i++)
            {
                UpgradeDefinition def = evolutions[i];
                UpgradeDefinition req1 = DefaultUpgradeTable.FindById(def.RequiredUpgradeId);
                UpgradeDefinition req2 = DefaultUpgradeTable.FindById(def.RequiredUpgradeId2);
                string reqName1 = req1 != null ? req1.Title : $"词条#{def.RequiredUpgradeId}";
                string reqName2 = req2 != null ? req2.Title : $"词条#{def.RequiredUpgradeId2}";

                float y = -i * (cardHeight + spacing);
                GameObject cardGo = new GameObject($"CodexRow_{def.Id}", typeof(RectTransform), typeof(Image));
                cardGo.transform.SetParent(contentGo.transform, false);
                RectTransform cardRt = cardGo.GetComponent<RectTransform>();
                SetAnchoredRect(cardRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(0f, cardHeight));

                Image bg = cardGo.GetComponent<Image>();
                bg.sprite = SciFiMenuStyle.CardSprite;
                bg.type = Image.Type.Sliced;
                bg.color = new Color(0.11f, 0.25f, 0.30f, 0.85f);
                bg.raycastTarget = false;

                CreateBar("AccentBar", cardGo.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(5f, -18f), SciFiMenuStyle.DangerColor);

                TMP_Text rowTitle = CreateText(
                    "Title",
                    cardGo.transform,
                    font,
                    $"{def.Title}  <size=17><color=#7EC9D6>[{DefaultUpgradeTable.GetCategoryName(def.Category)}]</color></size>",
                    24f,
                    FontStyles.Bold,
                    SciFiMenuStyle.TitleColor,
                    TextAlignmentOptions.MidlineLeft);
                SetAnchoredRect(rowTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -12f), new Vector2(300f, 34f));

                TMP_Text rowReq = CreateText(
                    "Req",
                    cardGo.transform,
                    font,
                    $"<color=#4ADE80>{reqName1} ×{def.RequiredMinStack}</color>  +  <color=#4ADE80>{reqName2} ×{def.RequiredMinStack2}</color>",
                    19f,
                    FontStyles.Normal,
                    SciFiMenuStyle.LabelColor,
                    TextAlignmentOptions.MidlineRight);
                SetAnchoredRect(rowReq.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -12f), new Vector2(-340f, 34f));

                TMP_Text rowDesc = CreateText(
                    "Desc",
                    cardGo.transform,
                    font,
                    def.Description.Replace("\n", "  "),
                    19f,
                    FontStyles.Normal,
                    SciFiMenuStyle.BodyColor,
                    TextAlignmentOptions.MidlineLeft);
                rowDesc.textWrappingMode = TextWrappingModes.Normal;
                SetAnchoredRect(rowDesc.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(4f, 10f), new Vector2(-48f, 48f));
            }
        }

        private void EnsureSettingsModalCreated()
        {
            if (_settingsModalRoot != null || _subModalHost == null)
            {
                return;
            }

            TMP_FontAsset font = TMP_Settings.instance != null ? TMP_Settings.defaultFontAsset : null;

            _settingsModalRoot = new GameObject("SettingsModalOverlay", typeof(RectTransform));
            _settingsModalRoot.transform.SetParent(_subModalHost, false);
            StretchFull(_settingsModalRoot.GetComponent<RectTransform>());

            GameObject backdropGo = new GameObject("DimmerBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            backdropGo.transform.SetParent(_settingsModalRoot.transform, false);
            StretchFull(backdropGo.GetComponent<RectTransform>());
            Image backdropImg = backdropGo.GetComponent<Image>();
            backdropImg.color = SciFiMenuStyle.BackdropColor;
            backdropImg.raycastTarget = true;
            Button backdropBtn = backdropGo.GetComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(CloseActiveModal);

            GameObject modalGo = new GameObject("SettingsPanel", typeof(RectTransform), typeof(Image));
            modalGo.transform.SetParent(_settingsModalRoot.transform, false);
            RectTransform modalRt = modalGo.GetComponent<RectTransform>();
            SetAnchoredRect(modalRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 720f));
            Image modalBg = modalGo.GetComponent<Image>();
            SciFiMenuStyle.ApplyPanelStyle(modalBg);
            modalBg.raycastTarget = true;

            TMP_Text title = CreateText("TitleText", modalGo.transform, font, "游戏设置", 36f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(-64f, 48f));

            CreateBar("HeaderDivider", modalGo.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(-64f, 1.5f), new Color(0.482f, 0.914f, 0.969f, 0.25f));

            // 主音量行
            GameObject volRow = new GameObject("VolumeRow", typeof(RectTransform));
            volRow.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(volRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(-96f, 52f));

            TMP_Text volLabel = CreateText("VolumeLabel", volRow.transform, font, "主音量", 24f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(volLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(180f, 40f));

            _settingsVolumeSlider = CreateSciFiSlider("VolumeSlider", volRow.transform);
            SetAnchoredRect(_settingsVolumeSlider.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(46f, 0f), new Vector2(-316f, 20f));
            _settingsVolumeSlider.onValueChanged.AddListener(HandleVolumeChanged);

            _settingsVolumeValueText = CreateText("VolumeValue", volRow.transform, font, "100%", 22f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(_settingsVolumeValueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(96f, 40f));

            // 音效音量行
            GameObject sfxVolRow = new GameObject("SfxVolumeRow", typeof(RectTransform));
            sfxVolRow.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(sfxVolRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -166f), new Vector2(-96f, 48f));

            TMP_Text sfxVolLabel = CreateText("SfxVolumeLabel", sfxVolRow.transform, font, "音效音量", 24f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(sfxVolLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(180f, 40f));

            _settingsSfxVolumeSlider = CreateSciFiSlider("SfxVolumeSlider", sfxVolRow.transform);
            SetAnchoredRect(_settingsSfxVolumeSlider.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(46f, 0f), new Vector2(-316f, 20f));
            _settingsSfxVolumeSlider.onValueChanged.AddListener(HandleSfxVolumeChanged);

            _settingsSfxVolumeValueText = CreateText("SfxVolumeValue", sfxVolRow.transform, font, "100%", 22f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineRight);
            SetAnchoredRect(_settingsSfxVolumeValueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(96f, 40f));

            // 操作方式行（自动 / 触控摇杆 / 键鼠）
            _settingsControlModeRow = new GameObject("ControlModeRow", typeof(RectTransform));
            _settingsControlModeRow.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(_settingsControlModeRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -220f), new Vector2(-96f, 46f));

            TMP_Text ctrlModeLabel = CreateText("ControlModeLabel", _settingsControlModeRow.transform, font, "操作方式", 24f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(ctrlModeLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(180f, 38f));

            Button ctrlAutoBtn = CreateButton("ControlAutoBtn", _settingsControlModeRow.transform, font, "自动", 21f, SciFiMenuStyle.TitleColor, out _controlAutoBtnBg);
            SetAnchoredRect(ctrlAutoBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(190f, 0f), new Vector2(138f, 44f));
            ctrlAutoBtn.onClick.AddListener(() => SetControlModePreference(ControlSchemeDetector.ModeAuto));

            Button ctrlTouchBtn = CreateButton("ControlTouchBtn", _settingsControlModeRow.transform, font, "触控摇杆", 21f, SciFiMenuStyle.TitleColor, out _controlTouchBtnBg);
            SetAnchoredRect(ctrlTouchBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(344f, 0f), new Vector2(158f, 44f));
            ctrlTouchBtn.onClick.AddListener(() => SetControlModePreference(ControlSchemeDetector.ModeTouch));

            Button ctrlDesktopBtn = CreateButton("ControlDesktopBtn", _settingsControlModeRow.transform, font, "键鼠", 21f, SciFiMenuStyle.TitleColor, out _controlDesktopBtnBg);
            SetAnchoredRect(ctrlDesktopBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(518f, 0f), new Vector2(138f, 44f));
            ctrlDesktopBtn.onClick.AddListener(() => SetControlModePreference(ControlSchemeDetector.ModeDesktop));

            // 显示模式行
            _settingsDisplayModeRow = new GameObject("DisplayModeRow", typeof(RectTransform));
            _settingsDisplayModeRow.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(_settingsDisplayModeRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -276f), new Vector2(-96f, 46f));

            TMP_Text displayLabel = CreateText("DisplayLabel", _settingsDisplayModeRow.transform, font, "显示模式", 24f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(displayLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(180f, 38f));

            Button fullscreenBtn = CreateButton("FullscreenBtn", _settingsDisplayModeRow.transform, font, "全屏模式", 21f, SciFiMenuStyle.TitleColor, out _fullscreenBtnBg);
            SetAnchoredRect(fullscreenBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(190f, 0f), new Vector2(176f, 44f));
            fullscreenBtn.onClick.AddListener(() => SetFullscreenMode(true));

            Button windowedBtn = CreateButton("WindowedBtn", _settingsDisplayModeRow.transform, font, "窗口模式", 21f, SciFiMenuStyle.TitleColor, out _windowedBtnBg);
            SetAnchoredRect(windowedBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(384f, 0f), new Vector2(176f, 44f));
            windowedBtn.onClick.AddListener(() => SetFullscreenMode(false));

            // 分辨率行
            _settingsResolutionRow = new GameObject("ResolutionRow", typeof(RectTransform));
            _settingsResolutionRow.transform.SetParent(modalGo.transform, false);
            SetAnchoredRect(_settingsResolutionRow.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -332f), new Vector2(-96f, 46f));

            TMP_Text resLabel = CreateText("ResolutionLabel", _settingsResolutionRow.transform, font, "分辨率", 24f, FontStyles.Normal, SciFiMenuStyle.LabelColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(resLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(180f, 38f));

            Button prevResBtn = CreateButton("PrevResBtn", _settingsResolutionRow.transform, font, "<", 24f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(prevResBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(190f, 0f), new Vector2(54f, 44f));
            prevResBtn.onClick.AddListener(() => StepResolution(-1));

            GameObject resValueBox = new GameObject("ResolutionValueBox", typeof(RectTransform), typeof(Image));
            resValueBox.transform.SetParent(_settingsResolutionRow.transform, false);
            SetAnchoredRect(resValueBox.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(254f, 0f), new Vector2(228f, 44f));
            Image resValueBg = resValueBox.GetComponent<Image>();
            resValueBg.sprite = SciFiMenuStyle.CardSprite;
            resValueBg.type = Image.Type.Sliced;
            resValueBg.color = new Color(0.08f, 0.19f, 0.24f, 0.85f);
            resValueBg.raycastTarget = false;

            _resolutionValueText = CreateText("ResolutionValueText", resValueBox.transform, font, "1920 × 1080", 21f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.Center);
            StretchFull(_resolutionValueText.rectTransform);

            Button nextResBtn = CreateButton("NextResBtn", _settingsResolutionRow.transform, font, ">", 24f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(nextResBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(492f, 0f), new Vector2(54f, 44f));
            nextResBtn.onClick.AddListener(() => StepResolution(1));

            _applyResolutionBtn = CreateButton("ApplyResBtn", _settingsResolutionRow.transform, font, "应用", 21f, SciFiMenuStyle.TitleColor, out _applyResolutionBtnBg);
            SetAnchoredRect(_applyResolutionBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(564f, 0f), new Vector2(124f, 44f));
            _applyResolutionBtn.onClick.AddListener(ApplySelectedResolution);

            // 操作说明切角卡片
            GameObject ctrlCard = new GameObject("ControlsCard", typeof(RectTransform), typeof(Image));
            ctrlCard.transform.SetParent(modalGo.transform, false);
            _settingsControlsCardRect = ctrlCard.GetComponent<RectTransform>();
            SetAnchoredRect(_settingsControlsCardRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -396f), new Vector2(-96f, 186f));
            Image ctrlCardBg = ctrlCard.GetComponent<Image>();
            ctrlCardBg.sprite = SciFiMenuStyle.CardSprite;
            ctrlCardBg.type = Image.Type.Sliced;
            ctrlCardBg.color = new Color(0.11f, 0.25f, 0.30f, 0.72f);
            ctrlCardBg.raycastTarget = false;

            TMP_Text ctrlTitle = CreateText("CtrlTitle", ctrlCard.transform, font, "操作说明", 25f, FontStyles.Bold, SciFiMenuStyle.TitleColor, TextAlignmentOptions.MidlineLeft);
            SetAnchoredRect(ctrlTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(-56f, 34f));

            _settingsControlsBodyText = CreateText(
                "CtrlBody",
                ctrlCard.transform,
                font,
                string.Empty,
                19f,
                FontStyles.Normal,
                SciFiMenuStyle.BodyColor,
                TextAlignmentOptions.TopLeft);
            _settingsControlsBodyText.lineSpacing = 11f;
            SetAnchoredRect(_settingsControlsBodyText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -18f), new Vector2(-56f, -62f));

            Button backBtn = CreateButton("BackToMenuBtn", modalGo.transform, font, "返回主菜单", 23f, SciFiMenuStyle.TitleColor, out _);
            SetAnchoredRect(backBtn.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(280f, 56f));
            backBtn.onClick.AddListener(CloseActiveModal);

            RefreshSettingsModalState();
        }

        private void HandleVolumeChanged(float value)
        {
            GameAudioSettings.MasterVolume = value;

            if (_settingsVolumeValueText != null)
            {
                _settingsVolumeValueText.text = $"{Mathf.RoundToInt(GameAudioSettings.MasterVolume * 100f)}%";
            }
        }

        private void HandleSfxVolumeChanged(float value)
        {
            GameAudioSettings.SfxVolume = value;

            if (_settingsSfxVolumeValueText != null)
            {
                _settingsSfxVolumeValueText.text = $"{Mathf.RoundToInt(GameAudioSettings.SfxVolume * 100f)}%";
            }
        }

        private void SetFullscreenMode(bool fullscreen)
        {
            Vector2Int res = GetCurrentSelectedOrScreenResolution();
            FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Screen.SetResolution(res.x, res.y, mode);
            PlayerPrefs.SetInt(FullscreenPrefsKey, fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(ResolutionWidthPrefsKey, res.x);
            PlayerPrefs.SetInt(ResolutionHeightPrefsKey, res.y);
            PlayerPrefs.Save();
            RefreshDisplayButtons(fullscreen);
            RefreshResolutionControls();
            PlaySfx(_hoverSfx, 0.45f);
        }

        private void BuildAvailableResolutions()
        {
            _availableResolutions.Clear();
            var seen = new HashSet<Vector2Int>();

            Resolution[] systemResolutions = Screen.resolutions;
            if (systemResolutions != null)
            {
                for (int i = 0; i < systemResolutions.Length; i++)
                {
                    int w = systemResolutions[i].width;
                    int h = systemResolutions[i].height;
                    if (w < 800 || h < 600)
                    {
                        continue;
                    }

                    var size = new Vector2Int(w, h);
                    if (seen.Add(size))
                    {
                        _availableResolutions.Add(size);
                    }
                }
            }

            if (_availableResolutions.Count == 0)
            {
                _availableResolutions.Add(new Vector2Int(1280, 720));
                _availableResolutions.Add(new Vector2Int(1600, 900));
                _availableResolutions.Add(new Vector2Int(1920, 1080));
                _availableResolutions.Add(new Vector2Int(2560, 1440));
            }

            _availableResolutions.Sort((a, b) =>
            {
                int areaCmp = (a.x * a.y).CompareTo(b.x * b.y);
                return areaCmp != 0 ? areaCmp : a.x.CompareTo(b.x);
            });

            _selectedResolutionIndex = FindClosestResolutionIndex(Screen.width, Screen.height);
        }

        private void ApplySavedDisplaySettings()
        {
            if (Application.isEditor || Application.isMobilePlatform)
            {
                return;
            }

            bool hasSavedRes = PlayerPrefs.HasKey(ResolutionWidthPrefsKey) && PlayerPrefs.HasKey(ResolutionHeightPrefsKey);
            bool hasSavedFullscreen = PlayerPrefs.HasKey(FullscreenPrefsKey);
            if (!hasSavedRes && !hasSavedFullscreen)
            {
                return;
            }

            int width = hasSavedRes ? PlayerPrefs.GetInt(ResolutionWidthPrefsKey, Screen.width) : Screen.width;
            int height = hasSavedRes ? PlayerPrefs.GetInt(ResolutionHeightPrefsKey, Screen.height) : Screen.height;
            bool fullscreen = hasSavedFullscreen ? PlayerPrefs.GetInt(FullscreenPrefsKey, 1) != 0 : Screen.fullScreen;

            if (width >= 800 && height >= 600)
            {
                FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
                Screen.SetResolution(width, height, mode);
                _selectedResolutionIndex = FindClosestResolutionIndex(width, height);
            }
        }

        private void StepResolution(int delta)
        {
            if (_availableResolutions.Count == 0)
            {
                BuildAvailableResolutions();
            }

            int count = _availableResolutions.Count;
            _selectedResolutionIndex = ((_selectedResolutionIndex + delta) % count + count) % count;
            RefreshResolutionControls();
            PlaySfx(_hoverSfx, 0.45f);
        }

        private void ApplySelectedResolution()
        {
            Vector2Int res = GetCurrentSelectedOrScreenResolution();
            bool fullscreen = Screen.fullScreen;
            FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Screen.SetResolution(res.x, res.y, mode);
            PlayerPrefs.SetInt(ResolutionWidthPrefsKey, res.x);
            PlayerPrefs.SetInt(ResolutionHeightPrefsKey, res.y);
            PlayerPrefs.SetInt(FullscreenPrefsKey, fullscreen ? 1 : 0);
            PlayerPrefs.Save();
            RefreshResolutionControls();
            PlaySfx(_confirmSfx, 0.6f);
        }

        private Vector2Int GetCurrentSelectedOrScreenResolution()
        {
            if (_availableResolutions.Count == 0)
            {
                BuildAvailableResolutions();
            }

            int idx = Mathf.Clamp(_selectedResolutionIndex, 0, _availableResolutions.Count - 1);
            return _availableResolutions[idx];
        }

        private int FindClosestResolutionIndex(int width, int height)
        {
            if (_availableResolutions.Count == 0)
            {
                return 0;
            }

            int bestIndex = 0;
            long bestDist = long.MaxValue;
            for (int i = 0; i < _availableResolutions.Count; i++)
            {
                Vector2Int r = _availableResolutions[i];
                if (r.x == width && r.y == height)
                {
                    return i;
                }

                long dx = (long)r.x - width;
                long dy = (long)r.y - height;
                long dist = dx * dx + dy * dy;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private void SetControlModePreference(int mode)
        {
            ControlSchemeDetector.Preference = mode;
            RefreshControlModeControls();
            PlaySfx(_hoverSfx, 0.45f);
        }

        private void RefreshControlModeControls()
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

            if (_settingsControlsBodyText != null)
            {
                _settingsControlsBodyText.text = ControlSchemeDetector.IsTouchControlsActive
                    ? "左摇杆     ：移动走位（自由落指，多点独立响应）\n右摇杆     ：轻推转向瞄准 · 推过阈值自动连续射击\n冲刺按钮   ：右摇杆左侧（无敌穿怪脱困）\n换弹按钮   ：右摇杆左上方 · 右上角打开构筑与设置"
                    : "WASD       ：移动走位              鼠标左键：瞄准射击\nSpace/Shift：战术冲刺（无敌穿怪）\nR          ：换弹与刷新选卡        1 / 2 / 3：升级快速选卡\nTAB        ：查看当前构筑          ESC：游戏设置（自动暂停）";
            }
        }

        private void RefreshSettingsModalState()
        {
            float vol = GameAudioSettings.MasterVolume;
            if (_settingsVolumeSlider != null)
            {
                _settingsVolumeSlider.SetValueWithoutNotify(vol);
            }

            if (_settingsVolumeValueText != null)
            {
                _settingsVolumeValueText.text = $"{Mathf.RoundToInt(vol * 100f)}%";
            }

            float sfxVol = GameAudioSettings.SfxVolume;
            if (_settingsSfxVolumeSlider != null)
            {
                _settingsSfxVolumeSlider.SetValueWithoutNotify(sfxVol);
            }

            if (_settingsSfxVolumeValueText != null)
            {
                _settingsSfxVolumeValueText.text = $"{Mathf.RoundToInt(sfxVol * 100f)}%";
            }

            bool isMobilePlatform = ControlSchemeDetector.IsMobilePlatform;
            if (_settingsControlModeRow != null)
            {
                _settingsControlModeRow.SetActive(!isMobilePlatform);
            }

            if (_settingsDisplayModeRow != null)
            {
                _settingsDisplayModeRow.SetActive(!isMobilePlatform);
            }

            if (_settingsResolutionRow != null)
            {
                _settingsResolutionRow.SetActive(!isMobilePlatform);
            }

            if (_settingsControlsCardRect != null)
            {
                _settingsControlsCardRect.anchoredPosition = new Vector2(0f, isMobilePlatform ? -228f : -396f);
                _settingsControlsCardRect.sizeDelta = new Vector2(-96f, isMobilePlatform ? 250f : 186f);
            }

            if (_availableResolutions.Count == 0)
            {
                BuildAvailableResolutions();
            }
            else
            {
                _selectedResolutionIndex = FindClosestResolutionIndex(Screen.width, Screen.height);
            }

            RefreshControlModeControls();
            RefreshDisplayButtons(Screen.fullScreen);
            RefreshResolutionControls();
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

            if (_applyResolutionBtn != null)
            {
                _applyResolutionBtn.interactable = true;
            }
        }

        private static Scrollbar CreateVerticalScrollbar(string name, Transform parent, float rightOffset, float bottomOffset, float topOffset)
        {
            GameObject scrollbarGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            scrollbarGo.transform.SetParent(parent, false);
            RectTransform sbRt = scrollbarGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.offsetMin = new Vector2(rightOffset - 14f, bottomOffset);
            sbRt.offsetMax = new Vector2(rightOffset, topOffset);

            Image trackImg = scrollbarGo.GetComponent<Image>();
            trackImg.sprite = SciFiMenuStyle.SliderTrackSprite;
            trackImg.type = Image.Type.Sliced;
            trackImg.color = new Color(0.22f, 0.44f, 0.52f, 0.65f);
            trackImg.raycastTarget = true;

            GameObject slideAreaGo = new GameObject("Sliding Area", typeof(RectTransform));
            slideAreaGo.transform.SetParent(scrollbarGo.transform, false);
            RectTransform slideRt = slideAreaGo.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 4f);
            slideRt.offsetMax = new Vector2(-2f, -4f);

            GameObject handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slideAreaGo.transform, false);
            RectTransform handleRt = handleGo.GetComponent<RectTransform>();
            StretchFull(handleRt);

            Image handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = SciFiMenuStyle.SliderFillSprite;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = SciFiMenuStyle.AccentCyan;
            handleImg.raycastTarget = true;

            Scrollbar scrollbar = scrollbarGo.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handleRt;
            scrollbar.targetGraphic = handleImg;
            scrollbar.transition = Selectable.Transition.ColorTint;
            ColorBlock cb = scrollbar.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = SciFiMenuStyle.ButtonHoverTint;
            cb.pressedColor = SciFiMenuStyle.ButtonActiveTint;
            cb.selectedColor = Color.white;
            scrollbar.colors = cb;
            return scrollbar;
        }

        private static Slider CreateSciFiSlider(string name, Transform parent)
        {
            GameObject sliderGo = new GameObject(name, typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(parent, false);
            Slider slider = sliderGo.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;

            GameObject bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(bgGo.GetComponent<RectTransform>());
            Image bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = SciFiMenuStyle.SliderTrackSprite;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;

            GameObject fillAreaGo = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(fillAreaGo.GetComponent<RectTransform>());

            GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(fillAreaGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            StretchFull(fillRect);
            Image fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = SciFiMenuStyle.SliderFillSprite;
            fillImg.type = Image.Type.Sliced;
            fillImg.color = Color.white;

            GameObject handleAreaGo = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGo.transform.SetParent(sliderGo.transform, false);
            StretchFull(handleAreaGo.GetComponent<RectTransform>());

            GameObject handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(handleAreaGo.transform, false);
            RectTransform handleRect = handleGo.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(36f, 36f);
            Image handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = SciFiMenuStyle.SliderHandleSprite;
            handleImg.color = Color.white;

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            return slider;
        }

        private static Button CreateButton(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string label,
            float fontSize,
            Color textColor,
            out Image bgImage)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            bgImage = go.GetComponent<Image>();
            bgImage.raycastTarget = true;

            Button btn = go.GetComponent<Button>();
            btn.targetGraphic = bgImage;
            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            SciFiMenuStyle.ApplyButtonStyle(btn, bgImage);

            TMP_Text text = CreateText("Label", go.transform, font, label, fontSize, FontStyles.Bold, textColor, TextAlignmentOptions.Center);
            StretchFull(text.rectTransform);
            return btn;
        }

        private static Image CreateBar(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            SetAnchoredRect(go.GetComponent<RectTransform>(), anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static TMP_Text CreateText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            string content,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null)
            {
                tmp.font = font;
            }
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableAutoSizing = false;
            tmp.raycastTarget = false;
            tmp.richText = true;
            return tmp;
        }

        private static void SetAnchoredRect(
            RectTransform rt,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        #endregion
    }
}
