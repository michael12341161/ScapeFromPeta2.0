using UnityEngine;

public class lockerjumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the locker jumpscare.")]
    [SerializeField] private Animator lockerAnimator;

    [Tooltip("Animator bool parameter name that triggers the locker to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = false;

    [Header("Audio")]
    [Tooltip("AudioSource used to play the jumpscare sound (looped).")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Clip to loop when the locker jumpscare triggers.")]
    [SerializeField] private AudioClip jumpscareClip;

    [Tooltip("If true, the audio plays when the jumpscare triggers.")]
    [SerializeField] private bool playAudio = true;

    [Tooltip("If true, the jumpscare audio will loop.")]
    [SerializeField] private bool loopAudio = true;

    private bool hasTriggered;
    private int openBoolHash;

    private void Reset()
    {
        if (lockerAnimator == null)
            lockerAnimator = GetComponent<Animator>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        var col2D = GetComponent<Collider2D>();
        if (col2D != null)
            col2D.isTrigger = true;

        var col3D = GetComponent<Collider>();
        if (col3D != null)
            col3D.isTrigger = true;
    }

    private void Awake()
    {
        if (lockerAnimator == null)
            lockerAnimator = GetComponent<Animator>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        CacheHashes();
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
        if (lockerAnimator == null)
            return false;

        foreach (var p in lockerAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the locker animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (lockerAnimator == null)
        {
            Debug.LogWarning("[lockerjumpscare] No Animator assigned for locker jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[lockerjumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        lockerAnimator.SetBool(openBoolHash, open);
    }

    private void TriggerIfPlayer(GameObject other)
    {
        if (other == null || !other.CompareTag(playerTag))
            return;

        if (triggerOnce && hasTriggered)
            return;

        hasTriggered = true;
        SetOpen(true);
        PlayAudio();
    }

    private void PlayAudio()
    {
        if (!playAudio)
            return;

        if (jumpscareClip == null)
            return;

        if (audioSource == null)
        {
            Debug.LogWarning("[lockerjumpscare] No AudioSource assigned; cannot loop audio.", this);
            return;
        }

        audioSource.clip = jumpscareClip;
        audioSource.loop = loopAudio;

        if (!audioSource.isPlaying)
            audioSource.Play();
    }

    public void StopAudio()
    {
        if (audioSource == null)
            return;

        if (audioSource.isPlaying)
            audioSource.Stop();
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
