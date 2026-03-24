using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System;
using System.Collections.Generic;

/// <summary>
/// Simple, coroutine-based UI fade controller.
///
/// - Uses a full screen UI Image to fade alpha smoothly.
/// - No Update() loop.
/// - Prevents overlapping fades.
///
/// Setup:
/// - Add this to a GameObject in your scene (e.g. a Canvas).
/// - Assign a full-screen Image (usually stretched to fill the screen).
/// </summary>
[DisallowMultipleComponent]
public class FadeController : MonoBehaviour
{
    private static FadeController _instance;

    /// <summary>
    /// Returns the active fade controller if one exists (including the persistent instance).
    /// </summary>
    public static FadeController FindAny()
    {
        if (_instance != null)
            return _instance;

        return FindObjectOfType<FadeController>();
    }

    /// <summary>
    /// True when a fade image is assigned and usable.
    /// </summary>
    public bool HasImage => fadeImage != null;

    // When true, scene filtering (allowedSceneNames/buildIndex range) is ignored.
    // Used for transitions like exiting to StartScene where we must keep the screen black
    // even if the start scene itself isn't allowed to fade.
    private static bool sForceFade;

    /// <summary>
    /// Forces fades to be allowed regardless of scene filter until cleared.
    /// </summary>
    public static void ForceFadesAllowed(bool allowed)
    {
        sForceFade = allowed;
    }

    [Header("Persistence")]
    [Tooltip("If enabled, this fade controller persists across scene loads and duplicates will be destroyed.")]
    [SerializeField] private bool dontDestroyOnLoad = true;

    [Header("References")]
    [Tooltip("Full-screen UI Image used as the fade overlay.")]
    [SerializeField] private Image fadeImage;

    [Header("Fade Settings")]
    [Tooltip("Fade duration in seconds.")]
    [Min(0.01f)]
    [SerializeField] private float fadeDuration = 0.35f;

    [Tooltip("Fade color (alpha is controlled by the fade).")]
    [SerializeField] private Color fadeColor = Color.black;

    [Tooltip("If true, the script forces the Image RGB to match Fade Color at runtime (prevents unexpected tint like red).")]
    [SerializeField] private bool forceFadeImageRgb = true;

    [Header("Scene Filter (Optional)")]
    [Tooltip("If this list has entries, fades only run in these scene names (case-insensitive).")]
    [SerializeField] private List<string> allowedSceneNames = new List<string> { "5th", "4th", "3rd", "2nd", "1st" };

    [Tooltip("If enabled, fades only run when the active scene build index is within the min/max range. Build index is 0-based (first scene = 0). This is only used when the scene name list is empty.")]
    [SerializeField] private bool limitToSceneBuildIndexRange = true;

    [Tooltip("Lowest allowed build index (inclusive). 0-based.")]
    [SerializeField] private int minSceneBuildIndex = 0;

    [Tooltip("Highest allowed build index (inclusive). 0-based.")]
    [SerializeField] private int maxSceneBuildIndex = 4;

    private Coroutine _fadeRoutine;
    private bool _isFading;

    public bool IsFading => _isFading;
    public bool IsFadeAllowedInCurrentScene => sForceFade || IsFadeAllowedForScene(SceneManager.GetActiveScene());

    private void Awake()
    {
        if (dontDestroyOnLoad)
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;

            // Ensure this object is a root before persisting
            if (transform.parent != null)
                transform.SetParent(null);

            DontDestroyOnLoad(gameObject);
        }

        if (fadeImage != null)
        {
            // Keep RGB consistent with fadeColor, preserve existing alpha.
            var c = fadeImage.color;
            c.a = fadeImage.color.a;

            if (forceFadeImageRgb)
            {
                c.r = fadeColor.r;
                c.g = fadeColor.g;
                c.b = fadeColor.b;
            }

            fadeImage.color = c;
            fadeImage.raycastTarget = false;
        }

        ApplySceneFilterImmediate();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void OnValidate()
    {
        if (fadeDuration < 0.01f)
            fadeDuration = 0.01f;

        if (fadeImage != null)
        {
            // Keep RGB consistent in-editor.
            var c = fadeImage.color;
            if (forceFadeImageRgb)
            {
                c.r = fadeColor.r;
                c.g = fadeColor.g;
                c.b = fadeColor.b;
            }
            fadeImage.color = c;
        }

        if (minSceneBuildIndex < 0)
            minSceneBuildIndex = 0;
        if (maxSceneBuildIndex < minSceneBuildIndex)
            maxSceneBuildIndex = minSceneBuildIndex;
    }

    /// <summary>
    /// Fade to black (alpha 1).
    /// </summary>
    public Coroutine FadeOut(System.Action onComplete = null)
    {
        return FadeTo(1f, onComplete);
    }

    /// <summary>
    /// Fade back to clear (alpha 0).
    /// </summary>
    public Coroutine FadeIn(System.Action onComplete = null)
    {
        return FadeTo(0f, onComplete);
    }

    /// <summary>
    /// Fades the overlay alpha to the target value.
    /// If a fade is already running, it is stopped and replaced.
    /// </summary>
    public Coroutine FadeTo(float targetAlpha, System.Action onComplete = null)
    {
        if (fadeImage == null)
        {
            onComplete?.Invoke();
            return null;
        }

        if (!IsFadeAllowedInCurrentScene)
        {
            // If this scene isn't in the allowed range, keep the overlay clear.
            ForceSetAlpha(0f);
            onComplete?.Invoke();
            return null;
        }

        // Clamp to valid alpha range.
        targetAlpha = Mathf.Clamp01(targetAlpha);

        if (_fadeRoutine != null)
            StopCoroutine(_fadeRoutine);

        _fadeRoutine = StartCoroutine(FadeRoutine(targetAlpha, fadeDuration, onComplete));
        return _fadeRoutine;
    }

    /// <summary>
    /// Hard-set current alpha. Useful to initialize without snapping during gameplay.
    /// </summary>
    public void SetAlpha(float alpha)
    {
        if (fadeImage == null)
            return;

        if (!IsFadeAllowedInCurrentScene)
        {
            // If this scene isn't in the allowed range, keep the overlay clear.
            ForceSetAlpha(0f);
            return;
        }

        ForceSetAlpha(alpha);
    }

    private void ForceSetAlpha(float alpha)
    {
        alpha = Mathf.Clamp01(alpha);
        var c = fadeImage.color;
        if (forceFadeImageRgb)
        {
            c.r = fadeColor.r;
            c.g = fadeColor.g;
            c.b = fadeColor.b;
        }
        c.a = alpha;
        fadeImage.color = c;
    }

    private IEnumerator FadeRoutine(float targetAlpha, float duration, System.Action onComplete)
    {
        _isFading = true;

        // Ensure RGB is correct during runtime too (optional).
        if (forceFadeImageRgb)
        {
            var startColor = fadeImage.color;
            startColor.r = fadeColor.r;
            startColor.g = fadeColor.g;
            startColor.b = fadeColor.b;
            fadeImage.color = startColor;
        }

        float startAlpha = fadeImage.color.a;
        if (Mathf.Approximately(startAlpha, targetAlpha) || duration <= 0f)
        {
            SetAlpha(targetAlpha);
            _isFading = false;
            _fadeRoutine = null;
            onComplete?.Invoke();
            yield break;
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float lerp = Mathf.Clamp01(t / duration);
            float a = Mathf.Lerp(startAlpha, targetAlpha, lerp);

            var c = fadeImage.color;
            if (forceFadeImageRgb)
            {
                c.r = fadeColor.r;
                c.g = fadeColor.g;
                c.b = fadeColor.b;
            }
            c.a = a;
            fadeImage.color = c;

            yield return null;
        }

        SetAlpha(targetAlpha);

        _isFading = false;
        _fadeRoutine = null;
        onComplete?.Invoke();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplySceneFilterImmediate();
    }

    private void ApplySceneFilterImmediate()
    {
        if (fadeImage == null)
            return;

        if (!IsFadeAllowedInCurrentScene)
        {
            if (_fadeRoutine != null)
            {
                StopCoroutine(_fadeRoutine);
                _fadeRoutine = null;
            }

            _isFading = false;
            ForceSetAlpha(0f);
        }
    }

    private bool IsFadeAllowedForScene(Scene scene)
    {
        if (allowedSceneNames != null && allowedSceneNames.Count > 0)
        {
            string sceneName = scene.name;
            for (int i = 0; i < allowedSceneNames.Count; i++)
            {
                string allowed = allowedSceneNames[i];
                if (string.IsNullOrWhiteSpace(allowed))
                    continue;

                if (string.Equals(sceneName, allowed, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        if (!limitToSceneBuildIndexRange)
            return true;

        int buildIndex = scene.buildIndex;
        return buildIndex >= minSceneBuildIndex && buildIndex <= maxSceneBuildIndex;
    }
}
