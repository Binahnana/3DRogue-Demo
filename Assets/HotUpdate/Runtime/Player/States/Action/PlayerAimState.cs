namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家持枪瞄准常态（动作通道）：监听换弹、开火与空弹匣自动换弹倒计时。
    /// </summary>
    public sealed class PlayerAimState : PlayerActionStateBase
    {
        /// <inheritdoc />
        public override PlayerActionStateId Id => PlayerActionStateId.Aim;

        /// <inheritdoc />
        public override void OnUpdate(PlayerStateContext ctx, float dt)
        {
            if (ctx.Weapon == null)
            {
                return;
            }

            if (WantsManualReload(ctx))
            {
                ctx.ChangeActionState(PlayerActionStateId.Reload);
                return;
            }

            if (HasFireInput(ctx))
            {
                if (ctx.Weapon.CanFire)
                {
                    ctx.ChangeActionState(PlayerActionStateId.Shoot);
                    return;
                }

                if (!ctx.Weapon.HasAmmo && ctx.Weapon.CombatEnabled)
                {
                    HandleEmptyMagTrigger(ctx);
                }
            }

            if (ctx.TickAutoReload(dt))
            {
                ctx.ChangeActionState(PlayerActionStateId.Reload);
            }
        }
    }
}
