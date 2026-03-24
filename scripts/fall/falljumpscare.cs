using System.Collections;
using UnityEngine;

public class falljumpscare : MonoBehaviour
{
    [Header("Player Filtering")]
    [SerializeField] private string playerTag = "Player";

    [Header("Animation")]
    [Tooltip("Animator that contains the bool parameter used for the fall jumpscare.")]
    [SerializeField] private Animator fallAnimator;

    [Tooltip("Animator bool parameter name that triggers the fall to open.")]
    [SerializeField] private string openBoolParam = "open";

    [Tooltip("If true, the jumpscare triggers only once.")]
    [SerializeField] private bool triggerOnce = false;

    [Header("Audio (Play Once)")]
    [Tooltip("AudioSource used to play the jumpscare sound.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Clip to play once when the fall jumpscare triggers.")]
    [SerializeField] private AudioClip jumpscareClip;

    [Tooltip("If true, the audio plays when the jumpscare triggers.")]
    [SerializeField] private bool playAudio = true;

    [Header("Collision")]
    [Tooltip("If true, disable the locker collider after it falls to prevent standing on top.")]
    [SerializeField] private bool disableColliderAfterFall = true;

    [Tooltip("Delay before disabling the collider (seconds). Set to match fall animation time.")]
    [Min(0f)]
    [SerializeField] private float disableColliderDelay = 0.5f;

    [Header("Player Placement")]
    [Tooltip("Optional: move the player to this point when the jumpscare triggers (top of fall).")]
    [SerializeField] private Transform topPlacementPoint;

    [Tooltip("If true, zeroes Rigidbody velocity when placing the player.")]
    [SerializeField] private bool resetRigidbodyVelocity = true;

    private bool hasTriggered;
    private bool audioPlayed;
    private int openBoolHash;
    private Collider2D solidCollider2D;
    private Collider solidCollider3D;

    private void Reset()
    {
        if (fallAnimator == null)
            fallAnimator = GetComponent<Animator>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        solidCollider2D = GetComponent<Collider2D>();
        solidCollider3D = GetComponent<Collider>();
    }

    private void Awake()
    {
        if (fallAnimator == null)
            fallAnimator = GetComponent<Animator>();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        solidCollider2D = GetComponent<Collider2D>();
        solidCollider3D = GetComponent<Collider>();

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
        if (fallAnimator == null)
            return false;

        foreach (var p in fallAnimator.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Public function to toggle the fall animation.
    /// This matches the requested boolean parameter "open".
    /// </summary>
    public void SetOpen(bool open)
    {
        if (fallAnimator == null)
        {
            Debug.LogWarning("[falljumpscare] No Animator assigned for fall jumpscare.", this);
            return;
        }

        if (!HasAnimatorBool(openBoolParam))
        {
            Debug.LogWarning($"[falljumpscare] Animator bool parameter '{openBoolParam}' not found.", this);
            return;
        }

        fallAnimator.SetBool(openBoolHash, open);
    }

    private void HandleTrigger(Transform playerTransform)
    {
        if (triggerOnce && hasTriggered)
            return;

        hasTriggered = true;
        SetOpen(true);
        PlayAudioOnce();
        PlacePlayerOnTop(playerTransform);
        TryDisableColliderAfterFall();
    }

    private void PlayAudioOnce()
    {
        if (!playAudio || audioPlayed)
            return;

        if (jumpscareClip == null)
            return;

        if (audioSource == null)
        {
            Debug.LogWarning("[falljumpscare] No AudioSource assigned; cannot play audio.", this);
            return;
        }

        audioSource.PlayOneShot(jumpscareClip);
        audioPlayed = true;
    }

    private void PlacePlayerOnTop(Transform playerTransform)
    {
        if (topPlacementPoint == null || playerTransform == null)
            return;

        Vector3 targetPos = topPlacementPoint.position;

        var rb2d = playerTransform.GetComponent<Rigidbody2D>();
        if (rb2d != null)
        {
            if (resetRigidbodyVelocity)
            {
                rb2d.velocity = Vector2.zero;
                rb2d.angularVelocity = 0f;
            }

            rb2d.position = targetPos;
            playerTransform.position = targetPos;
            return;
        }

        var rb3d = playerTransform.GetComponent<Rigidbody>();
        if (rb3d != null)
        {
            if (resetRigidbodyVelocity)
            {
                rb3d.velocity = Vector3.zero;
                rb3d.angularVelocity = Vector3.zero;
            }

            rb3d.position = targetPos;
            playerTransform.position = targetPos;
            return;
        }

        playerTransform.position = targetPos;
    }

    private void TryDisableColliderAfterFall()
    {
        if (!disableColliderAfterFall)
            return;

        StartCoroutine(DisableColliderAfterDelay());
    }

    private IEnumerator DisableColliderAfterDelay()
    {
        if (disableColliderDelay > 0f)
            yield return new WaitForSeconds(disableColliderDelay);

        if (solidCollider2D != null)
            solidCollider2D.enabled = false;

        if (solidCollider3D != null)
            solidCollider3D.enabled = false;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision == null || !collision.collider.CompareTag(playerTag))
            return;

        Transform playerTransform = collision.rigidbody != null
            ? collision.rigidbody.transform
            : collision.transform.root;

        HandleTrigger(playerTransform);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision == null || !collision.collider.CompareTag(playerTag))
            return;

        Transform playerTransform = collision.rigidbody != null
            ? collision.rigidbody.transform
            : collision.transform.root;

        HandleTrigger(playerTransform);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other == null || !other.CompareTag(playerTag))
            return;

        Transform playerTransform = other.attachedRigidbody != null
            ? other.attachedRigidbody.transform
            : other.transform.root;

        HandleTrigger(playerTransform);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other == null || !other.CompareTag(playerTag))
            return;

        Transform playerTransform = other.attachedRigidbody != null
            ? other.attachedRigidbody.transform
            : other.transform.root;

        HandleTrigger(playerTransform);
    }
}
