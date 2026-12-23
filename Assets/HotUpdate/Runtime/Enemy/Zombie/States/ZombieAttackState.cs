using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸攻击状态：停步朝向目标并播放近战挥击动画，到达命中帧执行扇形判定，结束后写入冷却。
    /// </summary>
    public sealed class ZombieAttackState : ZombieStateBase
    {
        private float _elapsed;
        private bool _hitExecuted;

        /// <inheritdoc />
        public override ZombieStateId Id => ZombieStateId.Attack;

        /// <inheritdoc />
        public override void OnEnter(ZombieStateContext ctx)
        {
            _elapsed = 0f;
            _hitExecuted = false;

            ctx.StopMovement();
            ctx.AnimatorBridge.ResetLocomotionImmediate();
            ctx.SnapRotationToTarget();
            ctx.AnimatorBridge.TriggerAttack();
            ctx.PlayAttackSound();
        }

        /// <inheritdoc />
        public override void OnUpdate(ZombieStateContext ctx, float dt)
        {
            if (EnsureDeadTransitionIfNeeded(ctx))
            {
                return;
            }

            _elapsed += dt;

            if (!_hitExecuted)
            {
                ctx.RotateTowardsTarget(dt, 0.35f);
                float effectiveHitTime = Mathf.Min(ctx.AttackHitTime, ctx.AttackDuration);
                if (_elapsed >= effectiveHitTime)
                {
                    _hitExecuted = true;
                    ctx.TryApplyMeleeHit();
                }
            }

            if (_elapsed >= ctx.AttackDuration)
            {
                ctx.MarkAttackCooldown();

                if (!ctx.HasLiveTarget)
                {
                    ctx.ChangeState(ZombieStateId.Idle);
                    return;
                }

                float dist = GetHorizontalDistanceToTarget(ctx);
                ctx.ChangeState(dist <= ctx.AttackRange ? ZombieStateId.Idle : ZombieStateId.Chase);
            }
        }

        /// <inheritdoc />
        public override void OnExit(ZombieStateContext ctx)
        {
            ctx.AnimatorBridge.ResetAttackTrigger();
        }
    }
}
