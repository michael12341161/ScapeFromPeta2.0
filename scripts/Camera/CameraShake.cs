using UnityEngine;

public class CameraShake : MonoBehaviour
{
    [Header("Intensity")]
    [Tooltip("Maximum positional shake amplitude in world units.")]
    public float shakeMagnitude = 0.05f;
    [Tooltip("Optional rotational shake (degrees) at maximum intensity.")]
    public float rotationMagnitude = 3f;

    [Header("Dynamics")]
    [Range(0.1f, 60f)]
    [Tooltip("How quickly the noise changes. Higher = more jittery, lower = smoother.")]
    public float frequency = 20f;
    [Tooltip("How quickly shake decays when not sustained (units per second).")]
    public float decayRate = 1.5f;
    [Tooltip("How fast to reach sustained intensity when StartShake() is active (units per second).")]
    public float recoveryRate = 3f;
    [Range(0f, 1f)]
    [Tooltip("Target trauma level while sustained. 1 = full intensity.")]
    public float sustainedTrauma = 0.7f;
    [Tooltip("Small damping to remove micro-jitter from noise.")]
    [Range(0f, 0.2f)] public float smoothingTime = 0.02f;

    [Header("Axes/Options")]
    [Tooltip("Scale per-axis contribution for positional shake.")]
    public Vector2 axisMultiplier = new Vector2(1f, 1f);
    public bool enablePosition = true;
    public bool enableRotation = true;
    public bool useUnscaledTime = true;

    [Header("Performance/Smoothing")]
    [Tooltip("Maximum updates per second for shake computations. Lower values reduce CPU.")]
    [Range(10, 120)] public int maxUpdateFPS = 60;
    [Tooltip("Only recompute shake when target offset changes by at least this many units.")]
    [Range(0f, 0.5f)] public float minOffsetChange = 0.002f;
    [Tooltip("Use FixedUpdate stepping for more consistent motion at lower frame rates.")]
    public bool useFixedStep = false;

    [Header("Noise Seed")]
    [Tooltip("Seed for noise sampling. If 0, a random seed will be generated at runtime.")]
    public int seed = 0;

    // Backwards compatibility: EnemyMovementShake calls StartShake/StopShake and sets shakeMagnitude.
    private bool isSustained = false;

    // Trauma drives intensity smoothly [0..1]
    private float trauma = 0f;

    // Noise time states
    private float timeX;
    private float timeY;

    // Smoothed positional offset to reduce harsh jitter
    private Vector3 currentOffset;
    private Vector3 offsetVelocity;

    // Cache last computed target to avoid redundant work
    private Vector3 lastTargetOffset;
    private float lastRotZ;
    private float nextAllowedTime;

    // Preserve original rotation baseline
    private Quaternion baseLocalRotation;

    void Awake()
    {
        baseLocalRotation = transform.localRotation;
        if (seed == 0) seed = Random.Range(1, 99999);
        timeX = seed * 0.123f;
        timeY = seed * 0.456f;
    }

    void OnEnable()
    {
        ResetOutput();
    }

    void OnDisable()
    {
        ResetOutput();
    }

    private void ResetOutput()
    {
        CameraController.externalOffset = Vector3.zero;
        currentOffset = Vector3.zero;
        lastTargetOffset = Vector3.zero;
        lastRotZ = 0f;
        transform.localRotation = baseLocalRotation;
    }

    // Public API -------------------------------------------------------------

    // Continuous shaking (compatible with existing EnemyMovementShake)
    public void StartShake()
    {
        isSustained = true;
    }

    public void StopShake()
    {
        isSustained = false;
    }

    // One-off kick: add a burst of intensity that will naturally decay.
    public void AddTrauma(float amount)
    {
        trauma = Mathf.Clamp01(trauma + Mathf.Abs(amount));
    }

    public void SetTrauma(float amount)
    {
        trauma = Mathf.Clamp01(amount);
    }

    // Update loop ------------------------------------------------------------

    void Update()
    {
        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        // Throttle heavy work
        float now = useUnscaledTime ? Time.unscaledTime : Time.time;
        float minInterval = maxUpdateFPS > 0 ? (1f / maxUpdateFPS) : 0f;
        bool doWork = (now >= nextAllowedTime);
        if (!doWork && minOffsetChange > 0f)
        {
            // Still apply smoothing toward last known target, cheap path
            currentOffset = Vector3.SmoothDamp(currentOffset, lastTargetOffset, ref offsetVelocity, smoothingTime);
            CameraController.externalOffset = currentOffset;
            if (enableRotation)
                transform.localRotation = baseLocalRotation * Quaternion.Euler(0f, 0f, lastRotZ);
            else
                transform.localRotation = baseLocalRotation;
            return;
        }
        nextAllowedTime = now + minInterval;

        if (useFixedStep)
        {
            // Step multiple small updates to keep consistent motion when throttled
            float step = Mathf.Max(0.001f, 1f / Mathf.Max(30f, maxUpdateFPS));
            float remaining = dt;
            while (remaining > 0f)
            {
                float s = Mathf.Min(step, remaining);
                Tick(s);
                remaining -= s;
            }
        }
        else
        {
            Tick(dt);
        }
    }

    private void Tick(float dt)
    {
        // Drive trauma towards target based on sustain state
        if (isSustained)
        {
            trauma = Mathf.MoveTowards(trauma, sustainedTrauma, recoveryRate * dt);
        }
        else
        {
            trauma = Mathf.MoveTowards(trauma, 0f, decayRate * dt);
        }

        // Compute amplitude (square to bias towards lower intensities and smooth response)
        float amp = shakeMagnitude * trauma * trauma;

        // Target offset and rotation
        Vector3 targetOffset = Vector3.zero;
        float rotZ = 0f;

        if (amp > 0.00001f)
        {
            // Advance noise times for smooth motion
            float f = frequency * dt;
            timeX += f;
            timeY += f * 1.37f;

            // Sample Perlin noise in [-1, 1]
            float nx = (Mathf.PerlinNoise(seed + timeX, seed + 0.0f) * 2f) - 1f;
            float ny = (Mathf.PerlinNoise(seed + 0.0f, seed + timeY) * 2f) - 1f;
            float nr = (Mathf.PerlinNoise(seed + timeX * 0.5f, seed + timeY * 0.5f) * 2f) - 1f;

            if (enablePosition)
            {
                targetOffset = new Vector3(nx * axisMultiplier.x, ny * axisMultiplier.y, 0f) * amp;
            }

            if (enableRotation)
            {
                // Use a stronger curve for rotation to keep it subtle at low intensities
                float rotAmp = rotationMagnitude * (trauma * trauma);
                rotZ = nr * rotAmp;
            }
        }

        // Skip heavy smoothing work if target barely changed
        if (minOffsetChange > 0f && (targetOffset - lastTargetOffset).sqrMagnitude < (minOffsetChange * minOffsetChange))
        {
            // keep previous targets, but still lightly nudge currentOffset
            currentOffset = Vector3.SmoothDamp(currentOffset, lastTargetOffset, ref offsetVelocity, smoothingTime);
        }
        else
        {
            lastTargetOffset = targetOffset;
            lastRotZ = rotZ;
            currentOffset = Vector3.SmoothDamp(currentOffset, targetOffset, ref offsetVelocity, smoothingTime);
        }

        // Apply to CameraController offset so it remains purely visual and additive to follow
        CameraController.externalOffset = currentOffset;

        // Apply rotation around Z while keeping original baseline
        if (enableRotation)
        {
            transform.localRotation = baseLocalRotation * Quaternion.Euler(0f, 0f, lastRotZ);
        }
        else
        {
            transform.localRotation = baseLocalRotation;
        }
    }
}
