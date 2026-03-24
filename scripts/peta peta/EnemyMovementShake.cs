using UnityEngine;
using System.Collections;

// Attach this to your Enemy GameObject. It will trigger the CameraShake
// when the enemy is running, either detected by speed or manually via SetRunning.
//
// Optimized: avoids heavy per-frame Update() by polling at a configurable interval.
public class EnemyMovementShake : MonoBehaviour
{
    [Header("References")]
    [Tooltip("CameraShake on the main camera. If left empty, it will try to find Camera.main's CameraShake.")]
    [SerializeField] private CameraShake cameraShake;

    [Tooltip("Optional: Rigidbody2D used to detect speed.")]
    [SerializeField] private Rigidbody2D rb2D;

    [Header("Detection")]
    [Tooltip("If enabled, the enemy will be considered running when its velocity magnitude is above the threshold.")]
    [SerializeField] private bool autoDetectBySpeed = true;
    [Tooltip("Speed threshold above which the enemy is considered running.")]
    [SerializeField] private float speedThreshold = 2.0f;

    [Header("Shake Settings")]
    [Tooltip("Target shake magnitude while running. The original magnitude will be restored when not running.")]
    [SerializeField] private float runShakeMagnitude = 0.05f;

    [Tooltip("Seconds to ramp shake in/out (smooth intensity change, no snapping).")]
    [SerializeField] private float magnitudeRampSeconds = 0.15f;

    [Tooltip("How often (seconds) the shake strength is updated while active.")]
    [SerializeField] private float magnitudeUpdateInterval = 0.03f;

    [Header("Distance Gating")]
    [Tooltip("Player transform used to compute distance gating. If null, will try to find by tag/name.")]
    [SerializeField] private Transform player;
    [Tooltip("Maximum distance from the player at which camera shake is allowed.")]
    [SerializeField] private float maxShakeDistance = 12f;
    [Tooltip("Tag used to auto-find the player if reference is unset.")]
    [SerializeField] private string playerTag = "Player";

    [Header("Optimization")]
    [Tooltip("How often (seconds) to poll speed/range when autoDetectBySpeed is enabled.")]
    [SerializeField] private float pollInterval = 0.1f;

    private float originalShakeMagnitude;
    private bool isRunning;
    private Coroutine pollRoutine;
    private Coroutine magnitudeRoutine;

    // Cached squared distance for gating
    private float maxShakeDistanceSqr;

    // Prevent repeated expensive player searches
    private float _nextPlayerResolveTime;

    private void Awake()
    {
        // Cache values
        maxShakeDistanceSqr = maxShakeDistance * maxShakeDistance;
        _nextPlayerResolveTime = 0f;

        // Auto-wire references where possible
        if (!cameraShake)
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cameraShake = cam.GetComponent<CameraShake>();
            }
        }

        if (rb2D == null) rb2D = GetComponent<Rigidbody2D>();
        if (player == null) ResolvePlayer();
    }

    private void Start()
    {
        if (cameraShake != null)
        {
            originalShakeMagnitude = cameraShake.shakeMagnitude;
            // Ensure we start from a clean state
            cameraShake.shakeMagnitude = originalShakeMagnitude;
            cameraShake.StopShake();
        }

        StartPollingIfNeeded();
    }

    private void OnEnable()
    {
        maxShakeDistanceSqr = maxShakeDistance * maxShakeDistance;
        StartPollingIfNeeded();
    }

    private void OnDisable()
    {
        StopPolling();
        StopMagnitudeRoutine();

        // Ensure we don't leave the camera shaking if this enemy gets disabled/destroyed
        if (cameraShake != null)
        {
            cameraShake.StopShake();
            cameraShake.shakeMagnitude = originalShakeMagnitude;
        }

        isRunning = false;
    }

    private void StartPollingIfNeeded()
    {
        if (!isActiveAndEnabled) return;

        // Only run the poller when auto detection is enabled.
        if (!autoDetectBySpeed)
        {
            StopPolling();
            return;
        }

        if (pollRoutine == null)
        {
            pollRoutine = StartCoroutine(PollRoutine());
        }
    }

    private void StopPolling()
    {
        if (pollRoutine != null)
        {
            StopCoroutine(pollRoutine);
            pollRoutine = null;
        }
    }

    private IEnumerator PollRoutine()
    {
        var wait = new WaitForSeconds(Mathf.Max(0.02f, pollInterval));

        while (true)
        {
            float speed = 0f;
            if (rb2D != null)
            {
                speed = rb2D.velocity.magnitude;
            }

            bool inRange = IsInRange();
            bool shouldBeRunning = (speed > speedThreshold) && inRange;

            if (shouldBeRunning != isRunning)
            {
                SetRunning(shouldBeRunning);
            }

            yield return wait;
        }
    }

    // Call this from an Animator event or other script to manually control running state.
    // Range gating is still enforced.
    public void SetRunning(bool running)
    {
        bool finalRunning = running && IsInRange();
        if (finalRunning == isRunning) return; // no re-trigger

        isRunning = finalRunning;

        if (cameraShake == null)
            return;

        // Smooth ramp in/out. This avoids harsh snapping and reduces jitter.
        StartMagnitudeRoutine(finalRunning ? runShakeMagnitude : originalShakeMagnitude, finalRunning);
    }

    private bool IsInRange()
    {
        // Resolve player occasionally (not every call) to avoid Find spikes.
        if (player == null && Time.time >= _nextPlayerResolveTime)
        {
            _nextPlayerResolveTime = Time.time + 0.5f;
            ResolvePlayer();
        }

        if (player == null) return false;

        Vector3 d = player.position - transform.position;
        return d.sqrMagnitude <= maxShakeDistanceSqr;
    }

    private void ResolvePlayer()
    {
        try
        {
            if (!string.IsNullOrEmpty(playerTag))
            {
                var go = GameObject.FindGameObjectWithTag(playerTag);
                if (go != null) { player = go.transform; return; }
            }
        }
        catch { }

        // Optional fallback (kept for compatibility)
        var named = GameObject.Find("Player");
        if (named != null) player = named.transform;
    }

    private void StartMagnitudeRoutine(float targetMagnitude, bool shouldBeShaking)
    {
        if (cameraShake == null) return;

        StopMagnitudeRoutine();

        // Ensure the shake generator is running if we are ramping up.
        // If ramping down to 0, we keep it running during the fade and stop at the end.
        if (shouldBeShaking)
        {
            if (!cameraShake.isActiveAndEnabled)
                return;
            cameraShake.StartShake();
        }
        else
        {
            // If already stopped, just restore magnitude.
            // (CameraShake may implement internal state; we avoid calling Play repeatedly.)
            cameraShake.StartShake();
        }

        magnitudeRoutine = StartCoroutine(CoRampMagnitude(targetMagnitude, shouldBeShaking));
    }

    private void StopMagnitudeRoutine()
    {
        if (magnitudeRoutine != null)
        {
            StopCoroutine(magnitudeRoutine);
            magnitudeRoutine = null;
        }
    }

    private IEnumerator CoRampMagnitude(float targetMagnitude, bool shouldKeepShaking)
    {
        if (cameraShake == null) yield break;

        float startMagnitude = cameraShake.shakeMagnitude;
        float duration = Mathf.Max(0.01f, magnitudeRampSeconds);
        float elapsed = 0f;

        // Throttled updates: reduces tiny per-frame writes and makes behavior stable.
        var wait = new WaitForSeconds(Mathf.Max(0.01f, magnitudeUpdateInterval));

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            cameraShake.shakeMagnitude = Mathf.Lerp(startMagnitude, targetMagnitude, t);
            yield return wait;
        }

        cameraShake.shakeMagnitude = targetMagnitude;

        if (!shouldKeepShaking)
        {
            cameraShake.StopShake();
        }

        magnitudeRoutine = null;
    }
}
