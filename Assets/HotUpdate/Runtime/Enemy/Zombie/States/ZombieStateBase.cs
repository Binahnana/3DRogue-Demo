using Game.HotUpdate.FSM;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸状态抽象基类：封装常用距离与存活检查辅助方法。
    /// </summary>
    public abstract class ZombieStateBase : StateBase<ZombieStateId, ZombieStateContext>
    {
        /// <summary>
        /// 检查自身是否仍处于存活状态；若已死亡则自动切换至 <see cref="ZombieStateId.Dead"/> 并返回 true。
        /// </summary>
        protected static bool EnsureDeadTransitionIfNeeded(ZombieStateContext ctx)
        {
            if (ctx.Owner.IsAlive)
            {
                return false;
            }

            ctx.ChangeState(ZombieStateId.Dead);
            return true;
        }

        /// <summary>
        /// 计算僵尸与当前目标之间的水平（XZ）距离；无有效目标时返回 <see cref="float.PositiveInfinity"/>。
        /// </summary>
        protected static float GetHorizontalDistanceToTarget(ZombieStateContext ctx)
        {
            return ctx.GetHorizontalDistanceToTarget();
        }
    }
}
