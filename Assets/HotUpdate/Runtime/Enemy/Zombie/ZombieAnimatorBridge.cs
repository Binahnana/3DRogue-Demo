using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸动画参数桥接器：集中管理 <c>ZombieAnimator.controller</c> 参数哈希与安全调用。
    /// </summary>
    public sealed class ZombieAnimatorBridge
    {
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int HitHash = Animator.StringToHash("Hit");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        private static readonly int LocomotionStateHash = Animator.StringToHash("Locomotion");

        private Animator _animator;

        /// <summary>当前绑定的 Animator 实例。</summary>
        public Animator Animator => _animator;

        private bool IsAnimatorUsable =>
            _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;

        /// <summary>
        /// 构造僵尸动画桥接器（允许传入 null 或未绑定 Controller 的 Animator，调用时安全空转）。
        /// </summary>
        public ZombieAnimatorBridge(Animator animator)
        {
            _animator = animator;
        }

        /// <summary>更新绑定的 Animator 引用。</summary>
        public void SetAnimator(Animator animator)
        {
            _animator = animator;
        }

        /// <summary>
        /// 以阻尼方式更新移动速度混合参数。
        /// </summary>
        public void SetMoveSpeed(float normalizedSpeed, float dampTime, float deltaTime)
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            float clamped = Mathf.Clamp01(normalizedSpeed);
            if (dampTime > 0f && deltaTime > 0f)
            {
                _animator.SetFloat(MoveSpeedHash, clamped, dampTime, deltaTime);
            }
            else
            {
                _animator.SetFloat(MoveSpeedHash, clamped);
            }
        }

        /// <summary>
        /// 无阻尼立即将移动速度参数归零。
        /// </summary>
        public void ResetLocomotionImmediate()
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.SetFloat(MoveSpeedHash, 0f);
        }

        /// <summary>
        /// 触发攻击动画（先 Reset 再 Set，避免同帧丢触发）。
        /// </summary>
        public void TriggerAttack()
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.ResetTrigger(AttackHash);
            _animator.SetTrigger(AttackHash);
        }

        /// <summary>
        /// 重置攻击 Trigger（退出攻击态或被打断时调用）。
        /// </summary>
        public void ResetAttackTrigger()
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.ResetTrigger(AttackHash);
        }

        /// <summary>
        /// 触发受击动画（先 Reset 再 Set）。
        /// </summary>
        public void TriggerHit()
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.ResetTrigger(HitHash);
            _animator.SetTrigger(HitHash);
        }

        /// <summary>
        /// 设置死亡布尔参数。
        /// </summary>
        public void SetDead(bool isDead)
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.SetBool(IsDeadHash, isDead);
        }

        /// <summary>
        /// 清理所有战斗与受击残留 Trigger（死亡/复活时调用）。
        /// </summary>
        public void ResetCombatTriggers()
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.ResetTrigger(AttackHash);
            _animator.ResetTrigger(HitHash);
        }

        /// <summary>
        /// 对象池复用或复活时立即将动画状态复位至 Locomotion 首帧，避免残留死亡姿态。
        /// </summary>
        public void SnapToLocomotionImmediate()
        {
            if (!IsAnimatorUsable)
            {
                return;
            }

            _animator.SetBool(IsDeadHash, false);
            _animator.SetFloat(MoveSpeedHash, 0f);
            _animator.ResetTrigger(AttackHash);
            _animator.ResetTrigger(HitHash);

            if (_animator.HasState(0, LocomotionStateHash))
            {
                _animator.Play(LocomotionStateHash, 0, 0f);
                _animator.Update(0f);
            }
        }
    }
}
