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

        /// <summary>当前波次发生切换时触发。</summary>
        public event WaveChangedHandler OnWaveChanged;

        /// <summary>关底 Boss 成功生成时触发。</summary>
        public event BossSpawnedHandler OnBossSpawned;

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
        [SerializeField] private string _eliteEnemyId = "ZombiePlus";
        [SerializeField] private string _bossEnemyId = "Boss";

        [Header("精英与占位 Boss 倍率微调")]
        [SerializeField, Min(0.1f)] private float _eliteHpFactor = 1.0f;
        [SerializeField, Min(0.1f)] private float _eliteSpeedFactor = 0.95f;
        [SerializeField, Min(0.1f)] private float _bossSpeedFactor = 0.90f;
        [SerializeField, Min(0.1f)] private float _placeholderBossHpFactor = 4.0f;
        [SerializeField, Min(0.1f)] private float _placeholderBossSpeedFactor = 0.85f;
        [SerializeField, Min(0.5f)] private float _placeholderBossScaleMultiplier = 1.35f;
        [SerializeField, Min(0f)] private float _initialNormalSpawnDelay = 1.5f;
        [SerializeField, Min(1)] private int _eliteHardAliveCapPadding = 8;
        [SerializeField] private bool _autoStartOnStart = true;
        [SerializeField] private bool _pauseWhenPlayerDead = true;

        [Header("10 分钟波次表（留空时自动填充 DefaultWaveTable）")]
        [SerializeField] private List<WaveConfig> _waves = new List<WaveConfig>();

        private WaveConfig _currentWave;
        private float _elapsedTime;
        private float _spawnTimer;
        private float _eliteTimer;
        private bool _bossSpawned;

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

        /// <summary>正式 Boss 相对波次移速倍率的微调系数。</summary>
        public float BossSpeedFactor => _bossSpeedFactor;

        /// <summary>当前波次配置只读列表。</summary>
        public IReadOnlyList<WaveConfig> Waves => _waves;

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

        /// <summary>
        /// 绑定目标玩家及其控制/经验组件，并同步透传至底层 EnemySpawner。
        /// </summary>
        public void BindTarget(Transform playerTransform, PlayerController playerController = null, PlayerExperience playerExperience = null)
        {
            _player = playerTransform;
            _playerController = playerController;
            _playerExperience = playerExperience;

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

            // Track 1: 普通怪轨道
            float safeSpawnInterval = Mathf.Max(0.1f, wave.spawnInterval);
            _spawnTimer += dt;
            if (_spawnTimer >= safeSpawnInterval)
            {
                _spawnTimer = 0f;
                int available = Mathf.Max(0, wave.maxActiveEnemies - _enemySpawner.AliveCount);
                int toSpawn = Mathf.Min(Mathf.Max(0, wave.spawnCountPerTick), available);
                for (int i = 0; i < toSpawn; i++)
                {
                    _enemySpawner.SpawnById(
                        _normalEnemyId,
                        _spawnRadius,
                        hpMultiplier: wave.hpMultiplier,
                        speedMultiplier: wave.speedMultiplier,
                        experienceRewardOverride: wave.normalExpReward,
                        isElite: false,
                        isBoss: false,
                        scaleMultiplier: 1f,
                        elapsedSurvivalTimeOverride: _elapsedTime);
                }
            }

            // Track 2: 精英怪轨道
            if (wave.hasElite)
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
                            elapsedSurvivalTimeOverride: _elapsedTime);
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
                    OnBossSpawned?.Invoke(bossTracker, wave);
                }
            }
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
