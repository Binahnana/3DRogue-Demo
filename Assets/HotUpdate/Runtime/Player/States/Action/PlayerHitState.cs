using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家受击状态（动作通道）：播放受击动画并维持短暂动作硬直，结束时若弹匣为空则重新排期自动换弹。
    /// </summary>
    public sealed class PlayerHitState : PlayerActionStateBase
    {
        private float _remainingTime;

        /// <inheritdoc />
        public override PlayerActionStateId Id => PlayerActionStateId.Hit;

        /// <inheritdoc />
        public override void OnEnter(PlayerStateContext ctx)
        {
            ctx.AnimatorBridge.TriggerHit();
            _remainingTime = Mathf.Max(0.05f, ctx.ConsumePendingHitDuration(ctx.DefaultHitDuration));
        }

        /// <inheritdoc />
        public override void OnUpdate(PlayerStateContext ctx, float dt)
        {
            _remainingTime -= dt;
            if (_remainingTime <= 0f)
            {
                if (ctx.Weapon != null && !ctx.Weapon.HasAmmo && ctx.Weapon.CanAutoReload)
                {
                    ctx.ArmAutoReload();
                }

                ctx.ChangeActionState(PlayerActionStateId.Aim);
            }
        }
    }
}
