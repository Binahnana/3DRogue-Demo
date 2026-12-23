using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 池化击杀掉落血包生成器：监听 EnemySpawner.OnEnemyKilled，按普通/精英/Boss 概率生成带磁吸的血包。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HealthPickupSpawner : MonoBehaviour
    {
        [Header("引用（支持自动绑定）")]
        [SerializeField] private EnemySpawner _enemySpawner;
        [SerializeField] private Transform _playerTransform;
        [SerializeField] private PlayerHealth _playerHealth;

        [Header("掉落概率与回复量")]
        [SerializeField, Range(0f, 1f)] private float _normalDropChance = 0.06f;
        [SerializeField, Min(1f)] private float _normalHealAmount = 15f;
        [SerializeField, Range(0f, 1f)] private float _eliteDropChance = 0.50f;
        [SerializeField, Min(1f)] private float _eliteHealAmount = 25f;
        [SerializeField, Range(0f, 1f)] private float _bossDropChance = 1.0f;
        [SerializeField, Min(1f)] private float _bossHealAmount = 40f;

        [Header("磁吸与对象池参数")]
        [SerializeField, Min(0.5f)] private float _magnetRadius = 2.4f;
        [SerializeField, Min(1f)] private float _pickupLifeTime = 20f;
        [SerializeField, Min(1)] private int _maxActivePickups = 16;

        private readonly Stack<HealthPickupItem> _pool = new Stack<HealthPickupItem>(16);
        private Transform _poolContainer;
        private Action<HealthPickupItem> _releaseAction;
        private int _activeCount;
        private bool _isSubscribed;

        private void Awake()
        {
            _releaseAction = ReturnToPool;
            EnsurePoolContainer();
        }

        private void OnDestroy()
        {
            UnsubscribeSpawner();
            if (_poolContainer != null)
            {
                Destroy(_poolContainer.gameObject);
                _poolContainer = null;
            }

            _pool.Clear();
        }

        /// <summary>
        /// 绑定刷怪器与玩家引用，并订阅击杀事件。
        /// </summary>
        public void Bind(EnemySpawner enemySpawner, Transform playerTransform, PlayerHealth playerHealth)
        {
            if (_enemySpawner != enemySpawner)
            {
                UnsubscribeSpawner();
                _enemySpawner = enemySpawner;
            }

            if (playerTransform != null) _playerTransform = playerTransform;
            if (playerHealth != null) _playerHealth = playerHealth;

            SubscribeSpawner();
        }

        private void SubscribeSpawner()
        {
            if (_enemySpawner != null && !_isSubscribed)
            {
                _enemySpawner.OnEnemyKilled -= HandleEnemyKilled;
                _enemySpawner.OnEnemyKilled += HandleEnemyKilled;
                _isSubscribed = true;
            }
        }

        private void UnsubscribeSpawner()
        {
            if (_enemySpawner != null && _isSubscribed)
            {
                _enemySpawner.OnEnemyKilled -= HandleEnemyKilled;
            }

            _isSubscribed = false;
        }

        private void HandleEnemyKilled(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition)
        {
            if (_activeCount >= _maxActivePickups)
            {
                return;
            }

            float dropChance = _normalDropChance;
            float healAmount = _normalHealAmount;

            if (enemy != null)
            {
                if (enemy.IsBoss)
                {
                    dropChance = _bossDropChance;
                    healAmount = _bossHealAmount;
                }
                else if (enemy.IsElite)
                {
                    dropChance = _eliteDropChance;
                    healAmount = _eliteHealAmount;
                }
            }

            if (UnityEngine.Random.value > dropChance)
            {
                return;
            }

            SpawnPickup(deathPosition, healAmount);
        }

        private void SpawnPickup(Vector3 worldPosition, float healAmount)
        {
            EnsurePoolContainer();
            if (_releaseAction == null)
            {
                _releaseAction = ReturnToPool;
            }

            HealthPickupItem item = _pool.Count > 0 ? _pool.Pop() : HealthPickupItem.CreateDefaultPickup(_poolContainer);
            _activeCount++;
            item.Activate(
                worldPosition,
                healAmount,
                _magnetRadius,
                _pickupLifeTime,
                _playerTransform,
                _playerHealth,
                _releaseAction);
        }

        private void ReturnToPool(HealthPickupItem item)
        {
            if (item == null)
            {
                return;
            }

            _activeCount = Mathf.Max(0, _activeCount - 1);
            if (_poolContainer != null)
            {
                item.transform.SetParent(_poolContainer, false);
            }

            _pool.Push(item);
        }

        private void EnsurePoolContainer()
        {
            if (_poolContainer != null)
            {
                return;
            }

            var go = new GameObject($"HealthPickupPool_{name}");
            _poolContainer = go.transform;
        }
    }
}
