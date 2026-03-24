using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class PauseMenu : MonoBehaviour
{
    // Global pause state accessor so other UI (e.g., instruction close button) can react.
    public static bool IsPaused { get; private set; }

    [SerializeField] private GameObject container;

    [Header("Visibility Overrides")]
    [Tooltip("Optional: DarkVision component used only to read overlay sorting order.")]
    [SerializeField] private DarkVision darkVision;

    [Tooltip("Keep pause menu above darkness by forcing a higher canvas sorting order.")]
    [SerializeField] private bool forceOnTopOfDarkVision = true;

    [Tooltip("Fallback sorting order if DarkVision is missing.")]
    [SerializeField] private int fallbackSortingOrder = 6000;

    [Header("Visibility Control")]
    [Tooltip("Optional. If set, will be used to hide/show instead of SetActive (helpful when the menu is on the same GameObject).")]
    [SerializeField] private CanvasGroup containerCanvasGroup;

    [Header("Pause Button (Always Visible)")]
    [Tooltip("Root object for the on-screen Pause button (assigned in Inspector).")]
    [SerializeField] private GameObject pauseButtonRoot;

    [Tooltip("Keep the Pause button above darkness by forcing a higher canvas sorting order.")]
    [SerializeField] private bool keepPauseButtonOnTop = true;

    [Header("Exit Settings")]
    [SerializeField] private string startSceneName = "StartScene";

    [Tooltip("Fade to black before loading the start scene (requires FadeController).")]
    [SerializeField] private bool fadeOnExit = true;

    [Header("Audio")]
    [Tooltip("UI click sound when pausing the game.")]
    [SerializeField] private AudioClip pauseSfx;
    [Tooltip("UI click sound when resuming the game.")]
    [SerializeField] private AudioClip resumeSfx;
    [Tooltip("UI click sound when exiting to Main Menu.")]
    [SerializeField] private AudioClip mainMenuSfx;
    [Tooltip("Master volume for UI SFX played by this menu.")]
    [Range(0f, 1f)]
    [SerializeField] private float sfxVolume = 1f;
    [Tooltip("Real-time delay to let UI click SFX be heard before fading/loading.")]
    [Range(0f, 1f)]
    [SerializeField] private float exitClickDelaySeconds = 0.15f;

    private AudioSource _uiAudio;

    private bool isPaused;
    private bool _canToggleContainerActive;
    private bool _exitInProgress;
    private bool _exitClickConsumed;
    private Coroutine _exitRoutine;

    // Sorting override cache
    private Canvas _pauseRootCanvas;
    private bool _pauseCanvasAdjusted;
    private bool _pauseOriginalOverrideSorting;
    private int _pauseOriginalSortingOrder;

    // Pause button sorting cache
    private Canvas _pauseButtonCanvas;
    private bool _pauseButtonCanvasAdjusted;
    private bool _pauseButtonOriginalOverrideSorting;
    private int _pauseButtonOriginalSortingOrder;
    private bool _pauseButtonCanvasCreated;
    private bool _pauseButtonRaycasterCreated;

    private void Awake()
    {
        ConfigureVisibilityReferences();
        // Ensure the pause menu is hidden on start.
        SetMenuVisible(false);
        RestoreCanvasSorting();
        isPaused = false;
        IsPaused = false;

        // Prepare a dedicated UI audio source that can play while the game is paused.
        if (_uiAudio == null)
            _uiAudio = GetComponent<AudioSource>();
        if (_uiAudio == null)
            _uiAudio = gameObject.AddComponent<AudioSource>();
        _uiAudio.playOnAwake = false;
        _uiAudio.loop = false;
        _uiAudio.spatialBlend = 0f; // 2D
        _uiAudio.dopplerLevel = 0f;
        _uiAudio.volume = 1f;
        _uiAudio.ignoreListenerPause = true; // allow UI SFX while game is paused
    }

    private void Start()
    {
        // Keep the always-visible pause button readable above DarkVision.
        EnsurePauseButtonOnTop();
    }

    private void OnEnable()
    {
        // Re-apply sorting if this component is re-enabled at runtime.
        EnsurePauseButtonOnTop();
    }

    private void Update()
    {
        // When paused, disable gameplay key input.
        // Keep only Escape working so the player can resume.
        if (isPaused)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                PlayUi(resumeSfx);
                ResumeGame();
            }

            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            // Play pause click before we pause audio via AudioListener
            PlayUi(pauseSfx);
            PauseGame();
        }
    }

    public void ResumeButton()
    {
        PlayUi(resumeSfx);
        ResumeGame();
    }

    public void PauseButton()
    {
        // Play pause click before we pause audio via AudioListener
        PlayUi(pauseSfx);
        PauseGame();
    }

    public void MainMenuButton()
    {
        // Mirror GameOver.cs behavior: only allow one Exit click, and stop game processes immediately.
        if (_exitClickConsumed)
            return;

        _exitClickConsumed = true;
        PlayUi(mainMenuSfx);

        if (_exitInProgress)
            return;

        // Hard-stop gameplay ASAP so nothing (e.g., flashlight/dark-vision logic) can tick during the transition.
        InputLock.Lock("PauseMenu Exit");
        try { Time.timeScale = 0f; } catch { }
        try { AudioListener.pause = true; } catch { }

        if (_exitRoutine != null)
            StopCoroutine(_exitRoutine);

        _exitRoutine = StartCoroutine(ExitToMainMenu());
    }

    private void PauseGame()
    {
        isPaused = true;
        IsPaused = true;
        InputLock.Lock("PauseMenu");
        SetMenuVisible(true);
        EnsurePauseMenuOnTop();
        Time.timeScale = 0;
        AudioListener.pause = true;
    }

    private void ResumeGame()
    {
        isPaused = false;
        IsPaused = false;
        InputLock.Unlock();
        SetMenuVisible(false);
        RestoreCanvasSorting();
        Time.timeScale = 1;
        AudioListener.pause = false;
    }

    private void ConfigureVisibilityReferences()
    {
        _canToggleContainerActive = CanToggleContainerActive();

        if (!_canToggleContainerActive && container != null && containerCanvasGroup == null)
        {
            containerCanvasGroup = container.GetComponent<CanvasGroup>();
            if (containerCanvasGroup == null)
                containerCanvasGroup = container.AddComponent<CanvasGroup>();
        }
    }

    private bool CanToggleContainerActive()
    {
        if (container == null)
            return false;

        Transform rootTransform = container.transform;
        return transform != rootTransform && !transform.IsChildOf(rootTransform);
    }

    private void SetMenuVisible(bool visible)
    {
        if (container != null && _canToggleContainerActive)
            container.SetActive(visible);

        if (containerCanvasGroup != null)
        {
            containerCanvasGroup.alpha = visible ? 1f : 0f;
            containerCanvasGroup.interactable = visible;
            containerCanvasGroup.blocksRaycasts = visible;

            // Keep the object enabled when we can't safely toggle SetActive.
            if (!_canToggleContainerActive)
                containerCanvasGroup.gameObject.SetActive(true);
            else if (container == null)
                containerCanvasGroup.gameObject.SetActive(visible);
        }
    }

    private void EnsurePauseMenuOnTop()
    {
        if (!forceOnTopOfDarkVision)
            return;

        int targetSortingOrder = fallbackSortingOrder;

        if (darkVision == null)
            darkVision = FindObjectOfType<DarkVision>();

        if (darkVision != null)
            targetSortingOrder = Mathf.Max(targetSortingOrder, darkVision.overlaySortingOrder + 10);

        if (containerCanvasGroup != null)
            _pauseRootCanvas = containerCanvasGroup.GetComponentInParent<Canvas>();
        if (_pauseRootCanvas == null && container != null)
            _pauseRootCanvas = container.GetComponentInParent<Canvas>();
        if (_pauseRootCanvas == null)
            _pauseRootCanvas = GetComponentInParent<Canvas>();

        if (_pauseRootCanvas == null)
            return;

        _pauseOriginalOverrideSorting = _pauseRootCanvas.overrideSorting;
        _pauseOriginalSortingOrder = _pauseRootCanvas.sortingOrder;

        _pauseRootCanvas.overrideSorting = true;
        _pauseRootCanvas.sortingOrder = targetSortingOrder;
        _pauseCanvasAdjusted = true;
    }

    private void RestoreCanvasSorting()
    {
        if (_pauseCanvasAdjusted && _pauseRootCanvas != null)
        {
            _pauseRootCanvas.overrideSorting = _pauseOriginalOverrideSorting;
            _pauseRootCanvas.sortingOrder = _pauseOriginalSortingOrder;
        }

        _pauseCanvasAdjusted = false;
    }

    private void EnsurePauseButtonOnTop()
    {
        if (!keepPauseButtonOnTop || pauseButtonRoot == null)
            return;

        int targetSortingOrder = fallbackSortingOrder;

        if (darkVision == null)
            darkVision = FindObjectOfType<DarkVision>();

        if (darkVision != null)
            targetSortingOrder = Mathf.Max(targetSortingOrder, darkVision.overlaySortingOrder + 10);

        if (_pauseButtonCanvasAdjusted && _pauseButtonCanvas != null)
        {
            _pauseButtonCanvas.overrideSorting = true;
            _pauseButtonCanvas.sortingOrder = targetSortingOrder;
            return;
        }

        // Prefer a Canvas directly on the Pause button so we don't lift the entire HUD above DarkVision.
        _pauseButtonCanvas = pauseButtonRoot.GetComponent<Canvas>();
        if (_pauseButtonCanvas == null)
            _pauseButtonCanvas = pauseButtonRoot.AddComponent<Canvas>();

        // Ensure the Pause button remains clickable if we created a dedicated Canvas.
        var raycaster = pauseButtonRoot.GetComponent<GraphicRaycaster>();
        if (raycaster == null)
            pauseButtonRoot.AddComponent<GraphicRaycaster>();

        _pauseButtonOriginalOverrideSorting = _pauseButtonCanvas.overrideSorting;
        _pauseButtonOriginalSortingOrder = _pauseButtonCanvas.sortingOrder;

        _pauseButtonCanvas.overrideSorting = true;
        _pauseButtonCanvas.sortingOrder = targetSortingOrder;
        _pauseButtonCanvasAdjusted = true;
    }

    private System.Collections.IEnumerator ExitToMainMenu()
    {
        _exitInProgress = true;

        // We're currently timescale-paused to prevent any late updates.
        // Before loading the start scene, restore global state so the menu scene isn't frozen/muted.
        InputLock.Unlock();
        try { Time.timeScale = 1f; } catch { }
        try { AudioListener.pause = false; } catch { }

        // Prevent extra clicks while exiting.
        if (containerCanvasGroup != null)
        {
            containerCanvasGroup.interactable = false;
            containerCanvasGroup.blocksRaycasts = false;
        }

        // Give the click SFX a moment to be audible before we fade/load.
        if (exitClickDelaySeconds > 0f)
            yield return new WaitForSecondsRealtime(exitClickDelaySeconds);

        // Smooth transition: fade to black before loading the start scene.
        // Force fade to be allowed regardless of scene filters, and keep it black through the load
        // so the current scene never flashes on screen.
        if (fadeOnExit)
        {
            FadeController.ForceFadesAllowed(true);
            var fade = FadeController.FindAny();
            if (fade != null && fade.HasImage)
            {
                // Snap to black instantly first to prevent a 1-frame flash,
                // then run the normal fade-out (if not already black).
                fade.SetAlpha(1f);
                fade.FadeOut();
                while (fade.IsFading)
                    yield return null;
            }
        }

        // Reset state so returning to start menu is clean (same flow as GameOver).
        try { GameReset.FullReset(); } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        try { PurgeDontDestroyOnLoadExceptLightReset(); } catch {}
        CleanupBlackoutAndOverlays();

        var sc = FindObjectOfType<SceneController>();
        if (string.IsNullOrEmpty(startSceneName))
            startSceneName = "StartScene";

        if (sc != null) sc.LoadScene(startSceneName);
        else SceneManager.LoadScene(startSceneName);

        // NOTE: Match GameOver behavior: fade to black, then load start scene.
        // Start scene fade-in (if desired) is handled by SceneController.OnSceneLoaded.
        FadeController.ForceFadesAllowed(false);

        _exitInProgress = false;
        _exitRoutine = null;
        _exitClickConsumed = false;
    }

    // Cleanup any persistent blackout/overlays from jumpscare before loading the start menu.
    private void CleanupBlackoutAndOverlays()
    {
        try
        {
            if (JumpscarePeta.Instance != null)
            {
                Destroy(JumpscarePeta.Instance.gameObject);
            }
        }
        catch {}

        // Ensure the Start Scene never shows gameplay darkness/flashlight overlay.
        // DarkVision creates a DontDestroyOnLoad overlay canvas, so we must explicitly clear/disable it.
        try
        {
            var dv = FindObjectOfType<DarkVision>();
            if (dv != null)
            {
                dv.DisableDarkness();
                dv.enabled = false;
            }

            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null)
                overlay.SetActive(false);
        }
        catch {}

        try
        {
            var allSources = FindObjectsOfType<AudioSource>();
            foreach (var src in allSources)
            {
                if (src == null) continue;
                src.mute = false;
                if (!src.enabled) src.enabled = true;
            }

            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
            if (player != null)
            {
                var pm = player.GetComponent<PlayerMovement>();
                if (pm != null) pm.enabled = true;
                var anim = player.GetComponent<Animator>();
                if (anim != null) anim.enabled = true;
                var rb = player.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.simulated = true;
                    if (rb.constraints != RigidbodyConstraints2D.None)
                    {
                        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                    }
                }
            }
        }
        catch {}
    }

    // Destroy all DontDestroyOnLoad scene GameObjects except LightResetEnforcer so next run is a clean boot.
    private static void PurgeDontDestroyOnLoadExceptLightReset()
    {
        try
        {
            var all = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (var go in all)
            {
                if (go == null) continue;
                var sc = go.scene;
                if (!sc.IsValid() || sc.name != "DontDestroyOnLoad") continue;
                if (go.GetComponent<LightResetEnforcer>() != null) continue;
                Object.Destroy(go);
            }
        }
        catch {}
    }

    private void PlayUi(AudioClip clip)
    {
        if (clip == null)
        {
            // Help in-editor if clips are not assigned.
            Debug.LogWarning("PauseMenu: UI SFX clip is not assigned.", this);
            return;
        }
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
        _uiAudio.PlayOneShot(clip, Mathf.Clamp01(sfxVolume));
    }

    private void OnDisable()
    {
        // Restore pause button sorting if this script gets disabled.
        if (_pauseButtonCanvasAdjusted && _pauseButtonCanvas != null)
        {
            _pauseButtonCanvas.overrideSorting = _pauseButtonOriginalOverrideSorting;
            _pauseButtonCanvas.sortingOrder = _pauseButtonOriginalSortingOrder;
        }

        _pauseButtonCanvasAdjusted = false;
    }
}
