namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸死亡状态：禁用寻路与碰撞体、播放死亡动作并在延迟后通知刷怪追踪器结算回收。
    /// </summary>
    public sealed class ZombieDeadState : ZombieStateBase
    {
        private float _despawnTimer;
        private bool _despawnNotified;

        /// <inheritdoc />
        public override ZombieStateId Id => ZombieStateId.Dead;

        /// <inheritdoc />
        public override void OnEnter(ZombieStateContext ctx)
        {
            ctx.StopMovement();
            ctx.DisableNavMeshAgent();
            ctx.SetCollidersEnabled(false);
            ctx.ClearAllKnockback();
            ctx.AnimatorBridge.ResetCombatTriggers();
            ctx.AnimatorBridge.ResetLocomotionImmediate();
            ctx.AnimatorBridge.SetDead(true);
            ctx.PlayDeathSound();

            _despawnTimer = ctx.DeathDespawnDelay;
            _despawnNotified = false;

            ctx.Owner.NotifyDied();

            if (_despawnTimer <= 0f &&
                !ctx.Owner.IsAlive &&
                ctx.StateMachine != null &&
                ctx.StateMachine.IsRunning)
            {
                _despawnNotified = true;
                ctx.CompleteDeathDespawn();
            }
        }

        /// <inheritdoc />
        public override void OnUpdate(ZombieStateContext ctx, float dt)
        {
            if (_despawnNotified)
            {
                return;
            }

            _despawnTimer -= dt;
            if (_despawnTimer <= 0f)
            {
                _despawnNotified = true;
                ctx.CompleteDeathDespawn();
            }
        }

        /// <inheritdoc />
        public override void OnExit(ZombieStateContext ctx)
        {
            ctx.AnimatorBridge.SetDead(false);
            ctx.SetCollidersEnabled(true);
        }
    }
}
