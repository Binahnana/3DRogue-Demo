using System;

namespace Game.HotUpdate.FSM
{
    /// <summary>
    /// 通用状态接口：约束状态的标识与四个生命周期回调。
    /// </summary>
    /// <typeparam name="TStateId">状态枚举标识类型。</typeparam>
    /// <typeparam name="TContext">状态共享上下文类型（逆变）。</typeparam>
    public interface IState<TStateId, in TContext> where TStateId : struct, Enum
    {
        /// <summary>当前状态的唯一标识。</summary>
        TStateId Id { get; }

        /// <summary>进入状态时调用。</summary>
        void OnEnter(TContext context);

        /// <summary>逻辑帧更新时调用。</summary>
        void OnUpdate(TContext context, float deltaTime);

        /// <summary>固定物理帧更新时调用。</summary>
        void OnFixedUpdate(TContext context, float fixedDeltaTime);

        /// <summary>离开状态时调用。</summary>
        void OnExit(TContext context);
    }
}
