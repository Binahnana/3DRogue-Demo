namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家移动状态（下半身通道）：驱动相机相对移动、瞄准转向与混合树动画参数。
    /// </summary>
    public sealed class PlayerMoveState : PlayerLocomotionStateBase
    {
        /// <inheritdoc />
        public override PlayerLocomotionStateId Id => PlayerLocomotionStateId.Move;

        /// <inheritdoc />
        public override void OnUpdate(PlayerStateContext ctx, float dt)
        {
            ctx.UpdateAim(dt);
            ctx.UpdateMovement(dt);
            ctx.UpdateLocomotionAnimator(dt);

            if (!ctx.IsDashing && !ctx.HasMoveInput && !ctx.IsHorizontallyMoving)
            {
                ctx.StopHorizontalVelocity();
                ctx.ChangeLocomotionState(PlayerLocomotionStateId.Idle);
            }
        }
    }
}
