using System.Collections;
using System.Collections.Generic;
using Game.AoT;
using UnityEngine;
using UnityEngine.AI;
using YooAsset;

namespace Game.HotUpdate
{
    /// <summary>
    /// 持续慢速刷怪控制器：提供对象池复用、Prefab/YooAsset 双模式加载、安全防卡墙选点与肉鸽经验结算联动。
    /// </summary>
    public sealed class EnemySpawner : MonoBehaviour
    {
        /// <summary>敌人生成事件委托。</summary>
        public delegate void EnemySpawnedHandler(EnemySpawnTracker enemy);

        /// <summary>敌人击杀事件委托。</summary>
        public delegate void EnemyKilledHandler(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition);

        /// <summary>敌人非击杀回收或外部销毁事件委托。</summary>
        public delegate void EnemyDespawnedHandler(EnemySpawnTracker enemy);

        /// <summary>当敌人从对象池生成到场景时触发。</summary>
        public event EnemySpawnedHandler OnEnemySpawned;

        /// <summary>当敌人被击杀并结算经验后触发。</summary>
        public event EnemyKilledHandler OnEnemyKilled;

        /// <summary>当敌人非击杀回收或被外部销毁时触发。</summary>
        public event EnemyDespawnedHandler OnEnemyDespawned;

        [Header("目标与成长引用（留空时自动查找）")]
        [SerializeField] private Transform _playerTransform;
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private PlayerExperience _playerExperience;

        [Header("敌人配置（Prefab 优先，未绑定则走 YooAsset）")]
        [SerializeField] private List<EnemySpawnEntry> _spawnEntries = new List<EnemySpawnEntry>();

        [Header("持续慢速刷怪与肉鸽节奏")]
        [SerializeField] private bool _externalDriveOnly = false;
        [SerializeField] private bool _autoStartOnStart = true;
        [SerializeField, Min(0f)] private float _initialSpawnDelay = 1.5f;
        [SerializeField, Min(0.1f)] private float _baseSpawnInterval = 3.0f;
        [SerializeField, Min(0.1f)] private float _minSpawnInterval = 1.0f;
        [SerializeField, Min(0f)] private float _intervalDecreasePerMinute = 0.25f;
        [SerializeField, Min(0)] private int _baseMaxAliveCount = 8;
        [SerializeField, Min(0)] private int _maxAliveIncreasePerMinute = 2;
        [SerializeField, Min(0)] private int _hardMaxAliveCap = 30;
        [SerializeField, Min(0f)] private float _difficultyGrowthPerMinute = 0.15f;
        [SerializeField] private bool _pauseWhenPlayerDead = true;
        [SerializeField] private bool _grantExpOnEnemyKilled = true;
        [SerializeField] private bool _autoBootstrapGameUi = true;
        [SerializeField, Min(0.1f)] private float _retryDelayOnNoValidPoint = 0.5f;

        [Header("生成位置与防卡墙校验")]
        [SerializeField] private Transform[] _spawnPoints;
        [SerializeField, Min(0f)] private float _minDistanceFromPlayer = 7.0f;
        [SerializeField, Min(0f)] private float _maxDistanceFromPlayer = 13.0f;
        [SerializeField] private bool _clampToArenaBounds = true;
        [SerializeField] private Vector2 _arenaBoundsMin = new Vector2(-20f, -20f);
        [SerializeField] private Vector2 _arenaBoundsMax = new Vector2(20f, 20f);
        [SerializeField] private float _spawnGroundY = 0f;
        [SerializeField] private bool _useNavMeshProjection = true;
        [SerializeField, Min(0.1f)] private float _navMeshSampleRadius = 2.0f;
        [SerializeField, Min(0.05f)] private float _clearanceRadius = 0.65f;
        [SerializeField, Min(0f)] private float _clearanceCheckHeight = 0.9f;
        [SerializeField] private LayerMask _obstacleLayerMask = ~0;
        [SerializeField, Min(1)] private int _maxPositionSampleAttempts = 16;

        private static readonly float[] RingRadiusFactors = { 1.0f, 0.75f, 0.55f, 0.4f };
        private static readonly float[] RingMinDistFactors = { 0.75f, 0.6f, 0.4f, 0.25f };

        // 仅使用 int 键与引用类型，避免热更值类型作为泛型参数引发 HybridCLR AOT 补充问题。
        private readonly Dictionary<int, GameObject> _resolvedPrefabs = new Dictionary<int, GameObject>(8);
        private readonly List<AssetHandle> _loadedAssetHandles = new List<AssetHandle>(8);
        private readonly Dictionary<int, Stack<EnemySpawnTracker>> _pools = new Dictionary<int, Stack<EnemySpawnTracker>>(8);
        private readonly List<EnemySpawnTracker> _activeEnemies = new List<EnemySpawnTracker>(32);
        private readonly List<int> _candidateEntryIndices = new List<int>(8);
        private readonly List<Transform> _candidateSpawnPoints = new List<Transform>(16);
        private readonly Collider[] _overlapBuffer = new Collider[16];

        private Transform _activeContainer;
        private Transform _poolContainer;
        private Transform _boundAuxiliaryPlayer;
        private Coroutine _prepareCoroutine;
        private bool _hasNavMeshCache;
        private float _spawnTimer;
        private float _spawnRateMultiplier = 1f;

        /// <summary>是否仅由外部导演组件（如 WaveSpawner）驱动生成。</summary>
        public bool ExternalDriveOnly => _externalDriveOnly;

        /// <summary>当前绑定的玩家 Transform。</summary>
        public Transform BoundPlayerTransform => _playerTransform;

        /// <summary>当前绑定的玩家控制器。</summary>
        public PlayerController BoundPlayerController => _playerController;

        /// <summary>当前绑定的玩家经验组件。</summary>
        public PlayerExperience BoundPlayerExperience => _playerExperience;

        /// <summary>场地生成边界最小值（XZ）。</summary>
        public Vector2 ArenaBoundsMin => _arenaBoundsMin;

        /// <summary>场地生成边界最大值（XZ）。</summary>
        public Vector2 ArenaBoundsMax => _arenaBoundsMax;

        /// <summary>是否将生成点夹紧在场地边界内。</summary>
        public bool ClampToArenaBounds => _clampToArenaBounds;

        /// <summary>刷怪器是否处于启动状态。</summary>
        public bool IsRunning { get; private set; }

        /// <summary>刷怪器是否处于暂停状态。</summary>
        public bool IsPaused { get; private set; }

        /// <summary>刷怪资源是否已就绪并可生成敌人。</summary>
        public bool IsReady { get; private set; }

        /// <summary>当前场上存活敌人数量。</summary>
        public int AliveCount => _activeEnemies.Count;

        /// <summary>本局累计生成敌人数量。</summary>
        public int TotalSpawnedCount { get; private set; }

        /// <summary>本局累计击杀敌人数量。</summary>
        public int TotalKilledCount { get; private set; }

        /// <summary>本局累计有效生存时长（秒）。</summary>
        public float ElapsedSurvivalTime { get; private set; }

        /// <summary>当前活跃敌人只读列表（请勿在外部修改）。</summary>
        public IReadOnlyList<EnemySpawnTracker> ActiveEnemies => _activeEnemies;

        /// <summary>当前实际刷怪间隔（秒），随生存时长渐进缩短并受速率倍率影响。</summary>
        public float CurrentSpawnInterval
        {
            get
            {
                float minutes = ElapsedSurvivalTime / 60f;
                float interval = Mathf.Max(_minSpawnInterval, _baseSpawnInterval - _intervalDecreasePerMinute * minutes);
                return Mathf.Max(0.1f, interval / Mathf.Max(0.05f, _spawnRateMultiplier));
            }
        }

        /// <summary>当前同屏最大存活敌人数，随生存时长渐进增长。</summary>
        public int CurrentMaxAliveCount
        {
            get
            {
                int minutesInt = Mathf.FloorToInt(ElapsedSurvivalTime / 60f);
                int cap = _baseMaxAliveCount + Mathf.Max(0, _maxAliveIncreasePerMinute) * minutesInt;
                return Mathf.Clamp(cap, 0, Mathf.Max(0, _hardMaxAliveCap));
            }
        }

        /// <summary>当前难度倍率，随生存时长线性提升。</summary>
        public float CurrentDifficultyMultiplier => 1f + Mathf.Max(0f, _difficultyGrowthPerMinute) * (ElapsedSurvivalTime / 60f);

        private void Start()
        {
            if (_autoStartOnStart && !IsRunning && _prepareCoroutine == null)
            {
                ResolveTargetReferencesIfNeeded();
                StartSpawning();
            }
        }

        private void Update()
        {
            if (_externalDriveOnly)
            {
                return;
            }

            if (!IsRunning || !IsReady || IsPaused)
            {
                return;
            }

            if (_playerTransform == null)
            {
                ResolveTargetReferencesIfNeeded();
            }

            if (_pauseWhenPlayerDead && _playerController != null && _playerController.IsDead)
            {
                return;
            }

            float dt = Time.deltaTime;
            ElapsedSurvivalTime += dt;

            if (_spawnTimer > 0f)
            {
                _spawnTimer -= dt;
            }

            if (AliveCount >= CurrentMaxAliveCount)
            {
                return;
            }

            if (_spawnTimer <= 0f)
            {
                if (TrySpawnOneInternal() != null)
                {
                    _spawnTimer = CurrentSpawnInterval;
                }
                else
                {
                    _spawnTimer = Mathf.Max(0.1f, _retryDelayOnNoValidPoint);
                }
            }
        }

        private void OnDestroy()
        {
            StopPrepareCoroutineIfNeeded();
            DestroyAllManagedInstances();
            ReleaseLoadedAssetHandles();
            _resolvedPrefabs.Clear();
            _boundAuxiliaryPlayer = null;
            IsRunning = false;
            IsPaused = false;
            IsReady = false;
        }

        /// <summary>
        /// 绑定目标玩家及其控制/经验组件，未显式传入的组件会在同对象上自动补全。
        /// </summary>
        public void BindTarget(Transform playerTransform, PlayerController playerController = null, PlayerExperience playerExperience = null)
        {
            _playerTransform = playerTransform;
            _playerController = playerController;
            _playerExperience = playerExperience;

            if (_playerTransform != null)
            {
                if (_playerController == null)
                {
                    _playerController = _playerTransform.GetComponent<PlayerController>();
                }

                if (_playerExperience == null)
                {
                    _playerExperience = _playerTransform.GetComponent<PlayerExperience>();
                }
            }
        }

        /// <summary>
        /// 通过代码或测试动态替换刷怪条目，并清理旧的解析缓存与对象池。
        /// </summary>
        public void SetSpawnEntries(IReadOnlyList<EnemySpawnEntry> entries)
        {
            StopPrepareCoroutineIfNeeded();
            DestroyAllManagedInstances();
            ReleaseLoadedAssetHandles();
            _resolvedPrefabs.Clear();
            _boundAuxiliaryPlayer = null;
            IsRunning = false;
            IsPaused = false;
            IsReady = false;

            _spawnEntries.Clear();
            if (entries == null)
            {
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i] != null)
                {
                    _spawnEntries.Add(entries[i]);
                }
            }
        }

        /// <summary>
        /// 启动持续刷怪（幂等安全；所有条目直绑 Prefab 时同步就绪，含 YooAsset 条目时异步加载）。
        /// </summary>
        public void StartSpawning()
        {
            if (IsRunning || _prepareCoroutine != null)
            {
                return;
            }

            if (_spawnEntries == null || _spawnEntries.Count == 0)
            {
                Debug.LogWarning("[EnemySpawner] 未配置任何刷怪条目，无法启动刷怪。", this);
                return;
            }

            EnsureContainers();
            _hasNavMeshCache = DetectNavMeshAvailable();

            IsRunning = true;
            IsPaused = false;

            if (TryResolveDirectPrefabsAndCheckReady())
            {
                FinishPreparation();
            }
            else
            {
                _prepareCoroutine = StartCoroutine(PrepareAssetsRoutine());
            }
        }

        /// <summary>
        /// 停止刷怪，可选是否同时回收当前场上所有活跃敌人。
        /// </summary>
        public void StopSpawning(bool despawnAllActive = false)
        {
            StopPrepareCoroutineIfNeeded();
            IsRunning = false;
            IsPaused = false;

            if (despawnAllActive)
            {
                DespawnAllActiveEnemies();
            }
        }

        /// <summary>
        /// 设置是否在直开场景时自动兜底创建/绑定局内 UI 与升级流程（默认 true，供隔离单元测试关闭）。
        /// </summary>
        public void SetAutoBootstrapGameUi(bool enabled)
        {
            _autoBootstrapGameUi = enabled;
        }

        /// <summary>
        /// 设置是否仅由外部导演组件（如 WaveSpawner）驱动生成。
        /// </summary>
        public void SetExternalDriveOnly(bool externalDriveOnly)
        {
            _externalDriveOnly = externalDriveOnly;
        }

        /// <summary>
        /// 暂停或恢复刷怪计时（例如打开肉鸽三选一面板时）。
        /// </summary>
        public void SetSpawningPaused(bool paused)
        {
            IsPaused = paused;
        }

        /// <summary>
        /// 设置刷怪速率倍率（大于 1 加快刷怪，下限 0.05）。
        /// </summary>
        public void SetSpawnRateMultiplier(float multiplier)
        {
            _spawnRateMultiplier = Mathf.Max(0.05f, multiplier);
        }

        /// <summary>
        /// 重置本局刷怪统计、计时器与速率倍率，可选是否回收全部活跃敌人。
        /// </summary>
        public void ResetSessionStats(bool despawnAllActive = true)
        {
            if (despawnAllActive)
            {
                DespawnAllActiveEnemies();
            }

            ElapsedSurvivalTime = 0f;
            TotalSpawnedCount = 0;
            TotalKilledCount = 0;
            _spawnRateMultiplier = 1f;
            _spawnTimer = Mathf.Max(0f, _initialSpawnDelay);
        }

        /// <summary>
        /// 立即尝试生成一只敌人（若尚未就绪则先尝试同步解析直绑 Prefab）。
        /// </summary>
        /// <returns>成功返回生成敌人的追踪组件，失败返回 null。</returns>
        public EnemySpawnTracker SpawnOneNow()
        {
            EnsureContainers();
            ResolveTargetReferencesIfNeeded();

            if (!IsReady)
            {
                _hasNavMeshCache = DetectNavMeshAvailable();
                TryResolveDirectPrefabsAndCheckReady();
                if (_resolvedPrefabs.Count > 0)
                {
                    PrewarmPools();
                    IsReady = true;
                }
            }

            if (_resolvedPrefabs.Count == 0)
            {
                return null;
            }

            return TrySpawnOneInternal();
        }

        /// <summary>
        /// 查找已就绪（已在对象池/预制体字典解析完成）的条目索引（不区分大小写），未找到返回 -1。
        /// </summary>
        public int FindEntryIndex(string enemyId)
        {
            int readyIdx = FindReadyEntryIndex(enemyId);
            if (readyIdx >= 0)
            {
                return readyIdx;
            }

            return IsReady ? -1 : FindConfiguredEntryIndex(enemyId);
        }

        /// <summary>
        /// 查找配置表中存在有效 Prefab 或 YooAsset 地址的条目索引（不区分大小写），未找到返回 -1。
        /// </summary>
        public int FindConfiguredEntryIndex(string enemyId)
        {
            if (string.IsNullOrEmpty(enemyId) || _spawnEntries == null)
            {
                return -1;
            }

            for (int i = 0; i < _spawnEntries.Count; i++)
            {
                EnemySpawnEntry entry = _spawnEntries[i];
                if (entry == null)
                {
                    continue;
                }

                bool hasAsset = entry.Prefab != null || !string.IsNullOrEmpty(entry.YooAssetLocation);
                if (hasAsset && string.Equals(entry.EnemyId, enemyId, System.StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 检查指定 enemyId 的条目是否已加载就绪并可用于 SpawnById。
        /// </summary>
        public bool HasReadyEntry(string enemyId)
        {
            return FindReadyEntryIndex(enemyId) >= 0;
        }

        /// <summary>
        /// 检查配置表或已解析缓存中是否存在指定 enemyId 的有效条目。
        /// </summary>
        public bool HasEntry(string enemyId)
        {
            return HasReadyEntry(enemyId) || FindConfiguredEntryIndex(enemyId) >= 0;
        }

        /// <summary>
        /// 围绕目标在指定首选半径的圆环上采样安全生成点；紧贴边界失败时自动收缩半径重试，最后回退常规采样。
        /// </summary>
        public bool TryFindRingSpawnPosition(float preferredRadius, out Vector3 spawnPos, float radiusJitter = 1.5f)
        {
            Vector3 refPos = GetReferencePosition();
            float minDist = Mathf.Max(0f, _minDistanceFromPlayer);
            float baseTargetRadius = Mathf.Max(0.5f, preferredRadius);
            float jitter = Mathf.Max(0f, radiusJitter);

            float minX = Mathf.Min(_arenaBoundsMin.x, _arenaBoundsMax.x);
            float maxX = Mathf.Max(_arenaBoundsMin.x, _arenaBoundsMax.x);
            float minZ = Mathf.Min(_arenaBoundsMin.y, _arenaBoundsMax.y);
            float maxZ = Mathf.Max(_arenaBoundsMin.y, _arenaBoundsMax.y);

            int attempts = Mathf.Max(12, _maxPositionSampleAttempts);
            float angleStep = (Mathf.PI * 2f) / attempts;

            for (int tier = 0; tier < RingRadiusFactors.Length; tier++)
            {
                float tierRadius = baseTargetRadius * RingRadiusFactors[tier];
                float tierMinDist = minDist * RingMinDistFactors[tier];
                float tierMinDistSq = tierMinDist * tierMinDist;
                float angleOffset = Random.Range(0f, Mathf.PI * 2f);

                for (int i = 0; i < attempts; i++)
                {
                    float angle = angleOffset + i * angleStep + Random.Range(-angleStep * 0.25f, angleStep * 0.25f);
                    float sampledRadius = tierRadius + Random.Range(-jitter, jitter);
                    sampledRadius = Mathf.Max(tierMinDist, sampledRadius);

                    Vector3 candidate = new Vector3(
                        refPos.x + Mathf.Cos(angle) * sampledRadius,
                        _spawnGroundY,
                        refPos.z + Mathf.Sin(angle) * sampledRadius);

                    if (_clampToArenaBounds)
                    {
                        candidate.x = Mathf.Clamp(candidate.x, minX, maxX);
                        candidate.z = Mathf.Clamp(candidate.z, minZ, maxZ);
                    }

                    if (HorizontalDistanceSq(candidate, refPos) < tierMinDistSq)
                    {
                        continue;
                    }

                    if (TryFinalizeSpawnPoint(candidate, out spawnPos))
                    {
                        if (_clampToArenaBounds &&
                            (spawnPos.x < minX || spawnPos.x > maxX || spawnPos.z < minZ || spawnPos.z > maxZ))
                        {
                            continue;
                        }

                        return true;
                    }
                }
            }

            return TryFindSpawnPosition(out spawnPos);
        }

        /// <summary>
        /// 围绕目标在指定定向扇区内采样安全生成点；若贴边或被障碍挡死导致全阶梯无解，则自动回退到全向环形采样。
        /// </summary>
        public bool TryFindDirectionalRingSpawnPosition(
            float preferredRadius,
            Vector3 preferredDirectionXZ,
            float halfArcDegrees,
            out Vector3 spawnPos,
            float radiusJitter = 1.5f)
        {
            Vector3 dir = new Vector3(preferredDirectionXZ.x, 0f, preferredDirectionXZ.z);
            if (dir.sqrMagnitude < 0.0001f)
            {
                return TryFindRingSpawnPosition(preferredRadius, out spawnPos, radiusJitter);
            }

            Vector3 refPos = GetReferencePosition();
            float minDist = Mathf.Max(0f, _minDistanceFromPlayer);
            float baseTargetRadius = Mathf.Max(0.5f, preferredRadius);
            float jitter = Mathf.Max(0f, radiusJitter);

            float minX = Mathf.Min(_arenaBoundsMin.x, _arenaBoundsMax.x);
            float maxX = Mathf.Max(_arenaBoundsMin.x, _arenaBoundsMax.x);
            float minZ = Mathf.Min(_arenaBoundsMin.y, _arenaBoundsMax.y);
            float maxZ = Mathf.Max(_arenaBoundsMin.y, _arenaBoundsMax.y);

            float baseAngle = Mathf.Atan2(dir.z, dir.x);
            float halfArcRad = Mathf.Clamp(halfArcDegrees, 5f, 180f) * Mathf.Deg2Rad;
            float fullArcRad = halfArcRad * 2f;

            int attempts = Mathf.Max(10, _maxPositionSampleAttempts);
            float arcStep = attempts > 1 ? fullArcRad / attempts : 0f;

            for (int tier = 0; tier < RingRadiusFactors.Length; tier++)
            {
                float tierRadius = baseTargetRadius * RingRadiusFactors[tier];
                float tierMinDist = minDist * RingMinDistFactors[tier];
                float tierMinDistSq = tierMinDist * tierMinDist;
                float angleOffset = Random.Range(0f, fullArcRad);

                for (int i = 0; i < attempts; i++)
                {
                    float localArc = Mathf.Repeat(angleOffset + i * arcStep, fullArcRad) - halfArcRad;
                    float angle = baseAngle + localArc;
                    float sampledRadius = tierRadius + Random.Range(-jitter, jitter);
                    sampledRadius = Mathf.Max(tierMinDist, sampledRadius);

                    Vector3 candidate = new Vector3(
                        refPos.x + Mathf.Cos(angle) * sampledRadius,
                        _spawnGroundY,
                        refPos.z + Mathf.Sin(angle) * sampledRadius);

                    if (_clampToArenaBounds)
                    {
                        candidate.x = Mathf.Clamp(candidate.x, minX, maxX);
                        candidate.z = Mathf.Clamp(candidate.z, minZ, maxZ);
                    }

                    if (HorizontalDistanceSq(candidate, refPos) < tierMinDistSq)
                    {
                        continue;
                    }

                    if (TryFinalizeSpawnPoint(candidate, out spawnPos))
                    {
                        if (_clampToArenaBounds &&
                            (spawnPos.x < minX || spawnPos.x > maxX || spawnPos.z < minZ || spawnPos.z > maxZ))
                        {
                            continue;
                        }

                        return true;
                    }
                }
            }

            return TryFindRingSpawnPosition(preferredRadius, out spawnPos, radiusJitter);
        }

        /// <summary>
        /// 按敌人 ID 在安全环形半径内精确生成一只敌人并注入波次倍率与标签。
        /// </summary>
        public EnemySpawnTracker SpawnById(
            string enemyId,
            float preferredRadius,
            float hpMultiplier = 1f,
            float speedMultiplier = 1f,
            int? experienceRewardOverride = null,
            bool isElite = false,
            bool isBoss = false,
            float scaleMultiplier = 1f,
            float elapsedSurvivalTimeOverride = -1f,
            Vector3? preferredSpawnDirection = null,
            float preferredDirectionHalfArcDegrees = 55f)
        {
            EnsureContainers();
            ResolveTargetReferencesIfNeeded();

            if (!IsReady)
            {
                _hasNavMeshCache = DetectNavMeshAvailable();
                TryResolveDirectPrefabsAndCheckReady();
                if (_resolvedPrefabs.Count > 0)
                {
                    PrewarmPools();
                    IsReady = true;
                }
            }

            if (_resolvedPrefabs.Count == 0)
            {
                return null;
            }

            int entryIndex = FindReadyEntryIndex(enemyId);
            if (entryIndex < 0)
            {
                return null;
            }

            Vector3 spawnPos;
            bool foundPoint;
            if (preferredSpawnDirection.HasValue)
            {
                Vector3 dir = preferredSpawnDirection.Value;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    foundPoint = TryFindDirectionalRingSpawnPosition(
                        preferredRadius,
                        dir,
                        preferredDirectionHalfArcDegrees,
                        out spawnPos);
                }
                else
                {
                    foundPoint = TryFindRingSpawnPosition(preferredRadius, out spawnPos);
                }
            }
            else
            {
                foundPoint = TryFindRingSpawnPosition(preferredRadius, out spawnPos);
            }

            if (!foundPoint)
            {
                return null;
            }

            EnemySpawnEntry entry = _spawnEntries[entryIndex];
            EnemySpawnTracker tracker = RentFromPool(entryIndex, entry);
            if (tracker == null)
            {
                return null;
            }

            Vector3 refPos = GetReferencePosition();
            Vector3 toTarget = refPos - spawnPos;
            toTarget.y = 0f;
            Quaternion spawnRot = toTarget.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(toTarget.normalized, Vector3.up)
                : Quaternion.identity;

            tracker.transform.SetParent(_activeContainer, false);
            tracker.transform.SetPositionAndRotation(spawnPos, spawnRot);
            tracker.gameObject.SetActive(true);

            int baseExpReward = experienceRewardOverride.HasValue
                ? Mathf.Max(0, experienceRewardOverride.Value)
                : entry.ExperienceReward;
            // 后期敌人血量提升时，按平方根曲线同步放大击杀经验收益，保证成长节奏跟得上血量膨胀。
            float expHpScale = hpMultiplier > 1f ? Mathf.Sqrt(hpMultiplier) : 1f;
            int expReward = baseExpReward > 0
                ? Mathf.Max(baseExpReward, Mathf.RoundToInt(baseExpReward * expHpScale))
                : 0;
            float effectiveElapsed = elapsedSurvivalTimeOverride >= 0f
                ? elapsedSurvivalTimeOverride
                : ElapsedSurvivalTime;

            var context = new EnemySpawnContext(
                this,
                tracker,
                _playerTransform,
                _playerController,
                entry.EnemyId,
                expReward,
                hpMultiplier,
                effectiveElapsed,
                hpMultiplier,
                speedMultiplier,
                isElite,
                isBoss,
                scaleMultiplier);

            _activeEnemies.Add(tracker);
            TotalSpawnedCount++;
            tracker.MarkSpawned(context);
            OnEnemySpawned?.Invoke(tracker);

            return tracker;
        }

        private int FindReadyEntryIndex(string enemyId)
        {
            if (string.IsNullOrEmpty(enemyId) || _spawnEntries == null)
            {
                return -1;
            }

            for (int i = 0; i < _spawnEntries.Count; i++)
            {
                if (!_resolvedPrefabs.ContainsKey(i))
                {
                    continue;
                }

                EnemySpawnEntry entry = _spawnEntries[i];
                if (entry != null && string.Equals(entry.EnemyId, enemyId, System.StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// 非击杀回收指定敌人至对象池，并广播 OnEnemyDespawned 事件。
        /// </summary>
        public void DespawnEnemy(EnemySpawnTracker tracker)
        {
            DespawnEnemyInternal(tracker, fireDespawnEvent: true);
        }

        /// <summary>
        /// 回收当前场上除指定追踪器外的全部活跃敌人至对象池（例如关底 Boss 击杀时清场小怪，保留 Boss 尸体完成死亡动画）。
        /// </summary>
        public void DespawnAllActiveEnemiesExcept(EnemySpawnTracker excludedTracker)
        {
            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                EnemySpawnTracker tracker = _activeEnemies[i];
                if (tracker == null)
                {
                    _activeEnemies.RemoveAt(i);
                    continue;
                }

                if (tracker == excludedTracker)
                {
                    continue;
                }

                DespawnEnemyInternal(tracker, fireDespawnEvent: true);
            }
        }

        /// <summary>
        /// 回收当前场上所有活跃敌人至对象池。
        /// </summary>
        public void DespawnAllActiveEnemies()
        {
            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                EnemySpawnTracker tracker = _activeEnemies[i];
                if (tracker != null)
                {
                    DespawnEnemyInternal(tracker, fireDespawnEvent: true);
                }
                else
                {
                    _activeEnemies.RemoveAt(i);
                }
            }
        }

        internal void HandleEnemyKilled(EnemySpawnTracker tracker, int experienceReward)
        {
            if (tracker == null || !tracker.IsActiveInWorld)
            {
                return;
            }

            Vector3 deathPos = tracker.transform.position;
            TotalKilledCount++;

            // 先回收回池，确保 OnEnemyKilled 订阅者读取的 AliveCount 已扣减。
            DespawnEnemyInternal(tracker, fireDespawnEvent: false);

            if (_grantExpOnEnemyKilled && experienceReward > 0)
            {
                if (_playerExperience == null)
                {
                    ResolveTargetReferencesIfNeeded();
                }

                if (_playerExperience != null)
                {
                    _playerExperience.AddExperience(experienceReward);
                }
            }

            OnEnemyKilled?.Invoke(tracker, experienceReward, deathPos);
        }

        internal void HandleEnemyDestroyedExternally(EnemySpawnTracker tracker)
        {
            if (tracker == null)
            {
                return;
            }

            _activeEnemies.Remove(tracker);
            OnEnemyDespawned?.Invoke(tracker);
        }

        private void DespawnEnemyInternal(EnemySpawnTracker tracker, bool fireDespawnEvent)
        {
            if (tracker == null || tracker.OwnerSpawner != this)
            {
                return;
            }

            bool removedFromActive = _activeEnemies.Remove(tracker);
            if (!removedFromActive && !tracker.IsActiveInWorld)
            {
                return;
            }

            if (tracker.IsActiveInWorld)
            {
                tracker.MarkDespawned();
            }

            EnsureContainers();
            tracker.gameObject.SetActive(false);
            tracker.transform.SetParent(_poolContainer, false);

            if (!_pools.TryGetValue(tracker.EntryIndex, out Stack<EnemySpawnTracker> stack))
            {
                stack = new Stack<EnemySpawnTracker>(8);
                _pools.Add(tracker.EntryIndex, stack);
            }

            stack.Push(tracker);

            if (fireDespawnEvent)
            {
                OnEnemyDespawned?.Invoke(tracker);
            }
        }

        private bool TryResolveDirectPrefabsAndCheckReady()
        {
            bool needsAsyncLoad = false;

            for (int i = 0; i < _spawnEntries.Count; i++)
            {
                if (_resolvedPrefabs.ContainsKey(i))
                {
                    continue;
                }

                EnemySpawnEntry entry = _spawnEntries[i];
                if (entry == null)
                {
                    continue;
                }

                if (entry.Prefab != null)
                {
                    _resolvedPrefabs[i] = entry.Prefab;
                }
                else if (!string.IsNullOrEmpty(entry.YooAssetLocation))
                {
                    needsAsyncLoad = true;
                }
            }

            return !needsAsyncLoad;
        }

        private IEnumerator PrepareAssetsRoutine()
        {
            for (int i = 0; i < _spawnEntries.Count; i++)
            {
                if (_resolvedPrefabs.ContainsKey(i))
                {
                    continue;
                }

                EnemySpawnEntry entry = _spawnEntries[i];
                if (entry == null)
                {
                    continue;
                }

                if (entry.Prefab != null)
                {
                    _resolvedPrefabs[i] = entry.Prefab;
                    continue;
                }

                string location = entry.YooAssetLocation;
                if (string.IsNullOrEmpty(location))
                {
                    continue;
                }

                if (ResourceCenter.MainPackage == null || !ResourceCenter.IsLocationValid(location))
                {
                    Debug.LogWarning($"[EnemySpawner] 跳过无效或未就绪的 YooAsset 敌人地址: {location} (EntryIndex={i})", this);
                    continue;
                }

                AssetHandle handle = ResourceCenter.LoadAssetAsync<GameObject>(location);
                _loadedAssetHandles.Add(handle);
                yield return handle;

                if (handle != null && handle.IsValid && handle.Status == EOperationStatus.Succeeded)
                {
                    GameObject prefab = handle.GetAssetObject<GameObject>();
                    if (prefab != null)
                    {
                        _resolvedPrefabs[i] = prefab;
                    }
                    else
                    {
                        Debug.LogWarning($"[EnemySpawner] YooAsset 加载的敌人预制体为空: {location}", this);
                    }
                }
                else
                {
                    string error = (handle != null && handle.IsValid) ? handle.Error : "句柄已失效";
                    Debug.LogWarning($"[EnemySpawner] 加载敌人预制体 {location} 失败: {error}", this);
                }
            }

            _prepareCoroutine = null;
            FinishPreparation();
        }

        private void FinishPreparation()
        {
            if (_resolvedPrefabs.Count == 0)
            {
                Debug.LogWarning("[EnemySpawner] 没有可用的敌人预制体，刷怪器已停止。", this);
                IsRunning = false;
                IsReady = false;
                return;
            }

            PrewarmPools();
            _spawnTimer = Mathf.Max(0f, _initialSpawnDelay);
            IsReady = true;
        }

        private void PrewarmPools()
        {
            EnsureContainers();

            for (int i = 0; i < _spawnEntries.Count; i++)
            {
                EnemySpawnEntry entry = _spawnEntries[i];
                if (entry == null || entry.PrewarmCount <= 0 || !_resolvedPrefabs.ContainsKey(i))
                {
                    continue;
                }

                if (!_pools.TryGetValue(i, out Stack<EnemySpawnTracker> stack))
                {
                    stack = new Stack<EnemySpawnTracker>(entry.PrewarmCount);
                    _pools.Add(i, stack);
                }

                int needed = entry.PrewarmCount - stack.Count;
                for (int j = 0; j < needed; j++)
                {
                    EnemySpawnTracker tracker = CreatePooledInstance(i, entry);
                    if (tracker != null)
                    {
                        stack.Push(tracker);
                    }
                }
            }
        }

        private EnemySpawnTracker CreatePooledInstance(int entryIndex, EnemySpawnEntry entry)
        {
            if (!_resolvedPrefabs.TryGetValue(entryIndex, out GameObject prefab) || prefab == null)
            {
                return null;
            }

            // _poolContainer 本身保持失活，实例化到其下可避免预热阶段触发多余 Awake/OnEnable。
            GameObject instance = Instantiate(prefab, _poolContainer, false);
            instance.name = string.IsNullOrEmpty(entry.EnemyId) ? prefab.name : entry.EnemyId;
            instance.SetActive(false);

            EnemySpawnTracker tracker = instance.GetComponent<EnemySpawnTracker>();
            if (tracker == null)
            {
                tracker = instance.AddComponent<EnemySpawnTracker>();
            }

            tracker.Bind(this, entryIndex, entry.EnemyId);
            return tracker;
        }

        private EnemySpawnTracker TrySpawnOneInternal()
        {
            if (!TrySelectEntryIndex(out int entryIndex))
            {
                return null;
            }

            if (!TryFindSpawnPosition(out Vector3 spawnPos))
            {
                return null;
            }

            EnemySpawnEntry entry = _spawnEntries[entryIndex];
            EnemySpawnTracker tracker = RentFromPool(entryIndex, entry);
            if (tracker == null)
            {
                return null;
            }

            Vector3 refPos = GetReferencePosition();
            Vector3 toTarget = refPos - spawnPos;
            toTarget.y = 0f;
            Quaternion spawnRot = toTarget.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(toTarget.normalized, Vector3.up)
                : Quaternion.identity;

            tracker.transform.SetParent(_activeContainer, false);
            tracker.transform.SetPositionAndRotation(spawnPos, spawnRot);
            tracker.gameObject.SetActive(true);

            var context = new EnemySpawnContext(
                this,
                tracker,
                _playerTransform,
                _playerController,
                entry.EnemyId,
                entry.ExperienceReward,
                CurrentDifficultyMultiplier,
                ElapsedSurvivalTime);

            _activeEnemies.Add(tracker);
            TotalSpawnedCount++;
            tracker.MarkSpawned(context);
            OnEnemySpawned?.Invoke(tracker);

            return tracker;
        }

        private EnemySpawnTracker RentFromPool(int entryIndex, EnemySpawnEntry entry)
        {
            if (_pools.TryGetValue(entryIndex, out Stack<EnemySpawnTracker> stack))
            {
                while (stack.Count > 0)
                {
                    EnemySpawnTracker candidate = stack.Pop();
                    if (candidate != null)
                    {
                        return candidate;
                    }
                }
            }

            return CreatePooledInstance(entryIndex, entry);
        }

        private bool TrySelectEntryIndex(out int entryIndex)
        {
            _candidateEntryIndices.Clear();
            float totalWeight = 0f;

            for (int i = 0; i < _spawnEntries.Count; i++)
            {
                EnemySpawnEntry entry = _spawnEntries[i];
                if (entry == null || entry.Weight <= 0f || !_resolvedPrefabs.ContainsKey(i))
                {
                    continue;
                }

                if (ElapsedSurvivalTime < entry.UnlockElapsedTime)
                {
                    continue;
                }

                _candidateEntryIndices.Add(i);
                totalWeight += entry.Weight;
            }

            if (_candidateEntryIndices.Count == 0 || totalWeight <= 0f)
            {
                entryIndex = -1;
                return false;
            }

            float roll = Random.Range(0f, totalWeight);
            float cumulative = 0f;

            for (int i = 0; i < _candidateEntryIndices.Count; i++)
            {
                int candidateIdx = _candidateEntryIndices[i];
                cumulative += _spawnEntries[candidateIdx].Weight;
                if (roll <= cumulative)
                {
                    entryIndex = candidateIdx;
                    return true;
                }
            }

            entryIndex = _candidateEntryIndices[_candidateEntryIndices.Count - 1];
            return true;
        }

        private bool TryFindSpawnPosition(out Vector3 spawnPos)
        {
            Vector3 refPos = GetReferencePosition();
            float minDist = Mathf.Max(0f, _minDistanceFromPlayer);
            float minDistSq = minDist * minDist;

            // 1. 优先尝试配置的固定刷怪点。
            if (_spawnPoints != null && _spawnPoints.Length > 0)
            {
                _candidateSpawnPoints.Clear();
                for (int i = 0; i < _spawnPoints.Length; i++)
                {
                    Transform pt = _spawnPoints[i];
                    if (pt == null)
                    {
                        continue;
                    }

                    if (HorizontalDistanceSq(pt.position, refPos) >= minDistSq)
                    {
                        _candidateSpawnPoints.Add(pt);
                    }
                }

                if (_candidateSpawnPoints.Count > 0)
                {
                    int startOffset = Random.Range(0, _candidateSpawnPoints.Count);
                    for (int i = 0; i < _candidateSpawnPoints.Count; i++)
                    {
                        Transform pt = _candidateSpawnPoints[(startOffset + i) % _candidateSpawnPoints.Count];
                        if (TryFinalizeSpawnPoint(pt.position, out spawnPos))
                        {
                            return true;
                        }
                    }
                }

                // 若固定刷怪点全部过近，则按距离最远优先做一次兜底尝试。
                _candidateSpawnPoints.Clear();
                for (int i = 0; i < _spawnPoints.Length; i++)
                {
                    Transform pt = _spawnPoints[i];
                    if (pt != null && HorizontalDistanceSq(pt.position, refPos) < minDistSq)
                    {
                        _candidateSpawnPoints.Add(pt);
                    }
                }

                while (_candidateSpawnPoints.Count > 0)
                {
                    int farthestIdx = 0;
                    float farthestDistSq = HorizontalDistanceSq(_candidateSpawnPoints[0].position, refPos);

                    for (int i = 1; i < _candidateSpawnPoints.Count; i++)
                    {
                        float dSq = HorizontalDistanceSq(_candidateSpawnPoints[i].position, refPos);
                        if (dSq > farthestDistSq)
                        {
                            farthestDistSq = dSq;
                            farthestIdx = i;
                        }
                    }

                    Transform pt = _candidateSpawnPoints[farthestIdx];
                    _candidateSpawnPoints.RemoveAt(farthestIdx);

                    if (TryFinalizeSpawnPoint(pt.position, out spawnPos))
                    {
                        return true;
                    }
                }
            }

            // 2. 回退到围绕目标的面积均匀环形随机采样。
            float maxDist = Mathf.Max(minDist, _maxDistanceFromPlayer);
            float minRSq = minDist * minDist;
            float maxRSq = maxDist * maxDist;
            float clampedMinDistSq = (minDist * 0.75f) * (minDist * 0.75f);

            float minX = Mathf.Min(_arenaBoundsMin.x, _arenaBoundsMax.x);
            float maxX = Mathf.Max(_arenaBoundsMin.x, _arenaBoundsMax.x);
            float minZ = Mathf.Min(_arenaBoundsMin.y, _arenaBoundsMax.y);
            float maxZ = Mathf.Max(_arenaBoundsMin.y, _arenaBoundsMax.y);

            int attempts = Mathf.Max(1, _maxPositionSampleAttempts);
            for (int i = 0; i < attempts; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Mathf.Sqrt(Random.Range(minRSq, maxRSq));
                Vector3 candidate = new Vector3(
                    refPos.x + Mathf.Cos(angle) * radius,
                    _spawnGroundY,
                    refPos.z + Mathf.Sin(angle) * radius);

                if (_clampToArenaBounds)
                {
                    candidate.x = Mathf.Clamp(candidate.x, minX, maxX);
                    candidate.z = Mathf.Clamp(candidate.z, minZ, maxZ);

                    if (HorizontalDistanceSq(candidate, refPos) < clampedMinDistSq)
                    {
                        continue;
                    }
                }

                if (TryFinalizeSpawnPoint(candidate, out spawnPos))
                {
                    return true;
                }
            }

            spawnPos = Vector3.zero;
            return false;
        }

        private bool TryFinalizeSpawnPoint(Vector3 rawPos, out Vector3 finalPos)
        {
            finalPos = rawPos;

            if (_useNavMeshProjection && _hasNavMeshCache)
            {
                if (!NavMesh.SamplePosition(finalPos, out NavMeshHit hit, Mathf.Max(0.1f, _navMeshSampleRadius), NavMesh.AllAreas))
                {
                    return false;
                }

                finalPos = hit.position;
            }

            return IsPositionClear(finalPos);
        }

        private bool IsPositionClear(Vector3 candidate)
        {
            float clearanceRadius = Mathf.Max(0.05f, _clearanceRadius);
            float minEnemyDist = clearanceRadius * 1.5f;
            float minEnemyDistSq = minEnemyDist * minEnemyDist;
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                EnemySpawnTracker active = _activeEnemies[i];
                if (active != null && HorizontalDistanceSq(active.transform.position, candidate) < minEnemyDistSq)
                {
                    return false;
                }
            }

            Vector3 checkCenter = candidate + Vector3.up * _clearanceCheckHeight;
            int hitCount = Physics.OverlapSphereNonAlloc(
                checkCenter,
                clearanceRadius,
                _overlapBuffer,
                _obstacleLayerMask,
                QueryTriggerInteraction.Ignore);

            float groundToleranceY = candidate.y + 0.15f;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                // 忽略贴近地面/地板的碰撞体，防止误判为障碍物。
                if (col.bounds.max.y <= groundToleranceY)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        private bool DetectNavMeshAvailable()
        {
            return NavMesh.SamplePosition(GetReferencePosition(), out _, 200f, NavMesh.AllAreas);
        }

        private Vector3 GetReferencePosition()
        {
            return _playerTransform != null ? _playerTransform.position : transform.position;
        }

        private void ResolveTargetReferencesIfNeeded()
        {
            if (_playerController == null)
            {
                if (_playerTransform != null)
                {
                    _playerController = _playerTransform.GetComponent<PlayerController>();
                }
                else
                {
                    _playerController = FindFirstObjectByType<PlayerController>();
                }
            }

            if (_playerTransform == null && _playerController != null)
            {
                _playerTransform = _playerController.transform;
            }

            if (_playerExperience == null && _playerTransform != null)
            {
                _playerExperience = _playerTransform.GetComponent<PlayerExperience>();
                if (_playerExperience == null && _grantExpOnEnemyKilled)
                {
                    _playerExperience = _playerTransform.gameObject.AddComponent<PlayerExperience>();
                }
            }

            if (_autoBootstrapGameUi && _playerExperience != null && _playerTransform != null && _boundAuxiliaryPlayer != _playerTransform)
            {
                _boundAuxiliaryPlayer = _playerTransform;

                PlayerUpgradeState upgradeState = _playerTransform.GetComponent<PlayerUpgradeState>();
                if (upgradeState == null)
                {
                    upgradeState = _playerTransform.gameObject.AddComponent<PlayerUpgradeState>();
                }

                PlayerHealth playerHealth = _playerTransform.GetComponent<PlayerHealth>();
                PistolWeapon pistolWeapon = _playerTransform.GetComponent<PistolWeapon>();
                PlayerInputHandler inputHandler = _playerTransform.GetComponent<PlayerInputHandler>();
                WaveSpawner waveSpawner = FindFirstObjectByType<WaveSpawner>();
                CrosshairCursorController crosshair = FindFirstObjectByType<CrosshairCursorController>();

                upgradeState.EnsureInitialized(_playerController, playerHealth, _playerExperience, pistolWeapon);
                upgradeState.BindEnemySpawner(this);

                LevelUpFlowController flow = FindFirstObjectByType<LevelUpFlowController>();
                if (flow == null)
                {
                    flow = gameObject.AddComponent<LevelUpFlowController>();
                }

                flow.Bind(
                    _playerExperience,
                    playerHealth,
                    upgradeState,
                    inputHandler,
                    waveSpawner,
                    this,
                    crosshair,
                    FindFirstObjectByType<LevelUpPanelController>());

                HealthPickupSpawner pickupSpawner = FindFirstObjectByType<HealthPickupSpawner>();
                if (pickupSpawner == null)
                {
                    pickupSpawner = gameObject.AddComponent<HealthPickupSpawner>();
                }
                pickupSpawner.Bind(this, _playerTransform, playerHealth);

                HudUtilityMenuController utilityMenu = HudUtilityMenuFactory.CreateOrFind();
                if (utilityMenu != null)
                {
                    utilityMenu.Bind(
                        upgradeState,
                        flow,
                        inputHandler,
                        waveSpawner,
                        this,
                        crosshair);
                }

                DeathMenuController deathMenu = DeathMenuFactory.CreateOrFind();
                if (deathMenu != null)
                {
                    deathMenu.Bind(
                        playerHealth,
                        _playerExperience,
                        inputHandler,
                        waveSpawner,
                        this,
                        crosshair,
                        upgradeState);
                }

                WaveHudController waveHud = WaveHudFactory.CreateOrFind();
                if (waveHud != null)
                {
                    waveHud.Bind(waveSpawner, this, _playerTransform, _playerController, pistolWeapon);
                }

                TouchControlsController touchControls = TouchControlsFactory.CreateOrFind();
                if (touchControls != null)
                {
                    touchControls.Bind(_playerController, inputHandler, pistolWeapon);
                }
            }
        }

        private void EnsureContainers()
        {
            if (_activeContainer == null)
            {
                GameObject activeGo = new GameObject("ActiveEnemies");
                activeGo.transform.SetParent(transform, false);
                _activeContainer = activeGo.transform;
            }

            if (_poolContainer == null)
            {
                GameObject poolGo = new GameObject("PooledEnemies");
                poolGo.transform.SetParent(transform, false);
                poolGo.SetActive(false);
                _poolContainer = poolGo.transform;
            }
        }

        private void StopPrepareCoroutineIfNeeded()
        {
            if (_prepareCoroutine != null)
            {
                StopCoroutine(_prepareCoroutine);
                _prepareCoroutine = null;
            }
        }

        private void DestroyAllManagedInstances()
        {
            for (int i = 0; i < _activeEnemies.Count; i++)
            {
                EnemySpawnTracker tracker = _activeEnemies[i];
                if (tracker != null)
                {
                    tracker.MarkDestroyedByOwner();
                    Destroy(tracker.gameObject);
                }
            }

            _activeEnemies.Clear();

            foreach (KeyValuePair<int, Stack<EnemySpawnTracker>> pair in _pools)
            {
                Stack<EnemySpawnTracker> stack = pair.Value;
                while (stack.Count > 0)
                {
                    EnemySpawnTracker tracker = stack.Pop();
                    if (tracker != null)
                    {
                        tracker.MarkDestroyedByOwner();
                        Destroy(tracker.gameObject);
                    }
                }
            }

            _pools.Clear();

            if (_activeContainer != null)
            {
                Destroy(_activeContainer.gameObject);
                _activeContainer = null;
            }

            if (_poolContainer != null)
            {
                Destroy(_poolContainer.gameObject);
                _poolContainer = null;
            }
        }

        private void ReleaseLoadedAssetHandles()
        {
            for (int i = 0; i < _loadedAssetHandles.Count; i++)
            {
                AssetHandle handle = _loadedAssetHandles[i];
                if (handle != null && handle.IsValid)
                {
                    handle.Release();
                }
            }

            _loadedAssetHandles.Clear();
        }

        private static float HorizontalDistanceSq(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }
}
