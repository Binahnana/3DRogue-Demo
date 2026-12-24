using System.Collections.Generic;
using Game.HotUpdate.FSM;
using UnityEngine;
using UnityEngine.AI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸主控制器：装配并驱动僵尸有限状态机（Idle/Chase/Attack/Hit/Dead），实现对象池回收与受击伤害接口。
    /// </summary>
    public sealed class ZombieController : MonoBehaviour, ISpawnedEnemy, IDamageable
    {
        /// <summary>僵尸受伤回调委托（HybridCLR 安全）。</summary>
        public delegate void ZombieDamagedHandler(ZombieController zombie, float damage, float currentHealth, float maxHealth);

        /// <summary>僵尸死亡回调委托。</summary>
        public delegate void ZombieDiedHandler(ZombieController zombie);

        /// <summary>僵尸近战命中回调委托。</summary>
        public delegate void ZombieAttackHitHandler(ZombieController zombie, Transform target, float damage);

        /// <summary>僵尸受击表现回调委托（HybridCLR 安全，避免值类型泛型事件）。</summary>
        public delegate void ZombieHitEffectHandler(
            ZombieController zombie,
            Vector3 hitPoint,
            Vector3 hitDirection,
            Vector3 hitNormal,
            float damage,
            bool isFatal);

        /// <summary>僵尸状态复位回调委托（对象池生成、独立初始化或复活后触发）。</summary>
        public delegate void ZombieResetHandler(ZombieController zombie);

        [Header("组件引用")]
        [SerializeField] private Animator _animator;
        [SerializeField] private NavMeshAgent _navMeshAgent;
        [SerializeField] private AudioSource _audioSource;

        [Header("生命属性")]
        [SerializeField, Min(1f)] private float _baseMaxHealth = 100f;
        [SerializeField] private bool _scaleHealthWithDifficulty = true;

        [Header("感知与移动")]
        [SerializeField, Min(0.1f)] private float _moveSpeed = 2.4f;
        [SerializeField, Min(30f)] private float _turnSpeed = 360f;
        [SerializeField, Min(0f)] private float _detectionRange = 18f;
        [SerializeField, Min(0f)] private float _loseTargetRange = 28f;
        [SerializeField] private bool _persistAggroWhenSpawned = true;
        [SerializeField, Min(0.05f)] private float _repathInterval = 0.15f;
        [SerializeField, Min(0f)] private float _animDampTime = 0.08f;

        [Header("近战攻击")]
        [SerializeField, Min(0.2f)] private float _attackRange = 1.6f;
        [SerializeField, Min(0.2f)] private float _attackHitRange = 2.1f;
        [SerializeField, Range(5f, 180f)] private float _attackHitHalfAngle = 75f;
        [SerializeField, Min(0f)] private float _attackDamage = 15f;
        [SerializeField] private bool _scaleDamageWithDifficulty = false;
        [SerializeField, Min(0f)] private float _attackHitTime = 0.35f;
        [SerializeField, Min(0.05f)] private float _attackDuration = 0.9f;
        [SerializeField, Min(0f)] private float _attackCooldown = 0.75f;
        [SerializeField] private bool _triggerPlayerHitOnAttack = true;

        [Header("受击与死亡")]
        [SerializeField, Min(0.05f)] private float _hitDuration = 0.333f;
        [SerializeField] private bool _canInterruptAttackOnHit = true;
        [SerializeField] private bool _immuneToHitStagger = false;
        [SerializeField, Min(0f)] private float _hitKnockbackSpeed = 2.2f;
        [SerializeField, Min(0f)] private float _hitKnockbackDecay = 12f;
        [SerializeField, Min(0f)] private float _deathDespawnDelay = 1.8f;
        [SerializeField] private bool _deactivateOnDeathWithoutSpawner = false;

        [Header("音效配置")]
        [SerializeField] private AudioClip[] _detectedClips;
        [SerializeField] private AudioClip[] _attackClips;
        [SerializeField] private AudioClip[] _hitClips;
        [SerializeField] private AudioClip[] _deathClips;

        private const float MaxExternalPushSpeed = 14f;

        private Collider[] _hitColliders;
        private ZombieAnimatorBridge _animatorBridge;
        private ZombieStateContext _context;
        private StateMachine<ZombieStateId, ZombieStateContext> _stateMachine;
        private bool _componentsInitialized;
        private bool _initializedFromPool;
        private bool _isAlive = true;
        private float _maxHealth = 100f;
        private float _currentHealth = 100f;
        private float _currentAttackDamage = 15f;
        private float _currentMoveSpeed;
        private float _innateSpeedMultiplier = 1f;
        private float _externalSpeedMultiplier = 1f;
        private bool _externalActionLocked;
        private Vector3 _externalPushVelocity;
        private float _externalPushDecay = 16f;
        private Vector3 _baseLocalScale = Vector3.one;
        private bool _hasBaseLocalScale;

        /// <summary>当前僵尸状态标识。</summary>
        public ZombieStateId CurrentState =>
            _stateMachine != null && _stateMachine.IsRunning ? _stateMachine.CurrentStateId : ZombieStateId.Idle;

        /// <summary>僵尸有限状态机实例。</summary>
        public StateMachine<ZombieStateId, ZombieStateContext> StateMachine => _stateMachine;

        /// <summary>当前最大生命值（已含难度缩放）。</summary>
        public float MaxHealth => _maxHealth;

        /// <summary>当前生命值。</summary>
        public float CurrentHealth => _currentHealth;

        /// <summary>基础最大生命值（未乘难度倍率）。</summary>
        public float BaseMaxHealth => _baseMaxHealth;

        /// <summary>配置的近战攻击伤害（未乘难度倍率）。</summary>
        public float AttackDamage => _attackDamage;

        /// <summary>配置的移动速度。</summary>
        public float ConfiguredMoveSpeed => _moveSpeed;

        /// <summary>当前是否处于外部技能行动锁状态（锁定期间暂停普通状态机推演，死亡态除外）。</summary>
        public bool ExternalActionLocked => _externalActionLocked;

        /// <summary>当前生效的移动速度（已含波次移速倍率、固有阶段倍率与外部减速/加速倍率）。</summary>
        public float CurrentMoveSpeed =>
            (_currentMoveSpeed > 0f ? _currentMoveSpeed : _moveSpeed) * _innateSpeedMultiplier * _externalSpeedMultiplier;

        /// <summary>设置外部行动锁（供 Boss 等技能系统在冲锋/震地期间接管移动与动作）。</summary>
        public void SetExternalActionLocked(bool locked)
        {
            _externalActionLocked = locked;
            if (locked)
            {
                _context?.StopMovement();
            }
            else if (_isAlive && isActiveAndEnabled && _context != null)
            {
                _context.EnsureAgentOnNavMeshOrFallback(transform.position);
                if (CurrentState == ZombieStateId.Chase)
                {
                    _context.StartChasing();
                }
            }
        }

        /// <summary>设置固有移速倍率（供 Boss 狂暴二阶段等自身状态调用，与外部减速正交叠加）。</summary>
        public void SetInnateSpeedMultiplier(float multiplier)
        {
            _innateSpeedMultiplier = Mathf.Clamp(multiplier, 0.2f, 3.0f);
            if (_navMeshAgent != null && _navMeshAgent.isActiveAndEnabled)
            {
                _navMeshAgent.speed = CurrentMoveSpeed;
            }
        }

        /// <summary>设置外部移速倍率（供减速/冰冻等异常状态调用，不覆盖波次基础移速）。</summary>
        public void SetExternalSpeedMultiplier(float multiplier)
        {
            _externalSpeedMultiplier = Mathf.Clamp(multiplier, 0.2f, 2.5f);
            if (_navMeshAgent != null && _navMeshAgent.isActiveAndEnabled)
            {
                _navMeshAgent.speed = CurrentMoveSpeed;
            }
        }

        /// <summary>当前实例本次生成是否被标记为精英单位。</summary>
        public bool IsEliteInstance { get; private set; }

        /// <summary>当前实例本次生成是否被标记为 Boss 单位。</summary>
        public bool IsBossInstance { get; private set; }

        /// <summary>受击时是否允许打断攻击动作。</summary>
        public bool CanInterruptAttackOnHit => _canInterruptAttackOnHit;

        /// <summary>常规受击时是否全程免疫硬直与击退（常驻霸体，例如关底 Boss）。</summary>
        public bool ImmuneToHitStagger => _immuneToHitStagger;

        /// <summary>受击水平击退初速度。</summary>
        public float HitKnockbackSpeed => _hitKnockbackSpeed;

        /// <summary>归一化当前生命值（0~1）。</summary>
        public float NormalizedHealth => _maxHealth > 0f ? Mathf.Clamp01(_currentHealth / _maxHealth) : 0f;

        /// <inheritdoc />
        public bool IsAlive => _isAlive;

        /// <summary>当前是否处于死亡状态。</summary>
        public bool IsDead => !_isAlive || CurrentState == ZombieStateId.Dead;

        /// <summary>当前目标 Transform。</summary>
        public Transform TargetTransform => _context != null ? _context.TargetTransform : null;

        /// <summary>当前近战攻击伤害（已含难度缩放）。</summary>
        public float CurrentAttackDamage => _currentAttackDamage;

        /// <summary>当前是否持有仇恨。</summary>
        public bool HasAggro => _context != null && _context.HasAggro;

        /// <summary>状态切换事件。</summary>
        public event StateMachine<ZombieStateId, ZombieStateContext>.StateChangedHandler OnStateChanged;

        /// <summary>受到伤害事件。</summary>
        public event ZombieDamagedHandler OnDamaged;

        /// <summary>死亡事件。</summary>
        public event ZombieDiedHandler OnDied;

        /// <summary>近战攻击命中目标事件。</summary>
        public event ZombieAttackHitHandler OnAttackHit;

        /// <summary>受击表现事件（提供命中点、穿透方向、法线与是否致命）。</summary>
        public event ZombieHitEffectHandler OnHitEffect;

        /// <summary>状态复位事件（对象池生成、独立初始化或复活完成后触发）。</summary>
        public event ZombieResetHandler OnReset;

        internal float MoveSpeed => CurrentMoveSpeed;
        internal float TurnSpeed => _turnSpeed;
        internal float DetectionRange => _detectionRange;
        internal float LoseTargetRange => _loseTargetRange;
        internal bool PersistAggroWhenSpawned => _persistAggroWhenSpawned;
        internal float RepathInterval => _repathInterval;
        internal float AnimDampTime => _animDampTime;
        internal float AttackRange => _attackRange;
        internal float AttackHitRange => _attackHitRange;
        internal float AttackHitHalfAngle => _attackHitHalfAngle;
        internal float AttackHitTime => _attackHitTime;
        internal float AttackDuration => _attackDuration;
        internal float AttackCooldown => _attackCooldown;
        internal bool TriggerPlayerHitOnAttack => _triggerPlayerHitOnAttack;
        internal float HitDuration => _hitDuration;
        internal float HitKnockbackDecay => _hitKnockbackDecay;
        internal float DeathDespawnDelay => _deathDespawnDelay;
        internal bool DeactivateOnDeathWithoutSpawner => _deactivateOnDeathWithoutSpawner;
        internal AudioClip[] DetectedClips => _detectedClips;
        internal AudioClip[] AttackClips => _attackClips;
        internal AudioClip[] HitClips => _hitClips;
        internal AudioClip[] DeathClips => _deathClips;

        private void Awake()
        {
            EnsureComponentsAndMachine();
        }

        private void OnEnable()
        {
            if (_componentsInitialized && _hitColliders != null)
            {
                CharacterCollisionFilter.RefreshEnemyColliders(_hitColliders);
            }
        }

        private void OnDisable()
        {
            CharacterCollisionFilter.UnregisterEnemyColliders(_hitColliders);
        }

        private void Start()
        {
            if (!_initializedFromPool)
            {
                InitializeStandalone();
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_isAlive && _externalPushVelocity.sqrMagnitude > 0.0001f && dt > 0f)
            {
                MoveBySkillDelta(_externalPushVelocity * dt);
                _externalPushVelocity = Vector3.MoveTowards(_externalPushVelocity, Vector3.zero, _externalPushDecay * dt);
                if (_externalPushVelocity.sqrMagnitude <= 0.0001f)
                {
                    _externalPushVelocity = Vector3.zero;
                }
            }

            if (!_externalActionLocked || IsDead)
            {
                _stateMachine?.Update(dt);
            }
        }

        private void FixedUpdate()
        {
            if (!_externalActionLocked || IsDead)
            {
                _stateMachine?.FixedUpdate(Time.fixedDeltaTime);
            }
        }

        private void OnDestroy()
        {
            CharacterCollisionFilter.UnregisterEnemyColliders(_hitColliders);

            if (_stateMachine != null)
            {
                _stateMachine.OnStateChanged -= HandleStateChanged;
                _stateMachine.Stop(notifyExit: false);
            }
        }

        /// <inheritdoc />
        public void OnSpawnedFromPool(EnemySpawnContext spawnContext)
        {
            EnsureComponentsAndMachine();
            _initializedFromPool = true;

            float hpMul = Mathf.Max(0.1f, spawnContext.HealthMultiplier > 0f ? spawnContext.HealthMultiplier : spawnContext.DifficultyMultiplier);
            float diff = Mathf.Max(0.1f, spawnContext.DifficultyMultiplier > 0f ? spawnContext.DifficultyMultiplier : hpMul);
            _maxHealth = Mathf.Max(1f, _scaleHealthWithDifficulty ? _baseMaxHealth * hpMul : _baseMaxHealth);
            _currentHealth = _maxHealth;
            _currentAttackDamage = Mathf.Max(0f, _scaleDamageWithDifficulty ? _attackDamage * diff : _attackDamage);
            float speedMul = Mathf.Max(0.1f, spawnContext.SpeedMultiplier > 0f ? spawnContext.SpeedMultiplier : 1f);
            _innateSpeedMultiplier = 1f;
            _externalSpeedMultiplier = 1f;
            _externalActionLocked = false;
            _externalPushVelocity = Vector3.zero;
            _currentMoveSpeed = Mathf.Max(0.1f, _moveSpeed * speedMul);
            float scaleMul = Mathf.Max(0.1f, spawnContext.ScaleMultiplier > 0f ? spawnContext.ScaleMultiplier : 1f);
            transform.localScale = _baseLocalScale * scaleMul;
            IsEliteInstance = spawnContext.IsElite;
            IsBossInstance = spawnContext.IsBoss;
            _isAlive = true;

            _context.SetSpawnContext(spawnContext);
            _context.ClearPendingHitDuration();
            _context.ClearAllKnockback();
            _context.ResetAttackCooldown();
            _context.SetCollidersEnabled(true);
            CharacterCollisionFilter.RefreshEnemyColliders(_hitColliders);
            _context.EnsureAgentOnNavMeshOrFallback(transform.position);
            _context.SetTarget(spawnContext.TargetPlayer, spawnContext.PlayerController);

            if (_persistAggroWhenSpawned && spawnContext.TargetPlayer != null)
            {
                _context.AcquireAggro();
            }
            else
            {
                _context.ClearAggro();
            }

            _animatorBridge.SnapToLocomotionImmediate();

            _stateMachine.Stop(notifyExit: false);
            _stateMachine.Start(ZombieStateId.Idle);
            OnReset?.Invoke(this);
        }

        /// <inheritdoc />
        public void OnDespawnedToPool()
        {
            if (_stateMachine != null)
            {
                _stateMachine.Stop(notifyExit: false);
            }

            if (_context != null)
            {
                _context.StopMovement();
                _context.DisableNavMeshAgent();
                _context.ClearAllKnockback();
                _context.ClearPendingHitDuration();
                _context.ClearAggro();
                _context.ClearSpawnContext();
                _context.SetTarget(null);
            }

            if (_animatorBridge != null)
            {
                _animatorBridge.ResetCombatTriggers();
                _animatorBridge.ResetLocomotionImmediate();
            }

            if (_hasBaseLocalScale)
            {
                transform.localScale = _baseLocalScale;
            }

            _currentMoveSpeed = _moveSpeed;
            _innateSpeedMultiplier = 1f;
            _externalActionLocked = false;
            _externalPushVelocity = Vector3.zero;
            IsEliteInstance = false;
            IsBossInstance = false;
            _initializedFromPool = false;
            CharacterCollisionFilter.UnregisterEnemyColliders(_hitColliders);
        }

        /// <summary>
        /// 施加独立于状态机的平滑水平外推速度（用于玩家冲刺、受击脱困或 Boss 技能清场推散）。
        /// 不改变当前 FSM 状态、不进入 Hit 硬直、不打断 Attack。
        /// </summary>
        public void ApplyExternalPush(Vector3 worldDirectionXZ, float initialSpeed, float decay = 16f, bool ignoreBoss = true)
        {
            if (!_isAlive || initialSpeed <= 0f || (ignoreBoss && IsBossInstance))
            {
                return;
            }

            Vector3 flat = new Vector3(worldDirectionXZ.x, 0f, worldDirectionXZ.z);
            if (flat.sqrMagnitude < 0.0001f)
            {
                return;
            }

            _externalPushVelocity += flat.normalized * initialSpeed;
            if (_externalPushVelocity.sqrMagnitude > MaxExternalPushSpeed * MaxExternalPushSpeed)
            {
                _externalPushVelocity = _externalPushVelocity.normalized * MaxExternalPushSpeed;
            }

            _externalPushDecay = Mathf.Max(1f, decay);
        }

        /// <summary>
        /// 设置当前追踪目标。
        /// </summary>
        public void SetTarget(Transform target, PlayerController playerController = null)
        {
            EnsureComponentsAndMachine();
            _context.SetTarget(target, playerController);
        }

        /// <inheritdoc />
        public bool TakeDamage(in DamageInfo damageInfo)
        {
            EnsureComponentsAndMachine();

            if (!_isAlive || damageInfo.Amount <= 0f || float.IsNaN(damageInfo.Amount))
            {
                return false;
            }

            if (!_stateMachine.IsRunning)
            {
                InitializeStandalone();
            }

            float appliedDamage = damageInfo.Amount;
            _currentHealth = Mathf.Max(0f, _currentHealth - appliedDamage);
            bool isFatal = _currentHealth <= 0f;
            OnDamaged?.Invoke(this, appliedDamage, _currentHealth, _maxHealth);
            OnHitEffect?.Invoke(
                this,
                damageInfo.HitPoint,
                damageInfo.HitDirection,
                damageInfo.HitNormal,
                appliedDamage,
                isFatal);

            if (isFatal)
            {
                EnterDeadState();
                return true;
            }

            _context.AcquireAggro();
            if (!_context.HasLiveTarget &&
                damageInfo.Instigator != null &&
                !damageInfo.Instigator.transform.IsChildOf(transform))
            {
                _context.SetTarget(damageInfo.Instigator.transform);
            }

            bool canEnterHit = !_immuneToHitStagger && (CurrentState != ZombieStateId.Attack || _canInterruptAttackOnHit);
            if (canEnterHit)
            {
                _context.SetPendingKnockback(damageInfo.HitDirection, _hitKnockbackSpeed);
                _stateMachine.ChangeState(ZombieStateId.Hit, allowReenter: true);
            }
            else
            {
                _context.PlayHitSound();
            }

            return true;
        }

        /// <summary>
        /// 便捷受伤重载方法。
        /// </summary>
        public bool TakeDamage(float amount, Vector3 hitDirection = default)
        {
            var info = new DamageInfo(amount, transform.position + Vector3.up, hitDirection, -hitDirection);
            return TakeDamage(in info);
        }

        /// <summary>
        /// 强制触发受击硬直状态（死亡状态下忽略）。
        /// </summary>
        public void TriggerHit(float? durationOverride = null)
        {
            EnsureComponentsAndMachine();
            if (!_isAlive)
            {
                return;
            }

            if (!_stateMachine.IsRunning)
            {
                InitializeStandalone();
            }

            if (durationOverride.HasValue)
            {
                _context.SetPendingHitDuration(durationOverride.Value);
            }

            _context.ClearAllKnockback();
            _stateMachine.ChangeState(ZombieStateId.Hit, allowReenter: true);
        }

        /// <summary>
        /// 立即击杀该僵尸并切入死亡状态（重复调用安全）。
        /// </summary>
        public void Kill()
        {
            EnsureComponentsAndMachine();
            if (!_isAlive)
            {
                return;
            }

            if (!_stateMachine.IsRunning)
            {
                InitializeStandalone();
            }

            _currentHealth = 0f;
            EnterDeadState();
        }

        /// <summary>
        /// 复活僵尸并恢复生命、碰撞体、NavMesh 与待机状态。
        /// </summary>
        public void Revive(float? healthOverride = null)
        {
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            EnsureComponentsAndMachine();
            _maxHealth = Mathf.Max(1f, healthOverride ?? _maxHealth);
            _currentHealth = _maxHealth;
            if (_hasBaseLocalScale)
            {
                transform.localScale = _baseLocalScale;
            }

            _currentMoveSpeed = _moveSpeed;
            _innateSpeedMultiplier = 1f;
            _externalActionLocked = false;
            _externalPushVelocity = Vector3.zero;
            IsEliteInstance = false;
            IsBossInstance = false;
            _isAlive = true;

            _context.ClearAllKnockback();
            _context.ClearPendingHitDuration();
            _context.ResetAttackCooldown();
            _context.SetCollidersEnabled(true);
            CharacterCollisionFilter.RefreshEnemyColliders(_hitColliders);
            _context.EnsureAgentOnNavMeshOrFallback(transform.position);
            _animatorBridge.SnapToLocomotionImmediate();

            if (_stateMachine.IsRunning)
            {
                _stateMachine.ChangeState(ZombieStateId.Idle, allowReenter: true);
            }
            else
            {
                _stateMachine.Start(ZombieStateId.Idle);
            }

            OnReset?.Invoke(this);
        }

        /// <summary>
        /// 供自动化测试干净覆写核心节奏参数，避免使用反射修改私有序列化字段。
        /// </summary>
        public void ConfigureTimingsForTesting(
            float? deathDespawnDelay = null,
            float? attackHitTime = null,
            float? attackDuration = null,
            float? attackCooldown = null,
            float? hitDuration = null,
            float? detectionRange = null,
            float? loseTargetRange = null,
            float? attackRange = null,
            float? attackHitRange = null,
            float? moveSpeed = null,
            float? baseMaxHealth = null,
            bool? persistAggroWhenSpawned = null,
            bool? deactivateOnDeathWithoutSpawner = null,
            bool? canInterruptAttackOnHit = null,
            bool? immuneToHitStagger = null)
        {
            if (deathDespawnDelay.HasValue) _deathDespawnDelay = Mathf.Max(0f, deathDespawnDelay.Value);
            if (attackHitTime.HasValue) _attackHitTime = Mathf.Max(0f, attackHitTime.Value);
            if (attackDuration.HasValue) _attackDuration = Mathf.Max(0.05f, attackDuration.Value);
            if (attackCooldown.HasValue) _attackCooldown = Mathf.Max(0f, attackCooldown.Value);
            if (hitDuration.HasValue) _hitDuration = Mathf.Max(0.05f, hitDuration.Value);
            if (detectionRange.HasValue) _detectionRange = Mathf.Max(0f, detectionRange.Value);
            if (loseTargetRange.HasValue) _loseTargetRange = Mathf.Max(0f, loseTargetRange.Value);
            if (attackRange.HasValue) _attackRange = Mathf.Max(0.2f, attackRange.Value);
            if (attackHitRange.HasValue) _attackHitRange = Mathf.Max(0.2f, attackHitRange.Value);
            if (moveSpeed.HasValue)
            {
                _moveSpeed = Mathf.Max(0.1f, moveSpeed.Value);
                _currentMoveSpeed = _moveSpeed;
            }
            if (baseMaxHealth.HasValue)
            {
                _baseMaxHealth = Mathf.Max(1f, baseMaxHealth.Value);
                _maxHealth = _baseMaxHealth;
                if (_isAlive)
                {
                    _currentHealth = _maxHealth;
                }
            }

            if (persistAggroWhenSpawned.HasValue) _persistAggroWhenSpawned = persistAggroWhenSpawned.Value;
            if (deactivateOnDeathWithoutSpawner.HasValue) _deactivateOnDeathWithoutSpawner = deactivateOnDeathWithoutSpawner.Value;
            if (canInterruptAttackOnHit.HasValue) _canInterruptAttackOnHit = canInterruptAttackOnHit.Value;
            if (immuneToHitStagger.HasValue) _immuneToHitStagger = immuneToHitStagger.Value;
        }

        internal void TriggerSkillAttackAnimation()
        {
            _animatorBridge?.TriggerAttack();
        }

        internal void SetSkillLocomotionSpeed(float normalized)
        {
            _animatorBridge?.SetMoveSpeed(normalized, 0f, 0f);
        }

        internal void MoveBySkillDelta(Vector3 worldDelta)
        {
            if (_context != null && _context.CanUseNavMeshAgent)
            {
                _navMeshAgent.Move(worldDelta);
            }
            else
            {
                transform.position += new Vector3(worldDelta.x, 0f, worldDelta.z);
            }
        }

        internal void ResyncNavMeshAfterSkill()
        {
            _context?.EnsureAgentOnNavMeshOrFallback(transform.position);
        }

        internal void NotifyAttackHit(Transform target, float damage)
        {
            OnAttackHit?.Invoke(this, target, damage);
        }

        internal void NotifyDied()
        {
            OnDied?.Invoke(this);
        }

        private void EnsureComponentsAndMachine()
        {
            if (_componentsInitialized)
            {
                return;
            }

            _componentsInitialized = true;

            if (!_hasBaseLocalScale)
            {
                _baseLocalScale = transform.localScale;
                _hasBaseLocalScale = true;
            }

            if (_currentMoveSpeed <= 0f)
            {
                _currentMoveSpeed = _moveSpeed;
            }

            if (_animator == null) _animator = GetComponent<Animator>();
            if (_navMeshAgent == null) _navMeshAgent = GetComponent<NavMeshAgent>();
            if (_audioSource == null) _audioSource = GetComponent<AudioSource>();

            var allColliders = GetComponentsInChildren<Collider>(true);
            var hitList = new List<Collider>(allColliders.Length);
            for (int i = 0; i < allColliders.Length; i++)
            {
                Collider col = allColliders[i];
                if (col != null && !col.isTrigger)
                {
                    hitList.Add(col);
                }
            }

            _hitColliders = hitList.ToArray();
            CharacterCollisionFilter.RefreshEnemyColliders(_hitColliders);
            _animatorBridge = new ZombieAnimatorBridge(_animator);
            _context = new ZombieStateContext(this, _navMeshAgent, _hitColliders, _audioSource, _animatorBridge);

            _stateMachine = new StateMachine<ZombieStateId, ZombieStateContext>(_context, static id => (int)id, 6);
            _stateMachine
                .AddState(new ZombieIdleState())
                .AddState(new ZombieChaseState())
                .AddState(new ZombieAttackState())
                .AddState(new ZombieHitState())
                .AddState(new ZombieDeadState());

            _context.StateMachine = _stateMachine;
            _stateMachine.OnStateChanged += HandleStateChanged;
        }

        private void InitializeStandalone()
        {
            EnsureComponentsAndMachine();

            _maxHealth = Mathf.Max(1f, _baseMaxHealth);
            _currentHealth = _maxHealth;
            _currentAttackDamage = Mathf.Max(0f, _attackDamage);
            if (_hasBaseLocalScale)
            {
                transform.localScale = _baseLocalScale;
            }

            _currentMoveSpeed = _moveSpeed;
            _innateSpeedMultiplier = 1f;
            _externalActionLocked = false;
            _externalPushVelocity = Vector3.zero;
            IsEliteInstance = false;
            IsBossInstance = false;
            _isAlive = true;

            _context.ClearSpawnContext();
            _context.ClearPendingHitDuration();
            _context.ClearAllKnockback();
            _context.ResetAttackCooldown();
            _context.SetCollidersEnabled(true);
            CharacterCollisionFilter.RefreshEnemyColliders(_hitColliders);
            _context.EnsureAgentOnNavMeshOrFallback(transform.position);
            _animatorBridge.SnapToLocomotionImmediate();

            _stateMachine.Start(ZombieStateId.Idle);
            OnReset?.Invoke(this);
        }

        private void EnterDeadState()
        {
            if (!_isAlive)
            {
                return;
            }

            _isAlive = false;
            _externalActionLocked = false;
            _externalPushVelocity = Vector3.zero;
            _stateMachine.ChangeState(ZombieStateId.Dead);
        }

        private void HandleStateChanged(ZombieStateId previousState, ZombieStateId currentState)
        {
            OnStateChanged?.Invoke(previousState, currentState);
        }
    }
}
