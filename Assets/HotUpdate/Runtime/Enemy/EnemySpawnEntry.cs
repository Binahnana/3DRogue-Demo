using System;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 刷怪条目配置：支持直接绑定 Prefab 或通过 YooAsset 地址异步加载。
    /// </summary>
    [Serializable]
    public sealed class EnemySpawnEntry
    {
        [SerializeField] private string _enemyId = "Zombie";
        [SerializeField] private GameObject _prefab;
        [SerializeField] private string _yooAssetLocation = "Zombie";
        [SerializeField, Min(0f)] private float _weight = 1f;
        [SerializeField, Min(0)] private int _experienceReward = 10;
        [SerializeField, Min(0f)] private float _unlockElapsedTime = 0f;
        [SerializeField, Min(0)] private int _prewarmCount = 0;

        /// <summary>敌人逻辑标识。</summary>
        public string EnemyId => _enemyId;

        /// <summary>直接引用的敌人预制体（优先于 YooAsset 地址）。</summary>
        public GameObject Prefab => _prefab;

        /// <summary>YooAsset 资源地址（当 Prefab 未绑定时使用）。</summary>
        public string YooAssetLocation => _yooAssetLocation;

        /// <summary>抽取权重（小于等于 0 时不参与抽取）。</summary>
        public float Weight => _weight;

        /// <summary>击杀该敌人后掉落的基础经验值。</summary>
        public int ExperienceReward => _experienceReward;

        /// <summary>该敌人开始加入刷怪池的存活时间门槛（秒）。</summary>
        public float UnlockElapsedTime => _unlockElapsedTime;

        /// <summary>对象池预热数量。</summary>
        public int PrewarmCount => _prewarmCount;

        /// <summary>
        /// 无参构造函数，供 Unity 序列化使用。
        /// </summary>
        public EnemySpawnEntry()
        {
        }

        /// <summary>
        /// 便捷构造函数，供代码或测试动态构建刷怪条目。
        /// </summary>
        public EnemySpawnEntry(
            string enemyId,
            GameObject prefab,
            string yooAssetLocation = "",
            float weight = 1f,
            int experienceReward = 10,
            float unlockElapsedTime = 0f,
            int prewarmCount = 0)
        {
            _enemyId = enemyId;
            _prefab = prefab;
            _yooAssetLocation = yooAssetLocation;
            _weight = Mathf.Max(0f, weight);
            _experienceReward = Mathf.Max(0, experienceReward);
            _unlockElapsedTime = Mathf.Max(0f, unlockElapsedTime);
            _prewarmCount = Mathf.Max(0, prewarmCount);
        }
    }
}
