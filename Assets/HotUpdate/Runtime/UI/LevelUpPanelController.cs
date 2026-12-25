using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 1920x1080 三选一肉鸽升级面板控制器：支持独立子 Canvas 隔离、unscaled 入场/选中动效与键盘 1/2/3 快选。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LevelUpPanelController : MonoBehaviour
    {
        /// <summary>玩家确认选择某张卡片的回调委托。</summary>
        public delegate void CardSelectedHandler(int cardIndex);

        /// <summary>玩家请求刷新当前候选卡片的回调委托。</summary>
        public delegate void RerollRequestedHandler();

        public event CardSelectedHandler OnCardSelected;
        public event RerollRequestedHandler OnRerollRequested;

        [Header("Canvas 与容器")]
        [SerializeField] private Canvas _panelCanvas;
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private RectTransform _contentRoot;

        [Header("标题与提示文本")]
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _subtitleText;
        [SerializeField] private TMP_Text _hintText;

        [Header("刷新按钮")]
        [SerializeField] private Button _rerollButton;
        [SerializeField] private TMP_Text _rerollButtonText;

        [Header("卡片槽位（长度 3）")]
        [SerializeField] private UpgradeCardView[] _cardViews = new UpgradeCardView[3];

        private const string HintLockedText = "升级展开中，请稍候...";
        private const string HintWaitingReleaseDesktopText = "松开鼠标左键后即可选择";
        private const string HintWaitingReleaseTouchText = "松开手指后即可选择";
        private const string HintReadyText = "点击卡片或按  [1] [2] [3]  选择   ·   按  [R]  刷新选项";
        private const string HintReadyTouchText = "点击卡片选择强化  ·  点击上方按钮刷新选项";

        private const int HintStateNone = 0;
        private const int HintStateLocked = 1;
        private const int HintStateWaitingRelease = 2;
        private const int HintStateReady = 3;

        [Header("交互与动效参数（unscaled）")]
        [SerializeField, Min(0f)] private float _inputLockDuration = 0.30f;
        [SerializeField, Min(0f)] private float _refreshInputLockDuration = 0.18f;
        [SerializeField, Min(0.05f)] private float _entranceDuration = 0.18f;
        [SerializeField, Range(0.8f, 1f)] private float _entranceStartScale = 0.92f;
        [SerializeField, Min(0f)] private float _selectionFeedbackDuration = 0.12f;
        [SerializeField, Min(0f)] private float _cardRevealDelay = 0.06f;
        [SerializeField, Min(0f)] private float _cardRevealStagger = 0.07f;
        [SerializeField, Min(0.05f)] private float _cardRevealDuration = 0.18f;
        [SerializeField] private float _cardRevealOffsetY = -44f;
        [SerializeField, Range(0.5f, 1f)] private float _cardRevealStartScale = 0.88f;
        [SerializeField, Min(0f)] private float _refreshCardRevealDelay = 0.02f;
        [SerializeField, Min(0f)] private float _refreshCardRevealStagger = 0.05f;
        [SerializeField, Min(0.05f)] private float _refreshCardRevealDuration = 0.16f;

        private bool _isOpen;
        private bool _isLocked;
        private bool _isInteractionReady;
        private bool _isWaitingSelectionFeedback;
        private bool? _mouseHeldOverride;
        private int _activeCardCount;
        private int _rerollCharges;
        private int _pendingSelectedIndex = -1;
        private int _hintDisplayState = HintStateNone;
        private float _activeInputLockDuration = 0.30f;
        private float _openElapsed;
        private float _entranceElapsed;
        private float _selectionFeedbackTimer;

        /// <summary>面板当前是否处于显示状态。</summary>
        public bool IsOpen => _isOpen;

        /// <summary>面板是否已结束入场锁定并等待鼠标左键松开，当前可以接受选择。</summary>
        public bool IsInteractionReady => _isOpen && !_isLocked && _isInteractionReady;

        /// <summary>入场锁定时间已过但玩家仍按住鼠标左键（释放守卫生效中）。</summary>
        public bool IsWaitingMouseRelease => _isOpen && !_isLocked && !_isInteractionReady && _openElapsed >= _activeInputLockDuration && IsPrimaryFireButtonHeld();

        /// <summary>当前生效的输入锁定时长（打开或刷新）。</summary>
        public float ActiveInputLockDuration => _activeInputLockDuration;

        /// <summary>供 PlayMode 测试模拟鼠标左键按住/松开状态（传 null 恢复真实输入）。</summary>
        public void SetMouseHeldOverrideForTesting(bool? isHeld)
        {
            _mouseHeldOverride = isHeld;
        }

        private void Awake()
        {
            if (_panelCanvas == null) _panelCanvas = GetComponent<Canvas>();
            if (_canvasGroup == null) _canvasGroup = GetComponent<CanvasGroup>();

            SubscribeCardEvents();
            ApplyHiddenStateImmediate();
        }

        /// <summary>
        /// 供运行时 UI 工厂显式注入面板节点引用并绑定卡片事件。
        /// </summary>
        public void InitializeReferences(
            Canvas panelCanvas,
            CanvasGroup canvasGroup,
            RectTransform contentRoot,
            TMP_Text titleText,
            TMP_Text subtitleText,
            TMP_Text hintText,
            UpgradeCardView[] cardViews,
            Button rerollButton = null,
            TMP_Text rerollButtonText = null)
        {
            UnsubscribeCardEvents();

            _panelCanvas = panelCanvas;
            _canvasGroup = canvasGroup;
            _contentRoot = contentRoot;
            _titleText = titleText;
            _subtitleText = subtitleText;
            _hintText = hintText;
            _cardViews = cardViews;
            _rerollButton = rerollButton;
            _rerollButtonText = rerollButtonText;

            SubscribeCardEvents();
            ApplyHiddenStateImmediate();
        }

        private void OnEnable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged += HandleTouchControlsModeChanged;
        }

        private void OnDisable()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
        }

        private void OnDestroy()
        {
            ControlSchemeDetector.OnTouchControlsModeChanged -= HandleTouchControlsModeChanged;
            UnsubscribeCardEvents();
        }

        private void HandleTouchControlsModeChanged(bool isTouchActive)
        {
            UpdateRerollButtonVisual();
            if (_isOpen && _hintDisplayState != HintStateNone)
            {
                int currentState = _hintDisplayState;
                _hintDisplayState = HintStateNone;
                UpdateHintVisual(currentState);
            }
        }

        private void Update()
        {
            if (!_isOpen)
            {
                return;
            }

            float udt = Time.unscaledDeltaTime;
            _openElapsed += udt;
            _entranceElapsed += udt;

            UpdateEntranceAnimation();

            if (_cardViews != null)
            {
                for (int i = 0; i < _cardViews.Length; i++)
                {
                    if (_cardViews[i] != null && _cardViews[i].gameObject.activeSelf)
                    {
                        _cardViews[i].TickVisual(udt);
                    }
                }
            }

            if (_isWaitingSelectionFeedback)
            {
                _selectionFeedbackTimer -= udt;
                if (_selectionFeedbackTimer <= 0f)
                {
                    _isWaitingSelectionFeedback = false;
                    int index = _pendingSelectedIndex;
                    _pendingSelectedIndex = -1;
                    OnCardSelected?.Invoke(index);
                }
                return;
            }

            if (_isLocked)
            {
                return;
            }

            if (!_isInteractionReady)
            {
                if (_openElapsed >= _activeInputLockDuration)
                {
                    if (IsPrimaryFireButtonHeld())
                    {
                        UpdateHintVisual(HintStateWaitingRelease);
                    }
                    else
                    {
                        UnlockInteraction();
                    }
                }
                else
                {
                    UpdateHintVisual(HintStateLocked);
                }
                return;
            }

            CheckKeyboardQuickSelect();
        }

        /// <summary>
        /// 打开升级面板并绑定本次候选词条。
        /// </summary>
        public void Show(
            UpgradeDefinition[] choices,
            int choiceCount,
            int currentLevel,
            int pendingIndex,
            int pendingTotal,
            int[] currentStacks,
            int rerollCharges = 0,
            string[] synergyCues = null)
        {
            _isOpen = true;
            _isLocked = false;
            _isInteractionReady = false;
            _isWaitingSelectionFeedback = false;
            _pendingSelectedIndex = -1;
            _activeInputLockDuration = _inputLockDuration;
            _openElapsed = 0f;
            _entranceElapsed = 0f;
            _hintDisplayState = HintStateNone;

            ClearEventSystemSelection();

            if (_panelCanvas != null)
            {
                _panelCanvas.enabled = true;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = true;
            }

            if (_contentRoot != null)
            {
                _contentRoot.localScale = new Vector3(_entranceStartScale, _entranceStartScale, 1f);
            }

            BindChoices(choices, choiceCount, currentLevel, pendingIndex, pendingTotal, currentStacks, rerollCharges, synergyCues, isRefresh: false);
            UpdateHintVisual(HintStateLocked);
        }

        /// <summary>
        /// 连升多级或刷新选项时复用当前面板刷新候选词条。
        /// </summary>
        public void RefreshChoices(
            UpgradeDefinition[] choices,
            int choiceCount,
            int currentLevel,
            int pendingIndex,
            int pendingTotal,
            int[] currentStacks,
            int rerollCharges = 0,
            string[] synergyCues = null)
        {
            _isLocked = false;
            _isInteractionReady = false;
            _isWaitingSelectionFeedback = false;
            _pendingSelectedIndex = -1;
            _activeInputLockDuration = _refreshInputLockDuration;
            _openElapsed = 0f;
            _entranceElapsed = _entranceDuration;
            _hintDisplayState = HintStateNone;

            ClearEventSystemSelection();

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 1f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = true;
            }

            if (_contentRoot != null)
            {
                _contentRoot.localScale = Vector3.one;
            }

            BindChoices(choices, choiceCount, currentLevel, pendingIndex, pendingTotal, currentStacks, rerollCharges, synergyCues, isRefresh: true);
            UpdateHintVisual(HintStateLocked);
        }

        /// <summary>
        /// 请求刷新当前候选词条（供按钮点击与 R 键共用）。
        /// </summary>
        public void RequestReroll()
        {
            if (!_isOpen || _isLocked || _isWaitingSelectionFeedback || !_isInteractionReady || _rerollCharges <= 0)
            {
                return;
            }

            OnRerollRequested?.Invoke();
        }

        /// <summary>
        /// 隐藏并禁用面板（关闭 Canvas 避免 Overdraw 与射线检测）。
        /// </summary>
        public void Hide()
        {
            _isOpen = false;
            _isLocked = true;
            _isInteractionReady = false;
            _isWaitingSelectionFeedback = false;
            _pendingSelectedIndex = -1;
            _hintDisplayState = HintStateNone;
            ClearEventSystemSelection();
            ApplyHiddenStateImmediate();
        }

        /// <summary>
        /// 统一选中入口（供鼠标点击与键盘 1/2/3 共用）。
        /// </summary>
        public void SelectCard(int cardIndex)
        {
            if (!_isOpen || _isLocked || !_isInteractionReady)
            {
                return;
            }

            if (cardIndex < 0 || cardIndex >= _activeCardCount)
            {
                return;
            }

            _isLocked = true;
            _isInteractionReady = false;
            _pendingSelectedIndex = cardIndex;
            ClearEventSystemSelection();

            if (_canvasGroup != null)
            {
                _canvasGroup.interactable = false;
            }

            if (_rerollButton != null)
            {
                _rerollButton.interactable = false;
            }

            if (_selectionFeedbackDuration > 0.001f && _cardViews != null)
            {
                for (int i = 0; i < _activeCardCount && i < _cardViews.Length; i++)
                {
                    if (_cardViews[i] != null)
                    {
                        _cardViews[i].SetSelectionFeedback(i == cardIndex);
                    }
                }

                _isWaitingSelectionFeedback = true;
                _selectionFeedbackTimer = _selectionFeedbackDuration;
                return;
            }

            OnCardSelected?.Invoke(cardIndex);
        }

        private void BindChoices(
            UpgradeDefinition[] choices,
            int choiceCount,
            int currentLevel,
            int pendingIndex,
            int pendingTotal,
            int[] currentStacks,
            int rerollCharges,
            string[] synergyCues,
            bool isRefresh)
        {
            _activeCardCount = Mathf.Max(0, choiceCount);
            _rerollCharges = Mathf.Max(0, rerollCharges);

            if (_titleText != null)
            {
                _titleText.text = "升级选择";
            }

            if (_subtitleText != null)
            {
                _subtitleText.text = pendingTotal > 1
                    ? $"Lv.{currentLevel}  ·  待选 {pendingIndex} / {pendingTotal}"
                    : $"Lv.{currentLevel}";
            }

            UpdateRerollButtonVisual();

            if (_cardViews == null)
            {
                return;
            }

            float baseDelay = isRefresh ? _refreshCardRevealDelay : _cardRevealDelay;
            float stagger = isRefresh ? _refreshCardRevealStagger : _cardRevealStagger;
            float duration = isRefresh ? _refreshCardRevealDuration : _cardRevealDuration;
            float offsetY = isRefresh ? _cardRevealOffsetY * 0.7f : _cardRevealOffsetY;

            for (int i = 0; i < _cardViews.Length; i++)
            {
                UpgradeCardView view = _cardViews[i];
                if (view == null)
                {
                    continue;
                }

                if (choices != null && i < _activeCardCount)
                {
                    int stack = currentStacks != null && i < currentStacks.Length ? currentStacks[i] : 0;
                    string cue = synergyCues != null && i < synergyCues.Length ? synergyCues[i] : null;
                    view.Bind(i, choices[i], stack, null, cue);
                    view.PrepareForReveal(baseDelay + i * stagger, duration, offsetY, _cardRevealStartScale);
                }
                else
                {
                    view.Bind(i, null, 0);
                }
            }
        }

        private void UnlockInteraction()
        {
            _isInteractionReady = true;
            ClearEventSystemSelection();

            if (_canvasGroup != null)
            {
                _canvasGroup.interactable = true;
                _canvasGroup.blocksRaycasts = true;
            }

            if (_cardViews != null)
            {
                for (int i = 0; i < _activeCardCount && i < _cardViews.Length; i++)
                {
                    UpgradeCardView view = _cardViews[i];
                    if (view != null && view.gameObject.activeSelf)
                    {
                        view.SetInteractive(true);
                        view.PlayUnlockPulse();
                    }
                }
            }

            UpdateRerollButtonVisual();
            UpdateHintVisual(HintStateReady);
        }

        private void UpdateHintVisual(int targetState)
        {
            if (_hintDisplayState == targetState)
            {
                return;
            }

            _hintDisplayState = targetState;
            if (_hintText == null)
            {
                return;
            }

            switch (targetState)
            {
                case HintStateLocked:
                    _hintText.text = HintLockedText;
                    _hintText.color = SciFiMenuStyle.MutedColor;
                    break;
                case HintStateWaitingRelease:
                    _hintText.text = ControlSchemeDetector.IsTouchControlsActive ? HintWaitingReleaseTouchText : HintWaitingReleaseDesktopText;
                    _hintText.color = SciFiMenuStyle.AccentGold;
                    break;
                case HintStateReady:
                    _hintText.text = ControlSchemeDetector.IsTouchControlsActive ? HintReadyTouchText : HintReadyText;
                    _hintText.color = SciFiMenuStyle.LabelColor;
                    break;
            }
        }

        private bool IsPrimaryFireButtonHeld()
        {
            if (_mouseHeldOverride.HasValue)
            {
                return _mouseHeldOverride.Value;
            }

            if (Mouse.current != null &&
                (Mouse.current.leftButton.isPressed || Mouse.current.leftButton.wasReleasedThisFrame))
            {
                return true;
            }

            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                var touches = touchscreen.touches;
                for (int i = 0; i < touches.Count; i++)
                {
                    var press = touches[i].press;
                    if (press.isPressed || press.wasReleasedThisFrame)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void ClearEventSystemSelection()
        {
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void UpdateRerollButtonVisual()
        {
            bool canReroll = _rerollCharges > 0;
            if (_rerollButton != null)
            {
                _rerollButton.interactable = _isInteractionReady && canReroll;
            }

            if (_rerollButtonText != null)
            {
                if (canReroll)
                {
                    _rerollButtonText.text = ControlSchemeDetector.IsTouchControlsActive
                        ? $"刷新选项  (剩余 {_rerollCharges})"
                        : $"刷新选项 [R]  (剩余 {_rerollCharges})";
                    _rerollButtonText.color = SciFiMenuStyle.AccentCyan;
                }
                else
                {
                    _rerollButtonText.text = "刷新次数已用尽";
                    _rerollButtonText.color = SciFiMenuStyle.MutedColor;
                }
            }
        }

        private void UpdateEntranceAnimation()
        {
            float progress = _entranceDuration > 0.001f
                ? Mathf.Clamp01(_entranceElapsed / _entranceDuration)
                : 1f;
            float eased = 1f - (1f - progress) * (1f - progress);

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = eased;
            }

            if (_contentRoot != null)
            {
                float s = Mathf.Lerp(_entranceStartScale, 1f, eased);
                _contentRoot.localScale = new Vector3(s, s, 1f);
            }
        }

        private void CheckKeyboardQuickSelect()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame)
            {
                SelectCard(0);
            }
            else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame)
            {
                SelectCard(1);
            }
            else if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame)
            {
                SelectCard(2);
            }
            else if (keyboard.rKey.wasPressedThisFrame)
            {
                RequestReroll();
            }
        }

        private void HandleCardClicked(int slotIndex)
        {
            SelectCard(slotIndex);
        }

        private void SubscribeCardEvents()
        {
            if (_rerollButton != null)
            {
                _rerollButton.onClick.RemoveListener(RequestReroll);
                _rerollButton.onClick.AddListener(RequestReroll);
            }

            if (_cardViews == null)
            {
                return;
            }

            for (int i = 0; i < _cardViews.Length; i++)
            {
                if (_cardViews[i] != null)
                {
                    _cardViews[i].OnCardClicked -= HandleCardClicked;
                    _cardViews[i].OnCardClicked += HandleCardClicked;
                }
            }
        }

        private void UnsubscribeCardEvents()
        {
            if (_rerollButton != null)
            {
                _rerollButton.onClick.RemoveListener(RequestReroll);
            }

            if (_cardViews == null)
            {
                return;
            }

            for (int i = 0; i < _cardViews.Length; i++)
            {
                if (_cardViews[i] != null)
                {
                    _cardViews[i].OnCardClicked -= HandleCardClicked;
                }
            }
        }

        private void ApplyHiddenStateImmediate()
        {
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = false;
                _canvasGroup.blocksRaycasts = false;
            }

            if (_panelCanvas != null)
            {
                _panelCanvas.enabled = false;
            }
        }
    }
}
