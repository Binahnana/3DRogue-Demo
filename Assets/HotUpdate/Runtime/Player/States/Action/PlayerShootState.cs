using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家射击状态（动作通道）：进入时立即执行一次发射，期间支持手动换弹打断、自动换弹衔接与连发重入。
    /// </summary>
    public sealed class PlayerShootState : PlayerActionStateBase
    {
        private float _remainingTime;

        /// <inheritdoc />
        public override PlayerActionStateId Id => PlayerActionStateId.Shoot;

        /// <inheritdoc />
        public override void OnEnter(PlayerStateContext ctx)
        {
            if (ctx.Weapon == null || !ctx.Weapon.TryFire(ctx.AimWorldPoint))
            {
                ctx.ChangeActionState(PlayerActionStateId.Aim);
                return;
            }

            ctx.AnimatorBridge.TriggerShoot();
            _remainingTime = Mathf.Max(0.05f, ctx.Weapon.FireInterval);

            if (!ctx.Weapon.HasAmmo)
            {
                ctx.ArmAutoReload();
            }
        }

        /// <inheritdoc />
        public override void OnUpdate(PlayerStateContext ctx, float dt)
        {
            _remainingTime -= dt;

            if (ctx.Weapon == null)
            {
                ctx.ChangeActionState(PlayerActionStateId.Aim);
                return;
            }

            if (WantsManualReload(ctx))
            {
                ctx.ChangeActionState(PlayerActionStateId.Reload);
                return;
            }

            if (ctx.TickAutoReload(dt))
            {
                ctx.ChangeActionState(PlayerActionStateId.Reload);
                return;
            }

            if (HasFireInput(ctx))
            {
                if (ctx.Weapon.CanFire)
                {
                    ctx.ChangeActionState(PlayerActionStateId.Shoot, allowReenter: true);
                    return;
                }

                if (!ctx.Weapon.HasAmmo && ctx.Weapon.IsFireCooldownReady)
                {
                    HandleEmptyMagTrigger(ctx);
                }
            }

            bool waitingCooldownToContinueFire = HasFireInput(ctx) && ctx.Weapon.HasAmmo && !ctx.Weapon.IsFireCooldownReady;
            if (_remainingTime <= 0f && !waitingCooldownToContinueFire)
            {
                ctx.ChangeActionState(PlayerActionStateId.Aim);
            }
        }
    }
}
