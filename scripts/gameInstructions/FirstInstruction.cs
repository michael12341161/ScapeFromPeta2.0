using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows an instruction image once on scene load, blocks player control while visible,
/// and waits for the player to close it via a Close button.
/// </summary>
public class FirstInstruction : MonoBehaviour
{
    [Header("UI")]
    [Tooltip("Instruction UI Image (assigned in Inspector).")]
    [SerializeField] private Image instructionImage;

    [Tooltip("Close button that hides the instructions (assigned in Inspector).")]
    [SerializeField] private Button closeButton;

    [Header("Visibility Overrides")]
    [Tooltip("Optional: DarkVision component used only to read overlay sorting order.")]
    [SerializeField] private DarkVision darkVision;

    [Tooltip("Keep instruction UI above darkness by forcing a higher canvas sorting order.")]
    [SerializeField] private bool forceOnTopOfDarkVision = true;

    [Tooltip("Fallback sorting order if DarkVision is missing.")]
    [SerializeField] private int fallbackSortingOrder = 6000;

    [Header("Optional Fade")]
    [Tooltip("Enable a small fade in/out using CanvasGroups (auto-added if missing).")]
    [SerializeField] private bool useFade = true;

    [Tooltip("Fade duration in seconds.")]
    [SerializeField] private float fadeSeconds = 0.25f;

    [Header("Player Control")]
    [Tooltip("Optional: assign your player movement script here to enable/disable it.")]
    [SerializeField] private Behaviour playerMovement;

    [Header("Audio")]
    [Tooltip("Click sound played when the Close button is pressed.")]
    [SerializeField] private AudioClip closeClickSfx;
    [Tooltip("Master volume for the Close button SFX.")]
    [Range(0f, 1f)]
    [SerializeField] private float closeClickVolume = 1f;

    private AudioSource _uiAudio;

    private CanvasGroup _canvasGroup;
    private CanvasGroup _closeButtonCanvasGroup;
    private bool _hasRun;
    private bool _isClosing;
    private Canvas _instructionRootCanvas;
    private Canvas _closeButtonRootCanvas;
    private bool _instructionCanvasAdjusted;
    private bool _closeButtonCanvasAdjusted;
    private bool _instructionOriginalOverrideSorting;
    private bool _closeButtonOriginalOverrideSorting;
    private int _instructionOriginalSortingOrder;
    private int _closeButtonOriginalSortingOrder;

    private void Awake()
    {
        // Ensure stable initial state and avoid null refs.
        if (instructionImage != null)
        {
            _canvasGroup = instructionImage.GetComponent<CanvasGroup>();
            if (useFade && _canvasGroup == null)
                _canvasGroup = instructionImage.gameObject.AddComponent<CanvasGroup>();
        }

        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(OnCloseClicked);
            closeButton.onClick.AddListener(OnCloseClicked);
        }

        // Prepare a dedicated UI audio source for click SFX.
        if (_uiAudio == null)
            _uiAudio = GetComponent<AudioSource>();
        if (_uiAudio == null)
            _uiAudio = gameObject.AddComponent<AudioSource>();
        _uiAudio.playOnAwake = false;
        _uiAudio.loop = false;
        _uiAudio.spatialBlend = 0f;
        _uiAudio.dopplerLevel = 0f;
        _uiAudio.volume = 1f;
        _uiAudio.ignoreListenerPause = true;
    }

    private void Start()
    {
        if (_hasRun) return;
        _hasRun = true;

        if (instructionImage == null)
        {
            // If not assigned, don't block gameplay.
            EnablePlayerControl(true);
            return;
        }

        // Show immediately on scene load.
        instructionImage.gameObject.SetActive(true);

        // Ensure the close button is usable while the overlay is shown.
        if (closeButton != null)
            closeButton.gameObject.SetActive(true);

        // Prefer fading a parent CanvasGroup (panel/root) if present so the image + close button fade together.
        // If the Close button is a child of the instruction image/panel, it will fade in/out with it.
        if (_canvasGroup == null)
        {
            var cg = instructionImage.GetComponentInParent<CanvasGroup>();
            if (cg != null) _canvasGroup = cg;
        }

        if (_canvasGroup != null)
        {
            // Allow clicks so the Close button can be pressed.
            _canvasGroup.interactable = true;
            _canvasGroup.blocksRaycasts = true;
        }

        // If the Close button is not under the main faded CanvasGroup, fade it separately.
        if (useFade && closeButton != null)
        {
            bool buttonAlreadyFadesWithMain = _canvasGroup != null &&
                                              closeButton.transform.IsChildOf(_canvasGroup.transform);

            if (!buttonAlreadyFadesWithMain)
            {
                _closeButtonCanvasGroup = closeButton.GetComponent<CanvasGroup>();
                if (_closeButtonCanvasGroup == null)
                    _closeButtonCanvasGroup = closeButton.gameObject.AddComponent<CanvasGroup>();

                _closeButtonCanvasGroup.interactable = true;
                _closeButtonCanvasGroup.blocksRaycasts = true;
            }
        }

        // Freeze player while instruction is visible.
        EnablePlayerControl(false);

        // Keep instructions readable without disabling DarkVision.
        EnsureInstructionOnTop();

        // Fade in (optional)
        if (useFade && (_canvasGroup != null || _closeButtonCanvasGroup != null))
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = 0f;

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = 0f;

            StartCoroutine(FadeTo(1f, fadeSeconds));
        }
        else
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = 1f;

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = 1f;
        }
    }

    private void OnCloseClicked()
    {
        // While the game is paused, the instruction Close button should be disabled.
        // (This also avoids closing UI while PauseMenu has focus.)
        if (PauseMenu.IsPaused)
            return;

        if (_isClosing) return;
        _isClosing = true;
        PlayUi(closeClickSfx);
        StartCoroutine(CloseRoutine());
    }

    private IEnumerator CloseRoutine()
    {
        // Fade out
        if (useFade && (_canvasGroup != null || _closeButtonCanvasGroup != null))
            yield return FadeTo(0f, fadeSeconds);

        // Hide UI
        if (closeButton != null)
            closeButton.gameObject.SetActive(false);

        if (instructionImage != null)
            instructionImage.gameObject.SetActive(false);

        // Resume control
        EnablePlayerControl(true);
        RestoreCanvasSorting();
    }

    private IEnumerator FadeTo(float targetAlpha, float duration)
    {
        if (_canvasGroup == null && _closeButtonCanvasGroup == null)
            yield break;

        if (duration <= 0f)
        {
            if (_canvasGroup != null)
                _canvasGroup.alpha = targetAlpha;

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = targetAlpha;

            yield break;
        }

        float startAlpha = (_canvasGroup != null) ? _canvasGroup.alpha : targetAlpha;
        float startButtonAlpha = (_closeButtonCanvasGroup != null) ? _closeButtonCanvasGroup.alpha : targetAlpha;
        float t = 0f;

        while (t < duration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);

            if (_canvasGroup != null)
                _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, p);

            if (_closeButtonCanvasGroup != null)
                _closeButtonCanvasGroup.alpha = Mathf.Lerp(startButtonAlpha, targetAlpha, p);

            yield return null;
        }

        if (_canvasGroup != null)
            _canvasGroup.alpha = targetAlpha;

        if (_closeButtonCanvasGroup != null)
            _closeButtonCanvasGroup.alpha = targetAlpha;
    }

    private void EnablePlayerControl(bool enabled)
    {
        if (playerMovement != null)
            playerMovement.enabled = enabled;
    }

    private void EnsureInstructionOnTop()
    {
        if (!forceOnTopOfDarkVision)
            return;

        int targetSortingOrder = fallbackSortingOrder;

        if (darkVision == null)
            darkVision = FindObjectOfType<DarkVision>();

        if (darkVision != null)
            targetSortingOrder = Mathf.Max(targetSortingOrder, darkVision.overlaySortingOrder + 10);

        if (instructionImage != null)
        {
            _instructionRootCanvas = instructionImage.canvas;
            if (_instructionRootCanvas != null)
            {
                _instructionOriginalOverrideSorting = _instructionRootCanvas.overrideSorting;
                _instructionOriginalSortingOrder = _instructionRootCanvas.sortingOrder;
                _instructionRootCanvas.overrideSorting = true;
                _instructionRootCanvas.sortingOrder = targetSortingOrder;
                _instructionCanvasAdjusted = true;
            }
        }

        if (closeButton != null)
        {
            _closeButtonRootCanvas = closeButton.GetComponentInParent<Canvas>();
            if (_closeButtonRootCanvas != null && _closeButtonRootCanvas != _instructionRootCanvas)
            {
                _closeButtonOriginalOverrideSorting = _closeButtonRootCanvas.overrideSorting;
                _closeButtonOriginalSortingOrder = _closeButtonRootCanvas.sortingOrder;
                _closeButtonRootCanvas.overrideSorting = true;
                _closeButtonRootCanvas.sortingOrder = targetSortingOrder;
                _closeButtonCanvasAdjusted = true;
            }
        }
    }

    private void RestoreCanvasSorting()
    {
        if (_instructionCanvasAdjusted && _instructionRootCanvas != null)
        {
            _instructionRootCanvas.overrideSorting = _instructionOriginalOverrideSorting;
            _instructionRootCanvas.sortingOrder = _instructionOriginalSortingOrder;
        }

        if (_closeButtonCanvasAdjusted && _closeButtonRootCanvas != null)
        {
            _closeButtonRootCanvas.overrideSorting = _closeButtonOriginalOverrideSorting;
            _closeButtonRootCanvas.sortingOrder = _closeButtonOriginalSortingOrder;
        }

        _instructionCanvasAdjusted = false;
        _closeButtonCanvasAdjusted = false;
    }

    private void Update()
    {
        // Disable the Close button while paused.
        if (closeButton != null)
            closeButton.interactable = !PauseMenu.IsPaused;
    }

    private void PlayUi(AudioClip clip)
    {
        if (clip == null) return;
        if (_uiAudio == null)
        {
            _uiAudio = gameObject.AddComponent<AudioSource>();
            _uiAudio.playOnAwake = false;
            _uiAudio.loop = false;
            _uiAudio.spatialBlend = 0f;
            _uiAudio.dopplerLevel = 0f;
            _uiAudio.volume = 1f;
            _uiAudio.ignoreListenerPause = true;
        }
        _uiAudio.PlayOneShot(clip, Mathf.Clamp01(closeClickVolume));
    }

    private void OnDisable()
    {
        // Safety: if this component gets disabled while instruction is showing,
        // ensure player doesn't remain frozen.
        if (closeButton != null)
            closeButton.onClick.RemoveListener(OnCloseClicked);

        StopAllCoroutines();
        EnablePlayerControl(true);
        RestoreCanvasSorting();
    }
}
