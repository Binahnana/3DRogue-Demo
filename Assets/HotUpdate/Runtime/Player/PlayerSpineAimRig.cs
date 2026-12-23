using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 脊柱偏航补偿器：抵消移动动画中盆骨（Spine1/Hips）侧转造成的枪口水平偏斜。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class PlayerSpineAimRig : MonoBehaviour
    {
        [Header("引用")]
        [SerializeField] private Animator _animator;

        [Header("补偿参数")]
        [SerializeField] private float _maxCompensationAngle = 110f;
        [Range(0f, 1f)]
        [SerializeField] private float _spineWeight = 0.5f;
        [SerializeField] private float _compensationSmoothSpeed = 30f;
        [SerializeField] private bool _isCompensationActive = true;

        private Transform _hipsBone;
        private Transform _spineBone;
        private Transform _chestBone;
        private float _currentCorrectionYaw;
        private bool _bonesResolved;

        /// <summary>
        /// 当前补偿是否启用。
        /// </summary>
        public bool IsCompensationActive => _isCompensationActive;

        /// <summary>
        /// 当前帧实际施加的偏航补偿总角度（度）。
        /// </summary>
        public float CurrentCorrectionYaw => _currentCorrectionYaw;

        private void Awake()
        {
            EnsureBonesResolved();
        }

        private void LateUpdate()
        {
            ApplyCompensation(Time.deltaTime);
        }

        /// <summary>
        /// 开启或关闭脊柱偏航补偿（例如死亡时关闭以保持死亡姿势自然）。
        /// </summary>
        public void SetCompensationEnabled(bool enabled)
        {
            _isCompensationActive = enabled;
        }

        /// <summary>
        /// 立即应用一次补偿计算（deltaTime &lt;= 0 时无阻尼直接到位）。
        /// </summary>
        public void ApplyCompensation(float deltaTime)
        {
            if (!EnsureBonesResolved())
            {
                return;
            }

            float targetCorrection = 0f;
            if (_isCompensationActive)
            {
                Vector3 hipsFwdXZ = Vector3.ProjectOnPlane(_hipsBone.forward, Vector3.up);
                Vector3 expectedHipsFwdXZ = Vector3.ProjectOnPlane(-transform.forward, Vector3.up);

                if (hipsFwdXZ.sqrMagnitude > 0.0001f && expectedHipsFwdXZ.sqrMagnitude > 0.0001f)
                {
                    hipsFwdXZ.Normalize();
                    expectedHipsFwdXZ.Normalize();
                    float hipsYawDrift = Vector3.SignedAngle(expectedHipsFwdXZ, hipsFwdXZ, Vector3.up);
                    targetCorrection = Mathf.Clamp(-hipsYawDrift, -_maxCompensationAngle, _maxCompensationAngle);
                }
            }

            if (deltaTime <= 0f)
            {
                _currentCorrectionYaw = targetCorrection;
            }
            else
            {
                float blend = 1f - Mathf.Exp(-_compensationSmoothSpeed * deltaTime);
                _currentCorrectionYaw = Mathf.LerpAngle(_currentCorrectionYaw, targetCorrection, blend);
            }

            if (Mathf.Abs(_currentCorrectionYaw) <= 0.0001f)
            {
                return;
            }

            float spineAngle = _currentCorrectionYaw * _spineWeight;
            float chestAngle = _currentCorrectionYaw * (1f - _spineWeight);
            _spineBone.rotation = Quaternion.AngleAxis(spineAngle, Vector3.up) * _spineBone.rotation;
            _chestBone.rotation = Quaternion.AngleAxis(chestAngle, Vector3.up) * _chestBone.rotation;
        }

        private bool EnsureBonesResolved()
        {
            if (_bonesResolved && _hipsBone != null && _spineBone != null && _chestBone != null)
            {
                return true;
            }

            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
                if (_animator == null)
                {
                    _animator = GetComponentInChildren<Animator>();
                }
            }

            if (_animator == null || !_animator.isHuman)
            {
                return false;
            }

            _hipsBone = _animator.GetBoneTransform(HumanBodyBones.Hips);
            _spineBone = _animator.GetBoneTransform(HumanBodyBones.Spine);
            _chestBone = _animator.GetBoneTransform(HumanBodyBones.Chest);
            _bonesResolved = _hipsBone != null && _spineBone != null && _chestBone != null;
            return _bonesResolved;
        }
    }
}
