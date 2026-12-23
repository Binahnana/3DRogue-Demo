using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 俯视角玩家主控制器：负责移动、鼠标瞄准转向、动画参数驱动与武器输入转发。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");

        [Header("组件引用")]
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private Animator _animator;
        [SerializeField] private PlayerInputHandler _inputHandler;
        [SerializeField] private PistolWeapon _weapon;
        [SerializeField] private PlayerSpineAimRig _spineAimRig;

        [Header("移动与转向参数")]
        [SerializeField] private float _moveSpeed = 5.5f;
        [SerializeField] private float _acceleration = 24f;
        [SerializeField] private float _deceleration = 20f;
        [SerializeField] private float _gravity = -20f;
        [SerializeField] private float _groundedGravity = -2f;
        [SerializeField] private float _turnSpeed = 900f;
        [SerializeField] private float _animDampTime = 0.08f;
        [SerializeField] private float _minAimDistance = 0.35f;
        [SerializeField] private float _aimPlaneHeightOffset = 1.66f;

        private Camera _camera;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private bool _isDead;

        /// <summary>角色是否处于死亡状态。</summary>
        public bool IsDead => _isDead;

        /// <summary>当前鼠标在瞄准平面上的世界坐标。</summary>
        public Vector3 AimWorldPoint { get; private set; }

        /// <summary>当前水平瞄准方向（归一化 XZ 向量）。</summary>
        public Vector3 AimDirectionXZ { get; private set; } = Vector3.forward;

        /// <summary>当前合成速度。</summary>
        public Vector3 Velocity => new Vector3(_horizontalVelocity.x, _verticalVelocity, _horizontalVelocity.z);

        private void Awake()
        {
            if (_characterController == null) _characterController = GetComponent<CharacterController>();
            if (_animator == null) _animator = GetComponent<Animator>();
            if (_inputHandler == null) _inputHandler = GetComponent<PlayerInputHandler>();
            if (_weapon == null) _weapon = GetComponent<PistolWeapon>();
            if (_spineAimRig == null) _spineAimRig = GetComponent<PlayerSpineAimRig>();

            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            AimDirectionXZ = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
            AimWorldPoint = transform.position + AimDirectionXZ * 5f;
        }

        private void Update()
        {
            if (_isDead)
            {
                return;
            }

            float dt = Time.deltaTime;
            UpdateAim(dt);
            UpdateMovement(dt);
            UpdateAnimator(dt);
            ForwardWeaponInput();
        }

        /// <summary>
        /// 注入主摄像机引用（未注入时自动回退到 Camera.main）。
        /// </summary>
        public void SetCamera(Camera cam)
        {
            _camera = cam;
        }

        /// <summary>
        /// 切换角色死亡/存活状态（供里程碑 3 生命系统调用）。
        /// </summary>
        public void SetDead(bool isDead)
        {
            if (_isDead == isDead)
            {
                return;
            }

            _isDead = isDead;

            if (_animator != null)
            {
                _animator.SetBool(IsDeadHash, isDead);
                if (isDead)
                {
                    _animator.SetFloat(MoveXHash, 0f);
                    _animator.SetFloat(MoveYHash, 0f);
                }
            }

            if (_inputHandler != null)
            {
                _inputHandler.InputEnabled = !isDead;
            }

            if (_spineAimRig != null)
            {
                _spineAimRig.SetCompensationEnabled(!isDead);
            }

            if (_weapon != null)
            {
                _weapon.SetCombatEnabled(!isDead);
                if (isDead)
                {
                    _weapon.CancelReload();
                }
            }

            if (isDead)
            {
                _horizontalVelocity = Vector3.zero;
            }
        }

        private void UpdateAim(float dt)
        {
            Camera cam = _camera != null ? _camera : Camera.main;
            if (cam == null || _inputHandler == null)
            {
                return;
            }

            float aimPlaneY = transform.position.y + _aimPlaneHeightOffset;
            var aimPlane = new Plane(Vector3.up, new Vector3(0f, aimPlaneY, 0f));
            Ray ray = cam.ScreenPointToRay(_inputHandler.PointerScreenPosition);

            if (!aimPlane.Raycast(ray, out float enterDistance))
            {
                return;
            }

            AimWorldPoint = ray.GetPoint(enterDistance);
            Vector3 toAim = AimWorldPoint - transform.position;
            toAim.y = 0f;

            if (toAim.sqrMagnitude < _minAimDistance * _minAimDistance)
            {
                return;
            }

            AimDirectionXZ = toAim.normalized;
            Quaternion targetRotation = Quaternion.LookRotation(AimDirectionXZ, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _turnSpeed * dt);
        }

        private void UpdateMovement(float dt)
        {
            Vector2 moveInput = _inputHandler != null ? _inputHandler.MoveInput : Vector2.zero;
            Vector3 desiredDirection = ComputeWorldMoveDirection(moveInput);
            Vector3 targetVelocity = desiredDirection * _moveSpeed;

            float rate = desiredDirection.sqrMagnitude > 0.0001f ? _acceleration : _deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetVelocity, rate * dt);

            if (_characterController != null)
            {
                if (_characterController.isGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = _groundedGravity;
                }
                else
                {
                    _verticalVelocity += _gravity * dt;
                }

                Vector3 motion = new Vector3(_horizontalVelocity.x, _verticalVelocity, _horizontalVelocity.z) * dt;
                _characterController.Move(motion);
            }
        }

        private Vector3 ComputeWorldMoveDirection(Vector2 moveInput)
        {
            if (moveInput.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            Camera cam = _camera != null ? _camera : Camera.main;
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;

            if (cam != null)
            {
                Vector3 camFwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                Vector3 camRight = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up);
                if (camFwd.sqrMagnitude > 0.0001f) forward = camFwd.normalized;
                if (camRight.sqrMagnitude > 0.0001f) right = camRight.normalized;
            }

            Vector3 dir = forward * moveInput.y + right * moveInput.x;
            if (dir.sqrMagnitude > 1f)
            {
                dir.Normalize();
            }

            return dir;
        }

        private void UpdateAnimator(float dt)
        {
            if (_animator == null)
            {
                return;
            }

            Vector2 moveInput = _inputHandler != null ? _inputHandler.MoveInput : Vector2.zero;
            if (moveInput.sqrMagnitude < 0.0001f && _horizontalVelocity.sqrMagnitude < 0.0004f)
            {
                _animator.SetFloat(MoveXHash, 0f, _animDampTime, dt);
                _animator.SetFloat(MoveYHash, 0f, _animDampTime, dt);
                return;
            }

            float invSpeed = _moveSpeed > 0.0001f ? 1f / _moveSpeed : 0f;
            Vector3 localVel = transform.InverseTransformDirection(_horizontalVelocity * invSpeed);
            _animator.SetFloat(MoveXHash, Mathf.Clamp(localVel.x, -1f, 1f), _animDampTime, dt);
            _animator.SetFloat(MoveYHash, Mathf.Clamp(localVel.z, -1f, 1f), _animDampTime, dt);
        }

        private void ForwardWeaponInput()
        {
            if (_inputHandler == null || _weapon == null)
            {
                return;
            }

            if (_inputHandler.ReloadPressedThisFrame)
            {
                _weapon.TryStartReload();
            }

            if (_inputHandler.IsFireHeld || _inputHandler.FirePressedThisFrame)
            {
                _weapon.TryFire(AimWorldPoint);
            }
        }
    }
}
