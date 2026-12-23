namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸待机状态：保持原地静止并周期索敌，发现目标后按距离与冷却切入追击或攻击。
    /// </summary>
    public sealed class ZombieIdleState : ZombieStateBase
    {
        /// <inheritdoc />
        public override ZombieStateId Id => ZombieStateId.Idle;

        /// <inheritdoc />
        public override void OnEnter(ZombieStateContext ctx)
        {
            ctx.StopMovement();
            ctx.AnimatorBridge.ResetLocomotionImmediate();
        }

        /// <inheritdoc />
        public override void OnUpdate(ZombieStateContext ctx, float dt)
        {
            if (EnsureDeadTransitionIfNeeded(ctx))
            {
                return;
            }

            if (!ctx.HasLiveTarget)
            {
                ctx.TryAutoResolveTarget(dt);
            }

            if (ctx.HasLiveTarget)
            {
                float dist = GetHorizontalDistanceToTarget(ctx);
                if (dist <= ctx.AttackRange && ctx.HasClearMeleeLineToTarget())
                {
                    ctx.RotateTowardsTarget(dt);
                    if (ctx.IsAttackCooldownReady)
                    {
                        ctx.AcquireAggro();
                        ctx.ChangeState(ZombieStateId.Attack);
                        return;
                    }
                }
                else if (ctx.HasAggro || ctx.DetectionRange <= 0f || dist <= ctx.DetectionRange)
                {
                    ctx.AcquireAggro();
                    ctx.ChangeState(ZombieStateId.Chase);
                    return;
                }
            }

            ctx.AnimatorBridge.SetMoveSpeed(0f, ctx.AnimDampTime, dt);
        }
    }
}
