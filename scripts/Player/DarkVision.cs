using UnityEngine;
using UnityEngine.UI;
using System;
using UnityEngine.SceneManagement;

// Adds a full-screen darkness overlay with optional flashlight cutout and cone path light.
// Attach this to the Player GameObject (requires Animator with "flashlight" bool) or a Manager and set player reference.
public class DarkVision : MonoBehaviour
{
    [Header("Dark Vision Settings (PETA2)")]
    [Tooltip("Alpha level for default darkness when enabled [0-1]. 0 = no darkness, 1 = full black.")]
    [Range(0f, 1f)] public float defaultDarkness = 0.85f;

    [Tooltip("Apply darkness automatically on Start.")]
    public bool enableOnStart = true;

    [Tooltip("Sorting order for the overlay Canvas so it renders above everything.")]
    public int overlaySortingOrder = 5000;

    [Header("Flashlight Settings")]
    [Tooltip("Reference to the player holding the flashlight (to read Animator bool 'flashlight' and facing). If null, will try GetComponent on this GameObject.")]
    public GameObject player;

    [Tooltip("Tag used to auto-find the player if reference is unset.")]
    public string playerTag = "Player";

    [Tooltip("Optional camera to compute screen position for the mask. If null, tries Camera.main or any active Camera.")]
    public Camera cameraOverride;

    [Tooltip("Soft circular radius (in screen percent, relative to min(screenWidth, screenHeight)) for ambient light around player when flashlight is on.")]
    [Range(0.05f, 0.6f)] public float flashlightAmbientRadius = 0.18f;

    [Tooltip("Cone length in screen percent for the pathway light in front of the player.")]
    [Range(0.1f, 1.5f)] public float coneLength = 0.6f;

    [Tooltip("Cone half-angle in degrees for the pathway light.")]
    [Range(5f, 60f)] public float coneHalfAngle = 20f;

    [Tooltip("Opacity of the darkness when flashlight is ON (lower = brighter).")]
    [Range(0f, 1f)] public float darknessWithFlashlight = 0.35f;

    [Header("Performance")]
    [Tooltip("Scale of the mask texture resolution relative to screen. Lower = faster. 1 = full res.")]
    [Range(0.1f, 1f)] public float maskResolutionScale = 0.33f;

    [Tooltip("Max updates per second for the flashlight mask.")]
    [Range(5, 120)] public int maxMaskFPS = 30;

    [Tooltip("Minimum movement (in mask pixels) before forcing a mask refresh between frames.")]
    [Range(0f, 10f)] public float motionThresholdPixels = 2f;

    [Header("Smoothing")]
    [Tooltip("Fade duration for darkness alpha changes.")]
    [Range(0f, 1.5f)] public float darknessFadeSeconds = 0.12f;
    [Tooltip("Maximum alpha change per second to avoid spikes on slow frames.")]
    [Range(0.1f, 10f)] public float darknessMaxDeltaPerSecond = 5f;

    private Canvas overlayCanvas;
    private Image darknessImage;

    private const string CanvasName = "DarknessOverlayCanvas";
    private const string ImageName = "DarknessOverlay";

    private Camera mainCam;
    private Animator playerAnimator;

    // A 1x1 white texture we can procedurally draw into for masking effect
    private Texture2D maskTexture;
    private Sprite maskSprite;

    // Persist flashlight state across scene loads
    private static bool sHasSavedState = false;
    private static bool sLastFlashlightOn = false;

    private void Awake()
    {
        EnsureOverlay();
        mainCam = Camera.main;
        if (player == null)
        {
            var tagged = !string.IsNullOrEmpty(playerTag) ? GameObject.FindWithTag(playerTag) : null;
            player = tagged != null ? tagged : gameObject;
        }
        playerAnimator = player != null ? player.GetComponent<Animator>() : null;
    }

    private void Start()
    {
        if (enableOnStart)
            EnableDarkness();
        else
            DisableDarkness();
    }

    private float _currentDarknessAlpha = 0f;
    private float _targetDarknessAlpha = 0f;
    private Coroutine _fadeRoutine;
    private Coroutine _maskRoutine;
    private bool _flashlightOnCached = false;

    private void Update()
    {
        // Keep references valid after scene transitions with minimal overhead
        EnsurePlayerReference();

        // Detect flashlight state changes and only react when it toggles
        bool flashlightOn = GetFlashlightState();
        if (flashlightOn != _flashlightOnCached)
        {
            _flashlightOnCached = flashlightOn;
            sHasSavedState = true;
            sLastFlashlightOn = flashlightOn;

            float target = Mathf.Clamp01(flashlightOn ? darknessWithFlashlight : defaultDarkness);
            StartDarknessFade(target, darknessFadeSeconds);

            if (!flashlightOn)
                ClearMask();
        }
    }

    // Public API

    // Enables darkness using the configured defaultDarkness.
    public void EnableDarkness()
    {
        SetDarkness(defaultDarkness);
    }

    // Disables darkness completely.
    public void DisableDarkness()
    {
        SetDarkness(0f);
        ClearMask();
    }

    // Sets darkness opacity from 0 (no darkness) to 1 (full black).
    public void SetDarkness(float alpha)
    {
        EnsureOverlay();
        if (darknessImage == null) return;
        var c = darknessImage.color;
        c.a = Mathf.Clamp01(alpha);
        darknessImage.color = c;
    }

    // Smooth fade to target darkness using unscaled time. Runs only when state changes.
    private void StartDarknessFade(float targetAlpha, float duration)
    {
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(DarknessFadeCR(targetAlpha, duration));
    }

    private System.Collections.IEnumerator DarknessFadeCR(float targetAlpha, float duration)
    {
        EnsureOverlay();
        float start = _currentDarknessAlpha;
        float t = 0f;
        targetAlpha = Mathf.Clamp01(targetAlpha);

        if (duration <= 0f)
        {
            _currentDarknessAlpha = targetAlpha;
            SetDarkness(_currentDarknessAlpha);
            yield break;
        }

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            // SmoothStep easing for softer fade
            k = k * k * (3f - 2f * k);
            float maxDelta = darknessMaxDeltaPerSecond * Time.unscaledDeltaTime;
            float raw = Mathf.Lerp(start, targetAlpha, k);
            _currentDarknessAlpha = Mathf.MoveTowards(_currentDarknessAlpha, raw, Mathf.Max(maxDelta, 0f));
            SetDarkness(_currentDarknessAlpha);
            yield return null;
        }

        _currentDarknessAlpha = targetAlpha;
        SetDarkness(_currentDarknessAlpha);
        _fadeRoutine = null;
    }

    // Internal helpers
    private void EnsureOverlay()
    {
        if (overlayCanvas != null && darknessImage != null)
            return;

        // Try to find an existing overlay in the scene
        overlayCanvas = GameObject.Find(CanvasName)?.GetComponent<Canvas>();
        if (overlayCanvas == null)
        {
            var go = new GameObject(CanvasName);
            overlayCanvas = go.AddComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = overlaySortingOrder;
            go.AddComponent<CanvasScaler>();
            go.AddComponent<GraphicRaycaster>();
            // Keep overlay across scene loads
            DontDestroyOnLoad(go);
        }
        else
        {
            overlayCanvas.sortingOrder = overlaySortingOrder;
        }

        // Find or create the darkness image
        var existingImage = overlayCanvas.transform.Find(ImageName);
        if (existingImage != null)
        {
            darknessImage = existingImage.GetComponent<Image>();
        }
        else
        {
            var imgGO = new GameObject(ImageName);
            imgGO.transform.SetParent(overlayCanvas.transform, false);
            darknessImage = imgGO.AddComponent<Image>();
            darknessImage.color = new Color(0f, 0f, 0f, 0f); // start transparent
            darknessImage.raycastTarget = false; // don't block input unless desired

            // Anchor to full screen
            var rt = darknessImage.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }

    private bool GetFlashlightState()
    {
        if (playerAnimator == null) return false;

        // Treat flashlight as ON when any flashlight-specific states or animations are active.
        bool idlef = playerAnimator.GetBool("idlef");
        bool walkf = playerAnimator.GetBool("walkf");
        bool runf = playerAnimator.GetBool("runf");
        if (idlef || walkf || runf)
            return true;

        // Jump with flashlight is driven by a trigger ("jumpf"); detect it by current/next state name or tag.
        try
        {
            var state = playerAnimator.GetCurrentAnimatorStateInfo(0);
            if (state.IsName("jumpf") || state.IsTag("jumpf"))
                return true;

            var next = playerAnimator.GetNextAnimatorStateInfo(0);
            if (next.IsName("jumpf") || next.IsTag("jumpf"))
                return true;
        }
        catch
        {
            // Animator may not be initialized yet this frame; fall through to false.
        }

        return false;
    }

    private int maskW, maskH;
    private Color32[] maskBuffer;
    private Vector3 lastScreenPos;
    private float lastFacing = 0f;
    private float cachedRadius = -1f, cachedConeLen = -1f, cachedHalfAngle = -1f;
    private float nextMaskUpdate = 0f;

    private void EnsureMaskTexture()
    {
        EnsureOverlay();

        float scale = Mathf.Clamp(maskResolutionScale, 0.1f, 1f);
        int desiredW = Mathf.Max(2, Mathf.RoundToInt(Screen.width * scale));
        int desiredH = Mathf.Max(2, Mathf.RoundToInt(Screen.height * scale));

        bool needRecreate = maskTexture == null || maskSprite == null || maskW != desiredW || maskH != desiredH;
        if (needRecreate)
        {
            maskW = desiredW;
            maskH = desiredH;

            maskTexture = new Texture2D(maskW, maskH, TextureFormat.RGBA32, false);
            maskTexture.wrapMode = TextureWrapMode.Clamp;
            maskTexture.filterMode = FilterMode.Bilinear;

            maskSprite = Sprite.Create(maskTexture, new Rect(0, 0, maskW, maskH), new Vector2(0.5f, 0.5f));
            if (darknessImage != null)
            {
                darknessImage.sprite = maskSprite;
                darknessImage.type = Image.Type.Simple;
                darknessImage.preserveAspect = false;
            }

            maskBuffer = new Color32[maskW * maskH];
            // Force refresh next update
            cachedRadius = cachedConeLen = cachedHalfAngle = -1f;
            lastFacing = 0f;
            lastScreenPos = new Vector3(float.NaN, float.NaN, 0f);
        }
        else if (darknessImage != null && darknessImage.sprite == null)
        {
            // Reattach sprite if it was cleared
            darknessImage.sprite = maskSprite;
            darknessImage.type = Image.Type.Simple;
            darknessImage.preserveAspect = false;
        }
    }

    private void ClearMask()
    {
        if (maskTexture == null) return;
        // Release sprite usage to avoid rendering outdated mask
        darknessImage.sprite = null;
    }

    // Lightweight mask updater running at capped FPS to reduce per-frame cost
    private System.Collections.IEnumerator MaskUpdateLoop()
    {
        while (true)
        {
            float interval = 1f / Mathf.Max(1, maxMaskFPS);
            // Only update mask when flashlight is on
            if (_flashlightOnCached || GetFlashlightState())
            {
                _flashlightOnCached = true; // cache so we don't ClearMask spuriously here
                UpdateFlashlightMask();
            }
            yield return new WaitForSecondsRealtime(interval);
        }
    }

    private void UpdateFlashlightMask()
    {
        EnsureMaskTexture();
        if (maskTexture == null || player == null || darknessImage == null) return;
        // Resolve camera to compute screen-space from player world position
        Camera cam = ResolveCamera();
        if (cam == null) return;

        // Throttle updates to reduce CPU usage
        float now = Time.unscaledTime;

        // Compute player position and facing
        Vector3 worldPos = player.transform.position;
        Vector3 screenPos = cam.WorldToScreenPoint(worldPos);

        // Convert to mask texture space
        float sx = screenPos.x * (maskW / (float)Screen.width);
        float sy = screenPos.y * (maskH / (float)Screen.height);
        Vector3 maskSpacePos = new Vector3(sx, sy, 0f);

        float facing = Mathf.Sign(player.transform.localScale.x == 0 ? 1 : player.transform.localScale.x);
        float minDim = Mathf.Min(maskW, maskH);
        float radius = flashlightAmbientRadius * minDim;
        float coneLen = coneLength * minDim;
        float halfAngleRad = coneHalfAngle * Mathf.Deg2Rad;

        bool movedEnough = float.IsNaN(lastScreenPos.x) || (maskSpacePos - lastScreenPos).sqrMagnitude >= (motionThresholdPixels * motionThresholdPixels);
        bool facingChanged = lastFacing == 0f || Mathf.Sign(lastFacing) != Mathf.Sign(facing);
        bool paramsChanged = !Mathf.Approximately(radius, cachedRadius) || !Mathf.Approximately(coneLen, cachedConeLen) || !Mathf.Approximately(halfAngleRad, cachedHalfAngle);
        bool timeOk = now >= nextMaskUpdate;

        if (!(movedEnough || facingChanged || paramsChanged || timeOk))
        {
            return; // skip this frame
        }

        // Prepare buffer as fully black (alpha = 255). We'll carve transparency for ambient circle and cone.
        if (maskBuffer == null || maskBuffer.Length != maskW * maskH)
            maskBuffer = new Color32[maskW * maskH];
        // Use Array.Fill to reduce loop overhead where available
        var fill = new Color32(0, 0, 0, 255);
        for (int i = 0; i < maskBuffer.Length; i++) maskBuffer[i] = fill;

        // Ambient circular light around player
        float softEdge = radius * 0.6f; // soft falloff area
        DrawRadialGradient(ref maskBuffer, maskW, maskH, maskSpacePos, radius, softEdge);

        // Directional cone in front of player based on localScale.x for facing
        Vector2 dir = facing > 0 ? Vector2.right : Vector2.left;
        DrawCone(ref maskBuffer, maskW, maskH, maskSpacePos, dir, coneLen, halfAngleRad);

        maskTexture.SetPixels32(maskBuffer);
        maskTexture.Apply(false);

        // Cache
        lastScreenPos = maskSpacePos;
        lastFacing = facing;
        cachedRadius = radius;
        cachedConeLen = coneLen;
        cachedHalfAngle = halfAngleRad;
        nextMaskUpdate = now + (maxMaskFPS > 0 ? (1f / maxMaskFPS) : 0f);
    }

    // Draw a soft circular transparency around center up to radius, with softEdge falloff
    private void DrawRadialGradient(ref Color32[] pixels, int w, int h, Vector3 center, float radius, float softEdge)
    {
        int x0 = Mathf.Clamp(Mathf.FloorToInt(center.x - radius - softEdge), 0, w - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(center.x + radius + softEdge), 0, w - 1);
        int y0 = Mathf.Clamp(Mathf.FloorToInt(center.y - radius - softEdge), 0, h - 1);
        int y1 = Mathf.Clamp(Mathf.CeilToInt(center.y + radius + softEdge), 0, h - 1);
        float r = Mathf.Max(1f, radius);
        float soft = Mathf.Max(1f, softEdge);

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - center.x;
                float dy = y - center.y;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d <= r + soft)
                {
                    float t = Mathf.InverseLerp(r + soft, r, d); // 0..1 where 1 inside radius
                    byte alpha = (byte)Mathf.RoundToInt(255 * (1f - t)); // carve transparency
                    int idx = y * w + x;
                    if (alpha < pixels[idx].a) pixels[idx].a = alpha;
                }
            }
        }
    }

    // Draws a triangular-ish cone with soft edges forward from origin along dir
    private void DrawCone(ref Color32[] pixels, int w, int h, Vector3 origin, Vector2 dir, float length, float halfAngleRad)
    {
        dir.Normalize();
        // Bounding box for the cone region
        int x0 = Mathf.Clamp(Mathf.FloorToInt(origin.x - length), 0, w - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(origin.x + length), 0, w - 1);
        int y0 = Mathf.Clamp(Mathf.FloorToInt(origin.y - length), 0, h - 1);
        int y1 = Mathf.Clamp(Mathf.CeilToInt(origin.y + length), 0, h - 1);

        float cosHalf = Mathf.Cos(halfAngleRad);
        float soft = Mathf.Max(2f, length * 0.08f);

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Vector2 v = new Vector2(x - origin.x, y - origin.y);
                float dist = v.magnitude;
                if (dist > length) continue;
                if (dist < 1f) dist = 1f;
                Vector2 vn = v / dist;
                float dot = Vector2.Dot(vn, dir);
                if (dot >= cosHalf)
                {
                    // inside cone; alpha falls off with distance and angle
                    float angleT = Mathf.InverseLerp(cosHalf, 1f, dot); // 0 at edge, 1 at center line
                    float distT = 1f - (dist / length);                // 1 near origin, 0 at far end
                    float t = Mathf.Clamp01(0.4f * angleT + 0.6f * distT);
                    byte alpha = (byte)Mathf.RoundToInt(255 * (1f - t));
                    int idx = y * w + x;
                    if (alpha < pixels[idx].a) pixels[idx].a = alpha;
                    // Soften further near boundaries
                    if (soft > 0f)
                    {
                        float edgeBlend = Mathf.Clamp01((dist - (length - soft)) / soft);
                        byte extra = (byte)Mathf.RoundToInt(255 * edgeBlend * 0.5f);
                        byte final = (byte)Mathf.Max(0, pixels[idx].a - extra);
                        pixels[idx].a = final;
                    }
                }
            }
        }
    }

    // Ensure player and animator references exist; attempt to find them in scene if missing
    private void EnsurePlayerReference()
    {
        if (player == null)
        {
            GameObject tagged = null;
            if (!string.IsNullOrEmpty(playerTag))
            {
                try { tagged = GameObject.FindWithTag(playerTag); } catch { tagged = null; }
            }
            if (tagged == null)
            {
                tagged = GameObject.Find("Player");
            }
            player = tagged;
        }
        if (playerAnimator == null && player != null)
        {
            playerAnimator = player.GetComponent<Animator>();
        }
    }

    // Choose a camera that actually renders the player on the active display
    private Camera ResolveCamera()
    {
        if (cameraOverride != null && cameraOverride.isActiveAndEnabled) return cameraOverride;
        if (mainCam != null && mainCam.isActiveAndEnabled) return mainCam;
        if (Camera.main != null && Camera.main.isActiveAndEnabled) return Camera.main;

        Camera best = null;
        float bestDepth = float.NegativeInfinity;
        var cams = Camera.allCameras;
        for (int i = 0; i < cams.Length; i++)
        {
            var c = cams[i];
            if (c == null || !c.isActiveAndEnabled) continue;
            if (c.targetDisplay != 0) continue;
            if (player != null)
            {
                Vector3 sp = c.WorldToScreenPoint(player.transform.position);
                if (sp.z <= 0f) continue; // behind camera
                if (sp.x < 0 || sp.y < 0 || sp.x > Screen.width || sp.y > Screen.height) continue; // off-screen
            }
            if (c.depth > bestDepth)
            {
                bestDepth = c.depth;
                best = c;
            }
        }
        if (best != null) return best;
        return Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        if (_maskRoutine == null) _maskRoutine = StartCoroutine(MaskUpdateLoop());
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (_fadeRoutine != null) { StopCoroutine(_fadeRoutine); _fadeRoutine = null; }
        if (_maskRoutine != null) { StopCoroutine(_maskRoutine); _maskRoutine = null; }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Re-acquire camera
        mainCam = ResolveCamera();

        // Re-acquire player and animator if needed
        if (player == null)
        {
            GameObject tagged = null;
            if (!string.IsNullOrEmpty(playerTag))
            {
                try { tagged = GameObject.FindWithTag(playerTag); } catch { tagged = null; }
            }
            if (tagged == null)
            {
                tagged = GameObject.Find("Player");
            }
            player = tagged;
        }
        playerAnimator = player != null ? player.GetComponent<Animator>() : null;
        // No fallback to arbitrary Animator; ensure the correct player is assigned in the inspector or by tag.

        // Restore last known flashlight state to animator so visuals match after scene load
        if (sHasSavedState && playerAnimator != null)
        {
            // No explicit animator bool to restore; per-state 'f' booleans are driven by PlayerMovement.
        }

        // Recreate or reconnect overlay and mask
        overlayCanvas = null;
        darknessImage = null;
        EnsureOverlay();
        if (overlayCanvas != null) overlayCanvas.enabled = true;
        if (darknessImage != null) darknessImage.enabled = true;

        maskTexture = null;
        maskSprite = null;
        maskBuffer = null;
        lastScreenPos = new Vector3(float.NaN, float.NaN, 0f);
        cachedRadius = cachedConeLen = cachedHalfAngle = -1f;
        lastFacing = 0f;
        nextMaskUpdate = 0f;

        // Apply current darkness state immediately with smoothing cache reset
        bool flashlightOn = GetFlashlightState();
        _targetDarknessAlpha = Mathf.Clamp01(flashlightOn ? darknessWithFlashlight : defaultDarkness);
        _currentDarknessAlpha = _targetDarknessAlpha;
        SetDarkness(_currentDarknessAlpha);
        if (!flashlightOn)
            ClearMask();
    }
}
