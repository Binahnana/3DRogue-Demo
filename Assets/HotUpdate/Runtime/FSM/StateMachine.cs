using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate.FSM
{
    /// <summary>
    /// 通用有限状态机（HybridCLR 安全）：
    /// 内部通过 <c>keySelector</c> 将状态枚举映射为 <c>int</c> 键，避免以热更枚举作为 AOT 泛型容器键引发装箱或补充元数据问题；
    /// 并使用自定义委托通知状态变化，支持在 <c>OnEnter</c>/<c>OnExit</c> 中安全排队收敛嵌套切换。
    /// </summary>
    /// <typeparam name="TStateId">状态枚举标识类型。</typeparam>
    /// <typeparam name="TContext">状态共享上下文类型。</typeparam>
    public sealed class StateMachine<TStateId, TContext> where TStateId : struct, Enum
    {
        private const int MaxChainedTransitions = 8;

        /// <summary>状态切换完成回调委托。</summary>
        public delegate void StateChangedHandler(TStateId previousState, TStateId currentState);

        private readonly TContext _context;
        private readonly Func<TStateId, int> _keySelector;
        private readonly Dictionary<int, IState<TStateId, TContext>> _states;

        private int _currentStateKey;
        private bool _isTransitioning;
        private bool _hasPendingTransition;
        private TStateId _pendingStateId;
        private bool _pendingAllowReenter;

        /// <summary>状态机是否正在运行。</summary>
        public bool IsRunning { get; private set; }

        /// <summary>当前激活的状态实例。</summary>
        public IState<TStateId, TContext> CurrentState { get; private set; }

        /// <summary>当前激活的状态标识。</summary>
        public TStateId CurrentStateId { get; private set; }

        /// <summary>上一个状态标识（仅当 <see cref="HasPreviousState"/> 为 true 时有效）。</summary>
        public TStateId PreviousStateId { get; private set; }

        /// <summary>是否存在上一个状态。</summary>
        public bool HasPreviousState { get; private set; }

        /// <summary>当前状态已持续的累计时间（秒）。</summary>
        public float StateElapsedTime { get; private set; }

        /// <summary>状态从上一状态切换至新状态并完成 OnEnter 后触发。</summary>
        public event StateChangedHandler OnStateChanged;

        /// <summary>
        /// 构造有限状态机实例。
        /// </summary>
        /// <param name="context">传给各状态的共享上下文。</param>
        /// <param name="keySelector">将状态枚举映射为唯一整数键的委托。</param>
        /// <param name="initialCapacity">状态表初始容量。</param>
        public StateMachine(TContext context, Func<TStateId, int> keySelector, int initialCapacity = 8)
        {
            _context = context;
            _keySelector = keySelector ?? throw new ArgumentNullException(nameof(keySelector));
            _states = new Dictionary<int, IState<TStateId, TContext>>(Mathf.Max(1, initialCapacity));
        }

        /// <summary>
        /// 注册一个状态（支持链式调用）。
        /// </summary>
        public StateMachine<TStateId, TContext> AddState(IState<TStateId, TContext> state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            int key = _keySelector(state.Id);
            if (_states.ContainsKey(key))
            {
                throw new ArgumentException($"状态 {state.Id} (key={key}) 已注册，不能重复添加。", nameof(state));
            }

            _states.Add(key, state);
            return this;
        }

        /// <summary>
        /// 查询指定状态是否已注册。
        /// </summary>
        public bool HasState(TStateId stateId)
        {
            return _states.ContainsKey(_keySelector(stateId));
        }

        /// <summary>
        /// 尝试获取已注册的状态实例。
        /// </summary>
        public bool TryGetState(TStateId stateId, out IState<TStateId, TContext> state)
        {
            return _states.TryGetValue(_keySelector(stateId), out state);
        }

        /// <summary>
        /// 启动状态机并进入初始状态。若已在运行中，会先执行 <see cref="Stop"/>。
        /// </summary>
        public void Start(TStateId initialStateId)
        {
            if (IsRunning)
            {
                Stop();
            }

            int initialKey = _keySelector(initialStateId);
            if (!_states.TryGetValue(initialKey, out IState<TStateId, TContext> initialState))
            {
                Debug.LogError($"[StateMachine] 启动失败：初始状态 {initialStateId} (key={initialKey}) 未注册。");
                return;
            }

            IsRunning = true;
            HasPreviousState = false;
            PreviousStateId = default;
            CurrentState = initialState;
            CurrentStateId = initialStateId;
            _currentStateKey = initialKey;
            StateElapsedTime = 0f;
            _hasPendingTransition = false;

            _isTransitioning = true;
            try
            {
                initialState.OnEnter(_context);

                if (IsRunning && _hasPendingTransition)
                {
                    DrainPendingTransitions();
                }
            }
            finally
            {
                _isTransitioning = false;
                _hasPendingTransition = false;
            }
        }

        /// <summary>
        /// 停止状态机并清理挂起切换；当 <paramref name="notifyExit"/> 为 true 时执行当前状态的 OnExit 回调。
        /// </summary>
        /// <param name="notifyExit">是否触发当前状态的 <see cref="IState{TStateId, TContext}.OnExit"/> 回调。</param>
        public void Stop(bool notifyExit = true)
        {
            if (!IsRunning)
            {
                return;
            }

            _hasPendingTransition = false;
            IsRunning = false;

            IState<TStateId, TContext> stateToExit = CurrentState;
            CurrentState = null;
            CurrentStateId = default;
            PreviousStateId = default;
            HasPreviousState = false;
            _currentStateKey = 0;
            StateElapsedTime = 0f;

            if (notifyExit)
            {
                stateToExit?.OnExit(_context);
            }
        }

        /// <summary>
        /// 请求切换到目标状态。若在状态回调中嵌套调用，则先记录为挂起切换并在外层收敛循环中顺序执行。
        /// </summary>
        public bool ChangeState(TStateId targetStateId, bool allowReenter = false)
        {
            if (!IsRunning)
            {
                Debug.LogWarning($"[StateMachine] 状态机未运行，忽略切换到 {targetStateId} 的请求。");
                return false;
            }

            int targetKey = _keySelector(targetStateId);
            if (!_states.TryGetValue(targetKey, out IState<TStateId, TContext> targetState))
            {
                Debug.LogError($"[StateMachine] 切换失败：目标状态 {targetStateId} (key={targetKey}) 未注册。");
                return false;
            }

            if (_isTransitioning)
            {
                _hasPendingTransition = true;
                _pendingStateId = targetStateId;
                _pendingAllowReenter = allowReenter;
                return true;
            }

            if (targetKey == _currentStateKey && !allowReenter)
            {
                return false;
            }

            _isTransitioning = true;
            try
            {
                ExecuteTransition(targetStateId, targetKey, targetState);

                if (IsRunning && _hasPendingTransition)
                {
                    DrainPendingTransitions();
                }
            }
            finally
            {
                _isTransitioning = false;
                _hasPendingTransition = false;
            }

            return true;
        }

        /// <summary>
        /// 驱动当前状态的逻辑帧更新。
        /// </summary>
        public void Update(float deltaTime)
        {
            if (!IsRunning)
            {
                return;
            }

            StateElapsedTime += deltaTime;
            CurrentState?.OnUpdate(_context, deltaTime);
        }

        /// <summary>
        /// 驱动当前状态的固定物理帧更新。
        /// </summary>
        public void FixedUpdate(float fixedDeltaTime)
        {
            if (!IsRunning)
            {
                return;
            }

            CurrentState?.OnFixedUpdate(_context, fixedDeltaTime);
        }

        private void DrainPendingTransitions()
        {
            int steps = 0;
            while (IsRunning && _hasPendingTransition)
            {
                if (steps >= MaxChainedTransitions)
                {
                    Debug.LogError($"[StateMachine] 嵌套状态切换超过最大步数上限 ({MaxChainedTransitions})，已强制终止以防止死循环。最后目标: {_pendingStateId}");
                    _hasPendingTransition = false;
                    break;
                }

                TStateId nextId = _pendingStateId;
                bool nextAllowReenter = _pendingAllowReenter;
                _hasPendingTransition = false;

                int nextKey = _keySelector(nextId);
                if (!_states.TryGetValue(nextKey, out IState<TStateId, TContext> nextState))
                {
                    Debug.LogError($"[StateMachine] 挂起切换失败：目标状态 {nextId} (key={nextKey}) 未注册。");
                    break;
                }

                if (nextKey == _currentStateKey && !nextAllowReenter)
                {
                    continue;
                }

                steps++;
                ExecuteTransition(nextId, nextKey, nextState);
            }
        }

        private void ExecuteTransition(TStateId targetStateId, int targetKey, IState<TStateId, TContext> targetState)
        {
            TStateId previousId = CurrentStateId;
            IState<TStateId, TContext> previousState = CurrentState;

            previousState?.OnExit(_context);
            if (!IsRunning)
            {
                return;
            }

            PreviousStateId = previousId;
            HasPreviousState = true;
            CurrentState = targetState;
            CurrentStateId = targetStateId;
            _currentStateKey = targetKey;
            StateElapsedTime = 0f;

            targetState.OnEnter(_context);
            if (!IsRunning)
            {
                return;
            }

            OnStateChanged?.Invoke(previousId, targetStateId);
        }
    }
}
