using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 血液表现管理器：负责持久地面/墙面血渍与死亡扩散血泊的环形对象池投射，以及 3D 血肉音效播放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BloodEffectManager : MonoBehaviour
    {
        private const int RaycastBufferSize = 16;
        private const float WallMaxAbsNormalY = 0.65f;
        private const int GroundDrawOrder = 1;
        private const int WallDrawOrder = 2;
        private const int DeathPoolDrawOrder = 0;

        /// <summary>当前场景内的血液效果管理器单例。</summary>
        public static BloodEffectManager Instance { get; private set; }

        [Header("血液 Decal 材质集")]
        [SerializeField] private Material[] _splatterMaterials;
        [SerializeField] private Material[] _deathPoolMaterials;

        [Header("环形对象池")]
        [SerializeField, Min(1)] private int _maxActiveDecals = 48;
        [SerializeField, Min(0)] private int _prewarmDecalCount = 16;

        [Header("地面与掩体投影参数")]
        [SerializeField] private LayerMask _surfaceLayerMask = ~0;
        [SerializeField, Min(0f)] private float _groundSplatterForwardMin = 0.45f;
        [SerializeField, Min(0f)] private float _groundSplatterForwardMax = 1.85f;
        [SerializeField, Min(0f)] private float _groundSplatterSideJitter = 0.45f;
        [SerializeField, Min(0.1f)] private float _groundSplatterSizeMin = 0.65f;
        [SerializeField, Min(0.1f)] private float _groundSplatterSizeMax = 1.15f;
        [SerializeField, Min(1f)] private float _groundSplatterStretch = 1.35f;
        [SerializeField, Min(0.05f)] private float _groundDecalDepth = 0.22f;
        [SerializeField, Min(0.2f)] private float _wallRayMaxDistance = 2.8f;
        [SerializeField, Min(0.1f)] private float _wallSplatterSizeMin = 0.65f;
        [SerializeField, Min(0.1f)] private float _wallSplatterSizeMax = 1.1f;
        [SerializeField, Min(0.05f)] private float _wallDecalDepth = 0.30f;

        [Header("死亡血泊与生命周期（默认总回收时长 10 秒）")]
        [SerializeField, Min(0.2f)] private float _deathPoolSizeMin = 1.65f;
        [SerializeField, Min(0.2f)] private float _deathPoolSizeMax = 2.25f;
        [SerializeField, Range(0.05f, 1f)] private float _deathPoolInitialScale = 0.22f;
        [Tooltip("死亡血泊扩散耗时（与停留、淡出合计默认 10 秒完全回收）。")]
        [SerializeField, Min(0.01f)] private float _deathPoolExpandDuration = 0.7f;
        [Tooltip("受击血渍停留时长（默认 8s + 淡出 2s = 10s 自动回收）。")]
        [SerializeField, Min(0f)] private float _splatterHoldDuration = 8.0f;
        [Tooltip("死亡血泊停留时长（默认扩散 0.7s + 停留 7.3s + 淡出 2s = 10s 自动回收）。")]
        [SerializeField, Min(0f)] private float _deathPoolHoldDuration = 7.3f;
        [Tooltip("贴花平滑淡出时长（默认 2.0s）。")]
        [SerializeField, Min(0.1f)] private float _decalFadeOutDuration = 2.0f;

        [Header("血肉音效（Blood&Gore）")]
        [SerializeField] private AudioClip[] _fleshHitClips;
        [SerializeField] private AudioClip[] _deathGoreClips;
        [SerializeField] private AudioClip[] _bloodDripClips;
        [SerializeField, Min(0f)] private float _hitSfxCooldown = 0.05f;
        [SerializeField, Range(0f, 1f)] private float _hitSfxVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float _deathSfxVolume = 0.9f;
        [SerializeField, Min(1)] private int _audioSourcePoolSize = 6;

        private readonly List<BloodDecalInstance> _activeDecals = new List<BloodDecalInstance>(64);
        private readonly Stack<BloodDecalInstance> _inactiveDecals = new Stack<BloodDecalInstance>(64);
        private readonly RaycastHit[] _raycastBuffer = new RaycastHit[RaycastBufferSize];

        private Transform _decalPoolRoot;
        private AudioSource[] _audioSources;
        private int _nextAudioIndex;
        private float _lastHitSfxTime = -999f;
        private int _totalSpawnedDecals;
        private bool _poolsInitialized;

        /// <summary>当前活跃贴花数量。</summary>
        public int ActiveDecalCount => _activeDecals.Count;

        /// <summary>允许同时活跃的最大贴花数量。</summary>
        public int MaxActiveDecals => _maxActiveDecals;

        /// <summary>累计生成/复用贴花次数。</summary>
        public int TotalSpawnedDecals => _totalSpawnedDecals;

        /// <summary>当前活跃贴花只读列表（按生成先后顺序排列）。</summary>
        public IReadOnlyList<BloodDecalInstance> ActiveDecals => _activeDecals;

        /// <summary>受击血渍总生命周期（停留 + 淡出）。</summary>
        public float DefaultSplatterTotalLifetime => Mathf.Max(0f, _splatterHoldDuration) + Mathf.Max(0.1f, _decalFadeOutDuration);

        /// <summary>死亡血泊总生命周期（扩散 + 停留 + 淡出）。</summary>
        public float DefaultDeathPoolTotalLifetime =>
            Mathf.Max(0f, _deathPoolExpandDuration) + Mathf.Max(0f, _deathPoolHoldDuration) + Mathf.Max(0.1f, _decalFadeOutDuration);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning($"[BloodEffectManager] 检测到重复实例 {name}，将保留既有单例 {Instance.name}。");
                Destroy(gameObject);
                return;
            }

            Instance = this;
            EnsurePoolsInitialized();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            for (int i = 0; i < _activeDecals.Count; i++)
            {
                if (_activeDecals[i] != null)
                {
                    _activeDecals[i].OnExpired -= HandleDecalExpired;
                }
            }

            while (_inactiveDecals.Count > 0)
            {
                BloodDecalInstance inst = _inactiveDecals.Pop();
                if (inst != null)
                {
                    inst.OnExpired -= HandleDecalExpired;
                }
            }

            _activeDecals.Clear();
        }

        /// <summary>
        /// 在目标受击时生成方向性地面/墙面血渍并播放血肉命中音效。
        /// </summary>
        public void SpawnHitBlood(
            Vector3 hitPoint,
            Vector3 hitDirection,
            Vector3 hitNormal,
            float damage,
            bool isFatal,
            Transform ignoredRoot = null)
        {
            EnsurePoolsInitialized();

            Vector3 dirXZ = ResolveHorizontalDirection(hitDirection, hitNormal);
            Vector3 sideXZ = Vector3.Cross(Vector3.up, dirXZ);
            if (sideXZ.sqrMagnitude < 0.0001f)
            {
                sideXZ = Vector3.right;
            }
            else
            {
                sideXZ.Normalize();
            }

            // 1. 地面溅落血渍（沿子弹穿透方向前抛并按速度感拉伸）
            float forwardOffset = Random.Range(
                Mathf.Min(_groundSplatterForwardMin, _groundSplatterForwardMax),
                Mathf.Max(_groundSplatterForwardMin, _groundSplatterForwardMax));
            float sideOffset = Random.Range(-_groundSplatterSideJitter, _groundSplatterSideJitter);
            Vector3 groundRayOrigin = new Vector3(
                hitPoint.x + dirXZ.x * forwardOffset + sideXZ.x * sideOffset,
                hitPoint.y + 0.8f,
                hitPoint.z + dirXZ.z * forwardOffset + sideXZ.z * sideOffset);

            Vector3 groundPos;
            Vector3 groundNormal;
            if (TryRaycastStaticSurface(groundRayOrigin, Vector3.down, 4.5f, ignoredRoot, out RaycastHit groundHit))
            {
                groundPos = groundHit.point;
                groundNormal = groundHit.normal.normalized;
            }
            else
            {
                // 无地面碰撞体的极简测试环境下安全降级到 y = 0 平面
                groundPos = new Vector3(groundRayOrigin.x, 0f, groundRayOrigin.z);
                groundNormal = Vector3.up;
            }

            Vector3 trailDirOnGround = Vector3.ProjectOnPlane(dirXZ, groundNormal);
            if (trailDirOnGround.sqrMagnitude < 0.0001f)
            {
                trailDirOnGround = Vector3.ProjectOnPlane(Vector3.forward, groundNormal);
            }
            trailDirOnGround.Normalize();

            float baseGroundSize = Random.Range(
                Mathf.Min(_groundSplatterSizeMin, _groundSplatterSizeMax),
                Mathf.Max(_groundSplatterSizeMin, _groundSplatterSizeMax));
            if (isFatal)
            {
                baseGroundSize *= 1.15f;
            }

            var groundTargetSize = new Vector3(
                baseGroundSize,
                baseGroundSize * _groundSplatterStretch,
                _groundDecalDepth);
            Quaternion groundRot = Quaternion.LookRotation(-groundNormal, trailDirOnGround);
            Vector3 groundCenter = groundPos + groundNormal * (_groundDecalDepth * 0.35f);
            Material groundMat = PickRandomMaterial(_splatterMaterials);

            SpawnDecalInternal(
                groundMat,
                groundCenter,
                groundRot,
                groundTargetSize,
                initialScaleFactor: 1f,
                expandDuration: 0f,
                holdDuration: _splatterHoldDuration,
                fadeOutDuration: _decalFadeOutDuration,
                drawOrder: GroundDrawOrder);

            // 2. 掩体/墙面溅射血渍
            if (TryRaycastStaticSurface(hitPoint, dirXZ, _wallRayMaxDistance, ignoredRoot, out RaycastHit wallHit) &&
                Mathf.Abs(wallHit.normal.y) < WallMaxAbsNormalY)
            {
                Vector3 wallNormal = wallHit.normal.normalized;
                Vector3 wallUp = Vector3.ProjectOnPlane(Vector3.up, wallNormal);
                if (wallUp.sqrMagnitude < 0.0001f)
                {
                    wallUp = Vector3.forward;
                }
                wallUp.Normalize();

                Quaternion wallBaseRot = Quaternion.LookRotation(-wallNormal, wallUp);
                float rollAngle = Random.Range(-35f, 35f);
                Quaternion wallRot = wallBaseRot * Quaternion.AngleAxis(rollAngle, Vector3.forward);

                float wallSize = Random.Range(
                    Mathf.Min(_wallSplatterSizeMin, _wallSplatterSizeMax),
                    Mathf.Max(_wallSplatterSizeMin, _wallSplatterSizeMax));
                var wallTargetSize = new Vector3(wallSize, wallSize * 1.1f, _wallDecalDepth);
                Vector3 wallCenter = wallHit.point + wallNormal * (_wallDecalDepth * 0.35f);
                Material wallMat = PickRandomMaterial(_splatterMaterials);

                SpawnDecalInternal(
                    wallMat,
                    wallCenter,
                    wallRot,
                    wallTargetSize,
                    initialScaleFactor: 1f,
                    expandDuration: 0f,
                    holdDuration: _splatterHoldDuration,
                    fadeOutDuration: _decalFadeOutDuration,
                    drawOrder: WallDrawOrder);
            }

            // 3. 播放 3D 肉体命中音效（带冷却防连发破音）
            PlayHitSfx(hitPoint);
        }

        /// <summary>
        /// 在目标死亡倒地位置生成平滑扩散血泊并播放湿润坠落/血滴音效。
        /// </summary>
        public void SpawnDeathBloodPool(
            Vector3 deathPosition,
            Vector3 lastHitDirection,
            Transform ignoredRoot = null)
        {
            EnsurePoolsInitialized();

            Vector3 dirXZ = ResolveHorizontalDirection(lastHitDirection, Vector3.zero);
            Vector3 poolOrigin = deathPosition + dirXZ * 0.25f + Vector3.up * 1.0f;

            Vector3 poolPos;
            Vector3 poolNormal;
            if (TryRaycastStaticSurface(poolOrigin, Vector3.down, 4.5f, ignoredRoot, out RaycastHit hit))
            {
                poolPos = hit.point;
                poolNormal = hit.normal.normalized;
            }
            else
            {
                poolPos = new Vector3(poolOrigin.x, 0f, poolOrigin.z);
                poolNormal = Vector3.up;
            }

            Vector3 tangentUp = Vector3.ProjectOnPlane(dirXZ, poolNormal);
            if (tangentUp.sqrMagnitude < 0.0001f)
            {
                tangentUp = Vector3.ProjectOnPlane(Vector3.forward, poolNormal);
            }
            tangentUp.Normalize();

            Quaternion baseRot = Quaternion.LookRotation(-poolNormal, tangentUp);
            Quaternion poolRot = baseRot * Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward);

            float poolDiameter = Random.Range(
                Mathf.Min(_deathPoolSizeMin, _deathPoolSizeMax),
                Mathf.Max(_deathPoolSizeMin, _deathPoolSizeMax));
            float aspect = Random.Range(0.92f, 1.12f);
            var poolSize = new Vector3(poolDiameter, poolDiameter * aspect, _groundDecalDepth);
            Vector3 poolCenter = poolPos + poolNormal * (_groundDecalDepth * 0.35f);
            Material poolMat = PickRandomMaterial(_deathPoolMaterials);

            SpawnDecalInternal(
                poolMat,
                poolCenter,
                poolRot,
                poolSize,
                initialScaleFactor: _deathPoolInitialScale,
                expandDuration: _deathPoolExpandDuration,
                holdDuration: _deathPoolHoldDuration,
                fadeOutDuration: _decalFadeOutDuration,
                drawOrder: DeathPoolDrawOrder);

            PlayDeathSfx(poolPos);
        }

        /// <summary>
        /// 立即清空所有活跃贴花并回收到对象池。
        /// </summary>
        public void ClearAllDecals()
        {
            for (int i = _activeDecals.Count - 1; i >= 0; i--)
            {
                BloodDecalInstance inst = _activeDecals[i];
                if (inst != null)
                {
                    inst.DeactivateImmediate();
                    _inactiveDecals.Push(inst);
                }
            }

            _activeDecals.Clear();
        }

        /// <summary>
        /// 供自动化测试 cleanly 覆写池上限、材质与投影尺寸，避免反射。
        /// </summary>
        public void ConfigureForTesting(
            int? maxActiveDecals = null,
            Material[] splatterMaterials = null,
            Material[] deathPoolMaterials = null,
            float? splatterHoldDuration = null,
            float? deathPoolHoldDuration = null,
            float? deathPoolExpandDuration = null,
            float? deathPoolInitialScale = null,
            float? decalFadeOutDuration = null,
            float? wallRayMaxDistance = null,
            float? groundSplatterForwardMin = null,
            float? groundSplatterForwardMax = null,
            float? groundSplatterSideJitter = null)
        {
            if (maxActiveDecals.HasValue)
            {
                _maxActiveDecals = Mathf.Max(1, maxActiveDecals.Value);
                EnforceActiveCap();
            }

            if (splatterMaterials != null) _splatterMaterials = splatterMaterials;
            if (deathPoolMaterials != null) _deathPoolMaterials = deathPoolMaterials;
            if (splatterHoldDuration.HasValue) _splatterHoldDuration = Mathf.Max(0f, splatterHoldDuration.Value);
            if (deathPoolHoldDuration.HasValue) _deathPoolHoldDuration = Mathf.Max(0f, deathPoolHoldDuration.Value);
            if (deathPoolExpandDuration.HasValue) _deathPoolExpandDuration = Mathf.Max(0.01f, deathPoolExpandDuration.Value);
            if (deathPoolInitialScale.HasValue) _deathPoolInitialScale = Mathf.Clamp(deathPoolInitialScale.Value, 0.05f, 1f);
            if (decalFadeOutDuration.HasValue) _decalFadeOutDuration = Mathf.Max(0.05f, decalFadeOutDuration.Value);
            if (wallRayMaxDistance.HasValue) _wallRayMaxDistance = Mathf.Max(0.2f, wallRayMaxDistance.Value);
            if (groundSplatterForwardMin.HasValue) _groundSplatterForwardMin = Mathf.Max(0f, groundSplatterForwardMin.Value);
            if (groundSplatterForwardMax.HasValue) _groundSplatterForwardMax = Mathf.Max(0f, groundSplatterForwardMax.Value);
            if (groundSplatterSideJitter.HasValue) _groundSplatterSideJitter = Mathf.Max(0f, groundSplatterSideJitter.Value);
        }

        private void EnsurePoolsInitialized()
        {
            if (_poolsInitialized)
            {
                return;
            }

            _poolsInitialized = true;

            if (_decalPoolRoot == null)
            {
                var rootGo = new GameObject("BloodDecalPool");
                rootGo.transform.SetParent(transform, false);
                _decalPoolRoot = rootGo.transform;
            }

            int prewarm = Mathf.Clamp(_prewarmDecalCount, 0, Mathf.Max(1, _maxActiveDecals));
            for (int i = 0; i < prewarm; i++)
            {
                BloodDecalInstance inst = CreateDecalInstance(i);
                inst.DeactivateImmediate();
                _inactiveDecals.Push(inst);
            }

            int audioCount = Mathf.Max(1, _audioSourcePoolSize);
            _audioSources = new AudioSource[audioCount];
            for (int i = 0; i < audioCount; i++)
            {
                var sfxGo = new GameObject($"BloodSfxSource_{i}");
                sfxGo.transform.SetParent(transform, false);
                var src = sfxGo.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.minDistance = 2.5f;
                src.maxDistance = 28f;
                src.rolloffMode = AudioRolloffMode.Linear;
                _audioSources[i] = src;
            }
        }

        private BloodDecalInstance CreateDecalInstance(int index)
        {
            var go = new GameObject($"BloodDecal_{index:00}");
            go.transform.SetParent(_decalPoolRoot, false);
            var instance = go.AddComponent<BloodDecalInstance>();
            instance.OnExpired += HandleDecalExpired;
            return instance;
        }

        private BloodDecalInstance AcquireDecalInstance()
        {
            BloodDecalInstance instance = null;

            if (_activeDecals.Count >= _maxActiveDecals && _activeDecals.Count > 0)
            {
                // 环形复用：淘汰最旧的活跃血迹
                instance = _activeDecals[0];
                _activeDecals.RemoveAt(0);
                if (instance != null)
                {
                    instance.DeactivateImmediate();
                }
            }

            if (instance == null)
            {
                while (_inactiveDecals.Count > 0 && instance == null)
                {
                    instance = _inactiveDecals.Pop();
                }
            }

            if (instance == null)
            {
                instance = CreateDecalInstance(_activeDecals.Count + _inactiveDecals.Count);
            }

            _activeDecals.Add(instance);
            return instance;
        }

        private void EnforceActiveCap()
        {
            while (_activeDecals.Count > _maxActiveDecals)
            {
                BloodDecalInstance oldest = _activeDecals[0];
                _activeDecals.RemoveAt(0);
                if (oldest != null)
                {
                    oldest.DeactivateImmediate();
                    _inactiveDecals.Push(oldest);
                }
            }
        }

        private void SpawnDecalInternal(
            Material material,
            Vector3 position,
            Quaternion rotation,
            Vector3 targetSize,
            float initialScaleFactor,
            float expandDuration,
            float holdDuration,
            float fadeOutDuration,
            int drawOrder)
        {
            BloodDecalInstance instance = AcquireDecalInstance();
            instance.Activate(
                material,
                position,
                rotation,
                targetSize,
                initialScaleFactor,
                expandDuration,
                holdDuration,
                fadeOutDuration,
                drawOrder);
            _totalSpawnedDecals++;
        }

        private void HandleDecalExpired(BloodDecalInstance instance)
        {
            if (instance == null)
            {
                return;
            }

            int idx = _activeDecals.IndexOf(instance);
            if (idx >= 0)
            {
                _activeDecals.RemoveAt(idx);
            }

            if (!_inactiveDecals.Contains(instance))
            {
                _inactiveDecals.Push(instance);
            }
        }

        private bool TryRaycastStaticSurface(
            Vector3 origin,
            Vector3 direction,
            float maxDistance,
            Transform ignoredRoot,
            out RaycastHit bestHit)
        {
            bestHit = default;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _raycastBuffer,
                maxDistance,
                _surfaceLayerMask,
                QueryTriggerInteraction.Ignore);

            if (hitCount <= 0)
            {
                return false;
            }

            float closestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _raycastBuffer[i];
                Collider col = candidate.collider;
                if (col == null)
                {
                    continue;
                }

                if (ignoredRoot != null && col.transform.IsChildOf(ignoredRoot))
                {
                    continue;
                }

                if (col.GetComponentInParent<ZombieController>() != null ||
                    col.GetComponentInParent<PlayerController>() != null)
                {
                    continue;
                }

                if (candidate.distance < closestDist)
                {
                    closestDist = candidate.distance;
                    bestHit = candidate;
                    found = true;
                }
            }

            return found;
        }

        private static Vector3 ResolveHorizontalDirection(Vector3 hitDirection, Vector3 hitNormal)
        {
            Vector3 dir = new Vector3(hitDirection.x, 0f, hitDirection.z);
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = new Vector3(-hitNormal.x, 0f, -hitNormal.z);
            }

            if (dir.sqrMagnitude < 0.0001f)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }

            return dir.normalized;
        }

        private static Material PickRandomMaterial(Material[] materials)
        {
            if (materials == null || materials.Length == 0)
            {
                return null;
            }

            return materials[Random.Range(0, materials.Length)];
        }

        private static AudioClip PickRandomClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
            {
                return null;
            }

            return clips[Random.Range(0, clips.Length)];
        }

        private void PlayHitSfx(Vector3 worldPos)
        {
            if (Time.unscaledTime - _lastHitSfxTime < _hitSfxCooldown)
            {
                return;
            }

            AudioClip clip = PickRandomClip(_fleshHitClips);
            if (clip == null)
            {
                return;
            }

            _lastHitSfxTime = Time.unscaledTime;
            PlayClipAtPosition(clip, worldPos, _hitSfxVolume, Random.Range(0.92f, 1.08f));
        }

        private void PlayDeathSfx(Vector3 worldPos)
        {
            AudioClip fallClip = PickRandomClip(_deathGoreClips);
            if (fallClip != null)
            {
                PlayClipAtPosition(fallClip, worldPos, _deathSfxVolume, Random.Range(0.92f, 1.06f));
            }

            AudioClip dripClip = PickRandomClip(_bloodDripClips);
            if (dripClip != null)
            {
                PlayClipAtPosition(dripClip, worldPos, _deathSfxVolume * 0.65f, Random.Range(0.94f, 1.06f));
            }
        }

        private void PlayClipAtPosition(AudioClip clip, Vector3 worldPos, float volume, float pitch)
        {
            if (clip == null || _audioSources == null || _audioSources.Length == 0)
            {
                return;
            }

            AudioSource src = _audioSources[_nextAudioIndex];
            _nextAudioIndex = (_nextAudioIndex + 1) % _audioSources.Length;
            if (src == null)
            {
                return;
            }

            src.transform.position = worldPos;
            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
        }
    }
}
