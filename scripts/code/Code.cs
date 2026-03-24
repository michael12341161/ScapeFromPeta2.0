using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 4-digit code system:
/// - There are 4 different digit papers in the level.
/// - When each paper is collected, we store the REAL digit in the order collected (this is the real code).
/// - The code the player sees on screen is NOT the real order. Instead:
///   - We show a horror-style UI counter while collecting.
///   - After all 4 digits are collected, we display a SHUFFLED version of the digits (random order).
///   - The player must figure out the correct order and enter the REAL code.
/// 
/// IMPORTANT FIX FOR "0 0 0 0":
/// Unity serializes lists. If the Inspector had [0,0,0,0] saved, it could appear.
/// This script now forces the runtime display list to be rebuilt at Awake(), and hidden slots
/// are rendered as "_".
/// </summary>
public class Code : MonoBehaviour
{
    public const int RequiredDigits = 4;

    [Header("Real Collected Digits (Read-only at runtime)")]
    [SerializeField, Tooltip("Digits collected so far (debug/inspector visibility).")]
    private List<int> collectedDigits = new List<int>(RequiredDigits);

    [Header("Randomized Display Digits (Read-only at runtime)")]
    [Tooltip("Digits shown to the player AFTER all 4 papers are collected (random order).")]
    [SerializeField] private List<int> randomizedDisplayDigits = new List<int>(RequiredDigits);

    [Header("Fixed Digits (Optional)")]
    [Tooltip("If enabled, papers must contain exactly these digits (in any order). Useful if you always want 3,2,5,1.")]
    [SerializeField] private bool enforceSpecificDigits = true;

    [Tooltip("Digits that must be collected (default: 3,2,5,1). Order does NOT matter for collection; order collected becomes the real code.")]
    [SerializeField] private int[] requiredDigitSet = new[] { 3, 2, 5, 1 };

    /// <summary>Fired once when all 4 papers are collected and the randomized display digits are generated.</summary>
    public event System.Action OnAllPapersCollected;

    /// <summary>Fired once when the player completes collecting all digits (used for notification UI).</summary>
    public event System.Action AllDigitsCollectedNotification;

    public int CollectedCount => collectedDigits.Count;
    public bool HasAllPapers => collectedDigits.Count >= RequiredDigits;

    /// <summary>
    /// The REAL door code.
    /// Requirement from your design: this code does NOT change (default 3251).
    /// We still require collecting all 4 papers before allowing the door to unlock.
    /// </summary>
    public string CollectedCode
    {
        get
        {
            // Build from the required digit set (default 3,2,5,1).
            // This makes the real code fixed and not dependent on pickup order.
            if (requiredDigitSet == null || requiredDigitSet.Length < 4)
                return "3251";

            return $"{requiredDigitSet[0]}{requiredDigitSet[1]}{requiredDigitSet[2]}{requiredDigitSet[3]}";
        }
    }

    public IReadOnlyList<int> RandomizedDisplayDigits => randomizedDisplayDigits;

    // Hidden slot sentinel (never show 0 unless it's a real digit 0).
    private const int Hidden = -1;

    private void Awake()
    {
        // Force runtime initialization so Inspector-saved values (like 0,0,0,0) can't leak into the UI.
        ResetCollected();
    }

    /// <summary>
    /// Adds a digit (0-9) in collection order.
    /// Returns true if it was accepted; false if already complete or invalid.
    /// </summary>
    public bool AddDigit(int digit)
    {
        if (digit < 0 || digit > 9)
        {
            Debug.LogWarning($"[Code] Invalid digit '{digit}'. Must be 0-9.");
            return false;
        }

        if (HasAllPapers)
            return false;

        if (enforceSpecificDigits && !IsDigitAllowed(digit))
        {
            Debug.LogWarning($"[Code] Digit '{digit}' is not part of the required digit set.");
            return false;
        }

        collectedDigits.Add(digit);
        Debug.Log($"[Code] Collected digit {digit}. Progress: {CollectedCount}/{RequiredDigits}");

        if (HasAllPapers)
        {
            // Display digits are shuffled to make the player think/solve.
            // The REAL door code remains fixed (CollectedCode).
            GenerateRandomizedDisplayDigits();
            Debug.Log($"[Code] All digits collected. Real door code is fixed: {CollectedCode}");
            Debug.Log($"[Code] Display digits (shuffled): {FormatDigits(randomizedDisplayDigits)}");
            OnAllPapersCollected?.Invoke();
            AllDigitsCollectedNotification?.Invoke();
        }

        return true;
    }

    /// <summary>Clears collected digits and resets the UI display to hidden slots.</summary>
    public void ResetCollected()
    {
        collectedDigits.Clear();

        // Force overwrite any serialized content.
        randomizedDisplayDigits.Clear();
        for (int i = 0; i < RequiredDigits; i++)
            randomizedDisplayDigits.Add(Hidden);

        // Reset message state.
        _showingMessage = false;
        _messageFired = false;
        _messageStartTime = 0f;
    }

    private bool IsDigitAllowed(int digit)
    {
        if (requiredDigitSet == null || requiredDigitSet.Length == 0)
            return true;

        for (int i = 0; i < requiredDigitSet.Length; i++)
        {
            if (requiredDigitSet[i] == digit)
                return true;
        }
        return false;
    }

    private void GenerateRandomizedDisplayDigits()
    {
        randomizedDisplayDigits.Clear();

        // Start from the fixed digit set and shuffle them for display.
        // This ensures the player always sees the digits 3,2,5,1 (shuffled) each run.
        if (requiredDigitSet == null || requiredDigitSet.Length < 4)
        {
            randomizedDisplayDigits.Add(3);
            randomizedDisplayDigits.Add(2);
            randomizedDisplayDigits.Add(5);
            randomizedDisplayDigits.Add(1);
        }
        else
        {
            for (int i = 0; i < RequiredDigits; i++)
                randomizedDisplayDigits.Add(requiredDigitSet[i]);
        }

        ShuffleInPlace(randomizedDisplayDigits);

        // Avoid accidentally showing the digits in the same order as the real code.
        int attempts = 0;
        while (attempts < 8 && IsSameOrderAsReal())
        {
            ShuffleInPlace(randomizedDisplayDigits);
            attempts++;
        }
    }

    private static void ShuffleInPlace(List<int> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }

    private bool IsSameOrderAsReal()
    {
        if (randomizedDisplayDigits.Count < RequiredDigits)
            return false;

        // Compare to the FIXED real door code digits.
        // If requiredDigitSet is missing, fallback to 3,2,5,1.
        int a0 = (requiredDigitSet != null && requiredDigitSet.Length > 0) ? requiredDigitSet[0] : 3;
        int a1 = (requiredDigitSet != null && requiredDigitSet.Length > 1) ? requiredDigitSet[1] : 2;
        int a2 = (requiredDigitSet != null && requiredDigitSet.Length > 2) ? requiredDigitSet[2] : 5;
        int a3 = (requiredDigitSet != null && requiredDigitSet.Length > 3) ? requiredDigitSet[3] : 1;

        return randomizedDisplayDigits[0] == a0
            && randomizedDisplayDigits[1] == a1
            && randomizedDisplayDigits[2] == a2
            && randomizedDisplayDigits[3] == a3;
    }

    private static string FormatDigits(List<int> digits)
    {
        if (digits == null || digits.Count < RequiredDigits)
            return "(none)";
        return $"{digits[0]} {digits[1]} {digits[2]} {digits[3]}";
    }

    // =========================
    // Horror UI (OnGUI)
    // =========================

    [Header("Horror UI - Code Display")]
    [Tooltip("Draw a simple horror-themed code UI on screen (top-left).")]
    [SerializeField] private bool showCodeUI = true;

    [Tooltip("If true: once complete, show ONLY shuffled digits. If false: still show progress line.")]
    [SerializeField] private bool showOnlyShuffledDigitsWhenComplete = true;

    [Tooltip("Optional icon shown on the code counter (e.g., keypad icon).")]
    [SerializeField] private Texture2D counterIcon;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 counterIconSize = new Vector2(26f, 26f);

    [Tooltip("Space between icon and text.")]
    [SerializeField] private float counterIconSpacing = 10f;

    [SerializeField] private Vector2 uiOffset = new Vector2(20f, 60f);
    [SerializeField] private Vector2 uiPadding = new Vector2(14f, 10f);
    [SerializeField] private float uiFontSize = 22f;

    [SerializeField] private Color uiTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color uiCompleteTextColor = new Color(1f, 0.25f, 0.25f, 1f);
    [SerializeField] private Color uiBackdropColor = new Color(0f, 0f, 0f, 0.70f);

    private static Texture2D _onePx;

    [Header("Horror UI - 4/4 Notification")]
    [Tooltip("Show a horror-style message when all 4 digits are collected.")]
    [SerializeField] private bool showFindExitMessage = true;

    [SerializeField] private string findExitText = "Find the exit and enter the code to escape";
    [SerializeField] private float fadeInSeconds = 0.6f;
    [SerializeField] private float holdSeconds = 2.0f;
    [SerializeField] private float fadeOutSeconds = 0.8f;

    [Tooltip("Bigger value = more intense flicker. Set to 0 to disable.")]
    [Range(0f, 1f)]
    [SerializeField] private float flickerIntensity = 0.15f;

    [SerializeField] private Color messageTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color messageBackdropColor = new Color(0f, 0f, 0f, 0.75f);

    private bool _showingMessage;
    private float _messageStartTime;
    private bool _messageFired;

    private void OnGUI()
    {
        EnsureOnePx();

        if (showCodeUI)
            DrawCodeUI();

        if (_showingMessage)
            DrawFindExitMessage();
    }

    private void DrawCodeUI()
    {
        bool complete = HasAllPapers;

        // Start notification when completed.
        if (complete && showFindExitMessage && !_messageFired)
        {
            _messageFired = true;
            _showingMessage = true;
            _messageStartTime = Time.unscaledTime;
        }

        string displayDigits = complete ? FormatShuffledDigitsForUI() : "_   _   _   _";

        string text;
        if (complete && showOnlyShuffledDigitsWhenComplete)
            text = displayDigits;
        else
            text = $"{CollectedCount} / {RequiredDigits}   {displayDigits}";

        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = Mathf.RoundToInt(uiFontSize),
            fontStyle = FontStyle.Bold
        };

        ApplyStyleColor(style, complete ? uiCompleteTextColor : uiTextColor);

        float iconW = (counterIcon != null) ? counterIconSize.x : 0f;
        float iconH = (counterIcon != null) ? counterIconSize.y : 0f;
        float spacing = (counterIcon != null) ? counterIconSpacing : 0f;

        Vector2 textSize = style.CalcSize(new GUIContent(text));
        float contentW = iconW + spacing + textSize.x;
        float contentH = Mathf.Max(iconH, textSize.y);

        Rect rect = new Rect(uiOffset.x, uiOffset.y,
            contentW + uiPadding.x * 2f,
            contentH + uiPadding.y * 2f);

        Color prev = GUI.color;
        GUI.color = uiBackdropColor;
        GUI.DrawTexture(rect, _onePx);
        GUI.color = prev;

        float x = rect.x + uiPadding.x;
        float y = rect.y + uiPadding.y;

        if (counterIcon != null)
        {
            Rect iconRect = new Rect(x, y + (contentH - iconH) * 0.5f, iconW, iconH);
            GUI.DrawTexture(iconRect, counterIcon);
            x += iconW + spacing;
        }

        Rect textRect = new Rect(x, y + (contentH - textSize.y) * 0.5f,
            rect.xMax - uiPadding.x - x,
            textSize.y);

        GUI.Label(textRect, text, style);
    }

    private string FormatShuffledDigitsForUI()
    {
        // At completion randomizedDisplayDigits should contain real digits in shuffled order.
        // If not ready, show placeholders.
        if (randomizedDisplayDigits == null || randomizedDisplayDigits.Count < RequiredDigits)
            return "_   _   _   _";

        string D(int idx) => randomizedDisplayDigits[idx] == Hidden ? "_" : randomizedDisplayDigits[idx].ToString();
        return $"{D(0)}   {D(1)}   {D(2)}   {D(3)}";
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
            fontSize = Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.06f, 22f, 52f)),
            fontStyle = FontStyle.Bold
        };

        Color msg = new Color(messageTextColor.r, messageTextColor.g, messageTextColor.b, a);
        ApplyStyleColor(style, msg);

        // Shadow
        var shadowStyle = new GUIStyle(style);
        ApplyStyleColor(shadowStyle, new Color(0f, 0f, 0f, a * 0.85f));

        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), findExitText, shadowStyle);
        GUI.Label(r, findExitText, style);

        GUI.color = prev;
    }

    private static void ApplyStyleColor(GUIStyle style, Color c)
    {
        style.normal.textColor = c;
        style.hover.textColor = c;
        style.active.textColor = c;
        style.focused.textColor = c;
        style.onNormal.textColor = c;
        style.onHover.textColor = c;
        style.onActive.textColor = c;
        style.onFocused.textColor = c;
    }

    private void OnValidate()
    {
        // Keep requiredDigitSet valid if enforcing.
        if (requiredDigitSet == null || requiredDigitSet.Length != 4)
            requiredDigitSet = new[] { 3, 2, 5, 1 };

        for (int i = 0; i < requiredDigitSet.Length; i++)
            requiredDigitSet[i] = Mathf.Clamp(requiredDigitSet[i], 0, 9);
    }
}
