using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class BatFly : MonoBehaviour
{
    // =============== Inspector ===============
    [Header("Patrol Points")]
    [SerializeField] private Transform leftEdge;
    [SerializeField] private Transform rightEdge;

    [Header("Bat")]
    [SerializeField] private Transform batVisual;

    [Header("Patrol")]
    [SerializeField, Min(0.01f)] private float patrolSpeed = 2f;
    [SerializeField, Min(0f)] private float pointReachThreshold = 0.05f;
    [SerializeField, Min(0f)] private float waitAtPoint = 0.6f;
    [Tooltip("If off, patrol points are captured once at start (prevents endless drift if points are parented to this bat).")]
    [SerializeField] private bool updatePatrolPointsEveryFrame = false;

    [Header("Floating (Ghost Drift)")]
    [SerializeField, Min(0f)] private float floatHeight = 0.25f;
    [SerializeField, Min(0.01f)] private float floatSpeed = 1.2f;
    [SerializeField] private bool randomizeFloatPhase = true;

    [Header("Audio")]
    [Tooltip("Looping clip played while the bat is flying/patrolling.")]
    [SerializeField] private AudioClip flyClip;
    [SerializeField, Range(0f, 1f)] private float flyVolume = 1f;
    [SerializeField, Min(0f)] private float flyFadeSpeed = 6f;

    [Header("Appearance (Optional)")]
    [SerializeField] private bool fadeOnStart = false;
    [SerializeField, Min(0.05f)] private float fadeInDuration = 1.2f;

    // =============== Cached ===============
    private Rigidbody2D _rb;
    private Collider2D[] _colliders;
    private SpriteRenderer _sr;
    private AudioSource _audio;

    // =============== Runtime State ===============
    private Vector2 _pathPos;            // Base path position (without float)
    private float _floatPhase;           // Per-instance phase offset
    private float _z;
    private Vector3 _initScale;
    private Vector3 _newScale;

    private bool _movingLeft;
    private float _idleTimer;
    private bool _isWaitingAtPoint;

    private bool _hasPatrolBounds;
    private float _patrolMinX;
    private float _patrolMaxX;

    // (Removed waypoint list; patrol is now driven by left/right edges like girlchase)

    // =============== Unity ===============
    private void Awake()
    {
        // Cache components
        _rb = GetComponent<Rigidbody2D>();
        _sr = GetComponentInChildren<SpriteRenderer>();
        _colliders = GetComponentsInChildren<Collider2D>(true);
        _audio = GetComponent<AudioSource>();
        if (_audio == null) _audio = gameObject.AddComponent<AudioSource>();
        if (batVisual == null) batVisual = transform;
        _initScale = batVisual.localScale;
        _newScale = _initScale;

        // Configure ghost-like physics: no solid collisions, no gravity, no rotation
        if (_rb != null)
        {
            _rb.gravityScale = 0f;
            _rb.constraints = RigidbodyConstraints2D.FreezeRotation;
#if UNITY_2018_3_OR_NEWER
            _rb.bodyType = RigidbodyType2D.Kinematic;
#else
            _rb.isKinematic = true;
#endif
        }
        if (_colliders != null)
        {
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null)
                    _colliders[i].isTrigger = true; // pass-through
            }
        }

        // Setup starting state
        _pathPos = transform.position;
        _z = transform.position.z;
        _floatPhase = randomizeFloatPhase ? Random.Range(0f, Mathf.PI * 2f) : 0f;
        RefreshPatrolBounds();

        // Start by moving toward the right edge (same feel as typical patrol)
        _movingLeft = false;
        _idleTimer = 0f;
        _isWaitingAtPoint = false;

        // Setup audio
        if (_audio != null)
        {
            _audio.playOnAwake = false;
            _audio.loop = true;
            _audio.spatialBlend = 1f; // 3D by default (works fine for 2D games too)
            _audio.volume = 0f;
            if (flyClip != null) _audio.clip = flyClip;
        }

        // Optional fade-in on appear
        if (fadeOnStart && _sr != null)
        {
            Color c = _sr.color; c.a = 0f; _sr.color = c;
            StartCoroutine(FadeInRoutine(_sr, fadeInDuration));
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Determine target base position
        Vector2 targetBase = GetPatrolTarget();

        // Face the current patrol direction like girlchase (left = negative X scale, right = positive).
        if (_hasPatrolBounds && !_isWaitingAtPoint)
            FaceDirection(_movingLeft ? -1 : 1);

        // Smooth, framerate-independent patrol movement only.
        _pathPos = Vector2.MoveTowards(_pathPos, targetBase, patrolSpeed * dt);

        // Audio (fade in/out depending on whether we're actually moving)
        UpdateFlyAudio(dt);

        // Floating offset (sine wave)
        float f = Mathf.Sin((Time.time + _floatPhase) * floatSpeed) * floatHeight;
        Vector3 finalPos = new Vector3(_pathPos.x, _pathPos.y + f, _z);
        transform.position = finalPos;
    }

    // =============== Logic ===============
    private void RefreshPatrolBounds()
    {
        if (leftEdge == null || rightEdge == null)
        {
            _hasPatrolBounds = false;
            _patrolMinX = _pathPos.x;
            _patrolMaxX = _pathPos.x;
            return;
        }

        _patrolMinX = Mathf.Min(leftEdge.position.x, rightEdge.position.x);
        _patrolMaxX = Mathf.Max(leftEdge.position.x, rightEdge.position.x);
        _hasPatrolBounds = true;
    }

    private bool TryGetPatrolBounds(out float minX, out float maxX)
    {
        if (updatePatrolPointsEveryFrame || !_hasPatrolBounds)
            RefreshPatrolBounds();

        if (!_hasPatrolBounds)
        {
            minX = maxX = _pathPos.x;
            return false;
        }

        minX = _patrolMinX;
        maxX = _patrolMaxX;
        return true;
    }

    private Vector2 GetPatrolTarget()
    {
        // Patrol like girlchase: bounds are read live from leftEdge/rightEdge each frame.
        if (!TryGetPatrolBounds(out float minX, out float maxX))
        {
            _idleTimer = 0f;
            _isWaitingAtPoint = false;
            return new Vector2(_pathPos.x, _pathPos.y);
        }

        if (_isWaitingAtPoint)
        {
            _idleTimer += Time.deltaTime;
            if (_idleTimer >= waitAtPoint)
            {
                _idleTimer = 0f;
                _isWaitingAtPoint = false;
                _movingLeft = !_movingLeft;
            }

            return new Vector2(_pathPos.x, _pathPos.y);
        }

        // Keep current Y as base path Y (float is applied later).
        float targetX = _movingLeft ? minX : maxX;
        if (Mathf.Abs(_pathPos.x - targetX) <= pointReachThreshold)
        {
            if (waitAtPoint > 0f)
            {
                _isWaitingAtPoint = true;
                _idleTimer = 0f;
                return new Vector2(_pathPos.x, _pathPos.y);
            }

            _movingLeft = !_movingLeft;
            targetX = _movingLeft ? minX : maxX;
        }

        return new Vector2(targetX, _pathPos.y);
    }

    private void UpdateFlyAudio(float dt)
    {
        if (_audio == null) return;

        // Consider it “flying” when not waiting and the patrol bounds exist.
        bool shouldPlay = flyClip != null && !_isWaitingAtPoint && _hasPatrolBounds;

        if (shouldPlay)
        {
            if (_audio.clip != flyClip) _audio.clip = flyClip;
            if (!_audio.isPlaying) _audio.Play();
        }

        float targetVolume = shouldPlay ? flyVolume : 0f;
        _audio.volume = Mathf.MoveTowards(_audio.volume, targetVolume, flyFadeSpeed * dt);

        if (!shouldPlay && _audio.isPlaying && _audio.volume <= 0.001f)
            _audio.Stop();
    }

    private void FaceDirection(int direction)
    {
        if (batVisual == null) return;

        float absX = Mathf.Abs(_initScale.x);
        if (absX < 0.0001f) absX = 1f;

        _newScale.Set(absX * direction, _initScale.y, _initScale.z);
        batVisual.localScale = _newScale;
    }

    // =============== Visuals ===============
    private IEnumerator FadeInRoutine(SpriteRenderer s, float duration)
    {
        if (s == null) yield break;
        duration = Mathf.Max(0.05f, duration);
        Color c = s.color;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float a = Mathf.Lerp(0f, 1f, Mathf.SmoothStep(0f, 1f, t / duration));
            c.a = a;
            s.color = c;
            yield return null;
        }
        c.a = 1f; s.color = c;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.7f, 0.1f, 0.8f, 0.9f);

        // Draw patrol bounds (left/right edges)
        if (leftEdge != null && rightEdge != null)
        {
            Gizmos.DrawSphere(leftEdge.position, 0.06f);
            Gizmos.DrawSphere(rightEdge.position, 0.06f);
            Gizmos.DrawLine(leftEdge.position, rightEdge.position);
        }

    }
#endif
}
