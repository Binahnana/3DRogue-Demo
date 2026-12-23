using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸受击状态：停步并播放受击硬直与击退位移，硬直结束后立即根据目标距离与冷却恢复战斗。
    /// </summary>
    public sealed class ZombieHitState : ZombieStateBase
    {
        private float _remainingTime;

        /// <inheritdoc />
        public override ZombieStateId Id => ZombieStateId.Hit;

        /// <inheritdoc />
        public override void OnEnter(ZombieStateContext ctx)
        {
            ctx.StopMovement();
            ctx.AnimatorBridge.ResetLocomotionImmediate();
            ctx.AnimatorBridge.TriggerHit();
            ctx.PlayHitSound();
            ctx.AcquireAggro();
            ctx.ConsumePendingKnockback();
            _remainingTime = Mathf.Max(0.05f, ctx.ConsumePendingHitDuration(ctx.DefaultHitDuration));
        }

        /// <inheritdoc />
        public override void OnUpdate(ZombieStateContext ctx, float dt)
        {
            if (EnsureDeadTransitionIfNeeded(ctx))
            {
                return;
            }

            ctx.UpdateKnockback(dt);
            _remainingTime -= dt;

            if (_remainingTime <= 0f)
            {
                if (!ctx.HasLiveTarget)
                {
                    ctx.ChangeState(ZombieStateId.Idle);
                    return;
                }

                float dist = GetHorizontalDistanceToTarget(ctx);
                if (dist <= ctx.AttackRange)
                {
                    ctx.ChangeState(ctx.IsAttackCooldownReady ? ZombieStateId.Attack : ZombieStateId.Idle);
                }
                else
                {
                    ctx.ChangeState(ZombieStateId.Chase);
                }
            }
        }

        /// <inheritdoc />
        public override void OnExit(ZombieStateContext ctx)
        {
            ctx.ClearKnockback();
        }
    }
}
