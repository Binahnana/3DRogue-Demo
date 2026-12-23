using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家动画参数桥接器：集中管理 <c>PlayerAnimator.controller</c> 的参数哈希与安全调用。
    /// </summary>
    public sealed class PlayerAnimatorBridge
    {
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int ShootHash = Animator.StringToHash("Shoot");
        private static readonly int ReloadHash = Animator.StringToHash("Reload");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");

        private Animator _animator;

        /// <summary>当前绑定的 Animator 实例。</summary>
        public Animator Animator => _animator;

        /// <summary>
        /// 构造动画桥接器（允许传入 null，后续调用将安全空转）。
        /// </summary>
        public PlayerAnimatorBridge(Animator animator)
        {
            _animator = animator;
        }

        /// <summary>
        /// 更新绑定的 Animator 引用。
        /// </summary>
        public void SetAnimator(Animator animator)
        {
            _animator = animator;
        }

        /// <summary>
        /// 以阻尼方式更新移动混合树参数。
        /// </summary>
        public void SetLocomotion(float moveX, float moveY, float dampTime, float deltaTime)
        {
            if (_animator == null)
            {
                return;
            }

            _animator.SetFloat(MoveXHash, moveX, dampTime, deltaTime);
            _animator.SetFloat(MoveYHash, moveY, dampTime, deltaTime);
        }

        /// <summary>
        /// 无阻尼立即将移动混合参数归零。
        /// </summary>
        public void ResetLocomotionImmediate()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.SetFloat(MoveXHash, 0f);
            _animator.SetFloat(MoveYHash, 0f);
        }

        /// <summary>
        /// 设置死亡布尔参数。
        /// </summary>
        public void SetDead(bool isDead)
        {
            if (_animator == null)
            {
                return;
            }

            _animator.SetBool(IsDeadHash, isDead);
        }

        /// <summary>
        /// 触发射击动画（先 Reset 再 Set，避免同帧或连发丢失触发）。
        /// </summary>
        public void TriggerShoot()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.ResetTrigger(ShootHash);
            _animator.SetTrigger(ShootHash);
        }

        /// <summary>
        /// 触发换弹动画（先 Reset 再 Set）。
        /// </summary>
        public void TriggerReload()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.ResetTrigger(ReloadHash);
            _animator.SetTrigger(ReloadHash);
        }

        /// <summary>
        /// 重置换弹 Trigger（换弹被打断或取消时调用）。
        /// </summary>
        public void ResetReloadTrigger()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.ResetTrigger(ReloadHash);
        }

        /// <summary>
        /// 触发受击动画（先 Reset 再 Set）。
        /// </summary>
        public void TriggerHit()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.ResetTrigger(HitHash);
            _animator.SetTrigger(HitHash);
        }

        /// <summary>
        /// 清理所有战斗与受击残留 Trigger（死亡/复活时调用）。
        /// </summary>
        public void ResetCombatTriggers()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.ResetTrigger(ShootHash);
            _animator.ResetTrigger(ReloadHash);
            _animator.ResetTrigger(HitHash);
        }
    }
}
