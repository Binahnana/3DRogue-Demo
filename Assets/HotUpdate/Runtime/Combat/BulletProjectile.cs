using System;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 轻量级池化子弹实体，使用「窄墙射线阻挡 + 宽体 SphereCast 判敌」零 GC 检测防止高速穿模与隔墙打怪。
    /// </summary>
    public sealed class BulletProjectile : MonoBehaviour
    {
        /// <summary>默认核心高亮内芯缩放。</summary>
        public static readonly Vector3 DefaultCoreVisualScale = new Vector3(0.095f, 0.095f, 0.84f);

        /// <summary>默认外层加粗曳光弹体缩放。</summary>
        public static readonly Vector3 DefaultOuterVisualScale = new Vector3(0.165f, 0.165f, 0.94f);

        /// <summary>默认宽体判敌碰撞半径（米）。</summary>
        public const float DefaultHitRadius = 0.14f;

        private const int HitBufferSize = 12;
        private const int MaxTrackedHits = 8;

        private static Material s_sharedCoreMaterial;
        private static Material s_sharedOuterMaterial;
        private static Mesh s_sharedTracerMesh;

        [SerializeField, Min(0f)] private float _hitRadius = DefaultHitRadius;

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[HitBufferSize];
        private readonly RaycastHit[] _sphereHitBuffer = new RaycastHit[HitBufferSize];
        private readonly Collider[] _hitColliders = new Collider[MaxTrackedHits];

        private Vector3 _baseLocalScale = Vector3.one;
        private bool _baseScaleCaptured;
        private Vector3 _direction;
        private float _speed;
        private float _maxDistance;
        private float _traveledDistance;
        private float _damage;
        private int _remainingPierceCount;
        private int _hitColliderCount;
        private LayerMask _hitMask;
        private Transform _ignoredRoot;
        private Action<BulletProjectile> _onRelease;
        private Action<RaycastHit, float> _onHit;
        private bool _isActive;

        /// <summary>当前子弹生效的判敌碰撞半径（米）。</summary>
        public float HitRadius => _hitRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            if (s_sharedCoreMaterial != null)
            {
                Destroy(s_sharedCoreMaterial);
                s_sharedCoreMaterial = null;
            }

            if (s_sharedOuterMaterial != null)
            {
                Destroy(s_sharedOuterMaterial);
                s_sharedOuterMaterial = null;
            }

            s_sharedTracerMesh = null;
        }

        private void Awake()
        {
            CaptureBaseScaleIfNeeded();
        }

        /// <summary>
        /// 设置发射者根变换，射线检测时自动忽略其自身及子级碰撞体。
        /// </summary>
        public void SetIgnoredRoot(Transform ignoredRoot)
        {
            _ignoredRoot = ignoredRoot;
        }

        /// <summary>
        /// 启动子弹飞行。
        /// </summary>
        public void Launch(
            Vector3 origin,
            Vector3 direction,
            float speed,
            float maxDistance,
            float damage,
            LayerMask hitMask,
            Action<BulletProjectile> onRelease,
            Action<RaycastHit, float> onHit = null,
            int pierceCount = 0,
            float hitRadius = DefaultHitRadius,
            float visualScaleMultiplier = 1f)
        {
            CaptureBaseScaleIfNeeded();

            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            _speed = speed;
            _maxDistance = maxDistance;
            _traveledDistance = 0f;
            _damage = damage;
            _remainingPierceCount = Mathf.Max(0, pierceCount);
            _hitRadius = Mathf.Max(0f, hitRadius);
            _hitColliderCount = 0;
            _hitMask = hitMask;
            _onRelease = onRelease;
            _onHit = onHit;
            _isActive = true;

            float scaleMul = Mathf.Max(0.25f, visualScaleMultiplier);
            transform.localScale = _baseLocalScale * scaleMul;
            transform.SetPositionAndRotation(origin, Quaternion.LookRotation(_direction, Vector3.up));
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!_isActive)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            float stepDistance = _speed * dt;
            float remaining = _maxDistance - _traveledDistance;
            if (stepDistance > remaining)
            {
                stepDistance = remaining;
            }

            Vector3 currentPos = transform.position;
            if (TryFindClosestHit(currentPos, _direction, stepDistance, out RaycastHit closestHit))
            {
                transform.position = closestHit.point;
                var hitCallback = _onHit;
                float hitDamage = _damage;
                bool canPierce = _remainingPierceCount > 0 && IsDamageableHit(closestHit.collider);
                if (canPierce)
                {
                    _remainingPierceCount--;
                    RecordHitCollider(closestHit.collider);
                    hitCallback?.Invoke(closestHit, hitDamage);
                    _traveledDistance += Mathf.Max(0f, closestHit.distance);
                    if (_traveledDistance >= _maxDistance)
                    {
                        ReleaseSelf();
                    }
                    return;
                }

                ReleaseSelf();
                hitCallback?.Invoke(closestHit, hitDamage);
                return;
            }

            transform.position = currentPos + _direction * stepDistance;
            _traveledDistance += stepDistance;

            if (_traveledDistance >= _maxDistance)
            {
                ReleaseSelf();
            }
        }

        private bool TryFindClosestHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit closestHit)
        {
            closestHit = default;

            bool hasDirectHit = false;
            RaycastHit directHit = default;
            float bestDirectDist = float.MaxValue;

            bool hasWallHit = false;
            float wallDist = distance;

            int rayCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _hitBuffer,
                distance,
                _hitMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < rayCount; i++)
            {
                RaycastHit hit = _hitBuffer[i];
                if (!IsValidHitCandidate(hit.collider))
                {
                    continue;
                }

                bool isDamageable = IsDamageableHit(hit.collider);
                if (!isDamageable && hit.distance < wallDist)
                {
                    hasWallHit = true;
                    wallDist = hit.distance;
                }

                if (hit.distance < bestDirectDist)
                {
                    bestDirectDist = hit.distance;
                    directHit = hit;
                    hasDirectHit = true;
                }
            }

            // 宽体判敌：仅检测可伤害目标，且距离不超过窄墙阻挡距离，杜绝隔墙穿模打怪。
            if (_hitRadius > 0.001f)
            {
                float maxSearchDist = hasWallHit ? Mathf.Max(0f, wallDist) : distance;
                int sphereCount = Physics.SphereCastNonAlloc(
                    origin,
                    _hitRadius,
                    direction,
                    _sphereHitBuffer,
                    maxSearchDist,
                    _hitMask,
                    QueryTriggerInteraction.Ignore);

                bool hasEnemySphereHit = false;
                RaycastHit bestEnemyHit = default;
                float bestEnemyDist = float.MaxValue;

                for (int i = 0; i < sphereCount; i++)
                {
                    RaycastHit hit = _sphereHitBuffer[i];
                    if (!IsValidHitCandidate(hit.collider) || !IsDamageableHit(hit.collider))
                    {
                        continue;
                    }

                    if (hasWallHit && hit.distance > wallDist)
                    {
                        continue;
                    }

                    // 严格几何防隔墙校验：任意角度射线被非可伤害墙体阻挡时跳过该敌方候选。
                    if (hit.distance > 0.0001f &&
                        Physics.Linecast(origin, hit.point, out RaycastHit blockHit, _hitMask, QueryTriggerInteraction.Ignore) &&
                        blockHit.collider != null &&
                        IsValidHitCandidate(blockHit.collider) &&
                        !IsDamageableHit(blockHit.collider))
                    {
                        continue;
                    }

                    if (hit.distance < bestEnemyDist)
                    {
                        bestEnemyDist = hit.distance;
                        bestEnemyHit = hit;
                        hasEnemySphereHit = true;
                    }
                }

                if (hasEnemySphereHit)
                {
                    if (bestEnemyHit.distance <= 0.0001f)
                    {
                        bestEnemyHit.point = origin;
                        if (bestEnemyHit.normal.sqrMagnitude < 0.0001f)
                        {
                            bestEnemyHit.normal = -direction;
                        }
                    }

                    if (!hasDirectHit || IsDamageableHit(directHit.collider) || bestEnemyHit.distance <= bestDirectDist)
                    {
                        closestHit = bestEnemyHit;
                        return true;
                    }
                }
            }

            if (hasDirectHit)
            {
                closestHit = directHit;
                return true;
            }

            return false;
        }

        private bool IsValidHitCandidate(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            if (_ignoredRoot != null && col.transform.IsChildOf(_ignoredRoot))
            {
                return false;
            }

            return !HasAlreadyHit(col);
        }

        private bool IsDamageableHit(Collider col)
        {
            return col != null && col.GetComponentInParent<IDamageable>() != null;
        }

        private bool HasAlreadyHit(Collider col)
        {
            for (int i = 0; i < _hitColliderCount; i++)
            {
                if (_hitColliders[i] == col)
                {
                    return true;
                }
            }

            return false;
        }

        private void RecordHitCollider(Collider col)
        {
            if (col == null || _hitColliderCount >= _hitColliders.Length)
            {
                return;
            }

            _hitColliders[_hitColliderCount++] = col;
        }

        private void CaptureBaseScaleIfNeeded()
        {
            if (_baseScaleCaptured)
            {
                return;
            }

            _baseLocalScale = transform.localScale;
            _baseScaleCaptured = true;
        }

        private void ReleaseSelf()
        {
            if (!_isActive)
            {
                return;
            }

            _isActive = false;
            _ignoredRoot = null;
            _remainingPierceCount = 0;
            if (_baseScaleCaptured)
            {
                transform.localScale = _baseLocalScale;
            }

            for (int i = 0; i < _hitColliderCount; i++)
            {
                _hitColliders[i] = null;
            }
            _hitColliderCount = 0;
            var releaseCallback = _onRelease;
            _onRelease = null;
            _onHit = null;

            gameObject.SetActive(false);
            releaseCallback?.Invoke(this);
        }

        /// <summary>
        /// 运行时创建双层加粗默认曳光弹视觉实例（无 Collider，共享静态材质避免泄漏）。
        /// </summary>
        public static BulletProjectile CreateDefaultBullet(Transform parent)
        {
            EnsureSharedTracerAssets();

            var go = new GameObject("Bullet_Tracer");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            // 外层加粗暖金曳光壳
            var outerGo = new GameObject("TracerVisual");
            outerGo.transform.SetParent(go.transform, false);
            outerGo.transform.localPosition = new Vector3(0f, 0f, -0.32f);
            outerGo.transform.localRotation = Quaternion.identity;
            outerGo.transform.localScale = DefaultOuterVisualScale;

            var outerFilter = outerGo.AddComponent<MeshFilter>();
            outerFilter.sharedMesh = s_sharedTracerMesh;

            var outerRenderer = outerGo.AddComponent<MeshRenderer>();
            if (s_sharedOuterMaterial != null)
            {
                outerRenderer.sharedMaterial = s_sharedOuterMaterial;
            }
            outerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outerRenderer.receiveShadows = false;

            // 内层亮白金高对比芯
            var coreGo = new GameObject("TracerCore");
            coreGo.transform.SetParent(go.transform, false);
            coreGo.transform.localPosition = new Vector3(0f, 0f, -0.26f);
            coreGo.transform.localRotation = Quaternion.identity;
            coreGo.transform.localScale = DefaultCoreVisualScale;

            var coreFilter = coreGo.AddComponent<MeshFilter>();
            coreFilter.sharedMesh = s_sharedTracerMesh;

            var coreRenderer = coreGo.AddComponent<MeshRenderer>();
            if (s_sharedCoreMaterial != null)
            {
                coreRenderer.sharedMaterial = s_sharedCoreMaterial;
            }
            coreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            coreRenderer.receiveShadows = false;

            var projectile = go.AddComponent<BulletProjectile>();
            go.SetActive(false);
            return projectile;
        }

        private static void EnsureSharedTracerAssets()
        {
            if (s_sharedTracerMesh == null)
            {
                var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tempCube.SetActive(false);
                s_sharedTracerMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tempCube);
            }

            if (s_sharedCoreMaterial == null)
            {
                s_sharedCoreMaterial = CreateUnlitMaterial("BulletTracerCore_RuntimeMat", new Color(1.55f, 1.42f, 1.00f, 1f), transparent: false);
            }

            if (s_sharedOuterMaterial == null)
            {
                s_sharedOuterMaterial = CreateUnlitMaterial("BulletTracerOuter_RuntimeMat", new Color(1f, 0.72f, 0.14f, 0.45f), transparent: true);
            }
        }

        private static Material CreateUnlitMaterial(string matName, Color color, bool transparent)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader)
            {
                name = matName
            };

            if (transparent)
            {
                if (mat.HasProperty("_Surface"))
                {
                    mat.SetFloat("_Surface", 1f);
                }

                if (mat.HasProperty("_Blend"))
                {
                    mat.SetFloat("_Blend", 0f);
                }

                if (mat.HasProperty("_AlphaClip"))
                {
                    mat.SetFloat("_AlphaClip", 0f);
                }

                if (mat.HasProperty("_SrcBlend"))
                {
                    mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                }

                if (mat.HasProperty("_DstBlend"))
                {
                    mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                }

                if (mat.HasProperty("_ZWrite"))
                {
                    mat.SetFloat("_ZWrite", 0f);
                }

                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }

            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }

            return mat;
        }
    }
}
