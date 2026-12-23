using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 通用伤害信息载体（值类型，避免热更堆分配；请勿作为热更泛型实参传给 AOT 泛型容器）。
    /// </summary>
    public readonly struct DamageInfo
    {
        /// <summary>伤害数值。</summary>
        public float Amount { get; }

        /// <summary>命中世界坐标。</summary>
        public Vector3 HitPoint { get; }

        /// <summary>受击/攻击方向（建议归一化）。</summary>
        public Vector3 HitDirection { get; }

        /// <summary>命中表面法线。</summary>
        public Vector3 HitNormal { get; }

        /// <summary>伤害来源对象（可为 null）。</summary>
        public GameObject Instigator { get; }

        /// <summary>
        /// 初始化伤害信息。
        /// </summary>
        public DamageInfo(
            float amount,
            Vector3 hitPoint,
            Vector3 hitDirection,
            Vector3 hitNormal,
            GameObject instigator = null)
        {
            Amount = amount;
            HitPoint = hitPoint;
            HitDirection = hitDirection;
            HitNormal = hitNormal;
            Instigator = instigator;
        }
    }

    /// <summary>
    /// 通用可受击伤害接口：供武器、近战攻击与后续技能系统统一调用。
    /// </summary>
    public interface IDamageable
    {
        /// <summary>目标当前是否存活。</summary>
        bool IsAlive { get; }

        /// <summary>
        /// 应用一次伤害。
        /// </summary>
        /// <param name="damageInfo">伤害详细信息。</param>
        /// <returns>若此次伤害实际生效（目标存活且数值合法）返回 true，否则返回 false。</returns>
        bool TakeDamage(in DamageInfo damageInfo);
    }
}
