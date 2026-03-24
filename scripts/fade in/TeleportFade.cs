using System.Collections;
using UnityEngine;

/// <summary>
/// Handles "fade out -> teleport -> fade in" as a single atomic sequence.
///
/// Notes:
/// - Coroutine-based (no Update polling).
/// - Prevents double triggers / overlapping fades.
/// - Disables movement by disabling the specified movement component (optional).
///
/// Typical usage:
/// - Place this on the same GameObject as the trigger/interaction script, OR anywhere in scene.
/// - Assign:
///   - FadeController (with a full-screen UI Image)
///   - Player transform (or leave null to auto-find by tag)
///   - Movement Behaviour to disable during teleport (e.g. your player controller script)
/// - Call RequestTeleport(destinationTransform) from your teleport trigger.
/// </summary>
[DisallowMultipleComponent]
public class TeleportFade : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private FadeController fadeController;

    [Tooltip("Player transform to move. If null, will try to find by tag.")]
    [SerializeField] private Transform player;

    [Tooltip("Tag used when auto-finding the player.")]
    [SerializeField] private string playerTag = "Player";

    [Tooltip("Optional: Movement script/component to disable during fade+teleport (e.g. PlayerMovement, CharacterController2D, etc.).")]
    [SerializeField] private Behaviour movementToDisable;

    [Tooltip("Optional: if player has a Rigidbody2D, we can zero velocity to avoid sliding after teleport.")]
    [SerializeField] private bool resetRigidbody2DVelocity = true;

    [Header("Audio (optional)")]
    [SerializeField] private AudioSource audioSource;

    [SerializeField] private AudioClip teleportSfx;

    private Coroutine _teleportRoutine;
    private bool _teleportInProgress;

    private void Awake()
    {
        // Auto-wire common references.
        ResolveFadeController();

        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag(playerTag);
            if (p != null)
                player = p.transform;
        }

        // If user forgot to assign, try to locate on the player.
        if (movementToDisable == null && player != null)
        {
            // Best-effort: find ANY enabled Behaviour on the player that could be a movement script.
            // We do not guess names; leaving it null is valid.
        }

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    private void ResolveFadeController()
    {
        if (fadeController != null && fadeController.HasImage)
            return;

        fadeController = FadeController.FindAny();
    }

    /// <summary>
    /// Public entry point.
    /// Safe to call rapidly; only one teleport sequence runs at a time.
    /// </summary>
    public void RequestTeleport(Transform destination)
    {
        if (destination == null)
            return;

        if (_teleportInProgress)
            return;

        if (_teleportRoutine != null)
            StopCoroutine(_teleportRoutine);

        _teleportRoutine = StartCoroutine(TeleportSequence(destination.position));
    }

    /// <summary>
    /// Overload for raw destination position.
    /// </summary>
    public void RequestTeleport(Vector3 destinationPosition)
    {
        if (_teleportInProgress)
            return;

        if (_teleportRoutine != null)
            StopCoroutine(_teleportRoutine);

        _teleportRoutine = StartCoroutine(TeleportSequence(destinationPosition));
    }

    private IEnumerator TeleportSequence(Vector3 destinationPosition)
    {
        _teleportInProgress = true;

        // Re-acquire player if needed (supports rapid triggers / player swap).
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag(playerTag);
            if (p != null)
                player = p.transform;
        }

        if (player == null)
        {
            _teleportInProgress = false;
            _teleportRoutine = null;
            yield break;
        }

        // Ensure we have the active fade controller (handles persistent + per-scene setups).
        ResolveFadeController();

        // Disable movement immediately to prevent "one more frame" of input during fade.
        if (movementToDisable != null)
            movementToDisable.enabled = false;

        // Fade out first.
        if (fadeController != null && fadeController.HasImage && fadeController.IsFadeAllowedInCurrentScene)
        {
            fadeController.FadeOut();
            // Wait until fade completes.
            while (fadeController.IsFading)
                yield return null;
        }

        // Teleport after fade-out is done.
        var rb2d = player.GetComponent<Rigidbody2D>();
        if (rb2d != null)
        {
            if (resetRigidbody2DVelocity)
            {
                rb2d.velocity = Vector2.zero;
                rb2d.angularVelocity = 0f;
            }

            rb2d.position = destinationPosition;
            player.position = destinationPosition;
        }
        else
        {
            player.position = destinationPosition;
        }

        // Optional SFX at the moment of teleport (while screen is black).
        if (audioSource != null && teleportSfx != null)
            audioSource.PlayOneShot(teleportSfx);

        // Fade in after teleport.
        if (fadeController != null && fadeController.HasImage && fadeController.IsFadeAllowedInCurrentScene)
        {
            fadeController.FadeIn();
            while (fadeController.IsFading)
                yield return null;
        }

        // Re-enable movement after fade-in completes.
        if (movementToDisable != null)
            movementToDisable.enabled = true;

        _teleportInProgress = false;
        _teleportRoutine = null;
    }
}
