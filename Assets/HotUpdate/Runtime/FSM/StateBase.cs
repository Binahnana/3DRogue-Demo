using System;

namespace Game.HotUpdate.FSM
{
    /// <summary>
    /// 通用状态抽象基类：提供生命周期回调的默认空实现。
    /// </summary>
    /// <typeparam name="TStateId">状态枚举标识类型。</typeparam>
    /// <typeparam name="TContext">状态共享上下文类型。</typeparam>
    public abstract class StateBase<TStateId, TContext> : IState<TStateId, TContext>
        where TStateId : struct, Enum
    {
        /// <inheritdoc />
        public abstract TStateId Id { get; }

        /// <inheritdoc />
        public virtual void OnEnter(TContext context)
        {
        }

        /// <inheritdoc />
        public virtual void OnUpdate(TContext context, float deltaTime)
        {
        }

        /// <inheritdoc />
        public virtual void OnFixedUpdate(TContext context, float fixedDeltaTime)
        {
        }

        /// <inheritdoc />
        public virtual void OnExit(TContext context)
        {
        }
    }
}
