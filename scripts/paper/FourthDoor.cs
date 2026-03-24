using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Attach to the 4th door trigger.
///
/// Interaction flow:
/// - Player enters trigger -> prompt appears.
/// - Player presses E while in range -> if 5 papers collected, door opens and the next scene loads.
///
/// Requires a 2D trigger collider.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class FourthDoor : MonoBehaviour
{
    [Header("Interaction")]
    [Tooltip("Tag used by the player GameObject.")]
    [SerializeField] private string playerTag = "Player";

    [Tooltip("Key used to open the door.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Tooltip("Delay before scene loads.")]
    [SerializeField] private float loadDelaySeconds = 0.0f;

    [Header("Scene Loading")]
    [Tooltip("If set, loads this scene name. If empty, loads the next scene in Build Settings.")]
    [SerializeField] private string nextSceneName;

    [Header("Styled Built-in Prompt (image-like)")]
    [Tooltip("Render a styled prompt similar to a keycap and label.")]
    [SerializeField] private bool useStyledBuiltInPrompt = true;
    [SerializeField] private Vector2 panelSize = new Vector2(240, 80);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(48, 48);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    [SerializeField] private string headerText = "Door";

    [Tooltip("Shown when the player doesn't have all required papers.")]
    [SerializeField] private string lockedText = "Locked. You need all 5 pages.";

    [Tooltip("Shown when the player has all required papers.")]
    [SerializeField] private string readyText = "Press E to leave";

    [Tooltip("Screen-space offset from the center for the styled prompt panel.")]
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);

    [Tooltip("Vertical offset applied to the text within the prompt. Positive moves text downward.")]
    [SerializeField] private float textYOffset = 0f;

    [Header("World Anchoring")]
    [Tooltip("Render prompt anchored to a world transform (door) instead of screen center.")]
    [SerializeField] private bool anchorToWorld = true;

    [Tooltip("Optional anchor. If null, this object's transform is used.")]
    [SerializeField] private Transform anchorTransform;

    [Tooltip("World-space offset from the anchor, useful to move the prompt up/down near the floor.")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    [Header("Horror Notification (on 5/5)")]
    [Tooltip("Show a horror-style notification when all papers are collected.")]
    [SerializeField] private bool showHorrorNotification = true;

    [SerializeField] private string horrorMessage = "Find the exit door";
    [SerializeField] private float fadeInSeconds = 0.6f;
    [SerializeField] private float holdSeconds = 2.0f;
    [SerializeField] private float fadeOutSeconds = 0.8f;

    [Tooltip("Bigger value = more intense flicker. Set to 0 to disable.")]
    [Range(0f, 1f)]
    [SerializeField] private float flickerIntensity = 0.15f;

    // Bright horror red.
    [SerializeField] private Color horrorTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color horrorBackdropColor = new Color(0f, 0f, 0f, 0.75f);

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;
    private static Texture2D _backdropTex;

    private bool _activated;
    private bool _playerInRange;

    // Notification state (only active briefly; uses no per-frame polling unless showing)
    private bool _showingNotification;
    private float _notificationStartTime;

    private void Reset()
    {
        var col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Awake()
    {
        var col = GetComponent<Collider2D>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;

        // Subscribe to the 5/5 event (no Update polling needed).
        CollectPaper.AllPapersCollected += OnAllPapersCollected;
    }

    private void OnDestroy()
    {
        CollectPaper.AllPapersCollected -= OnAllPapersCollected;
    }

    private void Update()
    {
        // Never allow interaction / scene load while paused.
        if (PauseMenu.IsPaused)
            return;

        if (_activated || !_playerInRange)
            return;

        if (Input.GetKeyDown(interactKey))
            TryOpen();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_activated)
            return;

        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = true;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (_activated)
            return;

        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = false;
    }

    private void TryOpen()
    {
        // Gate the door strictly by paper requirement.
        if (!CollectPaper.HasAllPapers)
        {
            Debug.Log($"Door locked: collect {CollectPaper.RequiredPapers} papers (currently {CollectPaper.CollectedCount}).");
            return;
        }

        _activated = true;
        _playerInRange = false;

        // Load the next scene.
        Invoke(nameof(LoadNextScene), Mathf.Max(0f, loadDelaySeconds));
    }

    private void LoadNextScene()
    {
        if (!string.IsNullOrWhiteSpace(nextSceneName))
        {
            SceneManager.LoadScene(nextSceneName);
            return;
        }

        int currentIndex = SceneManager.GetActiveScene().buildIndex;
        SceneManager.LoadScene(currentIndex + 1);
    }

    private void OnGUI()
    {
        // 1) Horror notification (screen-centered)
        if (_showingNotification)
            DrawHorrorNotification();

        // 2) Door prompt
        if (_activated || !_playerInRange)
            return;

        if (!useStyledBuiltInPrompt)
            return;

        Vector2 center;
        if (anchorToWorld)
        {
            Camera cam = Camera.main != null ? Camera.main : Camera.current;
            if (cam == null)
                return;

            Transform t = anchorTransform != null ? anchorTransform : transform;
            Vector3 worldPos = t.position + worldOffset;
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f) // behind camera
                return;

            center = new Vector2(sp.x, Screen.height - sp.y) + promptScreenOffset;
        }
        else
        {
            center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) + promptScreenOffset;
        }

        DrawStyledPrompt(center);
    }

    private void DrawStyledPrompt(Vector2 center)
    {
        EnsureTextures();

        Rect panelRect = new Rect(center.x - panelSize.x * 0.5f, center.y - panelSize.y * 0.5f, panelSize.x, panelSize.y);

        // Draw rounded panel
        Color prev = GUI.color;
        GUI.color = panelColor;
        GUI.DrawTexture(panelRect, _panelTex);
        GUI.color = prev;

        float padding = 12f;
        float spacing = 12f;

        // Keycap
        Rect keyRect = new Rect(panelRect.x + padding,
                                panelRect.y + (panelRect.height - keycapSize.y) * 0.5f,
                                keycapSize.x, keycapSize.y);
        GUI.color = keycapColor;
        GUI.DrawTexture(keyRect, _keycapTex);
        GUI.color = prev;

        // Letter
        var keyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(keycapSize.y * 0.5f),
            fontStyle = FontStyle.Bold
        };
        keyStyle.normal.textColor = Color.black;
        GUI.Label(keyRect, "E", keyStyle);

        // Text
        float textX = keyRect.xMax + spacing;
        float textW = panelRect.xMax - padding - textX;
        float lineH = panelRect.height * 0.42f;

        var headerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.LowerLeft,
            fontSize = Mathf.RoundToInt(lineH * 0.55f)
        };
        headerStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);

        var actionStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = Mathf.RoundToInt(lineH * 0.75f),
            fontStyle = FontStyle.Bold
        };
        actionStyle.normal.textColor = Color.white;

        GUI.Label(new Rect(textX, panelRect.y + 4 + textYOffset, textW, lineH), headerText, headerStyle);

        // Door message depends on whether player has all papers.
        string message = CollectPaper.HasAllPapers ? readyText : lockedText;
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4 + textYOffset, textW, lineH), message, actionStyle);
    }

    private void EnsureTextures()
    {
        if (_panelTex == null || _panelTex.width != Mathf.RoundToInt(panelSize.x) || _panelTex.height != Mathf.RoundToInt(panelSize.y))
        {
            if (_panelTex != null) Destroy(_panelTex);
            _panelTex = MakeRoundedRectTexture(Mathf.RoundToInt(panelSize.x), Mathf.RoundToInt(panelSize.y), panelCornerRadius);
        }

        if (_keycapTex == null || _keycapTex.width != Mathf.RoundToInt(keycapSize.x) || _keycapTex.height != Mathf.RoundToInt(keycapSize.y))
        {
            if (_keycapTex != null) Destroy(_keycapTex);
            _keycapTex = MakeCircleTexture(Mathf.RoundToInt(keycapSize.x), Mathf.RoundToInt(keycapSize.y));
        }

        // Full-screen 1x1 backdrop (tinted with GUI.color)
        if (_backdropTex == null)
        {
            _backdropTex = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            _backdropTex.wrapMode = TextureWrapMode.Clamp;
            _backdropTex.SetPixel(0, 0, Color.white);
            _backdropTex.Apply();
        }
    }

    private Texture2D MakeRoundedRectTexture(int width, int height, float radius)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.ARGB32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color[] pixels = new Color[width * height];
        float r = Mathf.Max(0f, radius);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float alpha = 1f;
                if (x < r && y < r)
                    alpha = (new Vector2(x - r, y - r)).magnitude <= r ? 1f : 0f;
                else if (x > width - r - 1 && y < r)
                    alpha = (new Vector2(x - (width - r - 1), y - r)).magnitude <= r ? 1f : 0f;
                else if (x < r && y > height - r - 1)
                    alpha = (new Vector2(x - r, y - (height - r - 1))).magnitude <= r ? 1f : 0f;
                else if (x > width - r - 1 && y > height - r - 1)
                    alpha = (new Vector2(x - (width - r - 1), y - (height - r - 1))).magnitude <= r ? 1f : 0f;

                pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private Texture2D MakeCircleTexture(int width, int height)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.ARGB32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color[] pixels = new Color[width * height];
        float cx = (width - 1) * 0.5f;
        float cy = (height - 1) * 0.5f;
        float r = Mathf.Min(cx, cy);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                float a = d <= r ? 1f : 0f;
                pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private void OnAllPapersCollected()
    {
        if (!showHorrorNotification)
            return;

        // Force the completion prompt to red at runtime even if inspector values changed.
        horrorTextColor = Color.red;
        _showingNotification = true;
        _notificationStartTime = Time.unscaledTime;
    }

    private void DrawHorrorNotification()
    {
        EnsureTextures();

        float t = Time.unscaledTime - _notificationStartTime;
        float total = Mathf.Max(0.01f, fadeInSeconds + holdSeconds + fadeOutSeconds);

        // Compute alpha from fade in/out segments.
        float a;
        if (t < fadeInSeconds)
            a = Mathf.InverseLerp(0f, Mathf.Max(0.01f, fadeInSeconds), t);
        else if (t < fadeInSeconds + holdSeconds)
            a = 1f;
        else
            a = 1f - Mathf.InverseLerp(fadeInSeconds + holdSeconds, total, t);

        if (t >= total)
        {
            _showingNotification = false;
            return;
        }

        // Optional subtle flicker.
        if (flickerIntensity > 0f)
        {
            // Low-cost pseudo-random flicker based on time.
            float flicker = 1f - (Mathf.PerlinNoise(Time.unscaledTime * 7.3f, 0.123f) * flickerIntensity);
            a *= Mathf.Clamp01(flicker);
        }

        // Fullscreen dark backdrop.
        Color prev = GUI.color;
        GUI.color = new Color(horrorBackdropColor.r, horrorBackdropColor.g, horrorBackdropColor.b, horrorBackdropColor.a * a);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _backdropTex);
        GUI.color = Color.white;

        // Centered message.
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.06f, 26f, 54f)),
            fontStyle = FontStyle.Bold
        };
        ApplyStyleColor(style, new Color(horrorTextColor.r, horrorTextColor.g, horrorTextColor.b, a));

        // Slight "ghost" shadow for horror feel.
        var shadowStyle = new GUIStyle(style);
        ApplyStyleColor(shadowStyle, new Color(0f, 0f, 0f, a * 0.85f));

        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), horrorMessage, shadowStyle);
        GUI.Label(r, horrorMessage, style);

        GUI.color = prev;
    }

    private static void ApplyStyleColor(GUIStyle style, Color c)
    {
        // Unity IMGUI labels may render from hover/active variants depending on input state.
        style.normal.textColor = c;
        style.hover.textColor = c;
        style.active.textColor = c;
        style.focused.textColor = c;
        style.onNormal.textColor = c;
        style.onHover.textColor = c;
        style.onActive.textColor = c;
        style.onFocused.textColor = c;
    }
}
