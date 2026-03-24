using System.Collections;
using UnityEngine;

public class girlchase : MonoBehaviour 
{
    [Header("Patrol Points")]
    [SerializeField] private Transform leftEdge;
    [SerializeField] private Transform rightEdge;

    [Header("girl")]
    [SerializeField] private Transform enemy;

    [Header("Movement parameters")]
    [SerializeField] private float speed;
    private Vector3 initScale;
    private bool movingLeft;

    [Header("Idle Behaviour")]
    [SerializeField] private float idleDuration;
    private float idleTimer;

    [Header("girl Animator")]
    [SerializeField] private Animator anim;

    [Header("Run Audio")]
    [SerializeField] private AudioSource runAudioSource;
    [SerializeField] private AudioClip runClip;
    [SerializeField, Range(0f, 1f)] private float runVolume = 1f;
    
    [Header("Laugh Audio")]
    [SerializeField] private AudioSource laughAudioSource;
    [SerializeField] private AudioClip laughClip;
    [SerializeField, Range(0f, 1f)] private float laughVolume = 0.8f;
    [SerializeField] private float laughInterval = 3f; // Time between laughs
    [SerializeField] private bool playLaughWhileChasing = true;
    
    [Header("Audio Settings")]
    [SerializeField] private bool randomizePitch = true;
    [SerializeField] private Vector2 pitchRange = new Vector2(0.95f, 1.05f);
    [SerializeField] private bool autoGetAudioSource = true;
    [SerializeField] private bool force2D = true;
    [SerializeField] private bool debugAudio = false;

    [Header("Audio Fade")]
    [SerializeField] private float fadeInSeconds = 0.15f;
    [SerializeField] private float fadeOutSeconds = 0.6f;

    // Audio coroutine management
    private Coroutine runVolumeFadeRoutine;
    private Coroutine laughVolumeFadeRoutine;
    private Coroutine laughPlayRoutine;
    private float runAudioTargetVolume = -1f;

    [Header("Chase Settings")]
    [SerializeField] private Transform player;
    [SerializeField] private float acceleration = 12f;
    [Tooltip("Extra distance beyond detectRange required to stop chasing (prevents rapid toggling).")]
    [SerializeField] private float disengageBuffer = 2f;
    
    [Header("Detection")]
    [SerializeField] private float detectRange = 20f;
    [Tooltip("How often to check player distance (seconds). Higher = less CPU; lower = more responsive.")]
    [SerializeField] private float detectCheckInterval = 0.08f;

    // Cached components
    private Rigidbody2D rb;
    private float detectRangeSqr;
    private bool hasRigidbody;
    private bool isRunAudioPlaying;
    private bool isLaughAudioActive;

    // Chase state and movement smoothing
    private bool isChasing;
    private float _desiredX = 0f; // desired horizontal velocity (units/sec)
    private bool _runAnimState = false;

    // Detection throttling
    private float _nextDetectTime;

    // Reusable Vector3 to reduce allocations
    private Vector3 newScale;
    private Vector3 newPosition;

    private void Awake()
    {
        InitializeReferences();
        CacheComponents();
        ConfigureAudio();

        detectRangeSqr = detectRange * detectRange;
        _nextDetectTime = 0f;

        // For smooth movement, if a Rigidbody2D is present we drive motion via velocity.
        // Interpolation reduces visible jitter when camera/render update rate differs from physics rate.
        if (hasRigidbody && rb != null)
        {
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        }
    }

    private void InitializeReferences()
    {
        if (enemy == null) enemy = transform;
        initScale = enemy.localScale;
        newScale = initScale;
    }

    private void CacheComponents()
    {
        rb = enemy.GetComponent<Rigidbody2D>();
        if (rb == null) rb = enemy.GetComponentInParent<Rigidbody2D>();
        if (rb == null) rb = GetComponent<Rigidbody2D>();
        hasRigidbody = rb != null;
    }

    private void ConfigureAudio()
    {
        TryAutoAssignAudioSources();
        
        // Configure Run Audio
        if (runAudioSource != null)
        {
            ConfigureAudioSource(runAudioSource, true);
            
            if (debugAudio)
            {
                string clipName = runClip != null ? runClip.name : 
                                 (runAudioSource.clip != null ? runAudioSource.clip.name : "none");
                Debug.Log("[girlchase] Run Audio: source=" + (runAudioSource != null) + " clip=" + clipName);
            }
        }
        
        // Configure Laugh Audio
        if (laughAudioSource != null)
        {
            ConfigureAudioSource(laughAudioSource, false);
            
            if (debugAudio)
            {
                string clipName = laughClip != null ? laughClip.name : 
                                 (laughAudioSource.clip != null ? laughAudioSource.clip.name : "none");
                Debug.Log("[girlchase] Laugh Audio: source=" + (laughAudioSource != null) + " clip=" + clipName);
            }
        }
    }

    private void ConfigureAudioSource(AudioSource source, bool shouldLoop)
    {
        if (source == null) return;
        
        if (force2D) source.spatialBlend = 0f;
        source.playOnAwake = false;
        source.loop = shouldLoop;
        source.dopplerLevel = 0f;
        source.ignoreListenerPause = true;
    }

    private void OnDisable()
    {
        SetRun(false);
        StopAllAudio();
    }

    private void Update()
    {
        if (player == null) TryResolvePlayer();

        // Throttle detection checks to reduce CPU cost on low-end machines.
        // When already chasing, we check more frequently for responsiveness.
        float interval = isChasing ? Mathf.Min(detectCheckInterval, 0.05f) : detectCheckInterval;
        if (Time.time >= _nextDetectTime)
        {
            _nextDetectTime = Time.time + Mathf.Max(0.02f, interval);
            EvaluateDetection();
        }

        if (isChasing)
        {
            // Reset idle timer so patrol doesn't immediately flip when chase ends
            idleTimer = 0f;
            ChasePlayer();
        }
        else
        {
            // Patrol handles its own movement and run animation state
            Patrol();
        }
    }

    private void FixedUpdate()
    {
        // Smooth, frame-rate independent physics movement.
        if (hasRigidbody && rb != null)
        {
            Vector2 current = rb.velocity;
            Vector2 target = new Vector2(_desiredX, current.y);

            // Always smooth velocity changes when a Rigidbody is present.
            // This avoids snapping/jitter and keeps gravity/jump intact.
            rb.velocity = Vector2.MoveTowards(current, target, acceleration * Time.fixedDeltaTime);
        }
    }

    // Returns true and outputs normalized min/max patrol X when both edges are assigned
    private bool TryGetPatrolBounds(out float minX, out float maxX)
    {
        if (leftEdge == null || rightEdge == null)
        {
            minX = maxX = enemy != null ? enemy.position.x : transform.position.x;
            return false;
        }
        minX = Mathf.Min(leftEdge.position.x, rightEdge.position.x);
        maxX = Mathf.Max(leftEdge.position.x, rightEdge.position.x);
        return true;
    }

    private void Patrol()
    {
        if (!TryGetPatrolBounds(out float minX, out float maxX))
        {
            // No patrol edges assigned: stay idle without errors
            SetRun(false);
            _desiredX = 0f;
            return;
        }

        // If we have a Rigidbody, do NOT write to transform.position (can fight physics and cause jitter).
        // Instead, stop at the edge and let the velocity logic handle movement.
        float x = hasRigidbody && rb != null ? rb.position.x : enemy.position.x;

        if (movingLeft)
        {
            if (x > minX)
                MoveInDirection(-1);
            else
                HandleDirectionChange();
        }
        else
        {
            if (x < maxX)
                MoveInDirection(1);
            else
                HandleDirectionChange();
        }
    }

    private void HandleDirectionChange()
    {
        SetRun(false);
        _desiredX = 0f;

        idleTimer += Time.deltaTime;
        if (idleTimer > idleDuration)
        {
            idleTimer = 0f;
            movingLeft = !movingLeft;
        }
    }

    private void MoveInDirection(int direction)
    {
        idleTimer = 0;
        SetRun(true);

        float absX = Mathf.Abs(initScale.x);
        newScale.Set(absX * direction, initScale.y, initScale.z);
        enemy.localScale = newScale;

        if (hasRigidbody && rb != null)
        {
            // Drive motion via Rigidbody velocity (smoothed in FixedUpdate)
            _desiredX = direction * speed;
        }
        else
        {
            // Fallback without Rigidbody
            Vector3 pos = enemy.position;
            pos.x += Time.deltaTime * direction * speed;
            enemy.position = pos;
        }
    }

    private void FaceTarget(Vector3 targetPos)
    {
        float magX = Mathf.Abs(initScale.x);
        if (magX < 0.0001f) magX = 1f;
        
        int direction = targetPos.x < enemy.position.x ? -1 : 1;
        
        newScale.Set(magX * direction, initScale.y, initScale.z);
        enemy.localScale = newScale;
    }

    private void TryResolvePlayer()
    {
        if (player != null) return;

        // Resolve player strictly by tag to ensure we only chase the intended target.
        // Make sure your Player GameObject is tagged as "Player" in the Inspector.
        GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj != null)
            player = playerObj.transform;
    }

    private void SetRun(bool value)
    {
        if (anim != null && _runAnimState != value)
        {
            anim.SetBool("run", value);
            _runAnimState = value;
        }
    }

    private void ToggleChase(bool chasing)
    {
        if (isChasing == chasing) return;
        isChasing = chasing;
        idleTimer = 0f;

        if (!chasing)
        {
            // Stop smoothly
            _desiredX = 0f;
            SetRun(false);
        }

        SetAudioState(chasing);
    }

    public void ChasePlayer()
    {
        if (player == null) return;
        ChaseTowards(player.position);
    }

    public void ChaseTowards(Vector3 worldTarget)
    {
        SetRun(true);

        FaceTarget(worldTarget);

        // Use Rigidbody position if available (avoids transform/physics mismatch)
        Vector2 currentPos = hasRigidbody && rb != null ? rb.position : (Vector2)enemy.position;
        float dx = worldTarget.x - currentPos.x;

        // Only chase horizontally (2D side-scroller style). This prevents jitter from tiny Y differences.
        float dirX = 0f;
        if (Mathf.Abs(dx) > 0.01f)
            dirX = dx > 0f ? 1f : -1f;

        if (hasRigidbody && rb != null)
        {
            // Desired velocity gets smoothed in FixedUpdate via MoveTowards.
            _desiredX = dirX * speed;
        }
        else
        {
            // Fallback without Rigidbody
            Vector3 pos = enemy.position;
            pos.x = Mathf.MoveTowards(pos.x, worldTarget.x, speed * Time.deltaTime);
            enemy.position = pos;
        }
    }

    // AUDIO MANAGEMENT
    private void SetAudioState(bool shouldPlay)
    {
        if (shouldPlay)
        {
            // Handle Run Audio
            if (runAudioSource != null)
            {
                if (runClip == null && debugAudio)
                    Debug.LogWarning("[girlchase] Run Clip not assigned.");
                
                EnsureRunAudioPlaying();
                FadeAudioTo(runAudioSource, ref runAudioTargetVolume, ref runVolumeFadeRoutine, 
                           runVolume, fadeInSeconds, false);
            }
            
            // Handle Laugh Audio
            if (laughAudioSource != null && playLaughWhileChasing)
            {
                if (laughClip == null && debugAudio)
                    Debug.LogWarning("[girlchase] Laugh Clip not assigned.");
                
                StartLaughSequence();
            }
        }
        else
        {
            // Fade out Run Audio
            if (isRunAudioPlaying && runAudioSource != null)
                FadeAudioTo(runAudioSource, ref runAudioTargetVolume, ref runVolumeFadeRoutine, 
                           0f, fadeOutSeconds, true);
            
            // Fade out Laugh Audio
            StopLaughSequence();
        }
    }

    private void StartLaughSequence()
    {
        if (!isLaughAudioActive)
        {
            // Reset any lingering state from a previous chase so the laugh can play again
            if (laughAudioSource != null)
            {
                laughAudioSource.time = 0f;
                laughAudioSource.volume = 0f;
            }
            CancelAudioFade(ref laughVolumeFadeRoutine);

            isLaughAudioActive = true;
            if (laughPlayRoutine != null)
                StopCoroutine(laughPlayRoutine);
            laughPlayRoutine = StartCoroutine(PlayLaughPeriodically());
        }
    }

    private void StopLaughSequence()
    {
        // Mark sequence inactive and cancel the coroutine immediately so we don't keep waiting
        isLaughAudioActive = false;

        if (laughPlayRoutine != null)
        {
            StopCoroutine(laughPlayRoutine);
            laughPlayRoutine = null;
        }

        // Immediately cancel any ongoing fade on laugh and stop the source so it can restart next chase
        CancelAudioFade(ref laughVolumeFadeRoutine);

        if (laughAudioSource != null)
        {
            if (laughAudioSource.isPlaying)
                laughAudioSource.Stop();

            // Reset state so next chase restarts cleanly
            laughAudioSource.clip = null;
        }
    }

    private IEnumerator PlayLaughPeriodically()
    {
        // Small initial delay alignment guard to avoid immediate replay race when re-entering chase
        float safeDelay = 0.02f;
        if (safeDelay > 0f) yield return new WaitForSeconds(safeDelay);

        while (isLaughAudioActive)
        {
            if (laughAudioSource != null && laughClip != null)
            {
                // Play laugh with fade in
                laughAudioSource.clip = laughClip;

                if (randomizePitch)
                    laughAudioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
                else
                    laughAudioSource.pitch = 1f;

                laughAudioSource.volume = 0f;
                laughAudioSource.Play();

                // Fade in
                yield return CoFadeAudio(laughAudioSource, laughVolume, fadeInSeconds);

                // Wait for clip to finish (guard against negative or tiny times)
                float waitAfterFadeIn = Mathf.Max(0f, laughClip.length - fadeInSeconds);
                float elapsed = 0f;
                while (elapsed < waitAfterFadeIn && isLaughAudioActive)
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                if (!isLaughAudioActive) yield break;

                // Fade out
                yield return CoFadeAudio(laughAudioSource, 0f, fadeOutSeconds);

                if (!isLaughAudioActive) yield break;

                // Wait before next laugh, but allow early exit if chase stops
                float t = 0f;
                while (t < laughInterval && isLaughAudioActive)
                {
                    t += Time.deltaTime;
                    yield return null;
                }
            }
            else
            {
                yield return null;
            }
        }
    }

    private void EnsureRunAudioPlaying()
    {
        if (runAudioSource == null) return;

        if (runClip == null)
        {
            if (runAudioSource.clip != null)
                runClip = runAudioSource.clip;
            else
                return;
        }

        if (runAudioSource.isPlaying && runAudioSource.clip == runClip) return;

        runAudioSource.clip = runClip;
        
        if (randomizePitch)
            runAudioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        else
            runAudioSource.pitch = 1f;

        if (runAudioTargetVolume < 0f)
            runAudioSource.volume = 0f;
        
        runAudioSource.Play();
        isRunAudioPlaying = true;
    }

    private void StopAllAudio()
    {
        StopRunAudio();
        StopLaughSequence();
    }

    private void StopRunAudio()
    {
        if (runAudioSource == null) return;
        
        CancelAudioFade(ref runVolumeFadeRoutine);
        
        if (runAudioSource.isPlaying)
            runAudioSource.Stop();
        
        isRunAudioPlaying = false;
        runAudioTargetVolume = -1f;
    }

    private void FadeAudioTo(AudioSource source, ref float targetVolume, ref Coroutine fadeRoutine, 
                             float target, float duration, bool stopWhenZero)
    {
        if (source == null) return;

        target = Mathf.Clamp01(target);
        
        if (Mathf.Approximately(source.volume, target) && 
            Mathf.Approximately(targetVolume, target))
            return;

        targetVolume = target;
        CancelAudioFade(ref fadeRoutine);
        fadeRoutine = StartCoroutine(CoFadeAudioRoutine(source, target, duration, stopWhenZero));
    }

    private IEnumerator CoFadeAudioRoutine(AudioSource source, float target, float duration, bool stopWhenZero)
    {
        if (target > 0f && !source.isPlaying)
        {
            source.volume = 0f;
            source.Play();
        }

        yield return CoFadeAudio(source, target, duration);

        if (stopWhenZero && target <= 0.001f && source != null)
        {
            source.Stop();
            if (source == runAudioSource)
                isRunAudioPlaying = false;
        }
    }

    private IEnumerator CoFadeAudio(AudioSource source, float target, float duration)
    {
        float start = source.volume;
        
        if (duration <= 0f)
        {
            source.volume = target;
        }
        else
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (source == null) yield break;
                
                elapsed += Time.deltaTime;
                source.volume = Mathf.Lerp(start, target, elapsed / duration);
                yield return null;
            }
            source.volume = target;
        }
    }

    private void CancelAudioFade(ref Coroutine fadeRoutine)
    {
        if (fadeRoutine != null)
        {
            StopCoroutine(fadeRoutine);
            fadeRoutine = null;
        }
    }

    private void TryAutoAssignAudioSources()
    {
        if (!autoGetAudioSource) return;

        // Auto-assign run audio source
        if (runAudioSource == null)
        {
            AudioSource[] sources = GetComponentsInChildren<AudioSource>(true);
            if (sources.Length > 0)
                runAudioSource = sources[0];
            else
            {
                Transform targetTransform = enemy != null ? enemy : transform;
                runAudioSource = targetTransform.gameObject.AddComponent<AudioSource>();
            }
        }

        // Auto-assign laugh audio source (create separate one)
        if (laughAudioSource == null)
        {
            AudioSource[] sources = GetComponentsInChildren<AudioSource>(true);
            foreach (var source in sources)
            {
                if (source != runAudioSource)
                {
                    laughAudioSource = source;
                    break;
                }
            }
            
            if (laughAudioSource == null)
            {
                Transform targetTransform = enemy != null ? enemy : transform;
                laughAudioSource = targetTransform.gameObject.AddComponent<AudioSource>();
            }
        }
    }

    private void OnValidate()
    {
        fadeInSeconds = Mathf.Max(0f, fadeInSeconds);
        fadeOutSeconds = Mathf.Max(0f, fadeOutSeconds);
        laughInterval = Mathf.Max(0.1f, laughInterval);
        detectRange = Mathf.Max(0.1f, detectRange);
        detectCheckInterval = Mathf.Clamp(detectCheckInterval, 0.02f, 0.5f);
        detectRangeSqr = detectRange * detectRange;
        disengageBuffer = Mathf.Max(0f, disengageBuffer);

        if (autoGetAudioSource && (runAudioSource == null || laughAudioSource == null))
            TryAutoAssignAudioSources();

        if (runAudioSource != null && force2D)
            runAudioSource.spatialBlend = 0f;

        if (laughAudioSource != null && force2D)
            laughAudioSource.spatialBlend = 0f;

        if (pitchRange == Vector2.zero)
            pitchRange = new Vector2(0.95f, 1.05f);
    }

    /// <summary>
    /// Distance + hysteresis detection, called at a throttled interval from Update.
    /// Keeps behavior stable and reduces per-frame work.
    /// </summary>
    private void EvaluateDetection()
    {
        if (player == null) return;

        // Use Rigidbody position if available (slightly cheaper than transform.position when physics-driven)
        Vector2 ePos = hasRigidbody && rb != null ? rb.position : (Vector2)enemy.position;
        Vector2 pPos = player.position;
        float sqrDist = (ePos - pPos).sqrMagnitude;

        // Hysteresis: enter at detectRange, exit only after exceeding detectRange + buffer
        float enterSqr = detectRangeSqr;
        float exitRange = detectRange + disengageBuffer;
        float exitSqr = exitRange * exitRange;

        if (!isChasing && sqrDist <= enterSqr)
            ToggleChase(true);
        else if (isChasing && sqrDist > exitSqr)
            ToggleChase(false);
    }
}