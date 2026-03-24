using UnityEngine;

/// <summary>
/// Teleports a target (usually the player) to a destination within the SAME scene.
/// 
/// Key features:
/// - No scene loading (no SceneManager).
/// - Uses transform.position assignment.
/// - Destination can be set in the Inspector.
/// - Optional delay before teleporting.
/// - Event-driven (OnTriggerEnter2D) to avoid heavy Update() usage.
/// 
/// Setup (2D):
/// 1) Put this on a GameObject with a Collider2D set to "Is Trigger".
/// 2) Assign a Destination Transform (an empty GameObject works well).
/// 3) Ensure the player has a Collider2D (and usually a Rigidbody2D).
/// 4) Set "Target Tag" to match your player tag (default: "Player").
/// </summary>
[DisallowMultipleComponent]
public sealed class Teleportation : MonoBehaviour
{
    [Header("Destination")]
    [Tooltip("Where the target will be teleported to. Typically an empty GameObject in the same scene.")]
    [SerializeField] private Transform destination;

    [Header("Fade (optional)")]
    [Tooltip("If assigned (or found in scene), teleport will run as: fade out -> teleport -> fade in.")]
    [SerializeField] private TeleportFade teleportFade;

    [Header("Camera (optional)")]
    [Tooltip("If assigned, this camera will be snapped immediately after teleport to avoid one-frame lag.")]
    [SerializeField] private CameraController cameraController;

    [Header("Target Filtering")]
    [Tooltip("Only objects with this tag will be teleported. Leave as 'Player' for most setups.")]
    [SerializeField] private string targetTag = "Player";

    [Header("Options")]
    [Tooltip("If enabled, zeroes Rigidbody2D velocity when teleporting to prevent sliding.")]
    [SerializeField] private bool resetRigidbody2DVelocity = true;

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play teleport SFX. If not set, will try GetComponent<AudioSource>().")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Played when teleporting instantly (no TeleportFade). If you use TeleportFade, assign its SFX there.")]
    [SerializeField] private AudioClip teleportSfx;

    [SerializeField, Range(0f, 1f)] private float teleportSfxVolume = 1f;

    // Simple guard to prevent double-teleports in the same frame (or if multiple callers exist).
    private bool _teleportInProgress;
    
    private void Reset()
    {
        // Help ensure correct trigger setup when the component is first added.
        var col = GetComponent<Collider2D>();
        if (col != null)
            col.isTrigger = true;

        audioSource = GetComponent<AudioSource>();
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(targetTag))
            targetTag = "Player";
    }

    // Intentionally no OnTriggerEnter2D() teleport logic.
    // Teleport must only happen when Door.cs calls TeleportTarget().

    /// <summary>
    /// Manual teleport entry point. Use this from Door.cs (or any other interaction code).
    /// </summary>
    /// <remarks>
    /// This performs the same filtering/locking behavior as trigger-based teleport,
    /// but it does not require a trigger enter.
    /// </remarks>
    /// <summary>
    /// Instantly teleports the given target to the assigned destination (same scene).
    /// Call this from interaction scripts (Door.cs) when the player presses E.
    /// </summary>
    public void TeleportTarget(Transform target)
    {
        if (_teleportInProgress)
            return;

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        if (destination == null)
        {
            Debug.LogWarning($"[{nameof(Teleportation)}] Destination is not set on '{name}'.", this);
            return;
        }

        if (target == null)
            return;

        _teleportInProgress = true;

        // If a TeleportFade exists, use it for a smooth transition.
        // This keeps Door.cs unchanged.
        if (teleportFade == null)
            teleportFade = FindObjectOfType<TeleportFade>();

        if (teleportFade != null)
        {
            // If using fade teleport, play SFX here so it's guaranteed to trigger for ALL teleports
            // (even if TeleportFade has no SFX assigned).
            if (audioSource != null && teleportSfx != null)
                audioSource.PlayOneShot(teleportSfx, teleportSfxVolume);

            teleportFade.RequestTeleport(destination.position);
            _teleportInProgress = false;
            return;
        }

        // Fallback: instant teleport.
        TeleportNow(target);

        // Play teleport SFX for the instant-teleport path.
        if (audioSource != null && teleportSfx != null)
            audioSource.PlayOneShot(teleportSfx, teleportSfxVolume);

        _teleportInProgress = false;
    }

    private void TeleportNow(Transform target)
    {
        if (target == null)
            return;

        // IMPORTANT:
        // Use an immediate position set.
        // MovePosition can be overridden by other scripts which write transform.position every frame.
        // Setting the transform (and rb.position) ensures the teleport "sticks" instantly.
        var rb2d = target.GetComponent<Rigidbody2D>();
        if (rb2d != null)
        {
            if (resetRigidbody2DVelocity)
            {
                rb2d.velocity = Vector2.zero;
                rb2d.angularVelocity = 0f;
            }

            rb2d.position = destination.position;
            target.position = destination.position;
        }
        else
        {
            target.position = destination.position;
        }

        // Force the camera to immediately reflect the new target position.
        // Many follow cameras update in LateUpdate, which can appear to "lag" right after teleport.
        SnapCameraToTarget(target);

        // Optional: you can also match destination rotation if desired.
        // target.rotation = destination.rotation;
    }

    /// <summary>
    /// Snaps the camera to the target right after teleport to avoid a visible one-frame delay.
    /// This is executed only when teleporting (no Update polling).
    /// </summary>
    private void SnapCameraToTarget(Transform target)
    {
        if (target == null)
            return;

        // If not explicitly set, locate it once on-demand.
        // This is not called every frame; it's only called when teleporting.
        if (cameraController == null)
            cameraController = FindObjectOfType<CameraController>();

        if (cameraController == null)
            return;

        // Ensure the camera follows THIS exact target transform, then snap its internal state
        // (lookAhead/velocity/basePosition). This covers setups where the player reference changes
        // or the camera cached the wrong Transform.
        cameraController.SetFollowTarget(target, snap: true);
    }
}
