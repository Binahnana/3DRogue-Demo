namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家待机状态（下半身通道）：保持瞄准与贴地减速，检测到移动输入时当帧无缝切入移动状态。
    /// </summary>
    public sealed class PlayerIdleState : PlayerLocomotionStateBase
    {
        /// <inheritdoc />
        public override PlayerLocomotionStateId Id => PlayerLocomotionStateId.Idle;

        /// <inheritdoc />
        public override void OnEnter(PlayerStateContext ctx)
        {
            if (!ctx.IsHorizontallyMoving)
            {
                ctx.StopHorizontalVelocity();
            }
        }

        /// <inheritdoc />
        public override void OnUpdate(PlayerStateContext ctx, float dt)
        {
            ctx.UpdateAim(dt);

            if (ctx.IsDashing)
            {
                ctx.UpdateIdlePhysics(dt);
                ctx.UpdateLocomotionAnimator(dt);
                return;
            }

            if (ctx.HasMoveInput)
            {
                if (ctx.ChangeLocomotionState(PlayerLocomotionStateId.Move)
                    && ctx.LocomotionStateMachine != null
                    && ctx.LocomotionStateMachine.CurrentStateId == PlayerLocomotionStateId.Move)
                {
                    ctx.UpdateMovement(dt);
                    ctx.UpdateLocomotionAnimator(dt);
                }

                return;
            }

            ctx.UpdateIdlePhysics(dt);
            ctx.AnimatorBridge.SetLocomotion(0f, 0f, ctx.AnimDampTime, dt);
        }
    }
}
