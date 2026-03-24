using System.Collections;
using UnityEngine;

public class crjumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the cr jumpscare.")]
    [SerializeField] private Animator crAnimator;

    [Tooltip("Animator bool parameter name that triggers the cr to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = true;

    [Header("Visibility")]
    [Tooltip("Visual root to hide/show (keep the trigger object active).")]
    [SerializeField] private GameObject visualRoot;

    [Tooltip("If true, the visual is hidden on start and shown when triggered.")]
    [SerializeField] private bool hideOnStart = true;

    [Header("Audio (Play Once)")]
    [Tooltip("Optional: drag an AudioSource here. If empty, one can be auto-created if a clip is set.")]
    [SerializeField] private AudioSource crAudio;

    [Tooltip("Optional: drag an AudioClip here if you don't want to add an AudioSource manually.")]
    [SerializeField] private AudioClip crClip;

    [Tooltip("Used only if an AudioSource is auto-created at runtime.")]
    [Range(0f, 1f)]
    [SerializeField] private float crVolume = 1f;

    [Header("Vanish")]
    [Tooltip("If true, the object will vanish after the audio finishes.")]
    [SerializeField] private bool vanishAfterAudio = true;

    [Tooltip("Optional: provide the animation clip used for the open state (fallback timing).")]
    [SerializeField] private AnimationClip openClip;

    [Tooltip("Fallback delay (seconds) if audio/clip length can't be detected.")]
    [Min(0f)]
    [SerializeField] private float fallbackVanishDelay = 1f;

    [Tooltip("Optional: object to disable when vanishing. If empty, this GameObject is disabled.")]
    [SerializeField] private GameObject vanishTarget;

    private bool hasTriggered;
    private bool createdAudioSource;
    private bool vanishing;
    private bool audioPlayed;
    private int openBoolHash;
    private Renderer[] cachedRenderers;

    private void Reset()
    {
        if (crAnimator == null)
            crAnimator = GetComponent<Animator>();

        if (crAudio == null)
            crAudio = GetComponent<AudioSource>();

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
        if (crAnimator == null)
            crAnimator = GetComponent<Animator>();

        if (crAudio == null)
            crAudio = GetComponent<AudioSource>();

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
        if (crAnimator == null)
            return false;

        foreach (var p in crAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the cr animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (crAnimator == null)
        {
            Debug.LogWarning("[crjumpscare] No Animator assigned for cr jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[crjumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        crAnimator.SetBool(openBoolHash, open);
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
        PlayAudioOnce();
        TryStartVanish();
    }

    private void EnsureAudioSource()
    {
        if (crAudio == null)
            crAudio = GetComponent<AudioSource>();

        if (crAudio == null && crClip != null)
        {
            crAudio = gameObject.AddComponent<AudioSource>();
            createdAudioSource = true;
        }

        if (crAudio == null)
            return;

        if (createdAudioSource)
        {
            crAudio.playOnAwake = false;
            crAudio.volume = crVolume;
        }

        crAudio.loop = false;
    }

    private void PlayAudioOnce()
    {
        if (audioPlayed)
            return;

        EnsureAudioSource();
        if (crAudio == null || crClip == null)
            return;

        crAudio.PlayOneShot(crClip);
        audioPlayed = true;
    }

    private void StopAudio()
    {
        if (crAudio == null)
            return;

        if (crAudio.isPlaying)
            crAudio.Stop();
    }

    private void TryStartVanish()
    {
        if (!vanishAfterAudio || vanishing)
            return;

        vanishing = true;
        StartCoroutine(VanishAfterAudio());
    }

    private IEnumerator VanishAfterAudio()
    {
        float wait = 0f;

        if (crClip != null)
        {
            wait = crClip.length;
        }
        else if (openClip != null)
        {
            wait = openClip.length;
        }
        else if (crAnimator != null)
        {
            // Wait a frame so transitions can enter the open state.
            yield return null;
            var state = crAnimator.GetCurrentAnimatorStateInfo(0);
            wait = state.length;
            if (state.speed > 0f)
                wait /= state.speed;
        }

        if (wait <= 0f)
            wait = fallbackVanishDelay;

        if (wait > 0f)
            yield return new WaitForSeconds(wait);

        VanishNow();
    }

    private void VanishNow()
    {
        StopAudio();
        GameObject target = vanishTarget != null ? vanishTarget : gameObject;
        target.SetActive(false);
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
