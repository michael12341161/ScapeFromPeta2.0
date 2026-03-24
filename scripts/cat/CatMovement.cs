using UnityEngine;
using UnityEngine.SceneManagement;

public class CatMovement : MonoBehaviour
{
    [Header("Audio")]
    [Tooltip("If not assigned, it will be auto-created at runtime.")]
    [SerializeField] private AudioSource runAudioSource;

    [Tooltip("If not assigned, it will be auto-created at runtime.")]
    [SerializeField] private AudioSource jumpscareAudioSource;

    [Tooltip("(Optional) Run audio clip.")]
    [SerializeField] private AudioClip runClip;

    [Tooltip("(Optional) Jumpscare audio clip.")]
    [SerializeField] private AudioClip jumpscareClip;

    [Tooltip("Optional: if set, this will be used as the player target. Otherwise we will search by tag 'Player'.")]
    [SerializeField] private Transform player;

    [Tooltip("Distance where the cat starts 'detecting' the player and the run audio starts becoming audible.")]
    [SerializeField] private float detectRange = 12f;

    [Tooltip("Distance at which the run audio reaches max volume.")]
    [SerializeField] private float closeRange = 3f;

    [Tooltip("Max volume for the run audio when the player is very close.")]
    [Range(0f, 1f)]
    [SerializeField] private float runMaxVolume = 1f;

    [Tooltip("How quickly the run audio fades in/out (higher = faster).")]
    [SerializeField] private float runFadeSpeed = 2.5f;

    private bool playerDetected;
    private bool jumpscarePlayed;
    [Header ("Patrol Points")]
    [SerializeField] private Transform leftEdge;
    [SerializeField] private Transform rightEdge;

    [Header("Cat")]
    [SerializeField] private Transform enemy;

    [Header("Movement parameters")]
    [SerializeField] private float speed;
    private Vector3 initScale;
    private bool movingLeft;

    [Header("Idle Behaviour")]
    [SerializeField] private float idleDuration;
    private float idleTimer;

    [Header("Cat Animator")]
    [SerializeField] private Animator anim;

    [Header("Ghost/Piercing")]
    [SerializeField] private bool piercing = true;
    [SerializeField] private bool affectChildColliders = true;
    [SerializeField] private bool disableRigidBodyForces = true;

    private void Awake()
    {
        initScale = enemy != null ? enemy.localScale : Vector3.one;
        if (piercing)
            ApplyPiercing();

        // Auto-find player if not wired in inspector
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        EnsureAudioSetup();
        jumpscarePlayed = false;

        TryLoadState();
    }
    private void OnDisable()
    {
        if (anim != null) anim.SetBool("run", false);

        // Stop audio when disabled to avoid leaks between scenes/disable-enable
        if (runAudioSource != null) runAudioSource.Stop();

        SaveState();
    }

    private void Update()
    {
        HandlePlayerAudio();

        if (movingLeft)
        {
            if (enemy.position.x >= leftEdge.position.x)
                MoveInDirection(-1);
            else
                DirectionChange();
        }
        else
        {
            if (enemy.position.x <= rightEdge.position.x)
                MoveInDirection(1);
            else
                DirectionChange();
        }
    }

    private void DirectionChange()
    {
        if (anim != null) anim.SetBool("run", false);
        idleTimer += Time.deltaTime;

        if(idleTimer > idleDuration)
            movingLeft = !movingLeft;
    }

    private void MoveInDirection(int _direction)
    {
        idleTimer = 0;
        if (anim != null) anim.SetBool("run", true);

        //Make enemy face direction
        enemy.localScale = new Vector3(Mathf.Abs(initScale.x) * _direction,
            initScale.y, initScale.z);

        //Move in that direction
        enemy.position = new Vector3(enemy.position.x + Time.deltaTime * _direction * speed,
            enemy.position.y, enemy.position.z);
    }

    // Make the cat non-blocking by converting colliders to triggers and optionally dampening physics
    private void ApplyPiercing()
    {
        if (enemy == null) return;

        // 2D colliders
        var cols2D = affectChildColliders ? enemy.GetComponentsInChildren<Collider2D>(true) : enemy.GetComponents<Collider2D>();
        foreach (var c in cols2D)
            c.isTrigger = true;

        // 3D colliders (in case the project uses 3D components)
        var cols3D = affectChildColliders ? enemy.GetComponentsInChildren<Collider>(true) : enemy.GetComponents<Collider>();
        foreach (var c in cols3D)
            c.isTrigger = true;

        if (disableRigidBodyForces)
        {
            var rbs2D = enemy.GetComponentsInChildren<Rigidbody2D>(true);
            foreach (var rb in rbs2D)
            {
                rb.velocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.gravityScale = 0f;
                rb.constraints |= RigidbodyConstraints2D.FreezeRotation;
            }

            var rbs3D = enemy.GetComponentsInChildren<Rigidbody>(true);
            foreach (var rb in rbs3D)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.useGravity = false;
                rb.constraints |= RigidbodyConstraints.FreezeRotation;
            }
        }
    }

    private void OnEnable()
    {
        // Reacquire player if needed
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        EnsureAudioSetup();

        playerDetected = false;

        TryLoadState();
    }

    private void OnApplicationQuit()
    {
        SaveState();
    }

    private void HandlePlayerAudio()
    {
        if (enemy == null) return;
        if (runAudioSource == null) EnsureAudioSetup();
        if (runAudioSource == null) return;

        // If player is missing we just fade out
        float targetVolume = 0f;
        bool inDetectRange = false;

        if (player != null)
        {
            float dist = Vector3.Distance(enemy.position, player.position);
            inDetectRange = dist <= detectRange;

            // Volume is 0 at detectRange and ramps to max at closeRange
            float t = Mathf.InverseLerp(detectRange, closeRange, dist);
            targetVolume = Mathf.Clamp01(t) * runMaxVolume;
        }

        // Fade volume smoothly
        runAudioSource.volume = Mathf.MoveTowards(runAudioSource.volume, targetVolume, runFadeSpeed * Time.deltaTime);

        // Trigger jumpscare once (ever) when first detected
        if (inDetectRange)
        {
            if (!playerDetected)
            {
                playerDetected = true;

                if (!jumpscarePlayed)
                {
                    jumpscarePlayed = true;
                    if (jumpscareAudioSource != null)
                        jumpscareAudioSource.Play();
                }
            }
        }
        else
        {
            playerDetected = false;
        }
    }

    private void EnsureAudioSetup()
    {
        // Create/fetch audio sources
        if (runAudioSource == null || jumpscareAudioSource == null)
        {
            var sources = GetComponentsInChildren<AudioSource>(true);
            if (runAudioSource == null && sources.Length > 0) runAudioSource = sources[0];
            if (jumpscareAudioSource == null && sources.Length > 1) jumpscareAudioSource = sources[1];

            // If still missing, add on this GameObject
            if (runAudioSource == null) runAudioSource = gameObject.AddComponent<AudioSource>();
            if (jumpscareAudioSource == null) jumpscareAudioSource = gameObject.AddComponent<AudioSource>();
        }

        // Assign clips
        if (runAudioSource != null && runAudioSource.clip == null && runClip != null)
            runAudioSource.clip = runClip;

        if (jumpscareAudioSource != null && jumpscareAudioSource.clip == null && jumpscareClip != null)
            jumpscareAudioSource.clip = jumpscareClip;

        // Configure run loop: silent by default, loop on
        if (runAudioSource != null)
        {
            runAudioSource.loop = true;
            runAudioSource.playOnAwake = false;

            // Only start playing if we actually have a clip
            if (runAudioSource.clip != null)
            {
                if (!runAudioSource.isPlaying) runAudioSource.Play();
                runAudioSource.volume = 0f;
            }
        }

        // Configure jumpscare: one-shot style
        if (jumpscareAudioSource != null)
        {
            jumpscareAudioSource.loop = false;
            jumpscareAudioSource.playOnAwake = false;
        }
    }

    private void SaveState()
    {
        if (enemy == null) return;
        string keyBase = GetKeyBase();
        PlayerPrefs.SetFloat(keyBase + "_x", enemy.position.x);
        PlayerPrefs.SetFloat(keyBase + "_y", enemy.position.y);
        PlayerPrefs.SetFloat(keyBase + "_z", enemy.position.z);
        PlayerPrefs.SetInt(keyBase + "_dir", movingLeft ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void TryLoadState()
    {
        if (enemy == null) return;
        string keyBase = GetKeyBase();
        if (PlayerPrefs.HasKey(keyBase + "_x"))
        {
            float x = PlayerPrefs.GetFloat(keyBase + "_x");
            float y = PlayerPrefs.GetFloat(keyBase + "_y");
            float z = PlayerPrefs.GetFloat(keyBase + "_z");
            enemy.position = new Vector3(x, y, z);
            movingLeft = PlayerPrefs.GetInt(keyBase + "_dir", movingLeft ? 1 : 0) == 1;
        }
    }

    private string GetKeyBase()
    {
        string scene = SceneManager.GetActiveScene().name;
        string catName = enemy != null ? enemy.name : name;
        return $"Cat_{scene}_{catName}";
    }
}
