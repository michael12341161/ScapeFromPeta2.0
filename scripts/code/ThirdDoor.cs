using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Handles the "third door" code input check.
/// Conditions:
/// - Player must collect all 4 digit papers to form the code.
/// - Player enters a 4-digit code via UI InputField.
/// Result:
/// - Correct: opens door + loads next scene.
/// - Incorrect: shows "Wrong Code" and does not open.
/// 
/// Uses UI events (onEndEdit) instead of polling in Update().
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ThirdDoor : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Reference to the Code state-holder in the scene.")]
    [SerializeField] private Code codeState;

    [Tooltip("UI InputField where the player enters the 4-digit code.")]
    [SerializeField] private InputField codeInputField;

    [Tooltip("UI Text used to display status messages (e.g., Wrong Code / Need all papers).")]
    [SerializeField] private Text statusText;

    [Header("Randomized Code Display UI")]
    [Tooltip("UI Text that shows the randomized digits after all 4 papers are collected (horror-style display).")]
    [SerializeField] private Text randomizedDigitsText;

    [Tooltip("Optional CanvasGroup for fading the randomized digits in. If not assigned, text will appear instantly.")]
    [SerializeField] private CanvasGroup randomizedDigitsCanvasGroup;

    [Tooltip("Fade in duration (seconds) for the randomized digits.")]
    [SerializeField] private float randomizedDigitsFadeSeconds = 0.8f;

    [Header("Door Behavior")]
    [Tooltip("Optional door object to disable when opened (e.g., collider/visual). If empty, this GameObject will be used.")]
    [SerializeField] private GameObject doorToDisable;

    [Tooltip("Delay before loading the next scene after successful code entry.")]
    [SerializeField] private float loadDelaySeconds = 0.2f;

    [Header("Scene Loading")]
    [Tooltip("If enabled, scene will load by name. Otherwise it loads by build index offset.")]
    [SerializeField] private bool loadBySceneName = false;

    [Tooltip("Scene name to load if 'Load By Scene Name' is enabled.")]
    [SerializeField] private string nextSceneName = "";

    [Tooltip("Build index offset to load if 'Load By Scene Name' is disabled. 1 means next scene.")]
    [SerializeField] private int buildIndexOffset = 1;

    private bool _isOpened;
    private bool _playerInRange;

    [Header("Horror UI - Wrong Code Notification")]
    [Tooltip("Show a horror-style notification overlay when the player enters a wrong code.")]
    [SerializeField] private bool showWrongCodeOverlay = true;

    [SerializeField] private string wrongCodeText = "Wrong Code";
    [SerializeField] private float wrongFadeInSeconds = 0.15f;
    [SerializeField] private float wrongHoldSeconds = 0.55f;
    [SerializeField] private float wrongFadeOutSeconds = 0.35f;

    [Range(0f, 1f)]
    [SerializeField] private float wrongFlickerIntensity = 0.25f;

    [SerializeField] private Color wrongTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color wrongBackdropColor = new Color(0f, 0f, 0f, 0.55f);

    // Overlay state
    private bool _showWrongOverlay;
    private float _wrongStartTime;

    // 1x1 texture for IMGUI backdrops
    private static Texture2D _onePx;

    private void Reset()
    {
        var col = GetComponent<Collider2D>();
        col.isTrigger = true;
    }

    private void Awake()
    {
        if (doorToDisable == null)
            doorToDisable = gameObject;

        // Subscribe to the code completion event (no Update polling).
        if (codeState != null)
            codeState.OnAllPapersCollected += HandleAllPapersCollected;

        // Event-driven input: no Update polling.
        // IMPORTANT: We only validate when the player explicitly submits the field.
        // Some UI setups may trigger onEndEdit when the field gains/loses focus; to avoid
        // accidental door opening, we ignore empty submits.
        if (codeInputField != null)
        {
            codeInputField.onEndEdit.RemoveListener(OnCodeSubmitted);
            codeInputField.onEndEdit.AddListener(OnCodeSubmitted);

            // Make sure we start clean.
            codeInputField.text = string.Empty;
        }

        // Hide UI at startup; it will only show when the player is in front of the door.
        SetDoorUIVisible(false);

    }

    private void OnDestroy()
    {
        if (codeInputField != null)
            codeInputField.onEndEdit.RemoveListener(OnCodeSubmitted);

        if (codeState != null)
            codeState.OnAllPapersCollected -= HandleAllPapersCollected;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Player"))
            return;

        _playerInRange = true;
        ClearStatus();
        SetDoorUIVisible(true);

        // Do NOT auto-focus the input.
        // Player must click the InputField before typing (prevents automatic input capture).

        // Only show randomized digits if player has all papers.
        if (codeState != null && codeState.HasAllPapers)
            ShowRandomizedDigitsUI();
    }

    private void OnCodeSubmitted(string rawInput)
    {
        // Never allow interaction / scene load while paused.
        if (PauseMenu.IsPaused)
            return;

        // Guard: only allow submission while player is in front of the door.
        if (_isOpened || !_playerInRange)
            return;

        if (string.IsNullOrWhiteSpace(rawInput))
            return;

        if (codeState == null)
        {
            SetStatus("Missing Code reference");
            return;
        }

        if (!codeState.HasAllPapers)
        {
            SetStatus("Collect all 4 papers");
            return;
        }

        // Only validate when the player has entered exactly 4 digits.
        // This prevents early "Wrong Code" when the player has typed fewer digits.
        string entered = ExtractExactly4Digits(rawInput);
        if (entered.Length < 4)
        {
            SetStatus("Enter 4 digits");
            return;
        }

        // Ensure we only compare 4 digits.
        if (entered.Length > 4)
            entered = entered.Substring(0, 4);

        // Compare entered code with the REAL door code (fixed 3251).
        // Randomized digits are only a hint display.
        if (entered == codeState.CollectedCode)
        {
            OpenDoorAndLoad();
        }
        else
        {
            SetStatus("Wrong Code");

            if (showWrongCodeOverlay)
                TriggerWrongCodeOverlay();

            // Clear the input so it doesn't accidentally resubmit the same value.
            if (codeInputField != null)
                codeInputField.text = string.Empty;
        }
    }

    private void OpenDoorAndLoad()
    {
        _isOpened = true;
        ClearStatus();

        // "Open" the door: simplest approach is disabling the door object.
        if (doorToDisable != null)
            doorToDisable.SetActive(false);

        // Load next scene (small delay allows audio/animation hooks if needed).
        if (loadDelaySeconds <= 0f)
            LoadNextScene();
        else
            Invoke(nameof(LoadNextScene), loadDelaySeconds);
    }

    private void LoadNextScene()
    {
        if (loadBySceneName)
        {
            if (string.IsNullOrEmpty(nextSceneName))
            {
                Debug.LogWarning("[ThirdDoor] 'Load By Scene Name' enabled but no scene name provided.");
                return;
            }

            SceneManager.LoadScene(nextSceneName);
            return;
        }

        int currentIndex = SceneManager.GetActiveScene().buildIndex;
        SceneManager.LoadScene(currentIndex + buildIndexOffset);
    }

    private void SetStatus(string msg)
    {
        if (statusText != null)
            statusText.text = msg;
    }

    private void ClearStatus()
    {
        if (statusText != null)
            statusText.text = string.Empty;
    }

    private void HandleAllPapersCollected()
    {
        // Only show the randomized digits if the player is currently at the door.
        if (_playerInRange)
            ShowRandomizedDigitsUI();
    }

    private void ShowRandomizedDigitsUI()
    {
        if (randomizedDigitsText == null || codeState == null || !codeState.HasAllPapers)
            return;

        // Horror-style minimal display (spaced digits).
        var d = codeState.RandomizedDisplayDigits;
        if (d == null || d.Count < 4)
            return;

        randomizedDigitsText.text = $"{d[0]}   {d[1]}   {d[2]}   {d[3]}";

        if (randomizedDigitsCanvasGroup != null)
        {
            randomizedDigitsCanvasGroup.gameObject.SetActive(true);
            randomizedDigitsCanvasGroup.alpha = 0f;
            CancelInvoke(nameof(FadeInRandomizedDigitsTick));
            InvokeRepeating(nameof(FadeInRandomizedDigitsTick), 0f, 0.02f);
        }
        else
        {
            randomizedDigitsText.gameObject.SetActive(true);
        }
    }

    private void HideRandomizedDigitsUI()
    {
        if (randomizedDigitsCanvasGroup != null)
        {
            randomizedDigitsCanvasGroup.alpha = 0f;
            randomizedDigitsCanvasGroup.gameObject.SetActive(false);
        }

        if (randomizedDigitsText != null)
            randomizedDigitsText.gameObject.SetActive(false);
    }

    private void SetDoorUIVisible(bool visible)
    {
        // Input
        if (codeInputField != null)
            codeInputField.gameObject.SetActive(visible);

        // Status text
        if (statusText != null)
            statusText.gameObject.SetActive(visible);

        // Randomized digits (only if complete)
        if (!visible)
        {
            HideRandomizedDigitsUI();
        }
        else
        {
            if (codeState != null && codeState.HasAllPapers)
                ShowRandomizedDigitsUI();
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag("Player"))
            return;

        _playerInRange = false;
        ClearStatus();
        SetDoorUIVisible(false);

        // Prevent accidental submits after leaving the door.
        if (codeInputField != null)
            codeInputField.text = string.Empty;
    }

    private float _fadeElapsed;
    private void FadeInRandomizedDigitsTick()
    {
        if (randomizedDigitsCanvasGroup == null)
        {
            CancelInvoke(nameof(FadeInRandomizedDigitsTick));
            return;
        }

        _fadeElapsed += 0.02f;
        float t = (randomizedDigitsFadeSeconds <= 0f) ? 1f : Mathf.Clamp01(_fadeElapsed / randomizedDigitsFadeSeconds);
        randomizedDigitsCanvasGroup.alpha = t;

        if (t >= 1f)
        {
            CancelInvoke(nameof(FadeInRandomizedDigitsTick));
            _fadeElapsed = 0f;
        }
    }

    /// <summary>
    /// Extracts up to 4 digits from the input, ignoring non-digit characters.
    /// Returns a string of length 0..4.
    /// </summary>
    private void TriggerWrongCodeOverlay()
    {
        _showWrongOverlay = true;
        _wrongStartTime = Time.unscaledTime;
    }

    private void OnGUI()
    {
        if (!_showWrongOverlay)
            return;

        EnsureOnePx();
        DrawWrongCodeOverlay();
    }

    private void DrawWrongCodeOverlay()
    {
        float t = Time.unscaledTime - _wrongStartTime;
        float total = Mathf.Max(0.01f, wrongFadeInSeconds + wrongHoldSeconds + wrongFadeOutSeconds);

        float a;
        if (t < wrongFadeInSeconds)
            a = Mathf.InverseLerp(0f, Mathf.Max(0.01f, wrongFadeInSeconds), t);
        else if (t < wrongFadeInSeconds + wrongHoldSeconds)
            a = 1f;
        else
            a = 1f - Mathf.InverseLerp(wrongFadeInSeconds + wrongHoldSeconds, total, t);

        if (t >= total)
        {
            _showWrongOverlay = false;
            return;
        }

        if (wrongFlickerIntensity > 0f)
        {
            float flicker = 1f - (Mathf.PerlinNoise(Time.unscaledTime * 15.3f, 0.321f) * wrongFlickerIntensity);
            a *= Mathf.Clamp01(flicker);
        }

        // Backdrop
        Color prev = GUI.color;
        GUI.color = new Color(wrongBackdropColor.r, wrongBackdropColor.g, wrongBackdropColor.b, wrongBackdropColor.a * a);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _onePx);
        GUI.color = prev;

        // Text
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.08f, 26f, 64f)),
            fontStyle = FontStyle.Bold
        };

        Color msg = new Color(wrongTextColor.r, wrongTextColor.g, wrongTextColor.b, a);
        ApplyStyleColor(style, msg);

        // Shadow
        var shadowStyle = new GUIStyle(style);
        ApplyStyleColor(shadowStyle, new Color(0f, 0f, 0f, a * 0.85f));

        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), wrongCodeText, shadowStyle);
        GUI.Label(r, wrongCodeText, style);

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
        style.normal.textColor = c;
        style.hover.textColor = c;
        style.active.textColor = c;
        style.focused.textColor = c;
        style.onNormal.textColor = c;
        style.onHover.textColor = c;
        style.onActive.textColor = c;
        style.onFocused.textColor = c;
    }

    private static string ExtractExactly4Digits(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        System.Text.StringBuilder sb = new System.Text.StringBuilder(4);
        foreach (char c in value)
        {
            if (char.IsDigit(c))
                sb.Append(c);

            if (sb.Length == 4)
                break;
        }

        return sb.ToString();
    }

}
