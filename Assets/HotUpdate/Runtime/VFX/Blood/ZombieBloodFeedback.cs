using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸血液反馈桥接组件：监听受击与死亡事件并驱动 BloodEffectManager 生成地面/墙面血渍与死亡血泊。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ZombieController))]
    public sealed class ZombieBloodFeedback : MonoBehaviour
    {
        private ZombieController _zombie;
        private Vector3 _lastHitDirection = Vector3.forward;
        private bool _subscribed;

        private void Awake()
        {
            _zombie = GetComponent<ZombieController>();
        }

        private void OnEnable()
        {
            _lastHitDirection = Vector3.zero;

            if (_zombie == null)
            {
                _zombie = GetComponent<ZombieController>();
            }

            if (_zombie != null && !_subscribed)
            {
                _zombie.OnHitEffect += HandleHitEffect;
                _zombie.OnDied += HandleDied;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            if (_zombie != null && _subscribed)
            {
                _zombie.OnHitEffect -= HandleHitEffect;
                _zombie.OnDied -= HandleDied;
                _subscribed = false;
            }
        }

        private void HandleHitEffect(
            ZombieController zombie,
            Vector3 hitPoint,
            Vector3 hitDirection,
            Vector3 hitNormal,
            float damage,
            bool isFatal)
        {
            if (hitDirection.sqrMagnitude > 0.0001f)
            {
                _lastHitDirection = hitDirection.normalized;
            }

            BloodEffectManager manager = BloodEffectManager.Instance;
            if (manager != null)
            {
                manager.SpawnHitBlood(hitPoint, hitDirection, hitNormal, damage, isFatal, transform);
            }
        }

        private void HandleDied(ZombieController zombie)
        {
            BloodEffectManager manager = BloodEffectManager.Instance;
            if (manager != null)
            {
                manager.SpawnDeathBloodPool(transform.position, _lastHitDirection, transform);
            }
        }
    }
}
