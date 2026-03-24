using System.Collections;
using UnityEngine;

/// <summary>
/// Detection + chase state machine for the white girl.
/// Uses squared distance checks on a fixed interval with hysteresis to avoid flicker.
/// Triggers the White Girl catch flow when touching the player.
///
/// Mirrors the same chase behavior pattern as ladychasing.
/// </summary>
[DisallowMultipleComponent]
public class PlayerCaught : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform player;
    [SerializeField] private GirlMovement movement;

    [Tooltip("Player tag used when 'player' reference is not assigned.")]
    [SerializeField] private string playerTag = "Player";

    [Header("Detection")]
    [SerializeField] private float detectionRange = 6f;

    [Tooltip("Max allowed vertical difference (Y) to detect/steer toward player. Player above/below beyond this won't be followed.")]
    [SerializeField] private float verticalDetectionTolerance = 0.5f;

    [Tooltip("Extra distance added to the range to stop chasing (hysteresis). Prevents flicker near edge.")]
    [SerializeField] private float stopChaseExtraRange = 1.0f;

    [Tooltip("How often to check distance (seconds). Lower = more responsive, higher = cheaper.")]
    [SerializeField] private float distanceCheckInterval = 0.12f;

    [Tooltip("Optional delay after leaving range before fully stopping (seconds).")]
    [SerializeField] private float stopDelay = 0.25f;

    [Header("Forward Drift")]
    [Tooltip("How far the girl continues moving forward after stopping a chase (units). 0 = no drift.")]
    [SerializeField] private float forwardDriftDistance = 0.6f;

    [Tooltip("Safety cap for forward drift time (seconds). 0 = no time cap.")]
    [SerializeField] private float forwardDriftMaxTime = 0.5f;

    [Header("Catch")]
    [Tooltip("Disable PlayerMovement on catch.")]
    [SerializeField] private bool disablePlayerMovementOnCatch = true;

    [Tooltip("Disable Rigidbody2D velocity on catch if present.")]
    [SerializeField] private bool zeroPlayerVelocityOnCatch = true;

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play shout/scream SFX. If not assigned, will use an AudioSource on this GameObject.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Played when the white girl starts chasing (shout).")]
    [SerializeField] private AudioClip shoutClip;

    [SerializeField, Range(0f, 1f)] private float shoutVolume = 1f;

    [Tooltip("If true, the shout will loop while chasing and stop when chase stops.")]
    [SerializeField] private bool loopShoutWhileChasing = true;

    [Tooltip("If false, shout plays only once per chase start.")]
    [SerializeField] private bool shoutOncePerChase = true;

    [Header("Vanish")]
    [Tooltip("Hide the white girl when the jumpscare starts.")]
    [SerializeField] private bool vanishOnJumpscare = true;

    [Header("Debug")]
    [SerializeField] private bool logState = false;

    private Transform _tr;
    private Rigidbody2D _playerRb;
    private PlayerMovement _playerMovement;

    private bool _isChasing;
    private bool _caught;

    private float _nextDistanceCheckTime;
    private Coroutine _stopRoutine;
    private Coroutine _forwardDriftRoutine;

    // Cached sqr distances
    private float _startChaseSqr;
    private float _stopChaseSqr;

    private void Reset()
    {
        movement = GetComponent<GirlMovement>();
    }

    private void Awake()
    {
        _tr = transform;

        if (movement == null)
            movement = GetComponent<GirlMovement>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        CacheRanges();

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag(playerTag);
            if (p != null) player = p.transform;
        }

        CachePlayerComponents();

        // Randomize the first check slightly so multiple enemies don't sync.
        _nextDistanceCheckTime = Time.time + Random.Range(0f, distanceCheckInterval);
    }

    private void OnValidate()
    {
        if (detectionRange < 0.1f) detectionRange = 0.1f;
        if (verticalDetectionTolerance < 0f) verticalDetectionTolerance = 0f;
        if (stopChaseExtraRange < 0f) stopChaseExtraRange = 0f;
        if (distanceCheckInterval < 0.02f) distanceCheckInterval = 0.02f;
        if (stopDelay < 0f) stopDelay = 0f;
        if (forwardDriftDistance < 0f) forwardDriftDistance = 0f;
        if (forwardDriftMaxTime < 0f) forwardDriftMaxTime = 0f;

        CacheRanges();
    }

    private void CacheRanges()
    {
        float start = Mathf.Max(0.01f, detectionRange);
        float stop = Mathf.Max(start, detectionRange + stopChaseExtraRange);

        _startChaseSqr = start * start;
        _stopChaseSqr = stop * stop;
    }

    private void CachePlayerComponents()
    {
        if (player == null)
        {
            _playerRb = null;
            _playerMovement = null;
            return;
        }

        _playerRb = player.GetComponent<Rigidbody2D>();
        _playerMovement = player.GetComponent<PlayerMovement>();
    }

    private void Update()
    {
        if (_caught)
            return;

        if (player == null)
        {
            // Player might get destroyed/reloaded; try reacquire cheaply on our normal check interval.
            if (Time.time >= _nextDistanceCheckTime)
            {
                _nextDistanceCheckTime = Time.time + distanceCheckInterval;
                GameObject p = GameObject.FindGameObjectWithTag(playerTag);
                if (p != null)
                {
                    player = p.transform;
                    CachePlayerComponents();
                }
            }
            return;
        }

        // Distance checks at interval (optimized; no sqrt)
        if (Time.time >= _nextDistanceCheckTime)
        {
            _nextDistanceCheckTime = Time.time + distanceCheckInterval;
            TickDetection();
        }

        // Movement is driven every frame for smoothness.
        // Only steer toward the player while they are within the vertical tolerance.
        // If the player goes into a room (above/below), we release steering and keep moving forward.
        // When they return to the hallway, we can turn and re-acquire them.
        if (_isChasing && movement != null)
        {
            Vector2 toPlayer = (Vector2)player.position - (Vector2)_tr.position;
            if (Mathf.Abs(toPlayer.y) <= verticalDetectionTolerance)
            {
                movement.MoveTowards(player.position);
            }
        }
    }

    private void TickDetection()
    {
        Vector2 toPlayer = (Vector2)player.position - (Vector2)_tr.position;
        float distSqr = toPlayer.sqrMagnitude;

        if (!_isChasing)
        {
            if (distSqr <= _startChaseSqr)
                StartChase();
        }
        else
        {
            if (distSqr > _stopChaseSqr)
                RequestStopChase();
        }
    }

    private void StartChase()
    {
        if (_caught) return;

        if (_forwardDriftRoutine != null)
        {
            StopCoroutine(_forwardDriftRoutine);
            _forwardDriftRoutine = null;
        }

        if (_stopRoutine != null)
        {
            StopCoroutine(_stopRoutine);
            _stopRoutine = null;
        }

        if (_isChasing) return;
        _isChasing = true;

        StartShoutAudio();

        if (logState) Debug.Log($"[PlayerCaught] {name}: StartChase");
    }

    private void StartShoutAudio()
    {
        if (audioSource == null || shoutClip == null)
            return;

        if (loopShoutWhileChasing)
        {
            if (audioSource.clip != shoutClip)
                audioSource.clip = shoutClip;

            audioSource.loop = true;
            audioSource.volume = shoutVolume;

            if (!audioSource.isPlaying)
                audioSource.Play();
        }
        else
        {
            // If we only want it once per chase, avoid replaying if it's already playing this clip.
            if (shoutOncePerChase && audioSource.isPlaying && audioSource.clip == shoutClip)
                return;

            audioSource.PlayOneShot(shoutClip, shoutVolume);
        }
    }

    private void StopShoutAudio()
    {
        if (audioSource == null)
            return;

        if (audioSource.isPlaying && audioSource.clip == shoutClip && audioSource.loop)
            audioSource.Stop();
    }

    private void RequestStopChase()
    {
        if (!_isChasing) return;

        if (_stopRoutine != null)
            return; // already stopping

        _stopRoutine = StartCoroutine(StopChaseAfterDelay());

        if (logState) Debug.Log($"[PlayerCaught] {name}: RequestStopChase (delay {stopDelay})");
    }

    private IEnumerator StopChaseAfterDelay()
    {
        if (stopDelay > 0f)
            yield return new WaitForSeconds(stopDelay);

        // Re-check before stopping to avoid rapid switching if player re-enters.
        if (player != null)
        {
            Vector2 toPlayer = (Vector2)player.position - (Vector2)_tr.position;
            if (toPlayer.sqrMagnitude <= _stopChaseSqr)
            {
                _stopRoutine = null;
                yield break;
            }
        }

        _isChasing = false;

        StopShoutAudio();

        if (movement != null)
        {
            if (forwardDriftDistance > 0f)
                StartForwardDrift();
            else
                movement.Stop();
        }

        if (logState) Debug.Log($"[PlayerCaught] {name}: StopChase");

        _stopRoutine = null;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_caught) return;
        if (other == null) return;

        if (!other.CompareTag(playerTag))
            return;

        // If a specific player Transform is assigned, enforce it.
        if (player != null && other.transform != player)
            return;

        CatchPlayer(other.gameObject);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (_caught) return;
        if (collision == null || collision.gameObject == null) return;

        if (!collision.gameObject.CompareTag(playerTag))
            return;

        if (player != null && collision.transform != player)
            return;

        CatchPlayer(collision.gameObject);
    }

    private void CatchPlayer(GameObject playerObj)
    {
        if (_caught) return;
        _caught = true;

        if (logState) Debug.Log($"[PlayerCaught] {name}: Player caught.");

        // Stop girl
        if (_stopRoutine != null)
        {
            StopCoroutine(_stopRoutine);
            _stopRoutine = null;
        }

        if (_forwardDriftRoutine != null)
        {
            StopCoroutine(_forwardDriftRoutine);
            _forwardDriftRoutine = null;
        }

        if (movement != null)
            movement.HardStop();

        StopShoutAudio();

        // Stop player
        if (playerObj != null)
        {
            if (disablePlayerMovementOnCatch)
            {
                if (_playerMovement == null) _playerMovement = playerObj.GetComponent<PlayerMovement>();
                if (_playerMovement != null) _playerMovement.enabled = false;
            }

            if (zeroPlayerVelocityOnCatch)
            {
                if (_playerRb == null) _playerRb = playerObj.GetComponent<Rigidbody2D>();
                if (_playerRb != null) _playerRb.velocity = Vector2.zero;
            }
        }

        // Turn off flashlight / dark vision cleanup after the catch.
        try
        {
            if (playerObj != null)
            {
                var pAnim = playerObj.GetComponent<Animator>();
                if (pAnim != null)
                {
                    // PlayerMovement drives flashlight visuals through these bools.
                    pAnim.SetBool("idlef", false);
                    pAnim.SetBool("walkf", false);
                    pAnim.SetBool("runf", false);
                }

                // Also disable any Light components under the player (if you have real lights attached).
                var lights = playerObj.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null) lights[i].enabled = false;
            }

            // Disable the darkness overlay system so the scene state is reset.
            var dv = FindObjectOfType<DarkVision>();
            if (dv != null)
            {
                dv.DisableDarkness();
                dv.enabled = false;
            }

            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null) overlay.SetActive(false);
        }
        catch { /* ignore cleanup failures */ }

        try
        {
            if (vanishOnJumpscare)
                VanishSelf();

            jumpscarewhitegirl.TriggerJumpscareOnly();
        }
        catch
        {
            Debug.LogError("[PlayerCaught] Failed to trigger White Girl jumpscare.");
        }
    }

    private void StartForwardDrift()
    {
        if (movement == null) return;

        if (_forwardDriftRoutine != null)
        {
            StopCoroutine(_forwardDriftRoutine);
            _forwardDriftRoutine = null;
        }

        _forwardDriftRoutine = StartCoroutine(ForwardDriftRoutine());
    }

    private IEnumerator ForwardDriftRoutine()
    {
        Vector2 startPos = _tr.position;
        float startTime = Time.time;

        // Determine facing direction from scale (matches GirlMovement facing logic).
        Vector2 forwardDir = _tr.localScale.x < 0f ? Vector2.right : Vector2.left;

        // Set a forward intent to keep moving for a short distance.
        movement.MoveTowards(startPos + forwardDir);

        while (true)
        {
            if (_isChasing || _caught)
                break;

            float traveled = Vector2.Distance(startPos, _tr.position);
            if (traveled >= forwardDriftDistance)
                break;

            if (forwardDriftMaxTime > 0f && (Time.time - startTime) >= forwardDriftMaxTime)
                break;

            yield return null;
        }

        if (!_isChasing && movement != null)
            movement.Stop();

        _forwardDriftRoutine = null;
    }

    private void VanishSelf()
    {
        // Hide all renderers (sprite, mesh, particles, etc.)
        var renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) renderers[i].enabled = false;

        // Disable colliders so we don't interact after vanishing.
        var colliders = GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i] != null) colliders[i].enabled = false;

        // Stop physics simulation if present.
        var rb = GetComponent<Rigidbody2D>();
        if (rb != null) rb.simulated = false;
    }
}
