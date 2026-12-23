using System;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 轻量级池化子弹实体，使用每帧线段射线检测防止高速穿模。
    /// </summary>
    public sealed class BulletProjectile : MonoBehaviour
    {
        private const int HitBufferSize = 8;
        private const int MaxTrackedHits = 8;

        private static Material s_sharedTracerMaterial;
        private static Mesh s_sharedTracerMesh;

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[HitBufferSize];
        private readonly Collider[] _hitColliders = new Collider[MaxTrackedHits];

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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            if (s_sharedTracerMaterial != null)
            {
                Destroy(s_sharedTracerMaterial);
                s_sharedTracerMaterial = null;
            }

            s_sharedTracerMesh = null;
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
            int pierceCount = 0)
        {
            _direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            _speed = speed;
            _maxDistance = maxDistance;
            _traveledDistance = 0f;
            _damage = damage;
            _remainingPierceCount = Mathf.Max(0, pierceCount);
            _hitColliderCount = 0;
            _hitMask = hitMask;
            _onRelease = onRelease;
            _onHit = onHit;
            _isActive = true;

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
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _hitBuffer,
                distance,
                _hitMask,
                QueryTriggerInteraction.Ignore);

            if (hitCount <= 0)
            {
                return false;
            }

            bool found = false;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                var hit = _hitBuffer[i];
                if (hit.collider == null)
                {
                    continue;
                }

                if (_ignoredRoot != null && hit.transform.IsChildOf(_ignoredRoot))
                {
                    continue;
                }

                if (HasAlreadyHit(hit.collider))
                {
                    continue;
                }

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    closestHit = hit;
                    found = true;
                }
            }

            return found;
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

        private void ReleaseSelf()
        {
            if (!_isActive)
            {
                return;
            }

            _isActive = false;
            _ignoredRoot = null;
            _remainingPierceCount = 0;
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
        /// 运行时创建默认曳光弹视觉实例（无 Collider，共享静态材质避免泄漏）。
        /// </summary>
        public static BulletProjectile CreateDefaultBullet(Transform parent)
        {
            EnsureSharedTracerAssets();

            var go = new GameObject("Bullet_Tracer");
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var visualGo = new GameObject("TracerVisual");
            visualGo.transform.SetParent(go.transform, false);
            visualGo.transform.localPosition = new Vector3(0f, 0f, -0.22f);
            visualGo.transform.localRotation = Quaternion.identity;
            visualGo.transform.localScale = new Vector3(0.045f, 0.045f, 0.55f);

            var filter = visualGo.AddComponent<MeshFilter>();
            filter.sharedMesh = s_sharedTracerMesh;

            var renderer = visualGo.AddComponent<MeshRenderer>();
            if (s_sharedTracerMaterial != null)
            {
                renderer.sharedMaterial = s_sharedTracerMaterial;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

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

            if (s_sharedTracerMaterial == null)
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

                if (shader != null)
                {
                    s_sharedTracerMaterial = new Material(shader)
                    {
                        name = "BulletTracer_RuntimeMat"
                    };

                    Color tracerColor = new Color(1f, 0.85f, 0.3f, 1f);
                    if (s_sharedTracerMaterial.HasProperty("_BaseColor"))
                    {
                        s_sharedTracerMaterial.SetColor("_BaseColor", tracerColor);
                    }

                    if (s_sharedTracerMaterial.HasProperty("_Color"))
                    {
                        s_sharedTracerMaterial.SetColor("_Color", tracerColor);
                    }
                }
            }
        }
    }
}
