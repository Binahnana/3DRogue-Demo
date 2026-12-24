using TMPro;
using UnityEngine;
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

        [Header("交互与动效参数（unscaled）")]
        [SerializeField, Min(0f)] private float _inputLockDuration = 0.15f;
        [SerializeField, Min(0.05f)] private float _entranceDuration = 0.18f;
        [SerializeField, Range(0.8f, 1f)] private float _entranceStartScale = 0.94f;
        [SerializeField, Min(0f)] private float _selectionFeedbackDuration = 0.10f;

        private bool _isOpen;
        private bool _isLocked;
        private bool _isWaitingSelectionFeedback;
        private int _activeCardCount;
        private int _rerollCharges;
        private int _pendingSelectedIndex = -1;
        private float _openElapsed;
        private float _entranceElapsed;
        private float _selectionFeedbackTimer;

        /// <summary>面板当前是否处于显示状态。</summary>
        public bool IsOpen => _isOpen;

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

        private void OnDestroy()
        {
            UnsubscribeCardEvents();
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

            if (!_isLocked && _openElapsed >= _inputLockDuration)
            {
                CheckKeyboardQuickSelect();
            }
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
            _isWaitingSelectionFeedback = false;
            _pendingSelectedIndex = -1;
            _openElapsed = 0f;
            _entranceElapsed = 0f;

            if (_panelCanvas != null)
            {
                _panelCanvas.enabled = true;
            }

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 0f;
                _canvasGroup.interactable = true;
                _canvasGroup.blocksRaycasts = true;
            }

            if (_contentRoot != null)
            {
                _contentRoot.localScale = new Vector3(_entranceStartScale, _entranceStartScale, 1f);
            }

            BindChoices(choices, choiceCount, currentLevel, pendingIndex, pendingTotal, currentStacks, rerollCharges, synergyCues);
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
            _isWaitingSelectionFeedback = false;
            _pendingSelectedIndex = -1;
            _openElapsed = 0f;
            _entranceElapsed = _entranceDuration;

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 1f;
            }

            if (_contentRoot != null)
            {
                _contentRoot.localScale = Vector3.one;
            }

            BindChoices(choices, choiceCount, currentLevel, pendingIndex, pendingTotal, currentStacks, rerollCharges, synergyCues);
        }

        /// <summary>
        /// 请求刷新当前候选词条（供按钮点击与 R 键共用）。
        /// </summary>
        public void RequestReroll()
        {
            if (!_isOpen || _isLocked || _isWaitingSelectionFeedback || _openElapsed < _inputLockDuration || _rerollCharges <= 0)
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
            _isWaitingSelectionFeedback = false;
            _pendingSelectedIndex = -1;
            ApplyHiddenStateImmediate();
        }

        /// <summary>
        /// 统一选中入口（供鼠标点击与键盘 1/2/3 共用）。
        /// </summary>
        public void SelectCard(int cardIndex)
        {
            if (!_isOpen || _isLocked || _openElapsed < _inputLockDuration)
            {
                return;
            }

            if (cardIndex < 0 || cardIndex >= _activeCardCount)
            {
                return;
            }

            _isLocked = true;
            _pendingSelectedIndex = cardIndex;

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
            string[] synergyCues)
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

            if (_hintText != null)
            {
                _hintText.text = "点击卡片或按  [1] [2] [3]  选择   ·   按  [R]  刷新选项";
            }

            UpdateRerollButtonVisual();

            if (_cardViews == null)
            {
                return;
            }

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
                }
                else
                {
                    view.Bind(i, null, 0);
                }
            }
        }

        private void UpdateRerollButtonVisual()
        {
            bool canReroll = _rerollCharges > 0;
            if (_rerollButton != null)
            {
                _rerollButton.interactable = canReroll;
            }

            if (_rerollButtonText != null)
            {
                if (canReroll)
                {
                    _rerollButtonText.text = $"刷新选项 [R]  (剩余 {_rerollCharges})";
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
