using Game.HotUpdate.FSM;
using UnityEngine;
using UnityEngine.AI;

namespace Game.HotUpdate
{
    /// <summary>
    /// 僵尸有限状态机共享上下文：封装组件引用、目标追踪、NavMesh/无 NavMesh 双模式移动、攻击判定、受击击退与音效播放。
    /// </summary>
    public sealed class ZombieStateContext
    {
        private const float AutoResolveInterval = 0.5f;
        private const float AlertSfxCooldown = 4.0f;
        private const float NavMeshSampleRadius = 2.0f;
        private const float MeleeLineOfSightHeight = 0.55f;
        private const float NavMeshRebindInterval = 0.5f;

        private readonly ZombieController _owner;
        private readonly Collider[] _hitColliders;
        private readonly RaycastHit[] _losHitBuffer = new RaycastHit[16];

        private float _repathTimer;
        private float _autoResolveTimer;
        private float _navMeshRebindTimer;
        private float _lastAlertSfxTime = -999f;
        private float _nextAttackTime;
        private float _pendingHitDuration;
        private bool _hasPendingHitDuration;
        private Vector3 _pendingKnockbackVelocity;
        private bool _hasPendingKnockback;
        private Vector3 _knockbackVelocity;
        private bool _hasSpawnContext;
        private EnemySpawnContext _spawnContext;

        /// <summary>所属僵尸控制器。</summary>
        public ZombieController Owner => _owner;

        /// <summary>僵尸根节点变换。</summary>
        public Transform Transform { get; }

        /// <summary>寻路代理组件（可为 null）。</summary>
        public NavMeshAgent NavMeshAgent { get; }

        /// <summary>主音频源组件（可为 null）。</summary>
        public AudioSource AudioSource { get; }

        /// <summary>僵尸动画桥接器。</summary>
        public ZombieAnimatorBridge AnimatorBridge { get; }

        /// <summary>僵尸有限状态机引用。</summary>
        public StateMachine<ZombieStateId, ZombieStateContext> StateMachine { get; internal set; }

        /// <summary>当前追踪目标变换。</summary>
        public Transform TargetTransform { get; private set; }

        /// <summary>当前追踪目标玩家控制器（若目标是玩家）。</summary>
        public PlayerController TargetPlayerController { get; private set; }

        /// <summary>当前追踪目标可受击接口（若目标实现 IDamageable）。</summary>
        public IDamageable TargetDamageable { get; private set; }

        /// <summary>当前是否持有仇恨。</summary>
        public bool HasAggro { get; private set; }

        /// <summary>本次对象池生成上下文。</summary>
        public EnemySpawnContext SpawnContext => _spawnContext;

        /// <summary>是否绑定了活跃的刷怪追踪器。</summary>
        public bool HasSpawnTracker => _hasSpawnContext && _spawnContext.Tracker != null && _spawnContext.Tracker.IsActiveInWorld;

        /// <summary>下一次允许发起攻击的时间戳。</summary>
        public float NextAttackTime => _nextAttackTime;

        /// <summary>攻击冷却是否已就绪。</summary>
        public bool IsAttackCooldownReady => Time.time >= _nextAttackTime;

        /// <summary>NavMeshAgent 当前是否已启用且位于有效 NavMesh 上。</summary>
        public bool CanUseNavMeshAgent => NavMeshAgent != null && NavMeshAgent.enabled && NavMeshAgent.isOnNavMesh;

        /// <summary>当前是否存在存活且激活的目标。</summary>
        public bool HasLiveTarget
        {
            get
            {
                if (TargetTransform == null || !TargetTransform.gameObject.activeInHierarchy)
                {
                    return false;
                }

                if (TargetPlayerController != null && TargetPlayerController.IsDead)
                {
                    return false;
                }

                if (TargetDamageable != null && !TargetDamageable.IsAlive)
                {
                    return false;
                }

                return true;
            }
        }

        // 实时透传控制器配置参数
        public float MoveSpeed => _owner.MoveSpeed;
        public float TurnSpeed => _owner.TurnSpeed;
        public float DetectionRange => _owner.DetectionRange;
        public float LoseTargetRange => _owner.LoseTargetRange;
        public bool PersistAggro => _owner.PersistAggroWhenSpawned && _hasSpawnContext;
        public float RepathInterval => _owner.RepathInterval;
        public float AnimDampTime => _owner.AnimDampTime;
        public float AttackRange => _owner.AttackRange;
        public float AttackHitRange => _owner.AttackHitRange;
        public float AttackHitHalfAngle => _owner.AttackHitHalfAngle;
        public float AttackHitTime => _owner.AttackHitTime;
        public float AttackDuration => _owner.AttackDuration;
        public float AttackCooldown => _owner.AttackCooldown;
        public float CurrentAttackDamage => _owner.CurrentAttackDamage;
        public bool TriggerPlayerHitOnAttack => _owner.TriggerPlayerHitOnAttack;
        public float DefaultHitDuration => _owner.HitDuration;
        public float HitKnockbackDecay => _owner.HitKnockbackDecay;
        public float DeathDespawnDelay => _owner.DeathDespawnDelay;
        public bool DeactivateOnDeathWithoutSpawner => _owner.DeactivateOnDeathWithoutSpawner;

        /// <summary>
        /// 构造僵尸状态上下文。
        /// </summary>
        public ZombieStateContext(
            ZombieController owner,
            NavMeshAgent navMeshAgent,
            Collider[] hitColliders,
            AudioSource audioSource,
            ZombieAnimatorBridge animatorBridge)
        {
            _owner = owner;
            Transform = owner.transform;
            NavMeshAgent = navMeshAgent;
            _hitColliders = hitColliders;
            AudioSource = audioSource;
            AnimatorBridge = animatorBridge;
        }

        /// <summary>切换僵尸状态。</summary>
        public bool ChangeState(ZombieStateId targetStateId, bool allowReenter = false)
        {
            return StateMachine != null && StateMachine.ChangeState(targetStateId, allowReenter);
        }

        /// <summary>设置对象池生成上下文。</summary>
        public void SetSpawnContext(EnemySpawnContext context)
        {
            _spawnContext = context;
            _hasSpawnContext = true;
        }

        /// <summary>清理对象池生成上下文。</summary>
        public void ClearSpawnContext()
        {
            _hasSpawnContext = false;
            _spawnContext = default;
            _navMeshRebindTimer = 0f;
        }

        /// <summary>设置追踪目标并解析其 PlayerController 与 IDamageable 引用。</summary>
        public void SetTarget(Transform target, PlayerController playerController = null)
        {
            TargetTransform = target;
            if (target == null)
            {
                TargetPlayerController = null;
                TargetDamageable = null;
                return;
            }

            TargetPlayerController = playerController != null ? playerController : target.GetComponent<PlayerController>();
            TargetDamageable = target.GetComponent<IDamageable>();
            if (TargetDamageable == null)
            {
                TargetDamageable = target.GetComponentInParent<IDamageable>();
            }
        }

        /// <summary>按节流间隔自动查找场景中的 PlayerController。</summary>
        public bool TryAutoResolveTarget(float dt)
        {
            _autoResolveTimer -= dt;
            if (_autoResolveTimer > 0f)
            {
                return false;
            }

            _autoResolveTimer = AutoResolveInterval;
            PlayerController player = Object.FindFirstObjectByType<PlayerController>();
            if (player != null && !player.IsDead && player.gameObject.activeInHierarchy)
            {
                SetTarget(player.transform, player);
                return true;
            }

            return false;
        }

        /// <summary>获取仇恨。</summary>
        public void AcquireAggro()
        {
            HasAggro = true;
        }

        /// <summary>清除仇恨。</summary>
        public void ClearAggro()
        {
            HasAggro = false;
        }

        /// <summary>标记攻击冷却。</summary>
        public void MarkAttackCooldown()
        {
            _nextAttackTime = Time.time + Mathf.Max(0f, AttackCooldown);
        }

        /// <summary>重置攻击冷却（立刻可攻击）。</summary>
        public void ResetAttackCooldown()
        {
            _nextAttackTime = 0f;
        }

        /// <summary>设置下一次进入受击状态时使用的时长覆盖值。</summary>
        public void SetPendingHitDuration(float duration)
        {
            _pendingHitDuration = duration;
            _hasPendingHitDuration = true;
        }

        /// <summary>清除待生效的受击时长覆盖值。</summary>
        public void ClearPendingHitDuration()
        {
            _hasPendingHitDuration = false;
            _pendingHitDuration = 0f;
        }

        /// <summary>读取并消费待生效的受击时长；无覆盖值时返回默认值。</summary>
        public float ConsumePendingHitDuration(float defaultDuration)
        {
            if (_hasPendingHitDuration)
            {
                _hasPendingHitDuration = false;
                return _pendingHitDuration;
            }

            return defaultDuration;
        }

        /// <summary>记录待在进入 Hit 状态时应用的水平击退速度（防止 Reenter 时被 OnExit 清零）。</summary>
        public void SetPendingKnockback(Vector3 direction, float speed)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (speed <= 0f || flat.sqrMagnitude < 0.0001f)
            {
                _pendingKnockbackVelocity = Vector3.zero;
                _hasPendingKnockback = false;
                return;
            }

            _pendingKnockbackVelocity = flat.normalized * speed;
            _hasPendingKnockback = true;
        }

        /// <summary>在进入 Hit 状态时消费待生效的击退速度。</summary>
        public void ConsumePendingKnockback()
        {
            if (_hasPendingKnockback)
            {
                _knockbackVelocity = _pendingKnockbackVelocity;
                _pendingKnockbackVelocity = Vector3.zero;
                _hasPendingKnockback = false;
            }
            else
            {
                _knockbackVelocity = Vector3.zero;
            }
        }

        /// <summary>按衰减率执行水平击退位移。</summary>
        public void UpdateKnockback(float dt)
        {
            if (_knockbackVelocity.sqrMagnitude < 0.0001f || dt <= 0f)
            {
                return;
            }

            Vector3 delta = _knockbackVelocity * dt;
            if (CanUseNavMeshAgent)
            {
                NavMeshAgent.Move(delta);
            }
            else
            {
                Transform.position += delta;
            }

            _knockbackVelocity = Vector3.MoveTowards(_knockbackVelocity, Vector3.zero, Mathf.Max(0f, HitKnockbackDecay) * dt);
        }

        /// <summary>清除当前击退速度。</summary>
        public void ClearKnockback()
        {
            _knockbackVelocity = Vector3.zero;
        }

        /// <summary>彻底清空击退与待生效击退。</summary>
        public void ClearAllKnockback()
        {
            _knockbackVelocity = Vector3.zero;
            _pendingKnockbackVelocity = Vector3.zero;
            _hasPendingKnockback = false;
        }

        /// <summary>计算与当前目标之间的水平（XZ）距离。</summary>
        public float GetHorizontalDistanceToTarget()
        {
            if (TargetTransform == null)
            {
                return float.PositiveInfinity;
            }

            Vector3 delta = TargetTransform.position - Transform.position;
            delta.y = 0f;
            return delta.magnitude;
        }

        /// <summary>
        /// 检测僵尸与目标之间是否存在未被实体障碍物阻挡的近战直线视线（忽略 Trigger、双方自身及其他僵尸）。
        /// </summary>
        public bool HasClearMeleeLineToTarget()
        {
            if (TargetTransform == null)
            {
                return false;
            }

            Vector3 origin = new Vector3(Transform.position.x, Transform.position.y + MeleeLineOfSightHeight, Transform.position.z);
            Vector3 dest = new Vector3(TargetTransform.position.x, TargetTransform.position.y + MeleeLineOfSightHeight, TargetTransform.position.z);
            Vector3 delta = dest - origin;
            float dist = delta.magnitude;
            if (dist < 0.05f)
            {
                return true;
            }

            int hitCount = Physics.RaycastNonAlloc(
                origin,
                delta / dist,
                _losHitBuffer,
                dist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _losHitBuffer[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform colTransform = col.transform;
                if (colTransform.IsChildOf(Transform) || colTransform.IsChildOf(TargetTransform))
                {
                    continue;
                }

                if (col.GetComponentInParent<ZombieController>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        /// <summary>
        /// 判断当前位置是否可直接攻击目标（目标存活、水平距离在 AttackRange 内且无实体障碍遮挡）。
        /// </summary>
        public bool CanAttackTargetFromCurrentPosition()
        {
            return HasLiveTarget && GetHorizontalDistanceToTarget() <= AttackRange && HasClearMeleeLineToTarget();
        }

        /// <summary>
        /// 尝试将 NavMeshAgent 对齐到最近有效 NavMesh 点；若场景无 NavMesh 则安全停用代理改走降级移动。
        /// </summary>
        public void EnsureAgentOnNavMeshOrFallback(Vector3 worldPos)
        {
            _navMeshRebindTimer = 0f;
            if (NavMeshAgent == null)
            {
                return;
            }

            if (NavMesh.SamplePosition(worldPos, out NavMeshHit hit, NavMeshSampleRadius, NavMesh.AllAreas))
            {
                if (!NavMeshAgent.enabled)
                {
                    NavMeshAgent.enabled = true;
                }

                NavMeshAgent.Warp(hit.position);
                if (NavMeshAgent.isOnNavMesh)
                {
                    NavMeshAgent.speed = Mathf.Max(0.1f, MoveSpeed);
                    NavMeshAgent.angularSpeed = Mathf.Max(60f, TurnSpeed);
                    NavMeshAgent.stoppingDistance = Mathf.Max(0.1f, Mathf.Min(AttackRange * 0.75f, AttackRange - 0.1f));
                    NavMeshAgent.ResetPath();
                    NavMeshAgent.isStopped = true;
                }
            }
            else
            {
                NavMeshAgent.enabled = false;
            }
        }

        /// <summary>禁用 NavMeshAgent（死亡或回池时调用，防止尸体阻挡寻路）。</summary>
        public void DisableNavMeshAgent()
        {
            _navMeshRebindTimer = 0f;
            if (NavMeshAgent == null)
            {
                return;
            }

            if (NavMeshAgent.enabled && NavMeshAgent.isOnNavMesh)
            {
                NavMeshAgent.isStopped = true;
                NavMeshAgent.ResetPath();
            }

            NavMeshAgent.enabled = false;
        }

        /// <summary>启动追击寻路并立即允许首次设路径。</summary>
        public void StartChasing()
        {
            _repathTimer = 0f;
            if (CanUseNavMeshAgent)
            {
                NavMeshAgent.speed = Mathf.Max(0.1f, MoveSpeed);
                NavMeshAgent.angularSpeed = Mathf.Max(60f, TurnSpeed);
                NavMeshAgent.stoppingDistance = Mathf.Max(0.1f, Mathf.Min(AttackRange * 0.75f, AttackRange - 0.1f));
                NavMeshAgent.isStopped = false;
            }
        }

        /// <summary>停止寻路位移并清零水平速度。</summary>
        public void StopMovement()
        {
            if (CanUseNavMeshAgent)
            {
                NavMeshAgent.isStopped = true;
                NavMeshAgent.velocity = Vector3.zero;
                NavMeshAgent.ResetPath();
            }
        }

        /// <summary>
        /// 驱动僵尸朝目标移动（NavMesh 寻路优先，无 NavMesh 时自动降级为 XZ 平面直线追击）。
        /// </summary>
        public void MoveTowardsTarget(float dt)
        {
            if (TargetTransform == null)
            {
                AnimatorBridge.SetMoveSpeed(0f, AnimDampTime, dt);
                return;
            }

            float speed = Mathf.Max(0.01f, MoveSpeed);

            if (NavMeshAgent != null && !CanUseNavMeshAgent)
            {
                _navMeshRebindTimer -= dt;
                if (_navMeshRebindTimer <= 0f)
                {
                    EnsureAgentOnNavMeshOrFallback(Transform.position);
                    _navMeshRebindTimer = NavMeshRebindInterval;
                    if (CanUseNavMeshAgent)
                    {
                        NavMeshAgent.isStopped = false;
                        _repathTimer = 0f;
                    }
                }
            }

            if (CanUseNavMeshAgent)
            {
                NavMeshAgent.speed = speed;
                NavMeshAgent.angularSpeed = Mathf.Max(60f, TurnSpeed);
                NavMeshAgent.stoppingDistance = Mathf.Max(0.1f, Mathf.Min(AttackRange * 0.75f, AttackRange - 0.1f));

                _repathTimer -= dt;
                if (_repathTimer <= 0f)
                {
                    NavMeshAgent.isStopped = false;
                    NavMeshAgent.SetDestination(TargetTransform.position);
                    _repathTimer = Mathf.Max(0.05f, RepathInterval);
                }

                float agentSpeed = NavMeshAgent.velocity.magnitude;
                float normalized = Mathf.Clamp01(agentSpeed / speed);
                AnimatorBridge.SetMoveSpeed(normalized, AnimDampTime, dt);
                return;
            }

            // 无 NavMesh 安全降级移动：沿 XZ 平面平滑转向并向目标推进，保持 Y 贴地不变。
            Vector3 toTarget = TargetTransform.position - Transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist > 0.001f)
            {
                Vector3 dir = toTarget / dist;
                Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
                Transform.rotation = Quaternion.RotateTowards(Transform.rotation, targetRot, TurnSpeed * dt);

                float step = Mathf.Min(speed * dt, dist);
                Vector3 nextPos = Transform.position + dir * step;
                nextPos.y = Transform.position.y;
                Transform.position = nextPos;

                AnimatorBridge.SetMoveSpeed(1f, AnimDampTime, dt);
            }
            else
            {
                AnimatorBridge.SetMoveSpeed(0f, AnimDampTime, dt);
            }
        }

        /// <summary>
        /// 在 XZ 平面立即将朝向对齐至当前目标。
        /// </summary>
        public void SnapRotationToTarget()
        {
            if (TargetTransform == null)
            {
                return;
            }

            Vector3 toTarget = TargetTransform.position - Transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
        }

        /// <summary>
        /// 在 XZ 平面平滑旋转朝向当前目标。
        /// </summary>
        public void RotateTowardsTarget(float dt, float speedMultiplier = 1f)
        {
            if (TargetTransform == null)
            {
                return;
            }

            Vector3 toTarget = TargetTransform.position - Transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            Transform.rotation = Quaternion.RotateTowards(
                Transform.rotation,
                targetRot,
                Mathf.Max(0f, TurnSpeed) * Mathf.Max(0f, speedMultiplier) * dt);
        }

        /// <summary>统一启用或禁用身上所有非 Trigger 受击碰撞体。</summary>
        public void SetCollidersEnabled(bool enabled)
        {
            if (_hitColliders == null)
            {
                return;
            }

            for (int i = 0; i < _hitColliders.Length; i++)
            {
                Collider col = _hitColliders[i];
                if (col != null)
                {
                    col.enabled = enabled;
                }
            }
        }

        /// <summary>
        /// 执行近战攻击命中判定：校验距离与前方扇形夹角后结算伤害、受击反应与攻击命中事件。
        /// </summary>
        public bool TryApplyMeleeHit()
        {
            if (!HasLiveTarget)
            {
                return false;
            }

            Vector3 toTarget = TargetTransform.position - Transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist > AttackHitRange)
            {
                return false;
            }

            if (dist > 0.01f)
            {
                Vector3 forwardXZ = Vector3.ProjectOnPlane(Transform.forward, Vector3.up);
                if (forwardXZ.sqrMagnitude > 0.0001f)
                {
                    float angle = Vector3.Angle(forwardXZ.normalized, toTarget / dist);
                    if (angle > AttackHitHalfAngle)
                    {
                        return false;
                    }
                }
            }

            if (!HasClearMeleeLineToTarget())
            {
                return false;
            }

            Vector3 hitDir = dist > 0.001f ? toTarget / dist : Transform.forward;
            float damage = CurrentAttackDamage;

            bool handledByPlayerHealth = false;
            if (TargetDamageable != null && TargetDamageable.IsAlive)
            {
                bool isSelf = TargetDamageable is Component targetComp && targetComp.transform.IsChildOf(Transform);
                if (!isSelf)
                {
                    var damageInfo = new DamageInfo(
                        damage,
                        TargetTransform.position + Vector3.up * 1.0f,
                        hitDir,
                        -hitDir,
                        _owner.gameObject);
                    if (TargetDamageable is PlayerHealth)
                    {
                        handledByPlayerHealth = true;
                    }

                    TargetDamageable.TakeDamage(in damageInfo);
                }
            }

            if (!handledByPlayerHealth && TargetPlayerController != null && TriggerPlayerHitOnAttack && !TargetPlayerController.IsDead)
            {
                TargetPlayerController.TriggerHit();
            }

            _owner.NotifyAttackHit(TargetTransform, damage);
            return true;
        }

        /// <summary>
        /// 死亡延迟结束后通知刷怪追踪器回收结算经验，或在独立场景中按配置失活。
        /// </summary>
        public void CompleteDeathDespawn()
        {
            if (HasSpawnTracker)
            {
                _spawnContext.Tracker.NotifyKilled();
                return;
            }

            if (DeactivateOnDeathWithoutSpawner)
            {
                _owner.gameObject.SetActive(false);
            }
        }

        /// <summary>播放警戒嘶吼音效（内置冷却防止连续刷屏）。</summary>
        public void TryPlayAlertSound()
        {
            if (Time.time - _lastAlertSfxTime < AlertSfxCooldown)
            {
                return;
            }

            if (PlayRandomClip(_owner.DetectedClips, 0.9f))
            {
                _lastAlertSfxTime = Time.time;
            }
        }

        /// <summary>播放攻击音效。</summary>
        public void PlayAttackSound()
        {
            PlayRandomClip(_owner.AttackClips, 0.95f);
        }

        /// <summary>播放受击音效。</summary>
        public void PlayHitSound()
        {
            PlayRandomClip(_owner.HitClips, 0.9f);
        }

        /// <summary>播放死亡音效。</summary>
        public void PlayDeathSound()
        {
            PlayRandomClip(_owner.DeathClips, 1.0f);
        }

        /// <summary>从音频数组中随机抽取一条通过 AudioSource 播放（无组件或数组为空时安全跳过）。</summary>
        public bool PlayRandomClip(AudioClip[] clips, float volume = 1f)
        {
            if (AudioSource == null || !AudioSource.isActiveAndEnabled || clips == null || clips.Length == 0)
            {
                return false;
            }

            int startIdx = Random.Range(0, clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                AudioClip clip = clips[(startIdx + i) % clips.Length];
                if (clip != null)
                {
                    AudioSource.PlayOneShot(clip, volume);
                    return true;
                }
            }

            return false;
        }
    }
}
