using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Enemy -> Player touch handler.
/// Attach to the ENEMY (the object that has the collider/trigger).
///
/// Requirements:
/// - Triggers Game Over when touching an object tagged "Player".
/// - Works with either Trigger or Collision.
/// - Prevents multiple triggers.
/// - Optional: disables player movement and/or plays audio/animation.
///
/// Unity 2019 (2D) compatible.
/// </summary>
public class Touch : MonoBehaviour
{
    /// <summary>
    /// Allows other scripts (like proximity-catch) to trigger the exact same caught/game-over flow
    /// without relying on physics OnTriggerEnter/OnCollisionEnter events.
    /// </summary>
    public void TriggerGameOverFromScript(GameObject playerObj)
    {
        if (_triggered) return;

        if (playerObj == null)
        {
            try
            {
                var go = GameObject.FindGameObjectWithTag(playerTag);
                if (go != null) playerObj = go;
                else
                {
                    var named = GameObject.Find("Player");
                    if (named != null) playerObj = named;
                }
            }
            catch { }
        }

        TriggerGameOver(playerObj);
    }

    [Header("Detection")]
    [Tooltip("Tag of the player object.")]
    [SerializeField] private string playerTag = "Player";

    [Tooltip("If set, only triggers when this exact player Transform is touched.")]
    [SerializeField] private Transform player;

    [Header("Game Over")]
    [Tooltip("If true, plays the JumpscarePeta video flow before loading the game over scene.")]
    [SerializeField] private bool useJumpscarePeta = true;

    [Tooltip("Optional override clip for the jumpscare (if empty, JumpscarePeta uses its default clip).")]
    [SerializeField] private UnityEngine.Video.VideoClip jumpscareOverrideClip;

    [Tooltip("Scene to load on Game Over when NOT using jumpscare, or as fallback. Default is 'gameover'.")]
    [SerializeField] private string gameOverSceneName = "gameover";

    [Tooltip("Optional: enable this object on Game Over (e.g. UI canvas).")]
    [SerializeField] private GameObject gameOverObject;

    [Header("Optional: Disable Player Control")]
    [Tooltip("If true, will disable common movement scripts on the player when caught.")]
    [SerializeField] private bool disablePlayerMovement = true;

    [Tooltip("Additional components (scripts) on the player to disable (optional).")]
    [SerializeField] private Behaviour[] extraPlayerComponentsToDisable;

    [Header("Optional: Sound / Animation")]
    [Tooltip("Optional: play a one-shot SFX when Game Over triggers.")]
    [SerializeField] private AudioClip gameOverSfx;

    [Range(0f, 1f)]
    [SerializeField] private float gameOverSfxVolume = 1f;

    [Tooltip("Optional: animator to trigger when caught (e.g. jumpscare).")]
    [SerializeField] private Animator animator;

    [Tooltip("Optional animator trigger parameter name. Leave empty to disable animator triggering.")]
    [SerializeField] private string caughtTrigger = "";

    [Header("Debug")]
    [SerializeField] private bool logTouch = false;

    private bool _triggered;
    private int _caughtHash;
    private bool _hasCaughtParam;

    private void Reset()
    {
        animator = GetComponent<Animator>();
    }

    private void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();

        // Cache trigger hash and validate it exists on the animator to avoid runtime errors.
        _hasCaughtParam = false;
        _caughtHash = 0;
        if (animator != null && !string.IsNullOrEmpty(caughtTrigger))
        {
            _caughtHash = Animator.StringToHash(caughtTrigger);
            try
            {
                var ps = animator.parameters;
                for (int i = 0; i < ps.Length; i++)
                {
                    if (ps[i].type == AnimatorControllerParameterType.Trigger && ps[i].nameHash == _caughtHash)
                    {
                        _hasCaughtParam = true;
                        break;
                    }
                }
            }
            catch { _hasCaughtParam = false; }
        }

        if (player == null)
        {
            var go = GameObject.FindGameObjectWithTag(playerTag);
            if (go != null) player = go.transform;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_triggered || other == null) return;
        if (!other.CompareTag(playerTag)) return;
        if (player != null && other.transform != player) return;

        TriggerGameOver(other.gameObject);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (_triggered || collision == null || collision.gameObject == null) return;
        if (!collision.gameObject.CompareTag(playerTag)) return;
        if (player != null && collision.transform != player) return;

        TriggerGameOver(collision.gameObject);
    }

    private void TriggerGameOver(GameObject playerObj)
    {
        _triggered = true;

        if (logTouch)
            Debug.Log($"[Touch] Player touched by '{name}'. Triggering Game Over.");

        // Ensure flashlight turns off and dark vision is disabled before switching scenes.
        // Mirrors the cleanup behavior used by other catch/game-over scripts in this project.
        try
        {
            if (playerObj == null)
            {
                var p = GameObject.FindGameObjectWithTag(playerTag);
                if (p != null) playerObj = p;
                else
                {
                    var named = GameObject.Find("Player");
                    if (named != null) playerObj = named;
                }
            }

            if (playerObj != null)
            {
                // PlayerMovement drives flashlight visuals through Animator bools (idlef/walkf/runf).
                var pAnim = playerObj.GetComponent<Animator>();
                if (pAnim != null)
                {
                    pAnim.SetBool("idlef", false);
                    pAnim.SetBool("walkf", false);
                    pAnim.SetBool("runf", false);
                }
            }

            // Disable darkness overlay system entirely so the game over screen isn't dark.
            var dv = FindObjectOfType<DarkVision>();
            if (dv != null)
            {
                dv.DisableDarkness();
                dv.enabled = false;
            }
        }
        catch { }

        // Optional: disable player movement/scripts
        if (disablePlayerMovement && playerObj != null)
        {
            // Common script names in Unity projects; disable if present.
            // (No hard dependency; safe even if these scripts don't exist.)
            var behaviours = playerObj.GetComponents<Behaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                var b = behaviours[i];
                if (b == null) continue;

                // Avoid disabling Animator/Audio/etc. Only attempt common movement/controller scripts.
                string t = b.GetType().Name;
                if (t == "PlayerMovement" || t == "PlayerController" || t == "CharacterController2D")
                    b.enabled = false;
            }

            if (extraPlayerComponentsToDisable != null)
            {
                for (int i = 0; i < extraPlayerComponentsToDisable.Length; i++)
                {
                    var b = extraPlayerComponentsToDisable[i];
                    if (b != null) b.enabled = false;
                }
            }

            // Stop player physics motion if any
            var rb = playerObj.GetComponent<Rigidbody2D>();
            if (rb != null) rb.velocity = Vector2.zero;
        }

        // Optional: play SFX
        if (gameOverSfx != null)
        {
            AudioSource.PlayClipAtPoint(gameOverSfx, transform.position, gameOverSfxVolume);
        }

        // Optional: animator trigger (jumpscare, etc.)
        // Only trigger if the parameter actually exists on this Animator.
        if (animator != null && _hasCaughtParam)
            animator.SetTrigger(_caughtHash);

        // Optional: enable game over UI
        if (gameOverObject != null)
            gameOverObject.SetActive(true);

        // Prefer your existing JumpscarePeta flow (video -> then gameover scene).
        if (useJumpscarePeta)
        {
            // JumpscarePeta already disables player movement, forces full darkness, stops audio,
            // and then loads its configured gameOverSceneName.
            JumpscarePeta.TriggerJumpscareGameOver(jumpscareOverrideClip);
            return;
        }

        // Fallback: load Game Over scene directly.
        if (!string.IsNullOrEmpty(gameOverSceneName))
            SceneManager.LoadScene(gameOverSceneName);
        else
            Debug.LogError("[Touch] gameOverSceneName is empty, cannot load Game Over scene.");
    }
}
