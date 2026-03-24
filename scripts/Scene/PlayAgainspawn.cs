using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Attach this to a GameObject placed at the desired spawn point in your main gameplay scene.
// It only activates when a Play-Again restart is requested from the Game Over screen.
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public class PlayAgainspawn : MonoBehaviour
{
    // Global flag: set true when Play Again is clicked
    static bool _pending;

    [Header("Ground Snap Settings")]
    [Tooltip("If true, will raycast down to place the player flush with the ground.")]
    [SerializeField] bool snapToGround = true;

    [Tooltip("Distance to raycast downward for ground detection.")]
    [SerializeField] float groundRayDistance = 30f;

    [Tooltip("Skin offset to keep the collider slightly above the ground after snapping.")]
    [SerializeField] float groundSkin = 0.02f;

    [Tooltip("Layers considered as ground during snap.")]
    [SerializeField] LayerMask groundLayers = ~0;

    [Tooltip("If true, freezes Y while snapping, then restores constraints after a short delay.")]
    [SerializeField] bool freezeYWhileSnapping = true;

    [Tooltip("Delay (seconds) before restoring constraints/gravity after snap.")]
    [SerializeField] float settleDelay = 0.1f;

    // Call from GameOver.Play() before loading the main scene
    public static void RequestPlayAgainSpawn()
    {
        _pending = true;
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    void Start()
    {
        // If scene is already loaded and pending, run now
        if (_pending)
            StartCoroutine(DoSpawnRoutine());
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_pending)
            StartCoroutine(DoSpawnRoutine());
    }

    IEnumerator DoSpawnRoutine()
    {
        // ensure all objects (player, colliders) are ready
        yield return null; // 1 frame

        var player = GameObject.FindGameObjectWithTag("Player");
        if (player == null) player = GameObject.Find("Player");

        // If still not found, wait a couple more frames
        int waitFrames = 5;
        while (player == null && waitFrames-- > 0)
        {
            yield return null;
            player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
        }

        if (player == null)
        {
            // No player found; cancel request so we don't loop in future loads
            _pending = false;
            yield break;
        }

        // Move player to this spawn point
        var p = player.transform.position;
        p.x = transform.position.x;
        p.y = transform.position.y;
        player.transform.position = p;

        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
        RigidbodyConstraints2D originalConstraints = rb ? rb.constraints : RigidbodyConstraints2D.None;
        float originalGravity = rb ? rb.gravityScale : 0f;

        // Compute bounds for accurate ground snap
        Bounds b = new Bounds(player.transform.position, Vector3.one * 0.5f);
        bool inited = false;
        var cols = player.GetComponentsInChildren<Collider2D>(true);
        foreach (var c in cols)
        {
            if (c == null) continue;
            if (!inited) { b = c.bounds; inited = true; }
            else b.Encapsulate(c.bounds);
        }
        if (!inited)
        {
            var c2d = player.GetComponent<Collider2D>();
            if (c2d != null) { b = c2d.bounds; inited = true; }
        }
        if (!inited)
        {
            var sr = player.GetComponentInChildren<SpriteRenderer>();
            if (sr != null) { b = sr.bounds; inited = true; }
        }
        float halfHeight = b.extents.y;

        if (rb)
        {
            rb.velocity = Vector2.zero;
            if (freezeYWhileSnapping)
                rb.constraints = originalConstraints | RigidbodyConstraints2D.FreezePositionY;
        }

        if (snapToGround)
        {
            float maxDist = Mathf.Max(0.1f, groundRayDistance) + halfHeight + 0.5f;
            Vector2 rayOrigin = new Vector2(b.center.x, b.max.y + 0.1f);
            var hit = Physics2D.Raycast(rayOrigin, Vector2.down, maxDist, groundLayers);
            if (hit.collider != null)
            {
                float newY = hit.point.y + halfHeight + groundSkin;
                var pos = player.transform.position;
                pos.y = newY;
                player.transform.position = pos;
            }
        }

        // Allow a short settle delay, then restore physics
        if (rb && freezeYWhileSnapping)
        {
            float wait = Mathf.Max(0f, settleDelay);
            if (wait > 0f)
                yield return new WaitForSecondsRealtime(wait);
            // Restore gravity and unfreeze, but ensure rotation freeze is kept as a sane default
            rb.gravityScale = originalGravity;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        }
        else if (rb)
        {
            // Ensure Rigidbody is not left frozen if we didn't freeze earlier
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
        }

        // Failsafe: ensure physics and typical movement components are enabled
        if (rb)
        {
            rb.simulated = true;
            rb.velocity = new Vector2(0, Mathf.Min(0f, rb.velocity.y)); // zero horizontal, don't pop upward
        }
        var pm = player.GetComponent<PlayerMovement>();
        if (pm != null) pm.enabled = true;
        var anim = player.GetComponent<Animator>();
        if (anim != null) anim.enabled = true;
        var pCols = player.GetComponentsInChildren<Collider2D>(true);
        foreach (var c in pCols) if (c != null) c.enabled = true;

        // One-shot
        _pending = false;
    }
}
