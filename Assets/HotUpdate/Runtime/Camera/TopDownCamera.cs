using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 俯视角跟随摄像机：固定斜俯角平滑跟随玩家，并支持朝鼠标瞄准方向轻量前瞻。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class TopDownCamera : MonoBehaviour
    {
        [Header("视角参数")]
        [SerializeField] private float _pitchAngle = 56f;
        [SerializeField] private float _yawAngle = 0f;
        [SerializeField] private float _distance = 13.5f;
        [SerializeField] private float _targetHeightOffset = 1.0f;
        [SerializeField] private float _followSmoothTime = 0.12f;

        [Header("瞄准前瞻")]
        [SerializeField] private bool _enableLookAhead = true;
        [SerializeField] private float _lookAheadFactor = 0.2f;
        [SerializeField] private float _maxLookAheadDistance = 2.2f;
        [SerializeField] private float _lookAheadSmoothTime = 0.16f;

        private Transform _target;
        private PlayerController _playerController;
        private Vector3 _positionVelocity;
        private Vector3 _currentLookAhead;
        private Vector3 _lookAheadVelocity;

        /// <summary>当前跟随目标。</summary>
        public Transform Target => _target;

        /// <summary>
        /// 设置跟随目标及可选的 PlayerController（用于读取瞄准点实现前瞻）。
        /// </summary>
        public void SetTarget(Transform target, PlayerController playerController = null)
        {
            _target = target;
            _playerController = playerController;
        }

        /// <summary>
        /// 立即将摄像机吸附到目标理想位置并清零平滑速度。
        /// </summary>
        public void SnapToTarget()
        {
            if (_target == null)
            {
                return;
            }

            _positionVelocity = Vector3.zero;
            _lookAheadVelocity = Vector3.zero;
            _currentLookAhead = ComputeDesiredLookAhead();

            Quaternion rot = Quaternion.Euler(_pitchAngle, _yawAngle, 0f);
            Vector3 desiredPos = ComputeFocusPoint() + _currentLookAhead + rot * new Vector3(0f, 0f, -_distance);
            transform.SetPositionAndRotation(desiredPos, rot);
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                return;
            }

            Vector3 desiredLookAhead = ComputeDesiredLookAhead();
            _currentLookAhead = Vector3.SmoothDamp(
                _currentLookAhead,
                desiredLookAhead,
                ref _lookAheadVelocity,
                _lookAheadSmoothTime);

            Quaternion rot = Quaternion.Euler(_pitchAngle, _yawAngle, 0f);
            Vector3 desiredPos = ComputeFocusPoint() + _currentLookAhead + rot * new Vector3(0f, 0f, -_distance);

            transform.position = Vector3.SmoothDamp(
                transform.position,
                desiredPos,
                ref _positionVelocity,
                _followSmoothTime);
            transform.rotation = rot;
        }

        private Vector3 ComputeFocusPoint()
        {
            return _target.position + Vector3.up * _targetHeightOffset;
        }

        private Vector3 ComputeDesiredLookAhead()
        {
            if (!_enableLookAhead || _playerController == null || _playerController.IsDead || _target == null)
            {
                return Vector3.zero;
            }

            Vector3 delta = _playerController.AimWorldPoint - _target.position;
            delta.y = 0f;
            Vector3 lookAhead = delta * _lookAheadFactor;
            if (lookAhead.magnitude > _maxLookAheadDistance)
            {
                lookAhead = lookAhead.normalized * _maxLookAheadDistance;
            }

            return lookAhead;
        }
    }
}
