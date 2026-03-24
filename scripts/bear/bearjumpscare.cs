using UnityEngine;

public class bearjumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the bear jumpscare.")]
    [SerializeField] private Animator bearAnimator;

    [Tooltip("Animator bool parameter name that triggers the bear to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = false;

    [Header("Audio (Range / Loop)")]
    [Tooltip("Optional: drag an AudioSource here. If empty, one can be auto-created if a clip is set.")]
    [SerializeField] private AudioSource bearAudio;

    [Tooltip("Optional: drag an AudioClip here if you don't want to add an AudioSource manually.")]
    [SerializeField] private AudioClip bearClip;

    [Tooltip("Used only if an AudioSource is auto-created at runtime.")]
    [Range(0f, 1f)]
    [SerializeField] private float bearVolume = 1f;

    [Tooltip("Loop the audio while the player is inside the box collider range.")]
    [SerializeField] private bool bearLoop = true;

    private bool hasTriggered;
    private int openBoolHash;
    private bool createdAudioSource;

    private void Reset()
    {
        if (bearAnimator == null)
            bearAnimator = GetComponent<Animator>();

        if (bearAudio == null)
            bearAudio = GetComponent<AudioSource>();

        var col2D = GetComponent<Collider2D>();
        if (col2D != null)
            col2D.isTrigger = true;

        var col3D = GetComponent<Collider>();
        if (col3D != null)
            col3D.isTrigger = true;
    }

    private void Awake()
    {
        if (bearAnimator == null)
            bearAnimator = GetComponent<Animator>();

        if (bearAudio == null)
            bearAudio = GetComponent<AudioSource>();

        CacheHashes();
        EnsureAudioSource();
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(playerTag))
            playerTag = "Player";

        if (string.IsNullOrWhiteSpace(openBoolParam))
            openBoolParam = "open";

        CacheHashes();
    }

    private void CacheHashes()
    {
        openBoolHash = Animator.StringToHash(openBoolParam ?? string.Empty);
    }

    private bool HasAnimatorBool(string boolName)
    {
        if (bearAnimator == null)
            return false;

        foreach (var p in bearAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the bear animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (bearAnimator == null)
        {
            Debug.LogWarning("[bearjumpscare] No Animator assigned for bear jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[bearjumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        bearAnimator.SetBool(openBoolHash, open);
    }

    private void TriggerIfPlayer(GameObject other)
    {
        if (other == null || !other.CompareTag(playerTag))
            return;

        if (triggerOnce && hasTriggered)
            return;

        hasTriggered = true;
        SetOpen(true);
        SetBearAudioActive(true);
    }

    private void HandlePlayerExit(GameObject other)
    {
        if (other == null || !other.CompareTag(playerTag))
            return;

        SetBearAudioActive(false);
    }

    private void EnsureAudioSource()
    {
        if (bearAudio == null)
            bearAudio = GetComponent<AudioSource>();

        if (bearAudio == null && bearClip != null)
        {
            bearAudio = gameObject.AddComponent<AudioSource>();
            createdAudioSource = true;
        }

        if (bearAudio == null)
            return;

        if (bearClip != null && bearAudio.clip == null)
            bearAudio.clip = bearClip;

        if (createdAudioSource)
        {
            bearAudio.playOnAwake = false;
            bearAudio.volume = bearVolume;
        }

        bearAudio.loop = bearLoop;
    }

    private void SetBearAudioActive(bool active)
    {
        EnsureAudioSource();
        if (bearAudio == null)
            return;

        if (active)
        {
            if (!bearAudio.isPlaying)
                bearAudio.Play();
        }
        else
        {
            if (bearAudio.isPlaying)
                bearAudio.Stop();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TriggerIfPlayer(other != null ? other.gameObject : null);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TriggerIfPlayer(other != null ? other.gameObject : null);
    }

    private void OnTriggerExit(Collider other)
    {
        HandlePlayerExit(other != null ? other.gameObject : null);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        HandlePlayerExit(other != null ? other.gameObject : null);
    }
}
