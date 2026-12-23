namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸追击状态：通过 NavMeshAgent（或无 NavMesh 降级）逼近目标，进入攻击范围后切换至攻击或待机等冷却。
    /// </summary>
    public sealed class ZombieChaseState : ZombieStateBase
    {
        /// <inheritdoc />
        public override ZombieStateId Id => ZombieStateId.Chase;

        /// <inheritdoc />
        public override void OnEnter(ZombieStateContext ctx)
        {
            ctx.StartChasing();
            ctx.TryPlayAlertSound();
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
                ctx.ChangeState(ZombieStateId.Idle);
                return;
            }

            float dist = GetHorizontalDistanceToTarget(ctx);
            if (!ctx.PersistAggro && ctx.LoseTargetRange > 0f && dist > ctx.LoseTargetRange)
            {
                ctx.ClearAggro();
                ctx.ChangeState(ZombieStateId.Idle);
                return;
            }

            if (dist <= ctx.AttackRange && ctx.HasClearMeleeLineToTarget())
            {
                ctx.StopMovement();
                ctx.RotateTowardsTarget(dt);
                if (ctx.IsAttackCooldownReady)
                {
                    ctx.ChangeState(ZombieStateId.Attack);
                }
                else
                {
                    ctx.ChangeState(ZombieStateId.Idle);
                }

                return;
            }

            ctx.MoveTowardsTarget(dt);
        }

        /// <inheritdoc />
        public override void OnExit(ZombieStateContext ctx)
        {
            ctx.StopMovement();
        }
    }
}
