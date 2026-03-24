using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Generator interaction logic:
/// - Requires exactly 2 fuels.
/// - Player inserts fuel one-by-one by pressing E near the generator.
/// - After 2 fuels inserted, prompts the player to press E again to turn on electricity.
///
/// Notes:
/// - Avoids heavy Update usage by only polling input while the player is inside the trigger.
/// - Uses simple GameObject-based UI prompts to stay compatible with Unity 2019.
/// </summary>
public class Generator : MonoBehaviour
{
    public const int RequiredFuel = 2;

    [Header("Player Detection")]
    [SerializeField] private string playerTag = "Player";

    [Header("Interaction")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("UI Prompts (optional)")]
    [Tooltip("Shown while player is near generator and can insert fuel (or indicates need fuel).")]
    [SerializeField] private GameObject insertFuelPrompt;

    [Tooltip("Shown after 2 fuels are inserted: 'Press E to turn on electricity'.")]
    [SerializeField] private GameObject turnOnPrompt;

    [Header("Styled Built-in Prompt (image-like)")]
    [Tooltip("If enabled, draw a Paper-like styled prompt using OnGUI instead of using UI GameObjects.")]
    [SerializeField] private bool useStyledBuiltInPrompt = false;

    [SerializeField] private Vector2 panelSize = new Vector2(320, 90);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(54, 54);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);

    [SerializeField] private string headerText = "Generator";
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);
    [SerializeField] private float textYOffset = 0f;

    [Header("World Anchoring")]
    [SerializeField] private bool anchorToWorld = true;
    [SerializeField] private Transform anchorTransform;
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    [Header("Audio (optional)")]
    [Tooltip("Optional: drag an AudioSource here. If left empty, a clip below can auto-create one at runtime.")]
    [SerializeField] private AudioSource generatorAudio;

    [Tooltip("Optional: drag an AudioClip here if you don't want to add an AudioSource manually.")]
    [SerializeField] private AudioClip generatorClip;

    [Header("SFX (optional)")]
    [Tooltip("Played when inserting a fuel.")]
    [SerializeField] private AudioClip insertFuelSfx;

    [SerializeField, Range(0f, 1f)] private float insertFuelSfxVolume = 1f;

    [Tooltip("Played when the generator is turned ON.")]
    [SerializeField] private AudioClip turnOnSfx;

    [SerializeField, Range(0f, 1f)] private float turnOnSfxVolume = 1f;

    [Tooltip("Used only if an AudioSource is auto-created at runtime.")]
    [Range(0f, 1f)]
    [SerializeField] private float generatorVolume = 1f;

    [Tooltip("Used only if an AudioSource is auto-created at runtime.")]
    [SerializeField] private bool generatorLoop = true;
    [Header("Animation (optional)")]
    [Tooltip("Animator to trigger when the generator is turned ON.")]
    [SerializeField] private Animator generatorAnimator;

    [Tooltip("Optional: set this bool parameter to true when generator is ON. Leave empty to skip.")]
    [SerializeField] private string poweredBoolName = "";

    [Header("Powered Objects (optional)")]
    [Tooltip("Objects to enable when the generator is powered ON (e.g., lights).")]
    [SerializeField] private GameObject[] objectsToEnableOnPower;

    [Header("Disable On Power (optional)")]
    [Tooltip("Optional: disable the DarkVision component when the generator is turned ON (turns off darkness/flashlight overlay system).")]
    [SerializeField] private bool disableDarkVisionOnPower = false;

    [Header("Notification (Paper-style, optional)")]
    [Tooltip("Show a paper-like full-screen notification when the player reaches 2 fuels.")]
    [SerializeField] private bool showStartGeneratorMessage = true;

    [SerializeField] private string startGeneratorText = "start the generator to restore power.";

    [Tooltip("Show a paper-like full-screen notification when 1 fuel is inserted.")]
    [SerializeField] private bool showNeedMoreFuelMessage = true;

    [SerializeField] private string needMoreFuelText = "You need 1 more to turn on the generator.";

    [Tooltip("Show a paper-like full-screen notification when the generator is turned ON.")]
    [SerializeField] private bool showFindElevatorMessage = true;

    [SerializeField] private string findElevatorText = "Find the elevator to exit.";

    [Header("Notification Timing")]
    [SerializeField] private float fadeInSeconds = 0.6f;
    [SerializeField] private float holdSeconds = 2.0f;
    [SerializeField] private float fadeOutSeconds = 0.8f;

    [Tooltip("Bigger value = more intense flicker. Set to 0 to disable.")]
    [Range(0f, 1f)]
    [SerializeField] private float flickerIntensity = 0.15f;

    [SerializeField] private Color messageTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color messageBackdropColor = new Color(0f, 0f, 0f, 0.75f);

    [Header("Remaining Count (optional)")]
    [Tooltip("Optional UI Text that shows how many fuels remain to power the generator.")]
    [SerializeField] private Text remainingCountText;

    [Tooltip("Format for remaining count text. Use {0} for the remaining number.")]
    [SerializeField] private string remainingCountFormat = "{0}";

    public static bool IsPoweredOn { get; private set; }
    public static int InsertedFuelGlobal { get; private set; }
    public static int RemainingFuelToPower => Mathf.Max(0, RequiredFuel - InsertedFuelGlobal);

    public int InsertedFuelCount { get; private set; }

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    private bool _playerInRange;
    private bool _createdAudioSource;
    private DarkVision _disabledDarkVision;
    private bool _didDisableDarkVision;

    private void Awake()
    {
        // Ensure prompts start hidden.
        SetPromptActive(insertFuelPrompt, false);
        SetPromptActive(turnOnPrompt, false);

        // Optional: if any powered objects were left enabled in editor, keep as-is.
        // We only turn them ON when the generator is activated.

        EnsureAudioSource();
        InsertedFuelGlobal = InsertedFuelCount;
        UpdateRemainingCountUI();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;

        _playerInRange = true;
        RefreshPrompts();

        // If generator is already powered, resume audio when player comes back in range.
        if (IsPoweredOn)
            SetGeneratorAudioActive(true);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;

        _playerInRange = false;
        SetPromptActive(insertFuelPrompt, false);
        SetPromptActive(turnOnPrompt, false);

        // Stop audio when player leaves range (teleporting out counts).
        if (IsPoweredOn)
            SetGeneratorAudioActive(false);
    }

    private void Update()
    {
        // Disable interaction while the game is paused.
        if (InputLock.IsLocked) return;

        // Poll input ONLY while player is near the generator.
        if (!_playerInRange) return;
        if (!Input.GetKeyDown(interactKey)) return;

        // If already powered, ignore additional interaction.
        if (IsPoweredOn)
        {
            RefreshPrompts();
            return;
        }

        // If fully fueled, pressing E turns it on.
        if (InsertedFuelCount >= RequiredFuel)
        {
            TurnOnGenerator();
            RefreshPrompts();
            return;
        }

        // Otherwise, attempt to insert 1 fuel.
        TryInsertFuel();
        RefreshPrompts();
    }

    private void LateUpdate()
    {
        // Lightweight check to show a one-shot message when player has collected 2 fuels.
        // LateUpdate avoids interfering with other scripts that may also collect fuel in Update/FixedUpdate.
        if (_startGeneratorMessageFired) return;
        if (!showStartGeneratorMessage) return;

        if (CollectFuel.FuelCollected >= RequiredFuel)
        {
            _startGeneratorMessageFired = true;
            StartMessage(startGeneratorText);
        }
    }

    private void TryInsertFuel()
    {
        // Do not allow inserting more than 2.
        if (InsertedFuelCount >= RequiredFuel) return;

        // Do not allow inserting if player has none.
        if (!CollectFuel.TryConsume(1))
        {
            // Player has no fuel; keep prompts as-is.
            return;
        }

        InsertedFuelCount++;
        InsertedFuelGlobal = InsertedFuelCount;

        UpdateRemainingCountUI();

        if (showNeedMoreFuelMessage && !_needMoreFuelMessageFired && InsertedFuelCount == RequiredFuel - 1)
        {
            _needMoreFuelMessageFired = true;
            StartMessage(needMoreFuelText);
        }

        // SFX for fuel insert.
        EnsureAudioSource();
        if (generatorAudio != null && insertFuelSfx != null)
            generatorAudio.PlayOneShot(insertFuelSfx, insertFuelSfxVolume);
    }

    private void TurnOnGenerator()
    {
        // Safety: only allow turning on if it has exactly 2 fuels inserted.
        if (InsertedFuelCount < RequiredFuel) return;

        IsPoweredOn = true;

        // Enable electricity-dependent objects.
        if (objectsToEnableOnPower != null)
        {
            for (int i = 0; i < objectsToEnableOnPower.Length; i++)
            {
                if (objectsToEnableOnPower[i] != null)
                    objectsToEnableOnPower[i].SetActive(true);
            }
        }

        // Trigger animation (optional).
        if (generatorAnimator != null)
        {
            if (!string.IsNullOrWhiteSpace(poweredBoolName))
                generatorAnimator.SetBool(poweredBoolName, true);

            // Trigger-based animation removed per request.
        }

        // SFX for turning on.
        EnsureAudioSource();
        if (generatorAudio != null && turnOnSfx != null)
            generatorAudio.PlayOneShot(turnOnSfx, turnOnSfxVolume);

        // Play loop sound (optional).
        if (_playerInRange)
            SetGeneratorAudioActive(true);

        // Disable dark vision system once electricity is ON (requested behavior).
        if (disableDarkVisionOnPower)
        {
            // FindObjectOfType is called only once at activation time (not per-frame), so it's safe.
            var darkVision = FindObjectOfType<DarkVision>();
            if (darkVision != null)
            {
                // Ensure overlay is cleared before disabling.
                darkVision.DisableDarkness();
                darkVision.enabled = false;
                _disabledDarkVision = darkVision;
                _didDisableDarkVision = true;
            }
        }

        // Paper-style notification once generator is ON.
        if (showFindElevatorMessage)
            StartFindElevatorMessage();
    }

    // ----------------------
    // Paper-style notification (IMGUI)
    // ----------------------

    // 1x1 texture used for backdrops (tinted with GUI.color)
    private static Texture2D _onePx;

    private bool _showingMessage;
    private float _messageStartTime;
    private string _currentMessageText;

    private bool _startGeneratorMessageFired;
    private bool _needMoreFuelMessageFired;

    private void StartFindElevatorMessage()
    {
        StartMessage(findElevatorText);
    }

    private void StartMessage(string message)
    {
        _currentMessageText = message;
        _showingMessage = true;
        _messageStartTime = Time.unscaledTime;
    }

    private void OnGUI()
    {
        // 1) Full-screen paper-style notifications
        if (_showingMessage)
        {
            EnsureOnePx();
            DrawFindElevatorMessage();
        }

        // 2) Small styled interaction prompt (Paper-like)
        DrawInteractionPromptGUI();
    }

    private void DrawInteractionPromptGUI()
    {
        if (!useStyledBuiltInPrompt) return;
        if (!_playerInRange) return;
        if (IsPoweredOn) return;

        string actionText = InsertedFuelCount >= RequiredFuel
            ? "Press E to turn on electricity"
            : (CollectFuel.FuelCollected > 0 ? "Press E to insert fuel" : "Need fuel");

        Vector2 center;
        if (anchorToWorld)
        {
            Camera cam = Camera.main != null ? Camera.main : Camera.current;
            if (cam == null)
                return;

            Transform t = anchorTransform != null ? anchorTransform : transform;
            Vector3 worldPos = t.position + worldOffset;
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f)
                return;

            center = new Vector2(sp.x, Screen.height - sp.y) + promptScreenOffset;
        }
        else
        {
            center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) + promptScreenOffset;
        }

        DrawStyledPrompt(center, actionText);
    }

    private void DrawFindElevatorMessage()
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
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), _currentMessageText, shadowStyle);
        GUI.Label(r, _currentMessageText, style);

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

    private void RefreshPrompts()
    {
        if (!_playerInRange)
        {
            SetPromptActive(insertFuelPrompt, false);
            SetPromptActive(turnOnPrompt, false);
            return;
        }

        if (IsPoweredOn)
        {
            SetPromptActive(insertFuelPrompt, false);
            SetPromptActive(turnOnPrompt, false);
            return;
        }

        // If fueled, show 'turn on electricity'. Otherwise show 'insert fuel'.
        bool canTurnOn = InsertedFuelCount >= RequiredFuel;
        SetPromptActive(turnOnPrompt, canTurnOn);
        SetPromptActive(insertFuelPrompt, !canTurnOn);

        if (!canTurnOn && InsertedFuelCount == RequiredFuel - 1)
            SetPromptText(insertFuelPrompt, needMoreFuelText);
    }

    private void UpdateRemainingCountUI()
    {
        if (remainingCountText == null) return;
        int remaining = Mathf.Max(0, RequiredFuel - InsertedFuelCount);
        remainingCountText.text = string.Format(remainingCountFormat, remaining);
    }

    
    private void DrawStyledPrompt(Vector2 center, string action)
    {
        EnsureTextures();

        Rect panelRect = new Rect(center.x - panelSize.x * 0.5f, center.y - panelSize.y * 0.5f, panelSize.x, panelSize.y);

        Color prev = GUI.color;
        GUI.color = panelColor;
        GUI.DrawTexture(panelRect, _panelTex);
        GUI.color = prev;

        float padding = 12f;
        float spacing = 12f;

        Rect keyRect = new Rect(panelRect.x + padding,
                                panelRect.y + (panelRect.height - keycapSize.y) * 0.5f,
                                keycapSize.x, keycapSize.y);
        GUI.color = keycapColor;
        GUI.DrawTexture(keyRect, _keycapTex);
        GUI.color = prev;

        var keyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(keycapSize.y * 0.5f),
            fontStyle = FontStyle.Bold
        };
        ApplyGuiStyleColor(keyStyle, Color.black);
        GUI.Label(keyRect, "E", keyStyle);

        float textX = keyRect.xMax + spacing;
        float textW = panelRect.xMax - padding - textX;
        float lineH = panelRect.height * 0.42f;

        var headerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.LowerLeft,
            fontSize = Mathf.RoundToInt(lineH * 0.55f)
        };
        ApplyGuiStyleColor(headerStyle, new Color(1f, 1f, 1f, 0.85f));

        var actionStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = Mathf.RoundToInt(lineH * 0.75f),
            fontStyle = FontStyle.Bold
        };
        ApplyGuiStyleColor(actionStyle, Color.white);

        GUI.Label(new Rect(textX, panelRect.y + 4 + textYOffset, textW, lineH), headerText, headerStyle);
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4 + textYOffset, textW, lineH), action, actionStyle);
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
    }

    private static Texture2D MakeRoundedRectTexture(int width, int height, float radius)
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

    private static Texture2D MakeCircleTexture(int width, int height)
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

    private static void ApplyGuiStyleColor(GUIStyle style, Color c)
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

    private void EnsureAudioSource()
    {
        if (generatorAudio == null)
            generatorAudio = GetComponent<AudioSource>();

        if (generatorAudio == null && generatorClip != null)
        {
            generatorAudio = gameObject.AddComponent<AudioSource>();
            _createdAudioSource = true;
        }

        if (generatorAudio == null)
            return;

        if (generatorClip != null && generatorAudio.clip == null)
            generatorAudio.clip = generatorClip;

        if (_createdAudioSource)
        {
            generatorAudio.playOnAwake = false;
            generatorAudio.volume = generatorVolume;
            generatorAudio.loop = generatorLoop;
        }
    }

    private void SetGeneratorAudioActive(bool active)
    {
        EnsureAudioSource();
        if (generatorAudio == null)
            return;

        if (active)
        {
            if (!generatorAudio.isPlaying)
                generatorAudio.Play();
        }
        else
        {
            if (generatorAudio.isPlaying)
                generatorAudio.Stop();
        }
    }

    private static void SetPromptActive(GameObject prompt, bool active)
    {
        if (prompt == null) return;
        if (prompt.activeSelf != active)
            prompt.SetActive(active);
    }

    private static void SetPromptText(GameObject prompt, string text)
    {
        if (prompt == null) return;

        var uiText = prompt.GetComponentInChildren<Text>();
        if (uiText != null)
        {
            uiText.text = text;
            return;
        }

        var meshText = prompt.GetComponentInChildren<TextMesh>();
        if (meshText != null)
            meshText.text = text;
    }

    private void OnDestroy()
    {
        // Reset power state when leaving the scene so other scenes keep DarkVision active.
        if (IsPoweredOn)
            IsPoweredOn = false;

        InsertedFuelGlobal = 0;

        // If this generator disabled DarkVision, restore it for subsequent scenes.
        if (_didDisableDarkVision && _disabledDarkVision != null)
        {
            _disabledDarkVision.enabled = true;
            _disabledDarkVision.EnableDarkness();
        }
    }
}
