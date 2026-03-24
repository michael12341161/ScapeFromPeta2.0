using UnityEngine;

public class ventjumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the vent jumpscare.")]
    [SerializeField] private Animator ventAnimator;

    [Tooltip("Animator bool parameter name that triggers the vent to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = true;

    [Header("Audio")]
    [Tooltip("AudioSource used to play the jumpscare sound.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Clip to play when the vent jumpscare triggers.")]
    [SerializeField] private AudioClip jumpscareClip;

    [Tooltip("If true, the audio plays when the jumpscare triggers.")]
    [SerializeField] private bool playAudio = true;

    private bool hasTriggered;
    private int openBoolHash;

    private void Reset()
    {
        if (ventAnimator == null)
            ventAnimator = GetComponent<Animator>();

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
        if (ventAnimator == null)
            ventAnimator = GetComponent<Animator>();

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
        if (ventAnimator == null)
            return false;

        foreach (var p in ventAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the vent animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (ventAnimator == null)
        {
            Debug.LogWarning("[ventjumpscare] No Animator assigned for vent jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[ventjumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        ventAnimator.SetBool(openBoolHash, open);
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

        if (audioSource != null)
        {
            audioSource.PlayOneShot(jumpscareClip);
            return;
        }

        // Fallback: play at this object's position if no AudioSource is assigned.
        AudioSource.PlayClipAtPoint(jumpscareClip, transform.position);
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
