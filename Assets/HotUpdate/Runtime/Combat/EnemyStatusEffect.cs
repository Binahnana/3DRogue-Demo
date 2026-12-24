using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 敌人负面状态组件（灼烧 / 剧毒 / 减速）：
    /// 按需挂载在受击敌人上，使用 MaterialPropertyBlock 为怪物模型整体染色（橙红灼烧/毒绿剧毒/冰蓝减速），
    /// 并辅以头顶发光状态球区分多层/多状态叠加；死亡或回池时自动清空状态并还原模型颜色与移速。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyStatusEffect : MonoBehaviour
    {
        private const float TickInterval = 0.5f;
        private const int MaxBurnStacks = 5;
        private const int MaxPoisonStacks = 8;
        private const float MaxSlowRatio = 0.60f;
        private const float IndicatorHeightOffset = 2.02f;
        private const float IndicatorSpacing = 0.24f;
        private const float TintBlendStrength = 0.68f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color BurnTintColor = new Color(1.0f, 0.42f, 0.08f, 1f);
        private static readonly Color PoisonTintColor = new Color(0.28f, 0.92f, 0.36f, 1f);
        private static readonly Color SlowTintColor = new Color(0.25f, 0.78f, 1.0f, 1f);

        private static Mesh s_indicatorMesh;
        private static Material s_burnMaterial;
        private static Material s_poisonMaterial;
        private static Material s_slowMaterial;

        private IDamageable _damageable;
        private ZombieController _zombieController;
        private GameObject _lastAttacker;
        private PlayerUpgradeState _attackerUpgrades;

        private Renderer[] _bodyRenderers;
        private Color[] _originalBaseColors;
        private Color[] _originalColors;
        private bool[] _hasBaseColorProp;
        private bool[] _hasColorProp;
        private MaterialPropertyBlock _propertyBlock;
        private bool _isBodyTinted;

        private int _burnStacks;
        private float _burnDamagePerSecond;
        private float _burnRemaining;

        private int _poisonStacks;
        private float _poisonDamagePerSecond;
        private float _poisonRemaining;

        private float _slowRatio;
        private float _slowRemaining;

        private float _tickTimer;

        private Transform _indicatorRoot;
        private Transform _burnBadge;
        private Transform _poisonBadge;
        private Transform _slowBadge;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCache()
        {
            if (s_burnMaterial != null) { Destroy(s_burnMaterial); s_burnMaterial = null; }
            if (s_poisonMaterial != null) { Destroy(s_poisonMaterial); s_poisonMaterial = null; }
            if (s_slowMaterial != null) { Destroy(s_slowMaterial); s_slowMaterial = null; }
            s_indicatorMesh = null;
        }

        /// <summary>当前是否处于灼烧状态。</summary>
        public bool IsBurning => _burnRemaining > 0f && _burnStacks > 0;

        /// <summary>当前是否处于中毒状态。</summary>
        public bool IsPoisoned => _poisonRemaining > 0f && _poisonStacks > 0;

        /// <summary>当前是否处于减速状态。</summary>
        public bool IsSlowed => _slowRemaining > 0f && _slowRatio > 0.001f;

        /// <summary>当前是否同时处于灼烧与中毒状态（可触发毒火爆燃）。</summary>
        public bool HasDualDot => IsBurning && IsPoisoned;

        /// <summary>当前灼烧每秒伤害。</summary>
        public float BurnDps => _burnDamagePerSecond;

        /// <summary>当前中毒每秒伤害。</summary>
        public float PoisonDps => _poisonDamagePerSecond;

        /// <summary>当前减速比例（0~0.6）。</summary>
        public float SlowRatio => _slowRatio;

        /// <summary>为目标施加灼烧效果（自动挂载组件、将模型染为橙红并刷新头顶标识）。</summary>
        public static EnemyStatusEffect ApplyBurn(
            GameObject target,
            float dpsPerStack,
            float duration,
            GameObject attacker,
            PlayerUpgradeState attackerUpgrades)
        {
            EnemyStatusEffect status = GetOrCreate(target);
            if (status == null || dpsPerStack <= 0f || duration <= 0f)
            {
                return null;
            }

            status.AddBurn(dpsPerStack, duration, attacker, attackerUpgrades);
            return status;
        }

        /// <summary>为目标施加剧毒效果（自动挂载组件、将模型染为毒绿并刷新头顶标识）。</summary>
        public static EnemyStatusEffect ApplyPoison(
            GameObject target,
            float dpsPerStack,
            float duration,
            GameObject attacker,
            PlayerUpgradeState attackerUpgrades)
        {
            EnemyStatusEffect status = GetOrCreate(target);
            if (status == null || dpsPerStack <= 0f || duration <= 0f)
            {
                return null;
            }

            status.AddPoison(dpsPerStack, duration, attacker, attackerUpgrades);
            return status;
        }

        /// <summary>为目标施加减速效果（自动挂载组件、降低移速、将模型染为冰蓝并刷新头顶标识）。</summary>
        public static EnemyStatusEffect ApplySlow(
            GameObject target,
            float slowRatio,
            float duration,
            GameObject attacker,
            PlayerUpgradeState attackerUpgrades)
        {
            EnemyStatusEffect status = GetOrCreate(target);
            if (status == null || slowRatio <= 0f || duration <= 0f)
            {
                return null;
            }

            status.AddSlow(slowRatio, duration, attacker, attackerUpgrades);
            return status;
        }

        private static EnemyStatusEffect GetOrCreate(GameObject target)
        {
            if (target == null)
            {
                return null;
            }

            IDamageable damageable = target.GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive)
            {
                return null;
            }

            Component dmgComp = damageable as Component;
            GameObject host = dmgComp != null ? dmgComp.gameObject : target;
            EnemyStatusEffect status = host.GetComponent<EnemyStatusEffect>();
            if (status == null)
            {
                status = host.AddComponent<EnemyStatusEffect>();
            }

            status._damageable = damageable;
            if (status._zombieController == null)
            {
                status._zombieController = host.GetComponent<ZombieController>();
            }

            return status;
        }

        private void Awake()
        {
            _damageable = GetComponent<IDamageable>();
            _zombieController = GetComponent<ZombieController>();
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void Update()
        {
            if (_damageable == null || !_damageable.IsAlive)
            {
                ClearAll();
                return;
            }

            if (!IsBurning && !IsPoisoned && !IsSlowed)
            {
                UpdateVisualFeedback(0f);
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_burnRemaining > 0f)
            {
                _burnRemaining -= dt;
                if (_burnRemaining <= 0f)
                {
                    _burnRemaining = 0f;
                    _burnStacks = 0;
                    _burnDamagePerSecond = 0f;
                }
            }

            if (_poisonRemaining > 0f)
            {
                _poisonRemaining -= dt;
                if (_poisonRemaining <= 0f)
                {
                    _poisonRemaining = 0f;
                    _poisonStacks = 0;
                    _poisonDamagePerSecond = 0f;
                }
            }

            if (_slowRemaining > 0f)
            {
                _slowRemaining -= dt;
                if (_slowRemaining <= 0f)
                {
                    _slowRemaining = 0f;
                    _slowRatio = 0f;
                    ApplySpeedMultiplierToHost();
                }
            }

            UpdateVisualFeedback(Time.time);

            if (!IsBurning && !IsPoisoned)
            {
                _tickTimer = 0f;
                return;
            }

            _tickTimer += dt;
            if (_tickTimer < TickInterval)
            {
                return;
            }

            _tickTimer -= TickInterval;
            ApplyDotTick();
        }

        private void AddBurn(float dpsPerStack, float duration, GameObject attacker, PlayerUpgradeState attackerUpgrades)
        {
            _lastAttacker = attacker;
            _attackerUpgrades = attackerUpgrades;

            _burnStacks = Mathf.Min(MaxBurnStacks, _burnStacks + 1);
            _burnDamagePerSecond = Mathf.Max(_burnDamagePerSecond, dpsPerStack * _burnStacks);
            _burnRemaining = Mathf.Max(_burnRemaining, duration);
            EnsureBodyRenderersCached();
            EnsureIndicatorObjects();
            UpdateVisualFeedback(Time.time);
        }

        private void AddPoison(float dpsPerStack, float duration, GameObject attacker, PlayerUpgradeState attackerUpgrades)
        {
            _lastAttacker = attacker;
            _attackerUpgrades = attackerUpgrades;

            _poisonStacks = Mathf.Min(MaxPoisonStacks, _poisonStacks + 1);
            _poisonDamagePerSecond = Mathf.Max(_poisonDamagePerSecond, dpsPerStack * _poisonStacks);
            _poisonRemaining = Mathf.Max(_poisonRemaining, duration);
            EnsureBodyRenderersCached();
            EnsureIndicatorObjects();
            UpdateVisualFeedback(Time.time);
        }

        private void AddSlow(float slowRatio, float duration, GameObject attacker, PlayerUpgradeState attackerUpgrades)
        {
            _lastAttacker = attacker;
            _attackerUpgrades = attackerUpgrades;

            _slowRatio = Mathf.Clamp(Mathf.Max(_slowRatio, slowRatio), 0f, MaxSlowRatio);
            _slowRemaining = Mathf.Max(_slowRemaining, duration);
            ApplySpeedMultiplierToHost();
            EnsureBodyRenderersCached();
            EnsureIndicatorObjects();
            UpdateVisualFeedback(Time.time);
        }

        private void ApplySpeedMultiplierToHost()
        {
            if (_zombieController != null)
            {
                float mul = IsSlowed ? (1f - _slowRatio) : 1f;
                _zombieController.SetExternalSpeedMultiplier(mul);
            }
        }

        private void ApplyDotTick()
        {
            if (_damageable == null || !_damageable.IsAlive)
            {
                ClearAll();
                return;
            }

            float totalDps = 0f;
            if (IsBurning) totalDps += _burnDamagePerSecond;
            if (IsPoisoned) totalDps += _poisonDamagePerSecond;

            if (totalDps <= 0f)
            {
                return;
            }

            // 炼狱毒火觉醒：同时灼烧与中毒时 DoT 伤害翻倍。
            if (HasDualDot && _attackerUpgrades != null && _attackerUpgrades.GetStackCount(UpgradeId.ElementalFusion) > 0)
            {
                totalDps *= 2f;
            }

            float tickDamage = totalDps * TickInterval;
            Vector3 hitPoint = transform.position + Vector3.up * 0.9f;
            var info = new DamageInfo(tickDamage, hitPoint, Vector3.zero, Vector3.up, _lastAttacker);
            _damageable.TakeDamage(in info);
        }

        private void UpdateVisualFeedback(float timeNow)
        {
            UpdateBodyTint(timeNow);
            UpdateIndicators(timeNow);
        }

        private void EnsureBodyRenderersCached()
        {
            if (_bodyRenderers != null)
            {
                return;
            }

            Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
            int count = 0;
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null)
                {
                    continue;
                }

                if (_indicatorRoot != null && r.transform.IsChildOf(_indicatorRoot))
                {
                    continue;
                }

                if (r is SkinnedMeshRenderer || r is MeshRenderer)
                {
                    count++;
                }
            }

            _bodyRenderers = new Renderer[count];
            _originalBaseColors = new Color[count];
            _originalColors = new Color[count];
            _hasBaseColorProp = new bool[count];
            _hasColorProp = new bool[count];
            _propertyBlock = new MaterialPropertyBlock();

            int idx = 0;
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null || (_indicatorRoot != null && r.transform.IsChildOf(_indicatorRoot)))
                {
                    continue;
                }

                if (!(r is SkinnedMeshRenderer || r is MeshRenderer))
                {
                    continue;
                }

                _bodyRenderers[idx] = r;
                Material mat = r.sharedMaterial;
                if (mat != null)
                {
                    bool hasBase = mat.HasProperty(BaseColorId);
                    bool hasCol = mat.HasProperty(ColorId);
                    _hasBaseColorProp[idx] = hasBase;
                    _hasColorProp[idx] = hasCol;
                    _originalBaseColors[idx] = hasBase ? mat.GetColor(BaseColorId) : Color.white;
                    _originalColors[idx] = hasCol ? mat.GetColor(ColorId) : Color.white;
                }
                else
                {
                    _originalBaseColors[idx] = Color.white;
                    _originalColors[idx] = Color.white;
                }

                idx++;
            }
        }

        private void UpdateBodyTint(float timeNow)
        {
            if (_bodyRenderers == null || _bodyRenderers.Length == 0 || _propertyBlock == null)
            {
                return;
            }

            int activeCount = (IsBurning ? 1 : 0) + (IsPoisoned ? 1 : 0) + (IsSlowed ? 1 : 0);
            if (activeCount == 0)
            {
                ClearBodyTint();
                return;
            }

            // 混合所有激活的负面状态色调（单灼烧为纯正暖橙色）。
            Color targetTint = Color.black;
            if (IsBurning) targetTint += BurnTintColor;
            if (IsPoisoned) targetTint += PoisonTintColor;
            if (IsSlowed) targetTint += SlowTintColor;
            targetTint /= activeCount;
            targetTint.a = 1f;

            float pulse = TintBlendStrength + 0.12f * Mathf.Sin(timeNow * 8f);
            float blend = Mathf.Clamp(pulse, 0.45f, 0.85f);

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer r = _bodyRenderers[i];
                if (r == null)
                {
                    continue;
                }

                r.GetPropertyBlock(_propertyBlock);
                if (_hasBaseColorProp[i])
                {
                    Color blended = Color.Lerp(_originalBaseColors[i], targetTint, blend);
                    blended.a = _originalBaseColors[i].a;
                    _propertyBlock.SetColor(BaseColorId, blended);
                }
                if (_hasColorProp[i])
                {
                    Color blended = Color.Lerp(_originalColors[i], targetTint, blend);
                    blended.a = _originalColors[i].a;
                    _propertyBlock.SetColor(ColorId, blended);
                }
                r.SetPropertyBlock(_propertyBlock);
            }

            _isBodyTinted = true;
        }

        private void ClearBodyTint()
        {
            if (!_isBodyTinted || _bodyRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer r = _bodyRenderers[i];
                if (r != null)
                {
                    r.SetPropertyBlock(null);
                }
            }

            _isBodyTinted = false;
        }

        private void EnsureIndicatorObjects()
        {
            if (_indicatorRoot != null)
            {
                return;
            }

            EnsureSharedAssets();

            GameObject rootGo = new GameObject("StatusIndicators");
            rootGo.transform.SetParent(transform, false);
            rootGo.transform.localPosition = new Vector3(0f, IndicatorHeightOffset, 0f);
            _indicatorRoot = rootGo.transform;

            _burnBadge = CreateBadge("BurnOrb", _indicatorRoot, s_burnMaterial);
            _poisonBadge = CreateBadge("PoisonOrb", _indicatorRoot, s_poisonMaterial);
            _slowBadge = CreateBadge("SlowOrb", _indicatorRoot, s_slowMaterial);
        }

        private static Transform CreateBadge(string name, Transform parent, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.SetActive(false);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = s_indicatorMesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (mat != null)
            {
                mr.sharedMaterial = mat;
            }
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private void UpdateIndicators(float timeNow)
        {
            if (_indicatorRoot == null)
            {
                return;
            }

            bool showBurn = IsBurning;
            bool showPoison = IsPoisoned;
            bool showSlow = IsSlowed;
            int count = (showBurn ? 1 : 0) + (showPoison ? 1 : 0) + (showSlow ? 1 : 0);

            if (count == 0)
            {
                if (_indicatorRoot.gameObject.activeSelf)
                {
                    _indicatorRoot.gameObject.SetActive(false);
                }
                return;
            }

            if (!_indicatorRoot.gameObject.activeSelf)
            {
                _indicatorRoot.gameObject.SetActive(true);
            }

            float parentScale = Mathf.Max(0.25f, transform.localScale.y);
            _indicatorRoot.localPosition = new Vector3(0f, IndicatorHeightOffset / parentScale + 0.12f * Mathf.Sin(timeNow * 5f), 0f);
            float invScale = 1f / parentScale;
            float pulse = 1f + 0.09f * Mathf.Sin(timeNow * 9f);

            float startX = -0.5f * (count - 1) * IndicatorSpacing * invScale;
            int idx = 0;

            PlaceBadge(_burnBadge, showBurn, startX + idx * IndicatorSpacing * invScale, (0.13f + _burnStacks * 0.015f) * pulse * invScale, ref idx);
            PlaceBadge(_poisonBadge, showPoison, startX + idx * IndicatorSpacing * invScale, (0.125f + _poisonStacks * 0.012f) * pulse * invScale, ref idx);
            PlaceBadge(_slowBadge, showSlow, startX + idx * IndicatorSpacing * invScale, (0.14f + _slowRatio * 0.07f) * pulse * invScale, ref idx);
        }

        private static void PlaceBadge(Transform badge, bool visible, float localX, float scale, ref int index)
        {
            if (badge == null)
            {
                return;
            }

            if (badge.gameObject.activeSelf != visible)
            {
                badge.gameObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            badge.localPosition = new Vector3(localX, 0f, 0f);
            badge.localScale = new Vector3(scale, scale, scale);
            index++;
        }

        private static void EnsureSharedAssets()
        {
            if (s_indicatorMesh == null)
            {
                GameObject tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                tempSphere.SetActive(false);
                s_indicatorMesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tempSphere);
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            if (shader == null)
            {
                return;
            }

            if (s_burnMaterial == null)
            {
                s_burnMaterial = CreateColoredMaterial(shader, BurnTintColor);
            }

            if (s_poisonMaterial == null)
            {
                s_poisonMaterial = CreateColoredMaterial(shader, PoisonTintColor);
            }

            if (s_slowMaterial == null)
            {
                s_slowMaterial = CreateColoredMaterial(shader, SlowTintColor);
            }
        }

        private static Material CreateColoredMaterial(Shader shader, Color color)
        {
            var mat = new Material(shader)
            {
                color = color,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
            return mat;
        }

        /// <summary>清空所有异常状态、恢复模型原色与移速并隐藏头顶指示器（回池或死亡时调用）。</summary>
        public void ClearAll()
        {
            _burnStacks = 0;
            _burnDamagePerSecond = 0f;
            _burnRemaining = 0f;
            _poisonStacks = 0;
            _poisonDamagePerSecond = 0f;
            _poisonRemaining = 0f;
            _slowRatio = 0f;
            _slowRemaining = 0f;
            _tickTimer = 0f;

            ApplySpeedMultiplierToHost();
            ClearBodyTint();

            if (_indicatorRoot != null && _indicatorRoot.gameObject.activeSelf)
            {
                _indicatorRoot.gameObject.SetActive(false);
            }
        }
    }
}
