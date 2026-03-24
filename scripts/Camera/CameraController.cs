using UnityEngine;
using UnityEngine.SceneManagement;

public class CameraController : MonoBehaviour
{
    // External offset used by effects (e.g., camera shake)
    public static Vector3 externalOffset = Vector3.zero;

    /// <summary>
    /// Forces the camera to immediately align with the current follow target.
    /// Call this after instantaneous player movement (teleport) to prevent one-frame lag
    /// and to reset smoothing state so there is no jitter.
    /// </summary>
    public void SnapToTarget()
    {
        if (!usePlayerFollow)
            return;

        if (player == null)
            TryBindPlayer();

        if (player == null)
            return;

        // Reset follow state so next LateUpdate continues smoothly from the new position.
        lookAhead = 0f;
        velocity = Vector3.zero;

        // Snap respecting axis settings and offsets (no lookAhead for snap).
        float snapX = followX ? (player.position.x + xOffset) : transform.position.x;
        float snapY = followY ? (player.position.y + yOffset) : transform.position.y;
        basePosition = new Vector3(snapX, snapY, fixedZ);
        transform.position = basePosition + externalOffset;
    }

    //Room camera
    [SerializeField] private float speed;
    private float currentPosX;
    private Vector3 velocity = Vector3.zero;

    //Follow player
    [SerializeField] private Transform player;
    [SerializeField] private float aheadDistance;
    [SerializeField] private float cameraSpeed;

    [Header("Axis Follow")]
    [Tooltip("If true, camera follows player's X position (plus lookAhead and xOffset).")]
    [SerializeField] private bool followX = true;

    [Tooltip("If true, camera follows player's Y position.")]
    [SerializeField] private bool followY = true;

    [Tooltip("Extra horizontal offset added to the camera when following X.")]
    [SerializeField] private float xOffset = 0f;

    [Tooltip("Extra vertical offset added to the camera when following Y.")]
    [SerializeField] private float yOffset = 0f;

    private float lookAhead;

    [SerializeField] private bool usePlayerFollow = true;

    // Base position without shake (used as the logical camera position)
    private Vector3 basePosition;
    // Fixed Y/Z used when following player in a side-scroller (prevents shake from drifting baseline)
    private float fixedY;
    private float fixedZ;

    private void Awake()
    {
        TryBindPlayer();
        // Initialize baseline positions so shake never alters the logical camera position
        fixedY = transform.position.y;
        fixedZ = transform.position.z;
        basePosition = transform.position;

        // Ensure internal follow state matches the starting positions.
        SnapToTarget();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // When a new scene loads, rebind to the persistent Player object (DontDestroyOnLoad)
        TryBindPlayer();
        // Reset lookAhead to avoid a big jump on first frame
        lookAhead = 0f;

        // Re-initialize baseline from current transform so next frames don't accumulate previous shake
        fixedY = transform.position.y;
        fixedZ = transform.position.z;
        basePosition = transform.position;
    }

    private void TryBindPlayer()
    {
        if (player != null) return;
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p != null)
        {
            player = p.transform;
        }
    }

    /// <summary>
    /// Explicitly assigns the follow target.
    /// Useful if your teleport/respawn system swaps the player GameObject,
    /// or if the camera cached the wrong Transform.
    /// </summary>
    public void SetFollowTarget(Transform newTarget, bool snap = true)
    {
        player = newTarget;

        if (snap)
            SnapToTarget();
    }

    private void LateUpdate()
    {
        // If the player reference becomes invalid (destroyed / swapped), re-acquire.
        if (player == null)
        {
            TryBindPlayer();
        }

        if (usePlayerFollow && player != null)
        {
            // Update look-ahead first
            lookAhead = Mathf.Lerp(lookAhead, (aheadDistance * player.localScale.x), Time.deltaTime * cameraSpeed);

            // Compute logical (base) position independent of shake, honoring axis settings and offsets.
            float x = followX ? (player.position.x + lookAhead + xOffset) : transform.position.x;
            float y = followY ? (player.position.y + yOffset) : transform.position.y;
            basePosition = new Vector3(x, y, fixedZ);

            // Apply visual shake offset only to the rendered position
            transform.position = basePosition + externalOffset;
        }
        else
        {
            // Room camera mode: smoothly move the logical position, then add shake visually
            basePosition = Vector3.SmoothDamp(
                basePosition,
                new Vector3(currentPosX, fixedY, fixedZ),
                ref velocity,
                speed
            );

            transform.position = basePosition + externalOffset;
        }
    }

    public void MoveToNewRoom(Transform _newRoom)
    {
        currentPosX = _newRoom.position.x;
    }
}