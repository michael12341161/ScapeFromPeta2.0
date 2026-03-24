using UnityEngine;
using UnityEngine.SceneManagement;
 
public class PlayerMovement : MonoBehaviour
{
    private static PlayerMovement instance;
    [SerializeField] private float speed;
    [SerializeField] private float sprintMultiplier = 1.5f;

    [Header("Audio")]
    [Tooltip("AudioSource used for footsteps. If not assigned, will use an AudioSource on this GameObject.")]
    [SerializeField] private AudioSource footstepSource;

    [Tooltip("Footstep clip to loop while walking.")]
    [SerializeField] private AudioClip walkFootstepClip;

    [Tooltip("Footstep clip to loop while sprinting.")]
    [SerializeField] private AudioClip runFootstepClip;

    [SerializeField, Range(0f, 1f)] private float footstepVolume = 1f;

    [Tooltip("If true, footsteps play only when grounded.")]
    [SerializeField] private bool footstepsRequireGrounded = true;

    [Header("Flashlight SFX")]
    [Tooltip("Played when toggling flashlight ON.")]
    [SerializeField] private AudioClip flashlightOnSfx;

    [Tooltip("Played when toggling flashlight OFF.")]
    [SerializeField] private AudioClip flashlightOffSfx;

    [SerializeField, Range(0f, 1f)] private float flashlightSfxVolume = 1f;

    [Tooltip("Optional AudioSource for flashlight SFX. If null, uses footstepSource.")]
    [SerializeField] private AudioSource flashlightSfxSource;

    [Header("Jump SFX")]
    [Tooltip("Played when the player jumps.")]
    [SerializeField] private AudioClip jumpSfx;

    [SerializeField, Range(0f, 1f)] private float jumpSfxVolume = 1f;

    [Tooltip("Optional AudioSource for jump SFX. If null, uses footstepSource.")]
    [SerializeField] private AudioSource jumpSfxSource;

    [Header("Jump Settings")]
    [SerializeField] private float jumpForce = 7f;
    private Rigidbody2D body;
    private Animator anim;  
    private bool grounded;
    private bool flashlightOn;
    private float initialScaleX;

    private bool _footstepsPlaying;
    private bool _lastFootstepWasRun;
    
    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        //Grabs references for rigidbody and animator from game object.
        body = GetComponent<Rigidbody2D>();
        anim = GetComponent<Animator>();

        if (footstepSource == null)
            footstepSource = GetComponent<AudioSource>();

        // Ensure we always have an AudioSource for SFX if none was assigned on the player.
        if (footstepSource == null)
        {
            footstepSource = gameObject.AddComponent<AudioSource>();
            footstepSource.playOnAwake = false;
        }

        if (flashlightSfxSource == null)
            flashlightSfxSource = footstepSource;

        // Use a dedicated AudioSource for jump SFX so it isn't affected by footstep looping/volume.
        if (jumpSfxSource == null)
        {
            jumpSfxSource = gameObject.AddComponent<AudioSource>();
            jumpSfxSource.playOnAwake = false;
            jumpSfxSource.loop = false;

            if (footstepSource != null)
            {
                jumpSfxSource.outputAudioMixerGroup = footstepSource.outputAudioMixerGroup;
                jumpSfxSource.spatialBlend = footstepSource.spatialBlend;
                jumpSfxSource.rolloffMode = footstepSource.rolloffMode;
                jumpSfxSource.minDistance = footstepSource.minDistance;
                jumpSfxSource.maxDistance = footstepSource.maxDistance;
            }
        }
        flashlightOn = false;
        // Ensure animator knows initial flashlight state for darkvision
        initialScaleX = Mathf.Abs(transform.localScale.x);
        DontDestroyOnLoad(gameObject);

        // No physical flashlight object used; lighting is handled by darkvision via Animator bool "flashlight".
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (footstepSource != null)
            footstepSource.Stop();

        _footstepsPlaying = false;
    }
 
    private void Update()
    {
        // Global pause/input lock: when the pause menu is open we don't want *any* gameplay input to work.
        if (InputLock.IsLocked)
        {
            // Stop any movement immediately.
            if (body != null)
                body.velocity = new Vector2(0f, body.velocity.y);

            // Stop footsteps if they were playing.
            if (footstepSource != null && _footstepsPlaying)
            {
                footstepSource.Stop();
                _footstepsPlaying = false;
            }

            // Keep animator in a stable idle state.
            if (anim != null)
            {
                anim.SetBool("walk", false);
                anim.SetBool("run", false);
                anim.SetBool("walkf", false);
                anim.SetBool("runf", false);
                anim.SetBool("idlef", flashlightOn && grounded);
            }

            return;
        }

        float horizontalInput = Input.GetAxis("Horizontal");
        bool sprinting = IsSprinting();

        // Toggle flashlight on F press (key down to avoid rapid repeat)
        if (Input.GetKeyDown(KeyCode.F))
        {
            flashlightOn = !flashlightOn;
            PlayFlashlightToggleSfx(flashlightOn);
        }

        // Drive Animator bool that darkvision reads (no physical object required)

        float currentSpeed = speed * (sprinting ? sprintMultiplier : 1f);
        body.velocity = new Vector2(horizontalInput * currentSpeed, body.velocity.y);
 
        // Flip only the X sign while preserving the current scale magnitude
        if (horizontalInput > 0.01f)
        {
            var s = transform.localScale;
            s.x = initialScaleX;
            transform.localScale = s;
        }
        else if (horizontalInput < -0.01f)
        {
            var s = transform.localScale;
            s.x = -initialScaleX;
            transform.localScale = s;
        }
 
        if (Input.GetKey(KeyCode.Space) && grounded)
            Jump();
 
        // Animation parameters (switch to flashlight variants when flashlight is on)
        bool moving = Mathf.Abs(horizontalInput) > 0.01f;
        anim.SetBool("grounded", grounded);

        UpdateFootsteps(moving, sprinting);

        // Non-flashlight states
        anim.SetBool("walk", !flashlightOn && moving);
        anim.SetBool("run", !flashlightOn && sprinting && moving);

        // Flashlight states
        anim.SetBool("walkf", flashlightOn && moving && !sprinting);
        anim.SetBool("runf", flashlightOn && moving && sprinting);
        anim.SetBool("idlef", flashlightOn && !moving && grounded);
    }
 
    private void PlayFlashlightToggleSfx(bool isOn)
    {
        var src = flashlightSfxSource != null ? flashlightSfxSource : footstepSource;
        if (src == null)
            return;

        AudioClip clip = isOn ? flashlightOnSfx : flashlightOffSfx;
        if (clip == null)
            return;

        src.PlayOneShot(clip, flashlightSfxVolume);
    }

    private bool IsSprinting()
    {
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    }
 
    private void Jump()
    {
        body.velocity = new Vector2(body.velocity.x, jumpForce);
        PlayJumpSfx();
        // Trigger different jump animations depending on flashlight state
        if (flashlightOn)
            anim.SetTrigger("jumpf");
        else
            anim.SetTrigger("jump");
        grounded = false;
    }

    private void PlayJumpSfx()
    {
        if (jumpSfx == null)
            return;

        var src = jumpSfxSource != null ? jumpSfxSource : footstepSource;
        if (src == null)
            return;

        src.PlayOneShot(jumpSfx, jumpSfxVolume);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Decide which spawn type to use based on SceneController flag
        bool useExit = SceneController.UseExitSpawn;

        GameObject spawnGO = null;

        if (useExit)
        {
            // Prefer dedicated Exit spawn points
            spawnGO = GameObject.Find("PlayerExitSpawn");
            if (spawnGO == null) spawnGO = GameObject.Find("ExitSpawnPoint");
            if (spawnGO == null)
            {
                try { spawnGO = GameObject.FindGameObjectWithTag("PlayerExitSpawn"); } catch (UnityException) {}
            }
            if (spawnGO == null)
            {
                try { spawnGO = GameObject.FindGameObjectWithTag("ExitSpawnPoint"); } catch (UnityException) {}
            }
        }

        // Fallback to normal spawn points if exit-specific not found or not requested
        if (spawnGO == null)
        {
            spawnGO = GameObject.Find("PlayerSpawn");
            if (spawnGO == null) spawnGO = GameObject.Find("SpawnPoint");
            if (spawnGO == null)
            {
                try { spawnGO = GameObject.FindGameObjectWithTag("PlayerSpawn"); } catch (UnityException) {}
            }
            if (spawnGO == null)
            {
                try { spawnGO = GameObject.FindGameObjectWithTag("SpawnPoint"); } catch (UnityException) {}
            }
        }

        if (spawnGO != null)
        {
            transform.position = spawnGO.transform.position;
        }

        // Reset velocity to avoid carrying over fall speed
        body.velocity = Vector2.zero;
    }
 
    private void UpdateFootsteps(bool moving, bool sprinting)
    {
        if (footstepSource == null)
            return;

        bool shouldPlay = moving;
        if (footstepsRequireGrounded)
            shouldPlay &= grounded;

        if (!shouldPlay)
        {
            if (_footstepsPlaying)
            {
                footstepSource.Stop();
                _footstepsPlaying = false;
            }
            return;
        }

        // If no run clip is assigned, fall back to walk clip so sprinting still has audio.
        AudioClip desired = sprinting
            ? (runFootstepClip != null ? runFootstepClip : walkFootstepClip)
            : walkFootstepClip;
        bool isRun = sprinting;

        if (desired == null)
        {
            if (_footstepsPlaying)
            {
                footstepSource.Stop();
                _footstepsPlaying = false;
            }
            return;
        }

        // Start or switch clip when sprint state changes.
        if (!_footstepsPlaying || footstepSource.clip != desired || _lastFootstepWasRun != isRun)
        {
            footstepSource.clip = desired;
            footstepSource.loop = true;
            footstepSource.volume = footstepVolume;
            footstepSource.Play();
            _footstepsPlaying = true;
            _lastFootstepWasRun = isRun;
        }
        else
        {
            // Keep volume in sync if changed in inspector at runtime.
            footstepSource.volume = footstepVolume;
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.tag == "ground")
            grounded = true;
    }

    }
