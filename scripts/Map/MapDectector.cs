using System.Collections;
using UnityEngine;

// Needed for optional visibility overrides (Canvas sorting orders)
using UnityEngine.UI;

/// <summary>
/// Interactive map UI controller:
/// - Toggle map visibility via key or UI button
///
/// Setup (in Inspector):
/// 1) Assign mapRoot (panel GameObject) OR mapCanvasGroup (for fade)
/// 2) Assign mapRect (the RectTransform area for zoom animation)
/// </summary>
public class MapDectector : MonoBehaviour
{
    [Header("UI References")]
    [Tooltip("Root object of the map UI. Hidden by default.")]
    [SerializeField] private GameObject mapRoot;

    [Header("Map Icon (On-Screen)")]
    [Tooltip("Optional icon texture drawn on screen (like the paper counter icon).")]
    [SerializeField] private Texture2D mapIcon;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 mapIconSize = new Vector2(34f, 34f);

    [Tooltip("Top-left screen offset in pixels.")]
    [SerializeField] private Vector2 mapIconOffset = new Vector2(20f, 100f);

    [Tooltip("Optional. If set, fade in/out will be used instead of SetActive only.")]
    [SerializeField] private CanvasGroup mapCanvasGroup;

    [Tooltip("RectTransform of the map image/container used for zoom animation.")]
    [SerializeField] private RectTransform mapRect;

    [Header("Input")]
    [SerializeField] private KeyCode toggleKey = KeyCode.M;

    [Tooltip("Prevents rapid toggles/spam.")]
    [SerializeField] private float toggleCooldownSeconds = 0.2f;

    [Header("Visibility Overrides")]
    [Tooltip("Optional: DarkVision component used only to read overlay sorting order.")]
    [SerializeField] private DarkVision darkVision;

    [Tooltip("Keep map UI above darkness by forcing a higher canvas sorting order.")]
    [SerializeField] private bool forceOnTopOfDarkVision = true;

    [Tooltip("Fallback sorting order if DarkVision is missing.")]
    [SerializeField] private int fallbackSortingOrder = 6000;

    [Header("Optional Enhancements")]
    [SerializeField] private bool useFade = true;

    [SerializeField] private float fadeDuration = 0.12f;

    [SerializeField] private bool useZoomOnOpen = true;

    [SerializeField] private float zoomScale = 1.03f;

    [SerializeField] private float zoomDuration = 0.12f;

    [Tooltip("If assigned, will be enabled/disabled while map is open.")]
    [SerializeField] private MonoBehaviour playerMovementScript;

    private bool _isOpen;
    private float _nextToggleAllowedTime;

    // Caches
    private Coroutine _transitionRoutine;
    private Vector3 _mapDefaultScale = Vector3.one;
    private bool _canToggleMapRootActive;

    // Sorting overrides (optional)
    private Canvas _mapRootCanvas;
    private bool _mapCanvasAdjusted;
    private bool _mapOriginalOverrideSorting;
    private int _mapOriginalSortingOrder;

    private void Awake()
    {
        if (mapRect != null)
        {
            _mapDefaultScale = mapRect.localScale;
        }

        ConfigureVisibilityReferences();

        // Icon is drawn via OnGUI (image-only), no UI binding needed.

        // Hidden by default (requirement)
        ForceSetOpen(false, instant: true);

        // Ensure map can render above darkness overlays if needed.
        EnsureMapOnTop();
    }

    private void OnEnable()
    {
        // Ensure hidden if someone enables this component at runtime.
        if (!_isOpen)
            ForceSetOpen(false, instant: true);

        // Icon is drawn via OnGUI (image-only), no UI binding needed.
    }

    private void Update()
    {
        // Keep Update light: only input check.
        if (Input.GetKeyDown(toggleKey))
        {
            ToggleMap();
        }
    }

    private void ToggleMap()
    {
        if (Time.unscaledTime < _nextToggleAllowedTime)
            return;

        _nextToggleAllowedTime = Time.unscaledTime + Mathf.Max(0.01f, toggleCooldownSeconds);
        SetOpen(!_isOpen);
    }

    private void SetOpen(bool open)
    {
        if (_isOpen == open)
            return;

        // Validate references to avoid null refs.
        bool canControlVisibility = (mapRoot != null && _canToggleMapRootActive) || mapCanvasGroup != null;
        if (!canControlVisibility)
        {
            Debug.LogWarning("MapDectector: No usable visibility target. Assign mapCanvasGroup, or assign mapRoot outside this script's own hierarchy.");
            return;
        }

        _isOpen = open;

        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        bool canAnimate = useFade && mapCanvasGroup != null && fadeDuration > 0f;
        if (canAnimate || (useZoomOnOpen && mapRect != null && zoomDuration > 0f))
            _transitionRoutine = StartCoroutine(AnimateOpenClose(open));
        else
            ForceSetOpen(open, instant: true);

        if (playerMovementScript != null)
            playerMovementScript.enabled = !open;

        // Apply/restore canvas sorting so the map can appear above DarkVision when opened,
        // and the UI returns to normal when closed.
        if (open)
            EnsureMapOnTop();
        else
            RestoreCanvasSorting();
    }

    private void ForceSetOpen(bool open, bool instant)
    {
        // Toggle root active only when it will not disable this script.
        if (mapRoot != null && _canToggleMapRootActive)
            mapRoot.SetActive(open);

        // If CanvasGroup exists, it controls visibility + raycasts.
        if (mapCanvasGroup != null)
        {
            mapCanvasGroup.alpha = open ? 1f : 0f;
            mapCanvasGroup.interactable = open;
            mapCanvasGroup.blocksRaycasts = open;

            // If there is no separate mapRoot, ensure the CanvasGroup gameobject is enabled.
            if (mapRoot == null)
                mapCanvasGroup.gameObject.SetActive(open);
        }

        if (mapRect != null)
            mapRect.localScale = _mapDefaultScale;
    }

    private IEnumerator AnimateOpenClose(bool open)
    {
        // Ensure objects active before fade-in.
        if (open)
        {
            if (mapRoot != null && _canToggleMapRootActive)
                mapRoot.SetActive(true);
            if (mapCanvasGroup != null && mapRoot == null)
                mapCanvasGroup.gameObject.SetActive(true);
        }

        float fadeTime = (useFade && mapCanvasGroup != null) ? Mathf.Max(0.01f, fadeDuration) : 0.01f;
        float zoomTime = (useZoomOnOpen && mapRect != null) ? Mathf.Max(0.01f, zoomDuration) : 0.01f;

        float duration = Mathf.Max(fadeTime, zoomTime);
        float startAlpha = mapCanvasGroup != null ? mapCanvasGroup.alpha : (open ? 0f : 1f);
        float targetAlpha = open ? 1f : 0f;

        Vector3 startScale = mapRect != null ? mapRect.localScale : Vector3.one;
        Vector3 targetScale = _mapDefaultScale;

        if (useZoomOnOpen && mapRect != null)
        {
            if (open)
            {
                startScale = _mapDefaultScale;
                targetScale = _mapDefaultScale * Mathf.Max(1f, zoomScale);
                mapRect.localScale = startScale;
            }
            else
            {
                startScale = mapRect.localScale;
                targetScale = _mapDefaultScale;
            }
        }

        if (mapCanvasGroup != null)
        {
            if (open)
            {
                mapCanvasGroup.interactable = true;
                mapCanvasGroup.blocksRaycasts = true;
            }
            else
            {
                // Disable interaction immediately when closing.
                mapCanvasGroup.interactable = false;
                mapCanvasGroup.blocksRaycasts = false;
            }
        }

        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = duration <= 0f ? 1f : Mathf.Clamp01(t / duration);

            // Smoothstep for a nicer feel.
            k = k * k * (3f - 2f * k);

            if (mapCanvasGroup != null)
                mapCanvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, k);

            if (useZoomOnOpen && mapRect != null)
                mapRect.localScale = Vector3.Lerp(startScale, targetScale, k);

            yield return null;
        }

        if (mapCanvasGroup != null)
            mapCanvasGroup.alpha = targetAlpha;

        if (useZoomOnOpen && mapRect != null)
            mapRect.localScale = targetScale;

        // If we opened with zoom, return to default scale quickly (a subtle pop).
        if (open && useZoomOnOpen && mapRect != null)
            mapRect.localScale = _mapDefaultScale;

        // After closing, disable objects.
        if (!open)
        {
            if (mapRoot != null && _canToggleMapRootActive)
                mapRoot.SetActive(false);
            if (mapCanvasGroup != null && mapRoot == null)
                mapCanvasGroup.gameObject.SetActive(false);
        }

        _transitionRoutine = null;
    }

    private void ConfigureVisibilityReferences()
    {
        _canToggleMapRootActive = CanToggleMapRootActive();

        // If root would disable this component, avoid SetActive toggles and use CanvasGroup visibility instead.
        if (!_canToggleMapRootActive && mapRoot != null && mapCanvasGroup == null)
        {
            mapCanvasGroup = mapRoot.GetComponent<CanvasGroup>();
            if (mapCanvasGroup == null)
                mapCanvasGroup = mapRoot.AddComponent<CanvasGroup>();
        }
    }

    private bool CanToggleMapRootActive()
    {
        if (mapRoot == null)
            return false;

        Transform rootTransform = mapRoot.transform;
        return transform != rootTransform && !transform.IsChildOf(rootTransform);
    }

    private void EnsureMapOnTop()
    {
        if (!forceOnTopOfDarkVision)
            return;

        int targetSortingOrder = fallbackSortingOrder;

        if (darkVision == null)
            darkVision = FindObjectOfType<DarkVision>();

        if (darkVision != null)
            targetSortingOrder = Mathf.Max(targetSortingOrder, darkVision.overlaySortingOrder + 10);

        // Prefer the canvas that actually renders the map.
        if (mapCanvasGroup != null)
            _mapRootCanvas = mapCanvasGroup.GetComponentInParent<Canvas>();
        if (_mapRootCanvas == null && mapRoot != null)
            _mapRootCanvas = mapRoot.GetComponentInParent<Canvas>();

        if (_mapRootCanvas == null)
            return;

        _mapOriginalOverrideSorting = _mapRootCanvas.overrideSorting;
        _mapOriginalSortingOrder = _mapRootCanvas.sortingOrder;

        _mapRootCanvas.overrideSorting = true;
        _mapRootCanvas.sortingOrder = targetSortingOrder;
        _mapCanvasAdjusted = true;
    }

    private void RestoreCanvasSorting()
    {
        if (_mapCanvasAdjusted && _mapRootCanvas != null)
        {
            _mapRootCanvas.overrideSorting = _mapOriginalOverrideSorting;
            _mapRootCanvas.sortingOrder = _mapOriginalSortingOrder;
        }

        _mapCanvasAdjusted = false;
    }

    private static Texture2D _onePx;

    private void OnGUI()
    {
        if (mapIcon == null)
            return;

        EnsureOnePx();

        Rect iconRect = new Rect(mapIconOffset.x, mapIconOffset.y, mapIconSize.x, mapIconSize.y);

        // Draw icon
        GUI.DrawTexture(iconRect, mapIcon);

        // Click detection (like a button, but still "image only")
        if (Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            Vector2 mouse = Event.current.mousePosition;
            if (iconRect.Contains(mouse))
            {
                ToggleMap();
                Event.current.Use();
            }
        }
    }

    private static void EnsureOnePx()
    {
        if (_onePx != null)
            return;

        _onePx = new Texture2D(1, 1, TextureFormat.ARGB32, false);
        _onePx.wrapMode = TextureWrapMode.Clamp;
        _onePx.SetPixel(0, 0, Color.white);
        _onePx.Apply();
    }

    private void OnValidate()
    {
        toggleCooldownSeconds = Mathf.Max(0.01f, toggleCooldownSeconds);
        fadeDuration = Mathf.Max(0f, fadeDuration);
        zoomDuration = Mathf.Max(0f, zoomDuration);
        zoomScale = Mathf.Max(1f, zoomScale);

        _canToggleMapRootActive = CanToggleMapRootActive();
    }
}
