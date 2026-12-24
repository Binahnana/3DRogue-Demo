using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 独立波次导演组件：驱动 10 分钟三轨道波次刷怪（普通怪 / 精英怪 / 关底 Boss），底层复用 EnemySpawner 对象池与安全选点。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaveSpawner : MonoBehaviour
    {
        /// <summary>波次切换事件委托（HybridCLR 安全）。</summary>
        public delegate void WaveChangedHandler(int waveIndex, WaveConfig wave);

        /// <summary>关底 Boss 生成事件委托（HybridCLR 安全）。</summary>
        public delegate void BossSpawnedHandler(EnemySpawnTracker bossTracker, WaveConfig wave);

        /// <summary>关底 Boss 被击败事件委托（HybridCLR 安全）。</summary>
        public delegate void BossDefeatedHandler(EnemySpawnTracker bossTracker, WaveConfig wave);

        /// <summary>当前波次发生切换时触发。</summary>
        public event WaveChangedHandler OnWaveChanged;

        /// <summary>关底 Boss 成功生成时触发。</summary>
        public event BossSpawnedHandler OnBossSpawned;

        /// <summary>关底 Boss 被击败时触发（严格仅触发一次）。</summary>
        public event BossDefeatedHandler OnBossDefeated;

        [Header("底层对象池与目标引用（留空时自动查找）")]
        [SerializeField] private EnemySpawner _enemySpawner;
        [SerializeField] private Transform _player;
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private PlayerExperience _playerExperience;

        [Header("刷怪半径与敌人 ID 映射")]
        [SerializeField, Min(1f)] private float _spawnRadius = 18f;
        [SerializeField, Min(0f)] private float _eliteRadiusOffset = 2f;
        [SerializeField, Min(0f)] private float _bossRadiusOffset = 4f;
        [SerializeField] private string _normalEnemyId = "Zombie";
        [SerializeField] private string[] _normalEnemyVariantIds;
        [SerializeField] private string _eliteEnemyId = "ZombiePlus";
        [SerializeField] private string _bossEnemyId = "Boss";

        [Header("精英与占位 Boss 倍率微调")]
        [SerializeField, Min(0.1f)] private float _eliteHpFactor = 1.0f;
        [SerializeField, Min(0.1f)] private float _eliteSpeedFactor = 1.05f;
        [SerializeField, Min(0.1f)] private float _bossSpeedFactor = 1.00f;
        [SerializeField, Min(0.1f)] private float _placeholderBossHpFactor = 4.0f;
        [SerializeField, Min(0.1f)] private float _placeholderBossSpeedFactor = 0.85f;
        [SerializeField, Min(0.5f)] private float _placeholderBossScaleMultiplier = 1.35f;
        [SerializeField, Min(0f)] private float _initialNormalSpawnDelay = 1.5f;
        [SerializeField, Min(1)] private int _eliteHardAliveCapPadding = 8;
        [SerializeField] private bool _autoStartOnStart = true;
        [SerializeField] private bool _pauseWhenPlayerDead = true;

        [Header("包抄截击刷怪参数")]
        [SerializeField] private bool _enableFlankSpawning = true;
        [SerializeField, Range(0f, 1f)] private float _flankSpawnRatio = 0.45f;
        [SerializeField, Range(15f, 120f)] private float _flankHalfArcDegrees = 50f;

        [Header("10 分钟波次表（留空时自动填充 DefaultWaveTable）")]
        [SerializeField] private List<WaveConfig> _waves = new List<WaveConfig>();

        private WaveConfig _currentWave;
        private float _elapsedTime;
        private float _spawnTimer;
        private float _eliteTimer;
        private bool _bossSpawned;
        private bool _bossDefeated;
        private EnemySpawnTracker _activeBossTracker;
        private ZombieController _activeBossZombie;
        private BossSkillController _activeBossSkill;
        private bool _subscribedEnemyKilled;
        private Vector3 _smoothedPlayerMoveDir;
        private Vector3 _lastTrackedPlayerPos;
        private bool _hasLastTrackedPlayerPos;

        /// <summary>波次导演是否处于运行状态。</summary>
        public bool IsRunning { get; private set; }

        /// <summary>波次导演是否处于暂停状态。</summary>
        public bool IsPaused { get; private set; }

        /// <summary>当前波次累计推进时间（秒）。</summary>
        public float ElapsedTime => _elapsedTime;

        /// <summary>当前所处波次配置。</summary>
        public WaveConfig CurrentWave => _currentWave;

        /// <summary>当前波次编号（无波次时返回 0）。</summary>
        public int CurrentWaveIndex => _currentWave != null ? _currentWave.waveIndex : 0;

        /// <summary>当前场上存活敌人数（代理底层 EnemySpawner）。</summary>
        public int ActiveEnemyCount => _enemySpawner != null ? _enemySpawner.AliveCount : 0;

        /// <summary>本局关底 Boss 是否已生成。</summary>
        public bool BossSpawned => _bossSpawned;

        /// <summary>本局关底 Boss 是否已被击败。</summary>
        public bool IsBossDefeated => _bossDefeated;

        /// <summary>当前追踪的关底 Boss 实例。</summary>
        public EnemySpawnTracker ActiveBossTracker => _activeBossTracker;

        /// <summary>正式 Boss 相对波次移速倍率的微调系数。</summary>
        public float BossSpeedFactor => _bossSpeedFactor;

        /// <summary>当前平滑追踪到的玩家移动方向（XZ 平面）。</summary>
        public Vector3 CurrentFlankDirection => _smoothedPlayerMoveDir;

        /// <summary>当前是否存在有效的包抄方向。</summary>
        public bool HasActiveFlankDirection => _smoothedPlayerMoveDir.sqrMagnitude > 0.04f;

        /// <summary>当前波次配置只读列表。</summary>
        public IReadOnlyList<WaveConfig> Waves => _waves;

        /// <summary>可选的普通怪变体 ID 列表（留空时回退至默认普通怪 ID）。</summary>
        public IReadOnlyList<string> NormalEnemyVariantIds => _normalEnemyVariantIds;

        /// <summary>底层对象池刷怪控制器。</summary>
        public EnemySpawner EnemySpawner => _enemySpawner;

        private void Awake()
        {
            if (_waves == null || _waves.Count == 0)
            {
                _waves = DefaultWaveTable.CreateWaves();
            }

            ResolveEnemySpawner();
            if (_enemySpawner != null)
            {
                _enemySpawner.SetExternalDriveOnly(true);
            }
        }

        private void Start()
        {
            if (_autoStartOnStart && !IsRunning)
            {
                ResolveTargetReferencesIfNeeded();
                StartWaves();
            }
        }

        private void Update()
        {
            TickWaves(Time.deltaTime);
        }

        private void OnDestroy()
        {
            UnsubscribeActiveBossZombie();
            UnsubscribeEnemyKilled();
        }

        /// <summary>
        /// 绑定目标玩家及其控制/经验组件，并同步透传至底层 EnemySpawner。
        /// </summary>
        public void BindTarget(Transform playerTransform, PlayerController playerController = null, PlayerExperience playerExperience = null)
        {
            _player = playerTransform;
            _playerController = playerController;
            _playerExperience = playerExperience;
            _smoothedPlayerMoveDir = Vector3.zero;
            _hasLastTrackedPlayerPos = _player != null;
            _lastTrackedPlayerPos = _player != null ? _player.position : Vector3.zero;

            if (_player != null)
            {
                if (_playerController == null)
                {
                    _playerController = _player.GetComponent<PlayerController>();
                }

                if (_playerExperience == null)
                {
                    _playerExperience = _player.GetComponent<PlayerExperience>();
                }
            }

            ResolveEnemySpawner();
            if (_enemySpawner != null)
            {
                _enemySpawner.BindTarget(_player, _playerController, _playerExperience);
            }
        }

        /// <summary>
        /// 启动波次刷怪导演（自动将底层 EnemySpawner 切换为外部驱动模式）。
        /// </summary>
        public void StartWaves()
        {
            if (_waves == null || _waves.Count == 0)
            {
                _waves = DefaultWaveTable.CreateWaves();
            }

            ResolveEnemySpawner();
            if (_enemySpawner == null)
            {
                Debug.LogWarning("[WaveSpawner] 未找到底层 EnemySpawner，无法启动波次刷怪。", this);
                return;
            }

            _enemySpawner.SetExternalDriveOnly(true);

            if (_player != null)
            {
                _enemySpawner.BindTarget(_player, _playerController, _playerExperience);
            }
            else
            {
                ResolveTargetReferencesIfNeeded();
                if (_player != null)
                {
                    _enemySpawner.BindTarget(_player, _playerController, _playerExperience);
                }
            }

            if (!_enemySpawner.IsRunning)
            {
                _enemySpawner.StartSpawning();
            }

            _currentWave = GetCurrentWave(_elapsedTime);
            if (_currentWave != null)
            {
                _spawnTimer = Mathf.Max(0f, _currentWave.spawnInterval - _initialNormalSpawnDelay);
            }
            else
            {
                _spawnTimer = 0f;
            }

            _eliteTimer = 0f;
            IsRunning = true;
            IsPaused = false;
        }

        /// <summary>
        /// 停止波次推进，可选是否同步回收当前场上全部敌人。
        /// </summary>
        public void StopWaves(bool despawnAllActive = false)
        {
            IsRunning = false;
            IsPaused = false;

            if (despawnAllActive && _enemySpawner != null)
            {
                _enemySpawner.DespawnAllActiveEnemies();
            }
        }

        /// <summary>
        /// 暂停或恢复波次导演推进。
        /// </summary>
        public void SetPaused(bool paused)
        {
            IsPaused = paused;
        }

        /// <summary>
        /// 重置本局波次进度与底层刷怪统计。
        /// </summary>
        public void ResetWaves(bool despawnAllActive = true)
        {
            _elapsedTime = 0f;
            _eliteTimer = 0f;
            _bossSpawned = false;
            _bossDefeated = false;
            _smoothedPlayerMoveDir = Vector3.zero;
            _hasLastTrackedPlayerPos = _player != null;
            _lastTrackedPlayerPos = _player != null ? _player.position : Vector3.zero;
            UnsubscribeActiveBossZombie();
            _activeBossTracker = null;
            _currentWave = IsRunning ? GetCurrentWave(0f) : null;
            _spawnTimer = _currentWave != null
                ? Mathf.Max(0f, Mathf.Max(0.1f, _currentWave.spawnInterval) - _initialNormalSpawnDelay)
                : 0f;

            if (_enemySpawner != null)
            {
                _enemySpawner.ResetSessionStats(despawnAllActive);
            }
        }

        /// <summary>
        /// 动态替换波次配置表。
        /// </summary>
        public void SetWaves(List<WaveConfig> waves)
        {
            _waves = waves != null ? new List<WaveConfig>(waves) : new List<WaveConfig>();
            if (IsRunning)
            {
                _currentWave = GetCurrentWave(_elapsedTime);
            }
        }

        /// <summary>
        /// 供自动化测试精确设置当前波次进度时间。
        /// </summary>
        public void SetElapsedTimeForTesting(float elapsedTime, bool resetTrackTimers = true)
        {
            _elapsedTime = Mathf.Max(0f, elapsedTime);
            if (resetTrackTimers)
            {
                _spawnTimer = 0f;
                _eliteTimer = 0f;
            }
        }

        /// <summary>
        /// 供自动化测试以固定步长单步驱动波次逻辑。
        /// </summary>
        public void StepForTesting(float deltaSeconds)
        {
            TickWaves(Mathf.Max(0f, deltaSeconds));
        }

        private void TickWaves(float dt)
        {
            if (_bossDefeated)
            {
                return;
            }

            if (!IsRunning || IsPaused || _enemySpawner == null || !_enemySpawner.IsReady || _enemySpawner.IsPaused)
            {
                return;
            }

            if (_player == null)
            {
                ResolveTargetReferencesIfNeeded();
                if (_player != null)
                {
                    _enemySpawner.BindTarget(_player, _playerController, _playerExperience);
                }
            }

            if (_pauseWhenPlayerDead && _playerController != null && _playerController.IsDead)
            {
                return;
            }

            UpdatePlayerMovementTracking(dt);

            if (_waves == null || _waves.Count == 0)
            {
                return;
            }

            _elapsedTime += Mathf.Max(0f, dt);

            WaveConfig wave = GetCurrentWave(_elapsedTime);
            if (wave == null)
            {
                return;
            }

            if (wave != _currentWave)
            {
                bool wasEliteWave = _currentWave != null && _currentWave.hasElite;
                _currentWave = wave;
                if (!wasEliteWave && wave.hasElite)
                {
                    _eliteTimer = 0f;
                }

                OnWaveChanged?.Invoke(wave.waveIndex, wave);
            }

            // Boss 正在释放技能期间暂缓普通怪与精英怪补刷，保持战局画面清晰可读
            bool suppressMinionSpawning = _activeBossSkill != null && _activeBossSkill.IsExecutingSkill;

            // Track 1: 普通怪轨道
            if (!suppressMinionSpawning)
            {
                float safeSpawnInterval = Mathf.Max(0.1f, wave.spawnInterval);
                _spawnTimer += dt;
                if (_spawnTimer >= safeSpawnInterval)
                {
                    _spawnTimer = 0f;
                    int available = Mathf.Max(0, wave.maxActiveEnemies - _enemySpawner.AliveCount);
                    int toSpawn = Mathf.Min(Mathf.Max(0, wave.spawnCountPerTick), available);
                    bool canFlankNormal = _enableFlankSpawning && wave.waveIndex >= 2 && HasActiveFlankDirection;
                    Vector3 flankDir = _smoothedPlayerMoveDir;

                    for (int i = 0; i < toSpawn; i++)
                    {
                        Vector3? spawnDir = null;
                        if (canFlankNormal)
                        {
                            if (toSpawn >= 2)
                            {
                                if (i == 0)
                                {
                                    spawnDir = flankDir;
                                }
                                else if (Random.value < _flankSpawnRatio)
                                {
                                    spawnDir = (i % 2 == 1) ? -flankDir : flankDir;
                                }
                            }
                            else if (Random.value < _flankSpawnRatio)
                            {
                                spawnDir = flankDir;
                            }
                        }

                        _enemySpawner.SpawnById(
                            ResolveNormalEnemyId(),
                            _spawnRadius,
                            hpMultiplier: wave.hpMultiplier,
                            speedMultiplier: wave.speedMultiplier,
                            experienceRewardOverride: wave.normalExpReward,
                            isElite: false,
                            isBoss: false,
                            scaleMultiplier: 1f,
                            elapsedSurvivalTimeOverride: _elapsedTime,
                            preferredSpawnDirection: spawnDir,
                            preferredDirectionHalfArcDegrees: _flankHalfArcDegrees);
                    }
                }
            }

            // Track 2: 精英怪轨道
            if (!suppressMinionSpawning && wave.hasElite)
            {
                float safeEliteInterval = Mathf.Max(0.1f, wave.eliteInterval);
                _eliteTimer += dt;
                if (_eliteTimer >= safeEliteInterval)
                {
                    _eliteTimer = 0f;
                    int eliteCap = wave.maxActiveEnemies + Mathf.Max(1, _eliteHardAliveCapPadding);
                    int eliteAvailable = Mathf.Max(0, eliteCap - _enemySpawner.AliveCount);
                    int eliteToSpawn = Mathf.Min(Mathf.Max(0, wave.eliteSpawnCount), eliteAvailable);
                    string resolvedEliteId = ResolveEliteEnemyId();
                    bool canFlankElite = _enableFlankSpawning && wave.waveIndex >= 3 && HasActiveFlankDirection;
                    Vector3? eliteSpawnDir = canFlankElite ? (Vector3?)_smoothedPlayerMoveDir : null;

                    for (int i = 0; i < eliteToSpawn; i++)
                    {
                        _enemySpawner.SpawnById(
                            resolvedEliteId,
                            _spawnRadius + _eliteRadiusOffset,
                            hpMultiplier: wave.hpMultiplier * _eliteHpFactor,
                            speedMultiplier: wave.speedMultiplier * _eliteSpeedFactor,
                            experienceRewardOverride: wave.eliteExpReward,
                            isElite: true,
                            isBoss: false,
                            scaleMultiplier: 1f,
                            elapsedSurvivalTimeOverride: _elapsedTime,
                            preferredSpawnDirection: eliteSpawnDir,
                            preferredDirectionHalfArcDegrees: 65f);
                    }
                }
            }

            // Track 3: 关底 Boss 轨道（仅成功刷出一次）
            if (wave.isBossWave && !_bossSpawned)
            {
                bool hasDedicatedBoss = _enemySpawner.HasReadyEntry(_bossEnemyId);
                string resolvedBossId;
                float bossHpMul;
                float bossSpeedMul;
                float bossScaleMul;

                if (hasDedicatedBoss)
                {
                    resolvedBossId = _bossEnemyId;
                    bossHpMul = wave.hpMultiplier;
                    bossSpeedMul = wave.speedMultiplier * _bossSpeedFactor;
                    bossScaleMul = 1f;
                }
                else
                {
                    resolvedBossId = ResolveEliteEnemyId();
                    bossHpMul = wave.hpMultiplier * _placeholderBossHpFactor;
                    bossSpeedMul = _placeholderBossSpeedFactor;
                    bossScaleMul = _placeholderBossScaleMultiplier;
                }

                EnemySpawnTracker bossTracker = _enemySpawner.SpawnById(
                    resolvedBossId,
                    _spawnRadius + _bossRadiusOffset,
                    hpMultiplier: bossHpMul,
                    speedMultiplier: bossSpeedMul,
                    experienceRewardOverride: wave.bossExpReward,
                    isElite: true,
                    isBoss: true,
                    scaleMultiplier: bossScaleMul,
                    elapsedSurvivalTimeOverride: _elapsedTime);

                if (bossTracker != null)
                {
                    _bossSpawned = true;
                    _activeBossTracker = bossTracker;
                    UnsubscribeActiveBossZombie();
                    _activeBossZombie = bossTracker.GetComponent<ZombieController>();
                    if (_activeBossZombie != null)
                    {
                        _activeBossZombie.OnDied += HandleActiveBossZombieDied;
                    }

                    BossSkillController skill = bossTracker.GetComponent<BossSkillController>();
                    if (skill == null)
                    {
                        skill = bossTracker.gameObject.AddComponent<BossSkillController>();
                        skill.ActivateForBoss(bossTracker, _player);
                    }

                    _activeBossSkill = skill;
                    EnsureEnemyKilledSubscribed();
                    OnBossSpawned?.Invoke(bossTracker, wave);
                }
            }
        }

        private void UpdatePlayerMovementTracking(float dt)
        {
            if (_player == null)
            {
                _hasLastTrackedPlayerPos = false;
                _smoothedPlayerMoveDir = Vector3.zero;
                return;
            }

            Vector3 currentPos = _player.position;
            Vector3 rawVel = _playerController != null ? _playerController.Velocity : Vector3.zero;
            rawVel.y = 0f;

            if (rawVel.sqrMagnitude <= 0.36f && _hasLastTrackedPlayerPos && dt > 0.0001f)
            {
                Vector3 delta = currentPos - _lastTrackedPlayerPos;
                delta.y = 0f;
                rawVel = delta / dt;
            }

            _lastTrackedPlayerPos = currentPos;
            _hasLastTrackedPlayerPos = true;

            if (rawVel.sqrMagnitude > 0.36f)
            {
                Vector3 targetDir = rawVel.normalized;
                if (_smoothedPlayerMoveDir.sqrMagnitude < 0.001f)
                {
                    _smoothedPlayerMoveDir = targetDir;
                }
                else
                {
                    float lerpT = 1f - Mathf.Exp(-6f * Mathf.Max(0f, dt));
                    _smoothedPlayerMoveDir = Vector3.Lerp(_smoothedPlayerMoveDir, targetDir, lerpT);
                    if (_smoothedPlayerMoveDir.sqrMagnitude > 1f)
                    {
                        _smoothedPlayerMoveDir.Normalize();
                    }
                }
            }
            else
            {
                float decayT = 1f - Mathf.Exp(-3f * Mathf.Max(0f, dt));
                _smoothedPlayerMoveDir = Vector3.Lerp(_smoothedPlayerMoveDir, Vector3.zero, decayT);
                if (_smoothedPlayerMoveDir.sqrMagnitude <= 0.0004f)
                {
                    _smoothedPlayerMoveDir = Vector3.zero;
                }
            }
        }

        private void EnsureEnemyKilledSubscribed()
        {
            if (_enemySpawner == null || _subscribedEnemyKilled)
            {
                return;
            }

            _enemySpawner.OnEnemyKilled += HandleSpawnerEnemyKilled;
            _subscribedEnemyKilled = true;
        }

        private void UnsubscribeEnemyKilled()
        {
            if (_enemySpawner != null && _subscribedEnemyKilled)
            {
                _enemySpawner.OnEnemyKilled -= HandleSpawnerEnemyKilled;
            }

            _subscribedEnemyKilled = false;
        }

        private void UnsubscribeActiveBossZombie()
        {
            if (_activeBossZombie != null)
            {
                _activeBossZombie.OnDied -= HandleActiveBossZombieDied;
                _activeBossZombie = null;
            }

            _activeBossSkill = null;
        }

        private void HandleActiveBossZombieDied(ZombieController zombie)
        {
            if (_activeBossZombie != zombie)
            {
                return;
            }

            CompleteBossDefeat(_activeBossTracker, despawnOtherEnemies: true);
        }

        private void HandleSpawnerEnemyKilled(EnemySpawnTracker enemy, int experienceReward, Vector3 deathPosition)
        {
            if (_activeBossTracker != null && enemy == _activeBossTracker)
            {
                CompleteBossDefeat(enemy, despawnOtherEnemies: true);
            }
        }

        private void CompleteBossDefeat(EnemySpawnTracker defeatedTracker, bool despawnOtherEnemies)
        {
            if (_bossDefeated)
            {
                return;
            }

            _bossDefeated = true;
            IsRunning = false;
            UnsubscribeActiveBossZombie();

            if (despawnOtherEnemies && _enemySpawner != null)
            {
                _enemySpawner.DespawnAllActiveEnemiesExcept(defeatedTracker);
            }

            OnBossDefeated?.Invoke(defeatedTracker, _currentWave);
        }

        private string ResolveNormalEnemyId()
        {
            if (_normalEnemyVariantIds != null && _normalEnemyVariantIds.Length > 0 && _enemySpawner != null)
            {
                int readyCount = 0;
                for (int i = 0; i < _normalEnemyVariantIds.Length; i++)
                {
                    string id = _normalEnemyVariantIds[i];
                    if (!string.IsNullOrEmpty(id) && _enemySpawner.HasReadyEntry(id))
                    {
                        readyCount++;
                    }
                }

                if (readyCount > 0)
                {
                    int targetIndex = Random.Range(0, readyCount);
                    int current = 0;
                    for (int i = 0; i < _normalEnemyVariantIds.Length; i++)
                    {
                        string id = _normalEnemyVariantIds[i];
                        if (!string.IsNullOrEmpty(id) && _enemySpawner.HasReadyEntry(id))
                        {
                            if (current == targetIndex)
                            {
                                return id;
                            }

                            current++;
                        }
                    }
                }
            }

            return _normalEnemyId;
        }

        private string ResolveEliteEnemyId()
        {
            if (_enemySpawner != null && _enemySpawner.HasReadyEntry(_eliteEnemyId))
            {
                return _eliteEnemyId;
            }

            return _normalEnemyId;
        }

        private WaveConfig GetCurrentWave(float elapsed)
        {
            if (_waves == null || _waves.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < _waves.Count; i++)
            {
                WaveConfig w = _waves[i];
                if (w != null && elapsed >= w.startTime && elapsed < w.endTime)
                {
                    return w;
                }
            }

            if (elapsed < _waves[0].startTime)
            {
                return _waves[0];
            }

            return _waves[_waves.Count - 1];
        }

        private void ResolveEnemySpawner()
        {
            if (_enemySpawner != null)
            {
                return;
            }

            _enemySpawner = GetComponent<EnemySpawner>();
            if (_enemySpawner == null)
            {
                _enemySpawner = FindFirstObjectByType<EnemySpawner>();
            }
        }

        private void ResolveTargetReferencesIfNeeded()
        {
            if (_enemySpawner != null && _player == null && _enemySpawner.BoundPlayerTransform != null)
            {
                _player = _enemySpawner.BoundPlayerTransform;
                _playerController = _enemySpawner.BoundPlayerController;
                _playerExperience = _enemySpawner.BoundPlayerExperience;
                return;
            }

            if (_playerController == null)
            {
                if (_player != null)
                {
                    _playerController = _player.GetComponent<PlayerController>();
                }
                else
                {
                    _playerController = FindFirstObjectByType<PlayerController>();
                }
            }

            if (_player == null && _playerController != null)
            {
                _player = _playerController.transform;
            }

            if (_playerExperience == null && _player != null)
            {
                _playerExperience = _player.GetComponent<PlayerExperience>();
            }
        }
    }
}
