using UnityEngine;

public class girljumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the girl jumpscare.")]
    [SerializeField] private Animator girlAnimator;

    [Tooltip("Animator bool parameter name that triggers the girl to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = false;

    [Header("Visibility")]
    [Tooltip("Visual root to hide/show (keep the trigger object active).")]
    [SerializeField] private GameObject visualRoot;

    [Tooltip("If true, the visual is hidden on start and shown when triggered.")]
    [SerializeField] private bool hideOnStart = true;

    [Header("Audio (Play Once)")]
    [Tooltip("Optional: drag an AudioSource here. If empty, one can be auto-created if a clip is set.")]
    [SerializeField] private AudioSource girlAudio;

    [Tooltip("Optional: drag an AudioClip here if you don't want to add an AudioSource manually.")]
    [SerializeField] private AudioClip girlClip;

    [Tooltip("Used only if an AudioSource is auto-created at runtime.")]
    [Range(0f, 1f)]
    [SerializeField] private float girlVolume = 1f;

    private bool hasTriggered;
    private int openBoolHash;
    private bool createdAudioSource;
    private bool audioPlayed;
    private Renderer[] cachedRenderers;

    private void Reset()
    {
        if (girlAnimator == null)
            girlAnimator = GetComponent<Animator>();

        if (girlAudio == null)
            girlAudio = GetComponent<AudioSource>();

        if (visualRoot == null)
            visualRoot = gameObject;

        var col2D = GetComponent<Collider2D>();
        if (col2D != null)
            col2D.isTrigger = true;

        var col3D = GetComponent<Collider>();
        if (col3D != null)
            col3D.isTrigger = true;
    }

    private void Awake()
    {
        if (girlAnimator == null)
            girlAnimator = GetComponent<Animator>();

        if (girlAudio == null)
            girlAudio = GetComponent<AudioSource>();

        if (visualRoot == null)
            visualRoot = gameObject;

        CacheHashes();
        CacheRenderers();
        EnsureAudioSource();

        if (hideOnStart)
            SetVisible(false);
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

    private void CacheRenderers()
    {
        if (visualRoot == null)
            visualRoot = gameObject;

        cachedRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
    }

    private void SetVisible(bool visible)
    {
        if (cachedRenderers == null || cachedRenderers.Length == 0)
            return;

        for (int i = 0; i < cachedRenderers.Length; i++)
            cachedRenderers[i].enabled = visible;
    }

    private bool HasAnimatorBool(string boolName)
    {
        if (girlAnimator == null)
            return false;

        foreach (var p in girlAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the girl animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (girlAnimator == null)
        {
            Debug.LogWarning("[girljumpscare] No Animator assigned for girl jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[girljumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        girlAnimator.SetBool(openBoolHash, open);
    }

    private void TriggerIfPlayer(GameObject other)
    {
        if (other == null || !other.CompareTag(playerTag))
            return;

        if (triggerOnce && hasTriggered)
            return;

        hasTriggered = true;
        SetOpen(true);
        SetVisible(true);
        PlayGirlAudioOnce();
    }

    private void EnsureAudioSource()
    {
        if (girlAudio == null)
            girlAudio = GetComponent<AudioSource>();

        if (girlAudio == null && girlClip != null)
        {
            girlAudio = gameObject.AddComponent<AudioSource>();
            createdAudioSource = true;
        }

        if (girlAudio == null)
            return;

        if (girlClip != null && girlAudio.clip == null)
            girlAudio.clip = girlClip;

        if (createdAudioSource)
        {
            girlAudio.playOnAwake = false;
            girlAudio.volume = girlVolume;
        }
        girlAudio.loop = false;
    }

    private void PlayGirlAudioOnce()
    {
        if (audioPlayed)
            return;

        EnsureAudioSource();
        if (girlAudio == null || girlClip == null)
            return;

        girlAudio.PlayOneShot(girlClip);
        audioPlayed = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        TriggerIfPlayer(other != null ? other.gameObject : null);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TriggerIfPlayer(other != null ? other.gameObject : null);
    }
}
