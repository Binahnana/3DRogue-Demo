using System;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 池化击杀掉落血包实体：支持低血量自动磁吸、浮动旋转表现、超时回池与零外部资源默认外观。
    /// </summary>
    public sealed class HealthPickupItem : MonoBehaviour
    {
        private const float VisualBaseHeight = 0.45f;
        private const float BobAmplitude = 0.12f;
        private const float BobFrequency = 3.2f;
        private const float RotateSpeed = 90f;
        private const float CollectRadius = 0.75f;
        private const float MagnetSpeed = 9.5f;

        private static Mesh s_sharedCubeMesh;
        private static Material s_sharedCrossMaterial;
        private static Material s_sharedBodyMaterial;

        private Transform _targetTransform;
        private PlayerHealth _targetHealth;
        private Transform _visualRoot;
        private Action<HealthPickupItem> _onRelease;
        private float _healAmount;
        private float _magnetRadius;
        private float _lifeTime;
        private float _elapsedTime;
        private float _bobPhase;
        private Vector3 _basePosition;
        private bool _isActive;
        private bool _isMagnetizing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            if (s_sharedCrossMaterial != null)
            {
                Destroy(s_sharedCrossMaterial);
                s_sharedCrossMaterial = null;
            }

            if (s_sharedBodyMaterial != null)
            {
                Destroy(s_sharedBodyMaterial);
                s_sharedBodyMaterial = null;
            }

            s_sharedCubeMesh = null;
        }

        /// <summary>
        /// 激活并初始化血包掉落实例。
        /// </summary>
        public void Activate(
            Vector3 worldPosition,
            float healAmount,
            float magnetRadius,
            float lifeTime,
            Transform targetTransform,
            PlayerHealth targetHealth,
            Action<HealthPickupItem> onRelease)
        {
            _basePosition = new Vector3(worldPosition.x, VisualBaseHeight, worldPosition.z);
            transform.position = _basePosition;
            _healAmount = Mathf.Max(1f, healAmount);
            _magnetRadius = Mathf.Max(0.5f, magnetRadius);
            _lifeTime = Mathf.Max(1f, lifeTime);
            _targetTransform = targetTransform;
            _targetHealth = targetHealth;
            _onRelease = onRelease;
            _elapsedTime = 0f;
            _bobPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            _isMagnetizing = false;
            _isActive = true;

            if (_visualRoot != null)
            {
                _visualRoot.localPosition = Vector3.zero;
                _visualRoot.localRotation = Quaternion.identity;
                _visualRoot.gameObject.SetActive(true);
            }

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

            _elapsedTime += dt;
            if (_elapsedTime >= _lifeTime)
            {
                ReleaseSelf();
                return;
            }

            // 临近过期（最后 3 秒）闪烁提示
            if (_visualRoot != null)
            {
                float remaining = _lifeTime - _elapsedTime;
                if (remaining < 3f)
                {
                    bool visible = Mathf.FloorToInt(remaining * 8f) % 2 == 0;
                    _visualRoot.gameObject.SetActive(visible);
                }
                else if (!_visualRoot.gameObject.activeSelf)
                {
                    _visualRoot.gameObject.SetActive(true);
                }

                float bobOffset = Mathf.Sin((_elapsedTime * BobFrequency) + _bobPhase) * BobAmplitude;
                _visualRoot.localPosition = new Vector3(0f, bobOffset, 0f);
                _visualRoot.Rotate(0f, RotateSpeed * dt, 0f, Space.Self);
            }

            if (_targetTransform == null || _targetHealth == null || !_targetHealth.IsAlive)
            {
                return;
            }

            // 满血时不磁吸不浪费血包
            bool needsHeal = _targetHealth.CurrentHealth < _targetHealth.MaxHealth - 0.1f;
            if (!needsHeal)
            {
                _isMagnetizing = false;
                return;
            }

            Vector3 targetPos = new Vector3(_targetTransform.position.x, VisualBaseHeight, _targetTransform.position.z);
            Vector3 toPlayer = targetPos - transform.position;
            float sqrDist = toPlayer.sqrMagnitude;

            if (sqrDist <= CollectRadius * CollectRadius)
            {
                _targetHealth.Heal(_healAmount);
                ReleaseSelf();
                return;
            }

            if (_isMagnetizing || sqrDist <= _magnetRadius * _magnetRadius)
            {
                _isMagnetizing = true;
                float dist = Mathf.Sqrt(sqrDist);
                float pullSpeed = MagnetSpeed * Mathf.Lerp(1.35f, 0.9f, Mathf.Clamp01(dist / Mathf.Max(0.1f, _magnetRadius)));
                transform.position = Vector3.MoveTowards(transform.position, targetPos, pullSpeed * dt);
            }
        }

        private void ReleaseSelf()
        {
            if (!_isActive)
            {
                return;
            }

            _isActive = false;
            _targetTransform = null;
            _targetHealth = null;
            _isMagnetizing = false;

            var callback = _onRelease;
            _onRelease = null;

            gameObject.SetActive(false);
            callback?.Invoke(this);
        }

        /// <summary>
        /// 运行时创建默认绿白十字医疗包外观（无 Collider、共享静态材质与 Mesh 零泄漏）。
        /// </summary>
        public static HealthPickupItem CreateDefaultPickup(Transform parent)
        {
            EnsureSharedAssets();

            var root = new GameObject("HealthPickup");
            if (parent != null)
            {
                root.transform.SetParent(parent, false);
            }

            var visualGo = new GameObject("VisualRoot");
            visualGo.transform.SetParent(root.transform, false);

            // 白色小药箱本体
            CreateMeshPart("Body", visualGo.transform, Vector3.zero, new Vector3(0.46f, 0.34f, 0.34f), s_sharedBodyMaterial);
            // 顶部与前后亮绿十字
            CreateMeshPart("CrossH", visualGo.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.28f, 0.38f, 0.09f), s_sharedCrossMaterial);
            CreateMeshPart("CrossV", visualGo.transform, new Vector3(0f, 0.02f, 0f), new Vector3(0.09f, 0.38f, 0.28f), s_sharedCrossMaterial);
            CreateMeshPart("CrossSideH", visualGo.transform, new Vector3(0f, 0f, 0f), new Vector3(0.50f, 0.09f, 0.22f), s_sharedCrossMaterial);
            CreateMeshPart("CrossSideV", visualGo.transform, new Vector3(0f, 0f, 0f), new Vector3(0.50f, 0.22f, 0.09f), s_sharedCrossMaterial);

            var item = root.AddComponent<HealthPickupItem>();
            item._visualRoot = visualGo.transform;
            root.SetActive(false);
            return item;
        }

        private static void CreateMeshPart(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = s_sharedCubeMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void EnsureSharedAssets()
        {
            if (s_sharedCubeMesh == null)
            {
                var tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tempCube.SetActive(false);
                s_sharedCubeMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tempCube);
            }

            if (s_sharedBodyMaterial == null)
            {
                s_sharedBodyMaterial = CreateUnlitMaterial("HealthPickupBody_RuntimeMat", new Color(0.95f, 0.97f, 1f, 1f));
            }

            if (s_sharedCrossMaterial == null)
            {
                s_sharedCrossMaterial = CreateUnlitMaterial("HealthPickupCross_RuntimeMat", new Color(0.18f, 0.88f, 0.45f, 1f));
            }
        }

        private static Material CreateUnlitMaterial(string matName, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader) { name = matName };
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
