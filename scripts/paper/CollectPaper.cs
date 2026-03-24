using UnityEngine;

/// <summary>
/// Central paper collection counter + lightweight horror UI.
/// 
/// Responsibilities:
/// - Track how many papers are collected.
/// - Provide HasAllPapers gate for doors.
/// - Broadcast events so other scripts don't need to poll in Update().
/// - Render a simple horror-themed counter and a one-shot "Find the exit door" message.
/// 
/// Notes:
/// - Uses OnGUI (IMGUI) to avoid creating extra UI files/prefabs.
/// - Counter is static so it can be read from anywhere.
/// - For UI to be visible, ensure there is at least ONE CollectPaper component in the scene.
/// </summary>
public class CollectPaper : MonoBehaviour
{
    // Prevent duplicate counter rendering if multiple CollectPaper components exist in the scene.
    private static CollectPaper _uiInstance;
    public const int RequiredPapers = 5;

    /// <summary>How many papers have been collected in the current run/scene.</summary>
    public static int CollectedCount { get; private set; }

    /// <summary>True when CollectedCount >= RequiredPapers.</summary>
    public static bool HasAllPapers => CollectedCount >= RequiredPapers;

    /// <summary>Fired every time the counter changes (including reaching 5/5).</summary>
    public static event System.Action<int> PaperCountChanged;

    /// <summary>Fired once when the player reaches RequiredPapers.</summary>
    public static event System.Action AllPapersCollected;

    [Header("Optional")]
    [Tooltip("Reset the paper counter when this component is enabled (useful on scene start).")]
    [SerializeField] private bool resetOnEnable = true;

    [Header("Horror UI - Counter")]
    [Tooltip("Draw a simple horror-themed paper counter on screen (top-left).")]
    [SerializeField] private bool showCounterUI = true;

    [Tooltip("Optional icon shown on the counter (e.g., paper/page sprite).")]
    [SerializeField] private Texture2D counterIcon;

    // Cache icon from the elected UI instance so it doesn't vanish if the pickup object is destroyed.
    private static Texture2D _cachedCounterIcon;
    // Cache counter settings from the first active instance so size doesn't shift when papers are destroyed.
    private static bool _cachedCounterSettings;
    private static Vector2 _cachedCounterOffset;
    private static Vector2 _cachedCounterIconSize;
    private static float _cachedCounterIconSpacing;
    private static float _cachedCounterFontSize;
    private static float _cachedCounterScale;
    private static Color _cachedCounterTextColor;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 counterIconSize = new Vector2(26f, 26f);

    [Tooltip("Space between icon and text.")]
    [SerializeField] private float counterIconSpacing = 10f;

    [SerializeField] private Vector2 counterOffset = new Vector2(20f, 20f);
    [SerializeField] private Vector2 counterPadding = new Vector2(14f, 10f);
    [SerializeField] private float counterFontSize = 22f;
    [Tooltip("Scale multiplier for the counter UI (icon + text).")]
    [SerializeField, Min(0.1f)] private float counterScale = 1.35f;
    [SerializeField] private Color counterTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color counterBackdropColor = new Color(0f, 0f, 0f, 0.70f);

    [Header("Horror UI - 5/5 Notification")]
    [Tooltip("Show a horror-style message when all papers are collected.")]
    [SerializeField] private bool showFindExitMessage = true;

    [SerializeField] private string findExitText = "Find the exit door";
    [SerializeField] private float fadeInSeconds = 0.6f;
    [SerializeField] private float holdSeconds = 2.0f;
    [SerializeField] private float fadeOutSeconds = 0.8f;

    [Tooltip("Bigger value = more intense flicker. Set to 0 to disable.")]
    [Range(0f, 1f)]
    [SerializeField] private float flickerIntensity = 0.15f;

    [SerializeField] private Color messageTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color messageBackdropColor = new Color(0f, 0f, 0f, 0.75f);

    // 1x1 texture used for backdrops (tinted with GUI.color)
    private static Texture2D _onePx;

    private static bool _eventFired;

    // Notification state
    private bool _showingMessage;
    private float _messageStartTime;

    private void OnEnable()
    {
        // Subscribe to our own event so we can show the message without Update polling.
        AllPapersCollected += OnAllPapersCollectedInternal;

        // Elect a single instance to render IMGUI. Other instances still update counters/events.
        if (_uiInstance == null)
            _uiInstance = this;

        // Cache icon so UI keeps the image even if the original GameObject is collected/destroyed.
        if (_cachedCounterIcon == null && counterIcon != null)
            _cachedCounterIcon = counterIcon;
        CacheCounterSettingsIfNeeded();

        if (resetOnEnable)
            ResetCount();
    }

    private void OnDisable()
    {
        AllPapersCollected -= OnAllPapersCollectedInternal;

        // Don't clear _uiInstance here.
        // Papers are typically destroyed/disabled when collected; clearing would make the UI vanish.
        // If this instance goes away, a remaining enabled CollectPaper will re-elect itself in OnEnable().
    }

    /// <summary>Increment paper count by one (clamped to RequiredPapers).</summary>
    public static void AddPaper()
    {
        if (CollectedCount < RequiredPapers)
            CollectedCount++;

        Debug.Log($"Paper collected: {CollectedCount}/{RequiredPapers}");

        PaperCountChanged?.Invoke(CollectedCount);

        if (!_eventFired && CollectedCount >= RequiredPapers)
        {
            _eventFired = true;
            AllPapersCollected?.Invoke();
        }
    }

    /// <summary>Manually reset the counter to 0.</summary>
    public static void ResetCount()
    {
        CollectedCount = 0;
        _eventFired = false;
        Debug.Log($"Paper counter reset: {CollectedCount}/{RequiredPapers}");

        PaperCountChanged?.Invoke(CollectedCount);
    }

    private void OnAllPapersCollectedInternal()
    {
        if (!showFindExitMessage)
            return;

        // Ensure the completion message always appears in red even if scene overrides changed it.
        messageTextColor = Color.red;
        _showingMessage = true;
        _messageStartTime = Time.unscaledTime;
    }

    private void OnGUI()
    {
        // If the elected UI instance got disabled/destroyed (common when collecting items),
        // allow another active instance to take over so the display doesn't vanish.
        if (_uiInstance == null || !_uiInstance.isActiveAndEnabled)
            _uiInstance = this;

        // Only one instance should render the UI to avoid duplicates.
        if (_uiInstance != this)
            return;

        EnsureOnePx();

        if (showCounterUI)
            DrawCounter();

        if (_showingMessage)
            DrawFindExitMessage();
    }

    private void DrawCounter()
    {
        string text = $"{CollectedCount}/{RequiredPapers}";

        float scale = Mathf.Max(0.1f, _cachedCounterSettings ? _cachedCounterScale : counterScale);
        float baseFontSize = _cachedCounterSettings ? _cachedCounterFontSize : counterFontSize;
        Vector2 baseIconSize = _cachedCounterSettings ? _cachedCounterIconSize : counterIconSize;
        float baseSpacing = _cachedCounterSettings ? _cachedCounterIconSpacing : counterIconSpacing;
        Vector2 offset = _cachedCounterSettings ? _cachedCounterOffset : counterOffset;
        Color textColor = _cachedCounterSettings ? _cachedCounterTextColor : counterTextColor;

        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = Mathf.RoundToInt(baseFontSize * scale),
            fontStyle = FontStyle.Bold
        };

        // Match fuel counter behavior: always use configured counterTextColor.
        // (Previously this forced a red tint at 5/5, which could look like a "bad"/broken display.)
        ApplyStyleColor(style, textColor);

        // Measure then draw a dark backdrop.
        Texture2D icon = _cachedCounterIcon != null ? _cachedCounterIcon : counterIcon;
        float iconW = (icon != null) ? baseIconSize.x * scale : 0f;
        float iconH = (icon != null) ? baseIconSize.y * scale : 0f;
        float spacing = (icon != null) ? baseSpacing * scale : 0f;

        Vector2 textSize = style.CalcSize(new GUIContent(text));
        float contentW = iconW + spacing + textSize.x;
        float contentH = Mathf.Max(iconH, textSize.y);

        // Only show icon + text (no backdrop/panel), like the fuel display request.
        float x = offset.x;
        float y = offset.y;

        Color prev = GUI.color;

        // Draw icon if provided
        if (icon != null)
        {
            Rect iconRect = new Rect(x, y + (contentH - iconH) * 0.5f, iconW, iconH);
            GUI.DrawTexture(iconRect, icon);
            x += iconW + spacing;
        }

        Rect textRect = new Rect(x, y + (contentH - textSize.y) * 0.5f,
            textSize.x,
            textSize.y);

        GUI.Label(textRect, text, style);

        GUI.color = prev;
    }

    private void DrawFindExitMessage()
    {
        float t = Time.unscaledTime - _messageStartTime;
        float total = Mathf.Max(0.01f, fadeInSeconds + holdSeconds + fadeOutSeconds);

        float a;
        if (t < fadeInSeconds)
            a = Mathf.InverseLerp(0f, Mathf.Max(0.01f, fadeInSeconds), t);
        else if (t < fadeInSeconds + holdSeconds)
            a = 1f;
        else
            a = 1f - Mathf.InverseLerp(fadeInSeconds + holdSeconds, total, t);

        if (t >= total)
        {
            _showingMessage = false;
            return;
        }

        if (flickerIntensity > 0f)
        {
            float flicker = 1f - (Mathf.PerlinNoise(Time.unscaledTime * 7.3f, 0.123f) * flickerIntensity);
            a *= Mathf.Clamp01(flicker);
        }

        // Backdrop
        Color prev = GUI.color;
        GUI.color = new Color(messageBackdropColor.r, messageBackdropColor.g, messageBackdropColor.b, messageBackdropColor.a * a);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _onePx);
        GUI.color = Color.white;

        // Message
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.06f, 26f, 54f)),
            fontStyle = FontStyle.Bold
        };

        Color msg = new Color(messageTextColor.r, messageTextColor.g, messageTextColor.b, a);
        ApplyStyleColor(style, msg);

        // Shadow/ghost
        var shadowStyle = new GUIStyle(style);
        ApplyStyleColor(shadowStyle, new Color(0f, 0f, 0f, a * 0.85f));

        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), findExitText, shadowStyle);
        GUI.Label(r, findExitText, style);

        GUI.color = prev;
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

    private static void ApplyStyleColor(GUIStyle style, Color c)
    {
        // Some Unity skins can render using hover/active, so set them all.
        style.normal.textColor = c;
        style.hover.textColor = c;
        style.active.textColor = c;
        style.focused.textColor = c;
        style.onNormal.textColor = c;
        style.onHover.textColor = c;
        style.onActive.textColor = c;
        style.onFocused.textColor = c;
    }

    private void CacheCounterSettingsIfNeeded()
    {
        if (_cachedCounterSettings)
            return;

        _cachedCounterSettings = true;
        _cachedCounterOffset = counterOffset;
        _cachedCounterIconSize = counterIconSize;
        _cachedCounterIconSpacing = counterIconSpacing;
        _cachedCounterFontSize = counterFontSize;
        _cachedCounterScale = counterScale;
        _cachedCounterTextColor = counterTextColor;
    }
}
