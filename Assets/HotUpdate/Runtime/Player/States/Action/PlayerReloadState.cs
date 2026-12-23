using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家换弹状态（动作通道）：驱动武器开始/完成换弹流程，并在被外部状态打断时安全取消换弹。
    /// </summary>
    public sealed class PlayerReloadState : PlayerActionStateBase
    {
        private float _remainingTime;

        /// <inheritdoc />
        public override PlayerActionStateId Id => PlayerActionStateId.Reload;

        /// <inheritdoc />
        public override void OnEnter(PlayerStateContext ctx)
        {
            ctx.ClearAutoReload();

            if (ctx.Weapon == null || !ctx.Weapon.BeginReload())
            {
                ctx.ChangeActionState(PlayerActionStateId.Aim);
                return;
            }

            ctx.AnimatorBridge.TriggerReload();
            _remainingTime = Mathf.Max(0.05f, ctx.Weapon.ReloadDuration);
        }

        /// <inheritdoc />
        public override void OnUpdate(PlayerStateContext ctx, float dt)
        {
            if (ctx.Weapon == null || !ctx.Weapon.IsReloading)
            {
                ctx.ChangeActionState(PlayerActionStateId.Aim);
                return;
            }

            _remainingTime -= dt;
            if (_remainingTime <= 0f)
            {
                ctx.Weapon.CompleteReload();
                ctx.ChangeActionState(PlayerActionStateId.Aim);
            }
        }

        /// <inheritdoc />
        public override void OnExit(PlayerStateContext ctx)
        {
            if (ctx.Weapon != null && ctx.Weapon.IsReloading)
            {
                ctx.Weapon.CancelReload();
                ctx.AnimatorBridge.ResetReloadTrigger();
            }
        }
    }
}
