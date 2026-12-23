using Game.HotUpdate.FSM;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家动作通道状态抽象基类，提供通用的开火/换弹输入判断辅助方法。
    /// </summary>
    public abstract class PlayerActionStateBase : StateBase<PlayerActionStateId, PlayerStateContext>
    {
        /// <summary>判断当前帧是否存在开火输入（按住或刚按下）。</summary>
        protected static bool HasFireInput(PlayerStateContext ctx)
        {
            return ctx.InputHandler != null && (ctx.InputHandler.IsFireHeld || ctx.InputHandler.FirePressedThisFrame);
        }

        /// <summary>判断当前帧是否触发了手动换弹且武器允许开始换弹。</summary>
        protected static bool WantsManualReload(PlayerStateContext ctx)
        {
            return ctx.InputHandler != null
                && ctx.InputHandler.ReloadPressedThisFrame
                && ctx.Weapon != null
                && ctx.Weapon.CanStartReload;
        }

        /// <summary>在空弹匣时触发空枪音效并排期自动换弹。</summary>
        protected static void HandleEmptyMagTrigger(PlayerStateContext ctx)
        {
            ctx.Weapon.TryPlayEmptyClick();
            ctx.ArmAutoReload();
        }
    }
}
