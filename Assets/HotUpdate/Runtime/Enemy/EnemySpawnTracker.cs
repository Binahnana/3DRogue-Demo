using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 挂载于生成敌人实例上的归属、击杀经验结算与对象池回收追踪组件。
    /// </summary>
    public sealed class EnemySpawnTracker : MonoBehaviour
    {
        private ISpawnedEnemy[] _poolReceivers;
        private bool _receiversCached;
        private bool _isBeingDestroyedByOwner;

        /// <summary>所属刷怪控制器。</summary>
        public EnemySpawner OwnerSpawner { get; private set; }

        /// <summary>对应的刷怪条目索引。</summary>
        public int EntryIndex { get; private set; }

        /// <summary>敌人逻辑标识。</summary>
        public string EnemyId { get; private set; }

        /// <summary>本次生成携带的基础经验奖励。</summary>
        public int ExperienceReward { get; private set; }

        /// <summary>本次生成携带的难度倍率。</summary>
        public float DifficultyMultiplier { get; private set; }

        /// <summary>该敌人实例当前是否处于场景活跃态。</summary>
        public bool IsActiveInWorld { get; private set; }

        /// <summary>该敌人实例最近一次离场是否因被击杀。</summary>
        public bool IsKilled { get; private set; }

        /// <summary>本次生成是否为精英单位。</summary>
        public bool IsElite { get; private set; }

        /// <summary>本次生成是否为 Boss 单位。</summary>
        public bool IsBoss { get; private set; }

        internal void Bind(EnemySpawner spawner, int entryIndex, string enemyId)
        {
            OwnerSpawner = spawner;
            EntryIndex = entryIndex;
            EnemyId = enemyId;

            if (!_receiversCached)
            {
                _poolReceivers = GetComponentsInChildren<ISpawnedEnemy>(true);
                _receiversCached = true;
            }
        }

        internal void MarkSpawned(EnemySpawnContext context)
        {
            IsActiveInWorld = true;
            IsKilled = false;
            ExperienceReward = context.ExperienceReward;
            DifficultyMultiplier = context.DifficultyMultiplier;
            IsElite = context.IsElite;
            IsBoss = context.IsBoss;

            if (_poolReceivers == null)
            {
                return;
            }

            for (int i = 0; i < _poolReceivers.Length; i++)
            {
                ISpawnedEnemy receiver = _poolReceivers[i];
                if (receiver != null)
                {
                    receiver.OnSpawnedFromPool(context);
                }
            }
        }

        internal void MarkDespawned()
        {
            IsActiveInWorld = false;

            if (_poolReceivers == null)
            {
                return;
            }

            for (int i = 0; i < _poolReceivers.Length; i++)
            {
                ISpawnedEnemy receiver = _poolReceivers[i];
                if (receiver != null)
                {
                    receiver.OnDespawnedToPool();
                }
            }
        }

        internal void MarkDestroyedByOwner()
        {
            _isBeingDestroyedByOwner = true;
        }

        /// <summary>
        /// 通知追踪器该敌人已被击杀，由所属刷怪器负责回收并结算经验（重复调用安全）。
        /// </summary>
        /// <param name="experienceOverride">可选的经验覆盖值；为空时使用生成时配置的经验奖励。</param>
        public void NotifyKilled(int? experienceOverride = null)
        {
            if (!IsActiveInWorld)
            {
                return;
            }

            IsKilled = true;
            int reward = Mathf.Max(0, experienceOverride ?? ExperienceReward);

            if (OwnerSpawner != null)
            {
                OwnerSpawner.HandleEnemyKilled(this, reward);
            }
            else
            {
                IsActiveInWorld = false;
                gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 通知追踪器该敌人需要非击杀回收回对象池。
        /// </summary>
        public void NotifyDespawned()
        {
            if (!IsActiveInWorld)
            {
                return;
            }

            if (OwnerSpawner != null)
            {
                OwnerSpawner.DespawnEnemy(this);
            }
            else
            {
                IsActiveInWorld = false;
                gameObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (!_isBeingDestroyedByOwner && IsActiveInWorld && OwnerSpawner != null)
            {
                IsActiveInWorld = false;
                OwnerSpawner.HandleEnemyDestroyedExternally(this);
            }
        }
    }
}
