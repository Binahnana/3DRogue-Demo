namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家死亡状态（动作通道）：清理自动换弹与战斗 Trigger，禁用武器战斗能力。
    /// </summary>
    public sealed class PlayerActionDeadState : PlayerActionStateBase
    {
        /// <inheritdoc />
        public override PlayerActionStateId Id => PlayerActionStateId.Dead;

        /// <inheritdoc />
        public override void OnEnter(PlayerStateContext ctx)
        {
            ctx.ClearAutoReload();
            ctx.ClearPendingHitDuration();
            ctx.Weapon?.SetCombatEnabled(false);
            ctx.AnimatorBridge.ResetCombatTriggers();
        }

        /// <inheritdoc />
        public override void OnExit(PlayerStateContext ctx)
        {
            ctx.Weapon?.SetCombatEnabled(true);
        }
    }
}
