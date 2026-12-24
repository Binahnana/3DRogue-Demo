namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家死亡状态（下半身通道）：停止移动、禁用输入与脊柱补偿并同步死亡动画参数。
    /// </summary>
    public sealed class PlayerLocomotionDeadState : PlayerLocomotionStateBase
    {
        /// <inheritdoc />
        public override PlayerLocomotionStateId Id => PlayerLocomotionStateId.Dead;

        /// <inheritdoc />
        public override void OnEnter(PlayerStateContext ctx)
        {
            ctx.CancelDashAndEscape();
            ctx.StopHorizontalVelocity();
            ctx.SetInputEnabled(false);
            ctx.SetSpineCompensationEnabled(false);
            ctx.AnimatorBridge.SetDead(true);
            ctx.AnimatorBridge.ResetLocomotionImmediate();
        }

        /// <inheritdoc />
        public override void OnExit(PlayerStateContext ctx)
        {
            ctx.AnimatorBridge.SetDead(false);
            ctx.SetInputEnabled(true);
            ctx.SetSpineCompensationEnabled(true);
        }
    }
}
