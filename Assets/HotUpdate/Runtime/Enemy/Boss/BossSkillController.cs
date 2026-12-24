using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 关底 Boss 技能与狂暴阶段控制器：驱动「毁灭冲锋」、「裂地冲击波」与 50% 血量狂暴二阶段（8 向能量弹）。
    /// 所有地面预警与弹幕渲染均位于独立根级容器中，不污染 Boss 预制体 Renderer 层级。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossSkillController : MonoBehaviour, ISpawnedEnemy
    {
        /// <summary>Boss 阶段切换委托（HybridCLR 安全）。</summary>
        public delegate void BossPhaseChangedHandler(BossSkillController controller, int newPhase);

        /// <summary>Boss 技能启动委托（HybridCLR 安全；skillType: 1=Charge, 2=GroundSlam）。</summary>
        public delegate void BossSkillStartedHandler(BossSkillController controller, int skillType);

        /// <summary>Boss 阶段切换事件（例如从 1 阶段进入 2 阶段狂暴）。</summary>
        public event BossPhaseChangedHandler OnPhaseChanged;

        /// <summary>Boss 开始释放技能事件。</summary>
        public event BossSkillStartedHandler OnSkillStarted;

        /// <summary>空闲无技能。</summary>
        public const int SkillNone = 0;

        /// <summary>技能 1：毁灭冲锋。</summary>
        public const int SkillCharge = 1;

        /// <summary>技能 2：裂地冲击波。</summary>
        public const int SkillGroundSlam = 2;

        private const int SubPhaseNone = 0;
        private const int SubPhaseWindup = 1;
        private const int SubPhaseDash = 2;
        private const int SubPhaseRecover = 3;

        private const float ChargeTurnSpeedDeg = 240f;
        private const float SlamTurnSpeedDeg = 200f;
        private const float ChargeWallCheckHeight = 1.0f;
        private const float ChargeWallCheckRadius = 0.55f;
        private const float ChargeWallPadding = 0.15f;

        private readonly RaycastHit[] _wallHitBuffer = new RaycastHit[12];
        private readonly Collider[] _scatterColliderBuffer = new Collider[48];
        private readonly ZombieController[] _scatterSeenBuffer = new ZombieController[32];

        [Header("引用")]
        [SerializeField] private ZombieController _zombie;

        [Header("技能节奏与狂暴阶段")]
        [SerializeField, Min(0f)] private float _initialSkillDelay = 2.8f;
        [SerializeField, Min(0.5f)] private float _phaseOneCooldown = 5.4f;
        [SerializeField, Min(0.5f)] private float _phaseTwoCooldown = 3.7f;
        [SerializeField, Range(0.05f, 0.95f)] private float _enrageHealthThreshold = 0.50f;
        [SerializeField, Min(1f)] private float _enrageSpeedMultiplier = 1.22f;

        [Header("技能 1：毁灭冲锋")]
        [SerializeField, Min(0.5f)] private float _chargeMinRange = 4.5f;
        [SerializeField, Min(1f)] private float _chargeMaxRange = 16.0f;
        [SerializeField, Min(0.1f)] private float _chargeWindupDuration = 0.90f;
        [SerializeField, Min(0.1f)] private float _chargeEnragedWindupDuration = 0.70f;
        [SerializeField, Min(0f)] private float _chargeTrackingDuration = 0.45f;
        [SerializeField, Min(1f)] private float _chargeSpeed = 18.5f;
        [SerializeField, Min(1f)] private float _chargeEnragedSpeed = 21.5f;
        [SerializeField, Min(1f)] private float _chargeMaxDistance = 11.5f;
        [SerializeField, Min(1f)] private float _chargeEnragedMaxDistance = 13.5f;
        [SerializeField, Min(0.5f)] private float _chargeLaneWidth = 2.4f;
        [SerializeField, Min(0.2f)] private float _chargeHitRadius = 1.35f;
        [SerializeField, Min(0f)] private float _chargeDamage = 42f;
        [SerializeField, Min(0f)] private float _chargeEnragedDamage = 52f;
        [SerializeField, Min(0.05f)] private float _chargeRecoverDuration = 0.55f;
        [SerializeField, Min(0.05f)] private float _chargeEnragedRecoverDuration = 0.40f;

        [Header("技能 2：裂地冲击波")]
        [SerializeField, Min(0.5f)] private float _slamMaxRange = 6.5f;
        [SerializeField, Min(0.5f)] private float _slamAlternateMaxRange = 8.0f;
        [SerializeField, Min(0.1f)] private float _slamWindupDuration = 1.00f;
        [SerializeField, Min(0.1f)] private float _slamEnragedWindupDuration = 0.80f;
        [SerializeField, Min(0.5f)] private float _slamRadius = 5.2f;
        [SerializeField, Min(0.5f)] private float _slamEnragedRadius = 6.4f;
        [SerializeField, Min(0f)] private float _slamDamage = 38f;
        [SerializeField, Min(0f)] private float _slamEnragedDamage = 48f;
        [SerializeField, Min(0.05f)] private float _slamShockwaveDuration = 0.35f;
        [SerializeField, Min(0.05f)] private float _slamRecoverDuration = 0.50f;
        [SerializeField, Min(0.05f)] private float _slamEnragedRecoverDuration = 0.38f;

        [Header("狂暴二阶段 8 向能量弹")]
        [SerializeField, Min(1)] private int _enragedOrbCount = 8;
        [SerializeField, Min(1f)] private float _enragedOrbSpeed = 9.5f;
        [SerializeField, Min(1f)] private float _enragedOrbMaxRange = 14.0f;
        [SerializeField, Min(0f)] private float _enragedOrbDamage = 22f;
        [SerializeField, Min(0f)] private float _enragedOrbSpawnHeight = 0.9f;

        private BossTelegraphVisual _telegraphVisual;
        private EnemySpawnTracker _bossTracker;
        private Transform _overrideTarget;
        private Transform _cachedTargetTransform;
        private PlayerController _cachedPlayerController;
        private IDamageable _cachedDamageable;

        private bool _subscribed;
        private bool _initializedFromPool;
        private bool _isActivated;
        private bool _isEnraged;
        private int _activeSkillType = SkillNone;
        private int _subPhase = SubPhaseNone;
        private int _lastSkillType = SkillNone;

        private float _initialGraceEndTime;
        private float _nextSkillReadyTime;
        private float _phaseElapsed;
        private float _chargeTraveled;
        private bool _chargeHitApplied;
        private bool _skillSnapshotEnraged;
        private Vector3 _lockedDirectionXZ = Vector3.forward;

        /// <summary>当前是否已进入 50% 血量狂暴二阶段。</summary>
        public bool IsEnraged => _isEnraged;

        /// <summary>当前 Boss 阶段编号（1 = 常态，2 = 狂暴）。</summary>
        public int CurrentPhase => _isEnraged ? 2 : 1;

        /// <summary>当前正在执行的技能类型（0 = 无，1 = 冲锋，2 = 裂地冲击波）。</summary>
        public int ActiveSkillType => _activeSkillType;

        /// <summary>当前是否正在释放技能。</summary>
        public bool IsExecutingSkill => _activeSkillType != SkillNone;

        private void Awake()
        {
            EnsureZombieReference();
        }

        private void OnEnable()
        {
            EnsureZombieReference();
            Subscribe();
        }

        private void Start()
        {
            if (!_initializedFromPool && !_isActivated)
            {
                ActivateInternal(resetCooldown: true);
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
            AbortSkillAndClearVisuals(despawnOrbs: false);
        }

        private void OnDestroy()
        {
            Unsubscribe();
            AbortSkillAndClearVisuals(despawnOrbs: true);
            if (_zombie != null)
            {
                _zombie.SetInnateSpeedMultiplier(1f);
            }

            if (_telegraphVisual != null)
            {
                Destroy(_telegraphVisual.gameObject);
                _telegraphVisual = null;
            }
        }

        private void Update()
        {
            if (!_isActivated || _zombie == null || _zombie.IsDead)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_activeSkillType == SkillNone)
            {
                TrySelectAndStartSkill();
                return;
            }

            if (_activeSkillType == SkillCharge)
            {
                TickChargeSkill(dt);
            }
            else if (_activeSkillType == SkillGroundSlam)
            {
                TickSlamSkill(dt);
            }
        }

        /// <inheritdoc />
        public void OnSpawnedFromPool(EnemySpawnContext spawnContext)
        {
            EnsureZombieReference();
            Subscribe();
            _initializedFromPool = true;
            _bossTracker = spawnContext.Tracker;
            _overrideTarget = spawnContext.TargetPlayer;
            CacheTargetComponents(_overrideTarget);

            ResetSkillAndPhaseState();
            _isActivated = spawnContext.IsBoss;
            if (_isActivated)
            {
                ApplyInitialGraceCooldown();
            }
        }

        /// <inheritdoc />
        public void OnDespawnedToPool()
        {
            _bossTracker = null;
            _overrideTarget = null;
            _cachedTargetTransform = null;
            _cachedPlayerController = null;
            _cachedDamageable = null;
            _initializedFromPool = false;
            _isActivated = false;

            ResetSkillAndPhaseState();
            BossTelegraphVisual.DespawnAllOrbs();
        }

        /// <summary>
        /// 供 <see cref="WaveSpawner"/> 动态兜底挂载时显式激活 Boss 技能系统并初始化冷却。
        /// </summary>
        public void ActivateForBoss(EnemySpawnTracker bossTracker, Transform target)
        {
            EnsureZombieReference();
            Subscribe();
            _initializedFromPool = true;
            _bossTracker = bossTracker;
            if (target != null)
            {
                _overrideTarget = target;
                CacheTargetComponents(target);
                if (_zombie != null && _zombie.TargetTransform == null)
                {
                    _zombie.SetTarget(target);
                }
            }

            ResetSkillAndPhaseState();
            _isActivated = true;
            ApplyInitialGraceCooldown();
        }

        /// <summary>
        /// 供自动化测试精确覆写核心冷却与前摇/收招时长。
        /// </summary>
        public void ConfigureForTesting(
            float? initialSkillDelay = null,
            float? phaseOneCooldown = null,
            float? phaseTwoCooldown = null,
            float? chargeWindup = null,
            float? slamWindup = null,
            float? recoverDuration = null)
        {
            if (initialSkillDelay.HasValue)
            {
                _initialSkillDelay = Mathf.Max(0f, initialSkillDelay.Value);
                if (_activeSkillType == SkillNone)
                {
                    ApplyInitialGraceCooldown();
                }
            }

            if (phaseOneCooldown.HasValue)
            {
                _phaseOneCooldown = Mathf.Max(0.1f, phaseOneCooldown.Value);
            }

            if (phaseTwoCooldown.HasValue)
            {
                _phaseTwoCooldown = Mathf.Max(0.1f, phaseTwoCooldown.Value);
            }

            if (chargeWindup.HasValue)
            {
                float w = Mathf.Max(0.05f, chargeWindup.Value);
                _chargeWindupDuration = w;
                _chargeEnragedWindupDuration = w;
            }

            if (slamWindup.HasValue)
            {
                float w = Mathf.Max(0.05f, slamWindup.Value);
                _slamWindupDuration = w;
                _slamEnragedWindupDuration = w;
            }

            if (recoverDuration.HasValue)
            {
                float r = Mathf.Max(0.02f, recoverDuration.Value);
                _chargeRecoverDuration = r;
                _chargeEnragedRecoverDuration = r;
                _slamRecoverDuration = r;
                _slamEnragedRecoverDuration = r;
            }
        }

        /// <summary>
        /// 供自动化测试立即强制触发「毁灭冲锋」技能。
        /// </summary>
        public void ForceTriggerChargeForTesting()
        {
            EnsureZombieReference();
            Subscribe();
            _isActivated = true;
            if (_activeSkillType != SkillNone)
            {
                AbortSkillAndClearVisuals(despawnOrbs: false);
            }

            StartChargeSkill();
        }

        /// <summary>
        /// 供自动化测试立即强制触发「裂地冲击波」技能。
        /// </summary>
        public void ForceTriggerSlamForTesting()
        {
            EnsureZombieReference();
            Subscribe();
            _isActivated = true;
            if (_activeSkillType != SkillNone)
            {
                AbortSkillAndClearVisuals(despawnOrbs: false);
            }

            StartSlamSkill();
        }

        private void ActivateInternal(bool resetCooldown)
        {
            EnsureZombieReference();
            Subscribe();
            _isActivated = true;
            if (resetCooldown)
            {
                ApplyInitialGraceCooldown();
            }
        }

        private void ApplyInitialGraceCooldown()
        {
            _initialGraceEndTime = Time.time + _initialSkillDelay;
            _nextSkillReadyTime = _initialGraceEndTime;
        }

        private void EnsureZombieReference()
        {
            if (_zombie == null)
            {
                _zombie = GetComponent<ZombieController>();
            }
        }

        private BossTelegraphVisual EnsureTelegraphVisual()
        {
            if (_telegraphVisual == null)
            {
                _telegraphVisual = BossTelegraphVisual.CreateWorldInstance($"BossTelegraphVisual_{gameObject.name}");
            }

            return _telegraphVisual;
        }

        private void Subscribe()
        {
            if (_zombie == null || _subscribed)
            {
                return;
            }

            _zombie.OnDamaged += HandleZombieDamaged;
            _zombie.OnDied += HandleZombieDied;
            _zombie.OnReset += HandleZombieReset;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (_zombie == null || !_subscribed)
            {
                return;
            }

            _zombie.OnDamaged -= HandleZombieDamaged;
            _zombie.OnDied -= HandleZombieDied;
            _zombie.OnReset -= HandleZombieReset;
            _subscribed = false;
        }

        private void HandleZombieDamaged(ZombieController zombie, float damage, float currentHealth, float maxHealth)
        {
            if (!_isActivated || _isEnraged || damage <= 0f || currentHealth <= 0f || maxHealth <= 0f)
            {
                return;
            }

            if ((currentHealth / maxHealth) <= _enrageHealthThreshold)
            {
                EnterEnragedPhase();
            }
        }

        private void HandleZombieDied(ZombieController zombie)
        {
            AbortSkillAndClearVisuals(despawnOrbs: true);
        }

        private void HandleZombieReset(ZombieController zombie)
        {
            if (!_initializedFromPool)
            {
                ResetSkillAndPhaseState();
                if (_isActivated)
                {
                    ApplyInitialGraceCooldown();
                }
            }
        }

        private void EnterEnragedPhase()
        {
            _isEnraged = true;
            if (_zombie != null)
            {
                _zombie.SetInnateSpeedMultiplier(_enrageSpeedMultiplier);
            }

            // 仅在初始宽限期过后才缩短冷却，防止出生 2.8s 内抢占普通状态机
            if (_activeSkillType == SkillNone && Time.time >= _initialGraceEndTime)
            {
                _nextSkillReadyTime = Mathf.Min(_nextSkillReadyTime, Time.time + 1.2f);
            }

            OnPhaseChanged?.Invoke(this, 2);
        }

        private void TrySelectAndStartSkill()
        {
            if (Time.time < _nextSkillReadyTime || Time.time < _initialGraceEndTime)
            {
                return;
            }

            Transform target = ResolveLiveTarget();
            if (target == null)
            {
                return;
            }

            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;

            bool canCharge = distance >= _chargeMinRange && distance <= _chargeMaxRange;
            float slamLimit = _lastSkillType == SkillCharge ? _slamAlternateMaxRange : _slamMaxRange;
            bool canSlam = distance <= slamLimit;

            if (!canCharge && !canSlam)
            {
                return;
            }

            int chosenSkill;
            if (canCharge && canSlam)
            {
                // 智能交替：双技能均满足距离时优先切换为另一种技能
                chosenSkill = _lastSkillType == SkillCharge ? SkillGroundSlam : SkillCharge;
            }
            else
            {
                chosenSkill = canCharge ? SkillCharge : SkillGroundSlam;
            }

            if (chosenSkill == SkillCharge)
            {
                StartChargeSkill();
            }
            else
            {
                StartSlamSkill();
            }
        }

        private void StartChargeSkill()
        {
            _activeSkillType = SkillCharge;
            _subPhase = SubPhaseWindup;
            _phaseElapsed = 0f;
            _chargeTraveled = 0f;
            _chargeHitApplied = false;
            _skillSnapshotEnraged = _isEnraged;

            Transform target = ResolveLiveTarget();
            Vector3 initialDir = target != null ? target.position - transform.position : transform.forward;
            initialDir.y = 0f;
            _lockedDirectionXZ = initialDir.sqrMagnitude > 0.0001f ? initialDir.normalized : Vector3.forward;
            transform.rotation = Quaternion.LookRotation(_lockedDirectionXZ, Vector3.up);

            if (_zombie != null)
            {
                _zombie.SetExternalActionLocked(true);
                _zombie.SetSkillLocomotionSpeed(0f);
            }

            float maxDist = _skillSnapshotEnraged ? _chargeEnragedMaxDistance : _chargeMaxDistance;
            ScatterMinionsForChargeLane(transform.position, _lockedDirectionXZ, maxDist, (_chargeLaneWidth + 2.0f) * 0.5f);
            EnsureTelegraphVisual().ShowChargeLane(transform.position, _lockedDirectionXZ, _chargeLaneWidth, maxDist, 0f);
            OnSkillStarted?.Invoke(this, SkillCharge);
        }

        private void StartSlamSkill()
        {
            _activeSkillType = SkillGroundSlam;
            _subPhase = SubPhaseWindup;
            _phaseElapsed = 0f;
            _skillSnapshotEnraged = _isEnraged;

            if (_zombie != null)
            {
                _zombie.SetExternalActionLocked(true);
                _zombie.SetSkillLocomotionSpeed(0f);
            }

            float radius = _skillSnapshotEnraged ? _slamEnragedRadius : _slamRadius;
            ScatterNearbyMinionsForSlam(transform.position, Mathf.Max(radius + 1.5f, 7.0f));
            EnsureTelegraphVisual().ShowSlamCircle(transform.position, radius, 0f);
            OnSkillStarted?.Invoke(this, SkillGroundSlam);
        }

        private void TickChargeSkill(float dt)
        {
            _phaseElapsed += dt;
            float windupDuration = _skillSnapshotEnraged ? _chargeEnragedWindupDuration : _chargeWindupDuration;
            float maxDist = _skillSnapshotEnraged ? _chargeEnragedMaxDistance : _chargeMaxDistance;
            float speed = _skillSnapshotEnraged ? _chargeEnragedSpeed : _chargeSpeed;
            float damage = _skillSnapshotEnraged ? _chargeEnragedDamage : _chargeDamage;
            float recoverDuration = _skillSnapshotEnraged ? _chargeEnragedRecoverDuration : _chargeRecoverDuration;

            if (_subPhase == SubPhaseWindup)
            {
                float trackLimit = Mathf.Min(_chargeTrackingDuration, windupDuration);
                if (_phaseElapsed <= trackLimit)
                {
                    Transform target = ResolveLiveTarget();
                    if (target != null)
                    {
                        Vector3 toTarget = target.position - transform.position;
                        toTarget.y = 0f;
                        if (toTarget.sqrMagnitude > 0.0001f)
                        {
                            Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, ChargeTurnSpeedDeg * dt);
                            Vector3 fwdXZ = new Vector3(transform.forward.x, 0f, transform.forward.z);
                            if (fwdXZ.sqrMagnitude > 0.0001f)
                            {
                                _lockedDirectionXZ = fwdXZ.normalized;
                            }
                        }
                    }
                }

                float progress = windupDuration > 0.0001f ? Mathf.Clamp01(_phaseElapsed / windupDuration) : 1f;
                EnsureTelegraphVisual().ShowChargeLane(transform.position, _lockedDirectionXZ, _chargeLaneWidth, maxDist, progress);

                if (_phaseElapsed >= windupDuration)
                {
                    _subPhase = SubPhaseDash;
                    _phaseElapsed = 0f;
                    _telegraphVisual?.HideTelegraphs();
                    _zombie?.SetSkillLocomotionSpeed(1f);
                }

                return;
            }

            if (_subPhase == SubPhaseDash)
            {
                transform.rotation = Quaternion.LookRotation(_lockedDirectionXZ, Vector3.up);

                float remaining = maxDist - _chargeTraveled;
                float step = Mathf.Min(speed * dt, remaining);
                bool hitWall = false;

                if (step > 0.0001f && TryGetWallDistance(transform.position, _lockedDirectionXZ, step + ChargeWallPadding, out float wallDist))
                {
                    step = Mathf.Max(0f, wallDist - ChargeWallPadding);
                    hitWall = true;
                }

                Vector3 prevPos = transform.position;
                if (step > 0.0001f)
                {
                    Vector3 delta = _lockedDirectionXZ * step;
                    _zombie?.MoveBySkillDelta(delta);
                    _chargeTraveled += step;
                }

                Vector3 newPos = transform.position;
                ScatterMinionsDuringDash(newPos, _lockedDirectionXZ, 2.2f, 12.0f, 14f);
                if (!_chargeHitApplied)
                {
                    Transform target = ResolveLiveTarget();
                    if (target != null &&
                        PointToSegmentSqrDistanceXZ(target.position, prevPos, newPos) <= _chargeHitRadius * _chargeHitRadius)
                    {
                        _chargeHitApplied = true;
                        ApplyDamageToTarget(target, damage, _lockedDirectionXZ);
                    }
                }

                if (hitWall || _chargeTraveled >= maxDist - 0.01f)
                {
                    _subPhase = SubPhaseRecover;
                    _phaseElapsed = 0f;
                    _zombie?.SetSkillLocomotionSpeed(0f);
                }

                return;
            }

            if (_subPhase == SubPhaseRecover)
            {
                if (_phaseElapsed >= recoverDuration)
                {
                    FinishCurrentSkill(SkillCharge);
                }
            }
        }

        private void TickSlamSkill(float dt)
        {
            _phaseElapsed += dt;
            float windupDuration = _skillSnapshotEnraged ? _slamEnragedWindupDuration : _slamWindupDuration;
            float radius = _skillSnapshotEnraged ? _slamEnragedRadius : _slamRadius;
            float damage = _skillSnapshotEnraged ? _slamEnragedDamage : _slamDamage;
            float recoverDuration = _skillSnapshotEnraged ? _slamEnragedRecoverDuration : _slamRecoverDuration;

            if (_subPhase == SubPhaseWindup)
            {
                Transform target = ResolveLiveTarget();
                if (target != null)
                {
                    Vector3 toTarget = target.position - transform.position;
                    toTarget.y = 0f;
                    if (toTarget.sqrMagnitude > 0.0001f)
                    {
                        Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, SlamTurnSpeedDeg * dt);
                    }
                }

                float progress = windupDuration > 0.0001f ? Mathf.Clamp01(_phaseElapsed / windupDuration) : 1f;
                EnsureTelegraphVisual().ShowSlamCircle(transform.position, radius, progress);

                if (_phaseElapsed >= windupDuration)
                {
                    ExecuteSlamImpact(radius, damage);
                    _subPhase = SubPhaseRecover;
                    _phaseElapsed = 0f;
                }

                return;
            }

            if (_subPhase == SubPhaseRecover)
            {
                if (_phaseElapsed >= recoverDuration)
                {
                    FinishCurrentSkill(SkillGroundSlam);
                }
            }
        }

        private void ExecuteSlamImpact(float radius, float damage)
        {
            Vector3 center = transform.position;
            BossTelegraphVisual visual = EnsureTelegraphVisual();
            visual.HideTelegraphs();
            visual.PlayShockwaveBurst(center, radius, _slamShockwaveDuration);
            _zombie?.TriggerSkillAttackAnimation();

            Transform target = ResolveLiveTarget();
            if (target != null)
            {
                Vector3 toTarget = target.position - center;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude <= radius * radius)
                {
                    Vector3 hitDir = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
                    ApplyDamageToTarget(target, damage, hitDir);
                }
            }

            if (_isEnraged)
            {
                Vector3 orbOrigin = center + Vector3.up * _enragedOrbSpawnHeight;
                BossTelegraphVisual.SpawnRadialOrbs(
                    orbOrigin,
                    _enragedOrbCount,
                    _enragedOrbSpeed,
                    _enragedOrbMaxRange,
                    _enragedOrbDamage,
                    gameObject,
                    target);
            }
        }

        private void FinishCurrentSkill(int finishedSkillType)
        {
            _lastSkillType = finishedSkillType;
            _activeSkillType = SkillNone;
            _subPhase = SubPhaseNone;
            _phaseElapsed = 0f;
            _chargeTraveled = 0f;
            _chargeHitApplied = false;

            _telegraphVisual?.HideTelegraphs();
            if (_zombie != null)
            {
                _zombie.SetSkillLocomotionSpeed(0f);
                if (_zombie.IsAlive)
                {
                    _zombie.SetExternalActionLocked(false);
                }
            }

            float cooldown = _isEnraged ? _phaseTwoCooldown : _phaseOneCooldown;
            _nextSkillReadyTime = Time.time + cooldown;
        }

        private void ResetSkillAndPhaseState()
        {
            AbortSkillAndClearVisuals(despawnOrbs: true);
            _isEnraged = false;
            _lastSkillType = SkillNone;
            _skillSnapshotEnraged = false;
            _initialGraceEndTime = 0f;
            _nextSkillReadyTime = 0f;

            if (_zombie != null)
            {
                _zombie.SetInnateSpeedMultiplier(1f);
            }
        }

        private void AbortSkillAndClearVisuals(bool despawnOrbs)
        {
            _activeSkillType = SkillNone;
            _subPhase = SubPhaseNone;
            _phaseElapsed = 0f;
            _chargeTraveled = 0f;
            _chargeHitApplied = false;

            if (_telegraphVisual != null)
            {
                _telegraphVisual.HideAllImmediate();
            }

            if (despawnOrbs)
            {
                BossTelegraphVisual.DespawnAllOrbs();
            }

            if (_zombie != null)
            {
                _zombie.SetSkillLocomotionSpeed(0f);
                if (_zombie.ExternalActionLocked)
                {
                    _zombie.SetExternalActionLocked(false);
                }
            }
        }

        private bool TryGetWallDistance(Vector3 position, Vector3 directionXZ, float castDistance, out float nearestDistance)
        {
            nearestDistance = float.PositiveInfinity;
            Vector3 origin = position + Vector3.up * ChargeWallCheckHeight;
            int count = Physics.SphereCastNonAlloc(
                origin,
                ChargeWallCheckRadius,
                directionXZ,
                _wallHitBuffer,
                castDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _wallHitBuffer[i];
                Collider col = hit.collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform colTransform = col.transform;
                if (colTransform.IsChildOf(transform))
                {
                    continue;
                }

                if (_cachedTargetTransform != null && colTransform.IsChildOf(_cachedTargetTransform))
                {
                    continue;
                }

                if (col.GetComponentInParent<ZombieController>() != null)
                {
                    continue;
                }

                if (col.GetComponentInParent<PlayerController>() != null ||
                    col.GetComponentInParent<PlayerHealth>() != null)
                {
                    continue;
                }

                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    found = true;
                }
            }

            return found;
        }

        private Transform ResolveLiveTarget()
        {
            Transform candidate = _zombie != null ? _zombie.TargetTransform : null;
            if (candidate == null)
            {
                candidate = _overrideTarget;
            }

            if (candidate == null || !candidate.gameObject.activeInHierarchy)
            {
                return null;
            }

            if (candidate != _cachedTargetTransform)
            {
                CacheTargetComponents(candidate);
            }

            if (_cachedPlayerController != null && _cachedPlayerController.IsDead)
            {
                return null;
            }

            if (_cachedDamageable != null && !_cachedDamageable.IsAlive)
            {
                return null;
            }

            return candidate;
        }

        private void CacheTargetComponents(Transform target)
        {
            _cachedTargetTransform = target;
            if (target == null)
            {
                _cachedPlayerController = null;
                _cachedDamageable = null;
                return;
            }

            _cachedPlayerController = target.GetComponent<PlayerController>();
            if (_cachedPlayerController == null)
            {
                _cachedPlayerController = target.GetComponentInParent<PlayerController>();
            }

            _cachedDamageable = target.GetComponent<IDamageable>();
            if (_cachedDamageable == null)
            {
                _cachedDamageable = target.GetComponentInParent<IDamageable>();
            }
        }

        private void ApplyDamageToTarget(Transform target, float damage, Vector3 hitDirectionXZ)
        {
            if (target == null || damage <= 0f)
            {
                return;
            }

            if (target != _cachedTargetTransform)
            {
                CacheTargetComponents(target);
            }

            if (_cachedDamageable == null || !_cachedDamageable.IsAlive)
            {
                return;
            }

            Vector3 dir = hitDirectionXZ.sqrMagnitude > 0.0001f ? hitDirectionXZ.normalized : transform.forward;
            var info = new DamageInfo(
                damage,
                target.position + Vector3.up * 1.0f,
                dir,
                -dir,
                gameObject);
            _cachedDamageable.TakeDamage(in info);
        }

        /// <summary>
        /// 震地技能开始时推散 Boss 周围的非 Boss 杂兵（不造成伤害）。
        /// </summary>
        public void ScatterNearbyMinionsForSlam(Vector3 center, float radius)
        {
            if (radius <= 0f)
            {
                return;
            }

            int hitCount = Physics.OverlapSphereNonAlloc(
                center + Vector3.up * 0.9f,
                radius,
                _scatterColliderBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int seenCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _scatterColliderBuffer[i];
                if (col == null || col.isTrigger || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                ZombieController zombie = col.GetComponentInParent<ZombieController>();
                if (zombie == null || zombie == _zombie || !zombie.IsAlive || zombie.IsBossInstance)
                {
                    continue;
                }

                if (ContainsZombie(_scatterSeenBuffer, seenCount, zombie))
                {
                    continue;
                }

                if (seenCount < _scatterSeenBuffer.Length)
                {
                    _scatterSeenBuffer[seenCount++] = zombie;
                }

                Vector3 away = zombie.transform.position - center;
                away.y = 0f;
                Vector3 pushDir = away.sqrMagnitude > 0.0001f ? away.normalized : transform.forward;
                zombie.ApplyExternalPush(pushDir, 10.5f, 13f, ignoreBoss: true);
            }

            ClearSeenBuffer(_scatterSeenBuffer, seenCount);
        }

        /// <summary>
        /// 冲锋预警开始时将 Boss 周围 5m 及冲锋通道内的非 Boss 杂兵沿两侧推开（不造成伤害）。
        /// </summary>
        public void ScatterMinionsForChargeLane(Vector3 origin, Vector3 dirXZ, float length, float halfWidth)
        {
            Vector3 flatDir = new Vector3(dirXZ.x, 0f, dirXZ.z);
            if (flatDir.sqrMagnitude < 0.0001f)
            {
                flatDir = Vector3.forward;
            }
            else
            {
                flatDir.Normalize();
            }

            float safeLength = Mathf.Max(1f, length);
            float safeHalfWidth = Mathf.Max(0.5f, halfWidth);
            Vector3 rightXZ = new Vector3(flatDir.z, 0f, -flatDir.x);
            Vector3 queryCenter = origin + flatDir * (safeLength * 0.5f) + Vector3.up * 0.9f;
            float queryRadius = safeLength * 0.5f + safeHalfWidth + 5.0f;

            int hitCount = Physics.OverlapSphereNonAlloc(
                queryCenter,
                queryRadius,
                _scatterColliderBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int seenCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _scatterColliderBuffer[i];
                if (col == null || col.isTrigger || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                ZombieController zombie = col.GetComponentInParent<ZombieController>();
                if (zombie == null || zombie == _zombie || !zombie.IsAlive || zombie.IsBossInstance)
                {
                    continue;
                }

                if (ContainsZombie(_scatterSeenBuffer, seenCount, zombie))
                {
                    continue;
                }

                if (seenCount < _scatterSeenBuffer.Length)
                {
                    _scatterSeenBuffer[seenCount++] = zombie;
                }

                Vector3 rel = zombie.transform.position - origin;
                rel.y = 0f;
                float along = Vector3.Dot(rel, flatDir);
                float lateral = Vector3.Dot(rel, rightXZ);
                bool inOriginCircle = rel.sqrMagnitude <= 25.0f; // 5.0m
                bool inLane = along >= -1.0f && along <= safeLength + 1.0f && Mathf.Abs(lateral) <= safeHalfWidth;
                if (!inOriginCircle && !inLane)
                {
                    continue;
                }

                float side = lateral >= 0f ? 1f : -1f;
                zombie.ApplyExternalPush(rightXZ * side, 11.0f, 13f, ignoreBoss: true);
            }

            ClearSeenBuffer(_scatterSeenBuffer, seenCount);
        }

        private void ScatterMinionsDuringDash(Vector3 bossPos, Vector3 dirXZ, float radius, float pushSpeed, float decay)
        {
            Vector3 flatDir = new Vector3(dirXZ.x, 0f, dirXZ.z);
            if (flatDir.sqrMagnitude < 0.0001f)
            {
                flatDir = Vector3.forward;
            }
            else
            {
                flatDir.Normalize();
            }

            Vector3 rightXZ = new Vector3(flatDir.z, 0f, -flatDir.x);
            int hitCount = Physics.OverlapSphereNonAlloc(
                bossPos + Vector3.up * 0.9f,
                radius,
                _scatterColliderBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int seenCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _scatterColliderBuffer[i];
                if (col == null || col.isTrigger || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                ZombieController zombie = col.GetComponentInParent<ZombieController>();
                if (zombie == null || zombie == _zombie || !zombie.IsAlive || zombie.IsBossInstance)
                {
                    continue;
                }

                if (ContainsZombie(_scatterSeenBuffer, seenCount, zombie))
                {
                    continue;
                }

                if (seenCount < _scatterSeenBuffer.Length)
                {
                    _scatterSeenBuffer[seenCount++] = zombie;
                }

                Vector3 rel = zombie.transform.position - bossPos;
                rel.y = 0f;
                float side = Vector3.Dot(rel, rightXZ) >= 0f ? 1f : -1f;
                zombie.ApplyExternalPush(rightXZ * side, pushSpeed, decay, ignoreBoss: true);
            }

            ClearSeenBuffer(_scatterSeenBuffer, seenCount);
        }

        private static bool ContainsZombie(ZombieController[] buffer, int count, ZombieController target)
        {
            for (int i = 0; i < count; i++)
            {
                if (buffer[i] == target)
                {
                    return true;
                }
            }

            return false;
        }

        private static void ClearSeenBuffer(ZombieController[] buffer, int count)
        {
            for (int i = 0; i < count; i++)
            {
                buffer[i] = null;
            }
        }

        private static float PointToSegmentSqrDistanceXZ(Vector3 point, Vector3 a, Vector3 b)
        {
            float abx = b.x - a.x;
            float abz = b.z - a.z;
            float apx = point.x - a.x;
            float apz = point.z - a.z;
            float abSqr = abx * abx + abz * abz;
            if (abSqr < 0.000001f)
            {
                return apx * apx + apz * apz;
            }

            float t = Mathf.Clamp01((apx * abx + apz * abz) / abSqr);
            float dx = point.x - (a.x + abx * t);
            float dz = point.z - (a.z + abz * t);
            return dx * dx + dz * dz;
        }
    }
}
