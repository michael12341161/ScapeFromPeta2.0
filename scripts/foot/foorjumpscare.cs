using System.Collections;
using UnityEngine;

public class foorjumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the foot jumpscare.")]
    [SerializeField] private Animator footAnimator;

    [Tooltip("Animator bool parameter name that triggers the foot to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = true;

    [Header("Audio (Loop)")]
    [Tooltip("Optional: drag an AudioSource here. If empty, one can be auto-created if a clip is set.")]
    [SerializeField] private AudioSource footAudio;

    [Tooltip("Optional: drag an AudioClip here if you don't want to add an AudioSource manually.")]
    [SerializeField] private AudioClip footClip;

    [Tooltip("Used only if an AudioSource is auto-created at runtime.")]
    [Range(0f, 1f)]
    [SerializeField] private float footVolume = 1f;

    [Tooltip("Loop the audio after the jumpscare triggers.")]
    [SerializeField] private bool footLoop = true;

    [Header("Visibility")]
    [Tooltip("Visual root to hide/show (keep the trigger object active).")]
    [SerializeField] private GameObject visualRoot;

    [Tooltip("If true, the visual is hidden on start and shown when triggered.")]
    [SerializeField] private bool hideOnStart = true;

    [Header("Vanish")]
    [Tooltip("If true, the object will vanish after the open animation finishes.")]
    [SerializeField] private bool vanishAfterAnimation = true;

    [Tooltip("Optional: provide the animation clip used for the open state.")]
    [SerializeField] private AnimationClip openClip;

    [Tooltip("Fallback delay (seconds) if clip/state length can't be detected.")]
    [Min(0f)]
    [SerializeField] private float fallbackVanishDelay = 1f;

    [Tooltip("Optional: object to disable when vanishing. If empty, this GameObject is disabled.")]
    [SerializeField] private GameObject vanishTarget;

    private bool hasTriggered;
    private bool createdAudioSource;
    private bool vanishing;
    private int openBoolHash;
    private Renderer[] cachedRenderers;

    private void Reset()
    {
        if (footAnimator == null)
            footAnimator = GetComponent<Animator>();

        if (footAudio == null)
            footAudio = GetComponent<AudioSource>();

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
        if (footAnimator == null)
            footAnimator = GetComponent<Animator>();

        if (footAudio == null)
            footAudio = GetComponent<AudioSource>();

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
        if (footAnimator == null)
            return false;

        foreach (var p in footAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the foot animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (footAnimator == null)
        {
            Debug.LogWarning("[foorjumpscare] No Animator assigned for foot jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[foorjumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        footAnimator.SetBool(openBoolHash, open);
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
        PlayLoopAudio();
        TryStartVanish();
    }

    private void EnsureAudioSource()
    {
        if (footAudio == null)
            footAudio = GetComponent<AudioSource>();

        if (footAudio == null && footClip != null)
        {
            footAudio = gameObject.AddComponent<AudioSource>();
            createdAudioSource = true;
        }

        if (footAudio == null)
            return;

        if (footClip != null && footAudio.clip == null)
            footAudio.clip = footClip;

        if (createdAudioSource)
        {
            footAudio.playOnAwake = false;
            footAudio.volume = footVolume;
        }

        footAudio.loop = footLoop;
    }

    private void PlayLoopAudio()
    {
        EnsureAudioSource();
        if (footAudio == null || footClip == null)
            return;

        if (footAudio.clip != footClip)
            footAudio.clip = footClip;

        footAudio.loop = footLoop;

        if (!footAudio.isPlaying)
            footAudio.Play();
    }

    private void StopAudio()
    {
        if (footAudio == null)
            return;

        if (footAudio.isPlaying)
            footAudio.Stop();
    }

    private void TryStartVanish()
    {
        if (!vanishAfterAnimation || vanishing)
            return;

        vanishing = true;
        StartCoroutine(VanishAfterAnimation());
    }

    private IEnumerator VanishAfterAnimation()
    {
        float wait = 0f;

        if (openClip != null)
        {
            wait = openClip.length;
        }
        else if (footAnimator != null)
        {
            // Wait a frame so transitions can enter the open state.
            yield return null;
            var state = footAnimator.GetCurrentAnimatorStateInfo(0);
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
