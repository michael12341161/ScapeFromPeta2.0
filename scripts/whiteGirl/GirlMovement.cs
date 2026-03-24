using UnityEngine;

/// <summary>
/// Handles only white girl movement + facing.
/// Chasing / detection decisions are handled by <see cref="PlayerCaught"/>.
///
/// Mirrors the same movement API as DogMovement (MoveTowards/Stop/HardStop)
/// so other behaviors can reuse the same pattern.
/// </summary>
[DisallowMultipleComponent]
public class GirlMovement : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2.8f;

    [Tooltip("How fast the girl accelerates/decelerates while chasing (units/sec^2). Higher = snappier, lower = smoother.")]
    [SerializeField] private float acceleration = 18f;

    [Tooltip("If true and a Rigidbody2D exists, movement is done in FixedUpdate via Rigidbody2D.MovePosition.")]
    [SerializeField] private bool preferRigidbodyMovement = true;

    [Header("Animation")]
    [Tooltip("Optional Animator. If assigned or present on this GameObject, it will receive movement parameters.")]
    [SerializeField] private Animator animator;

    [Tooltip("Animator bool parameter to indicate girl is moving (walk/run).")]
    [SerializeField] private string movingBool = "run";

    [Tooltip("Animator float parameter to indicate speed (optional).")]
    [SerializeField] private string speedFloat = "speed";

    [Header("Facing")]
    [Tooltip("If true, flips by setting localScale.x sign (common for 2D sprites).")]
    [SerializeField] private bool flipByScale = true;

    private Rigidbody2D _rb;
    private Transform _tr;

    private float _baseScaleX;

    private bool _isMoving;
    private bool _stopRequested;

    private Vector2 _desiredVelocity;
    private Vector2 _currentVelocity;

    private int _movingBoolHash;
    private int _speedFloatHash;
    private bool _hasMovingBool;
    private bool _hasSpeedFloat;

    private void Awake()
    {
        _tr = transform;
        _rb = GetComponent<Rigidbody2D>();

        if (animator == null) animator = GetComponent<Animator>();

        _movingBoolHash = Animator.StringToHash(movingBool);
        _speedFloatHash = Animator.StringToHash(speedFloat);

        // Validate parameters once (cheap) to avoid silent animation issues.
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            foreach (var p in animator.parameters)
            {
                if (!_hasMovingBool && p.type == AnimatorControllerParameterType.Bool && p.nameHash == _movingBoolHash)
                    _hasMovingBool = true;

                if (!_hasSpeedFloat && p.type == AnimatorControllerParameterType.Float && p.nameHash == _speedFloatHash)
                    _hasSpeedFloat = true;
            }
        }

        _baseScaleX = Mathf.Abs(_tr.localScale.x);
        if (_baseScaleX <= 0f) _baseScaleX = 1f;
    }

    /// <summary>
    /// Begin moving toward a world position.
    /// </summary>
    public void MoveTowards(Vector2 worldTarget)
    {
        _stopRequested = false;
        _isMoving = true;

        Vector2 pos = GetPosition();
        Vector2 toTarget = worldTarget - pos;

        if (toTarget.sqrMagnitude < 0.0001f)
        {
            _desiredVelocity = Vector2.zero;
            return;
        }

        _desiredVelocity = toTarget.normalized * moveSpeed;

        // Face the target (only X flip for typical side-scroller).
        // NOTE: Different sprites are authored facing different default directions.
        // DogMovement uses the opposite sign; for the girl we want her to look *towards* the player.
        if (toTarget.x > 0.01f) SetFacing(-1);
        else if (toTarget.x < -0.01f) SetFacing(+1);
    }

    /// <summary>
    /// Smoothly stop the girl.
    /// </summary>
    public void Stop()
    {
        _stopRequested = true;
        _isMoving = false;
        _desiredVelocity = Vector2.zero;
    }

    /// <summary>
    /// Immediately stops the girl and clears velocities.
    /// Useful for Game Over / cutscenes.
    /// </summary>
    public void HardStop()
    {
        _stopRequested = true;
        _isMoving = false;
        _desiredVelocity = Vector2.zero;
        _currentVelocity = Vector2.zero;

        if (_rb != null)
            _rb.velocity = Vector2.zero;
    }

    private void Update()
    {
        // Transform-movement path (uses deltaTime)
        if (!ShouldUseRigidbodyMovement())
            TickMovement(Time.deltaTime);
    }

    private void FixedUpdate()
    {
        // Rigidbody-movement path (uses fixedDeltaTime)
        if (ShouldUseRigidbodyMovement())
            TickMovement(Time.fixedDeltaTime);
    }

    private void TickMovement(float dt)
    {
        if (dt <= 0f) return;

        // When stop requested, we still ease-out using acceleration.
        Vector2 targetVel = (_stopRequested || !_isMoving) ? Vector2.zero : _desiredVelocity;
        _currentVelocity = Vector2.MoveTowards(_currentVelocity, targetVel, acceleration * dt);

        // Update animator based on actual velocity (more reliable than intent).
        float speed = _currentVelocity.magnitude;
        if (animator != null)
        {
            if (_hasMovingBool) animator.SetBool(_movingBoolHash, speed > 0.05f);
            if (_hasSpeedFloat) animator.SetFloat(_speedFloatHash, speed);
        }

        if (ShouldUseRigidbodyMovement())
        {
            Vector2 newPos = _rb.position + _currentVelocity * dt;
            _rb.MovePosition(newPos);
        }
        else
        {
            _tr.position = (Vector2)_tr.position + _currentVelocity * dt;
        }
    }

    private bool ShouldUseRigidbodyMovement()
    {
        return preferRigidbodyMovement && _rb != null;
    }

    private Vector2 GetPosition()
    {
        if (_rb != null) return _rb.position;
        return _tr.position;
    }

    private void SetFacing(int dir)
    {
        if (!flipByScale) return;

        Vector3 s = _tr.localScale;
        s.x = (dir >= 0) ? _baseScaleX : -_baseScaleX;
        _tr.localScale = s;
    }
}
