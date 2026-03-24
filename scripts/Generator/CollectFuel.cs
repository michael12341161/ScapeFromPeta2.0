using UnityEngine;

/// <summary>
/// Collectible fuel pickup.
///
/// Attach this to a fuel GameObject that has a 2D trigger collider.
/// When the player enters the trigger, 1 fuel is added to the player's inventory
/// (tracked statically to avoid creating additional scripts/files), then the pickup
/// is destroyed.
/// </summary>
public class CollectFuel : MonoBehaviour
{
    /// <summary>
    /// Simple static inventory shared across scenes.
    /// Generator consumes from this pool.
    /// </summary>
    public static int FuelCollected { get; private set; }

    [Header("Fuel Settings")]
    [SerializeField] private int fuelValue = 1;
    [SerializeField] private int maxFuelToCarry = 2;

    [Header("Horror UI - Counter (like Paper)")]
    [Tooltip("Draw a small on-screen fuel counter (top-left), similar to the paper counter.")]
    [SerializeField] private bool showFuelCounterUI = true;

    // Prevent duplicate counter rendering if multiple CollectFuel instances exist in the scene.
    private static CollectFuel _uiInstance;

    private enum CounterMode
    {
        Auto,
        Inventory,
        GeneratorRemaining
    }

    [Tooltip("Choose what the counter displays.")]
    [SerializeField] private CounterMode counterMode = CounterMode.Auto;

    [SerializeField] private Vector2 counterOffset = new Vector2(20f, 60f);
    [SerializeField] private Vector2 counterPadding = new Vector2(14f, 10f);
    [SerializeField] private float counterFontSize = 22f;
    [Tooltip("Scale multiplier for the counter UI (icon + text + padding).")]
    [SerializeField, Min(0.1f)] private float counterScale = 1.35f;
    [SerializeField] private Color counterTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color counterBackdropColor = new Color(0f, 0f, 0f, 0.70f);

    [Tooltip("Optional icon shown on the counter (e.g., fuel sprite).")]
    [SerializeField] private Texture2D counterIcon;

    // Cache icon from the elected UI instance so it doesn't vanish if the pickup object is destroyed.
    private static Texture2D _cachedCounterIcon;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 counterIconSize = new Vector2(26f, 26f);

    [Tooltip("Space between icon and text.")]
    [SerializeField] private float counterIconSpacing = 10f;

    [Header("Player Detection")]
    [SerializeField] private string playerTag = "Player";

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play pickup SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when fuel is picked up.")]
    [SerializeField] private AudioClip pickupSfx;

    [SerializeField, Range(0f, 1f)] private float pickupSfxVolume = 1f;

    [Header("Styled Built-in Prompt (image-like)")]
    [Tooltip("Show a Paper-like styled prompt when the player is near the fuel.")]
    [SerializeField] private bool useStyledBuiltInPrompt = true;
    [SerializeField] private Vector2 panelSize = new Vector2(240, 80);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(48, 48);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);

    [Tooltip("Small header text above the action.")]
    [SerializeField] private string headerText = "Fuel";

    [Tooltip("Action text shown to the player.")]
    [SerializeField] private string actionText = "Pick up";

    [Tooltip("Shown instead of actionText when inventory is full.")]
    [SerializeField] private string fullText = "Inventory Full";

    [Tooltip("Screen-space offset from the center for the styled prompt panel.")]
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);

    [Tooltip("Vertical offset applied to the text within the prompt. Positive moves text downward.")]
    [SerializeField] private float textYOffset = 0f;

    [Header("World Anchoring")]
    [Tooltip("Render prompt anchored to a world transform (fuel) instead of screen center.")]
    [SerializeField] private bool anchorToWorld = true;

    [Tooltip("Optional anchor. If null, this object's transform is used.")]
    [SerializeField] private Transform anchorTransform;

    [Tooltip("World-space offset from the anchor, useful to move the prompt up/down near the floor.")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    // 1x1 texture used for counter backdrop (tinted with GUI.color)
    private static Texture2D _onePx;

    private bool _playerInRange;

    /// <summary>
    /// Reset fuel to 0 (useful for replays / gameover).
    /// </summary>
    public static void ResetFuel()
    {
        FuelCollected = 0;
    }

    /// <summary>
    /// Try to consume fuel from the inventory.
    /// Returns true if successful.
    /// </summary>
    public static bool TryConsume(int amount)
    {
        if (amount <= 0) return false;
        if (FuelCollected < amount) return false;

        FuelCollected -= amount;
        return true;
    }

    private void Reset()
    {
        // Ensure the collider is set up as a trigger.
        var col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Awake()
    {
        // Defensive: fuel must be triggers.
        var col = GetComponent<Collider2D>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Camera.main != null)
                audioSource = Camera.main.GetComponent<AudioSource>();
        }
    }

    private void OnEnable()
    {
        // Elect a single instance to render IMGUI counter. Other instances still update pickups/prompts.
        if (_uiInstance == null)
            _uiInstance = this;

        // Cache icon so UI keeps the image even if the original GameObject is collected/destroyed.
        if (_cachedCounterIcon == null && counterIcon != null)
            _cachedCounterIcon = counterIcon;
    }

    [Header("Interaction")]
    [Tooltip("Key used to pick up the fuel.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;
        _playerInRange = true;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;
        _playerInRange = false;
    }

    private void Update()
    {
        if (!_playerInRange) return;

        // If inventory is full, do not allow pickup.
        if (FuelCollected >= maxFuelToCarry) return;

        if (Input.GetKeyDown(interactKey))
            TryCollectAndDestroy();
    }

    private void TryCollectAndDestroy()
    {
        // Cap inventory so the player only needs (and can carry) 2 fuels.
        if (FuelCollected >= maxFuelToCarry)
            return;

        FuelCollected = Mathf.Min(maxFuelToCarry, FuelCollected + fuelValue);

        PlayPickupSfx();

        // Pickup consumed immediately (do not wait for audio to finish).
        Destroy(gameObject);
    }

    public void Interact()
    {
        if (FuelCollected >= maxFuelToCarry)
            return;

        TryCollectAndDestroy();
    }

    private void PlayPickupSfx()
    {
        if (pickupSfx == null)
            return;

        // If we have a shared AudioSource (not on this object), use it.
        if (audioSource != null && audioSource.gameObject != gameObject)
        {
            audioSource.PlayOneShot(pickupSfx, pickupSfxVolume);
            return;
        }

        // Otherwise, spawn a temporary 2D AudioSource so the clip plays after this object is destroyed.
        GameObject temp = new GameObject("FuelPickupSFX");
        temp.transform.position = Camera.main != null ? Camera.main.transform.position : transform.position;
        var tempSrc = temp.AddComponent<AudioSource>();
        tempSrc.clip = pickupSfx;
        tempSrc.volume = pickupSfxVolume;
        tempSrc.spatialBlend = 0f;
        tempSrc.Play();
        Destroy(temp, pickupSfx.length);
    }

    private void OnGUI()
    {
        // Fuel counter is static, but must be drawn by at least one enabled CollectFuel instance.
        if (showFuelCounterUI)
        {
            // If the elected UI instance got disabled/destroyed, allow another active instance to take over.
            if (_uiInstance == null || !_uiInstance.isActiveAndEnabled)
                _uiInstance = this;

            if (_uiInstance == this)
            {
                EnsureOnePx();
                DrawFuelCounter();
            }
        }

        if (!_playerInRange) return;
        if (!useStyledBuiltInPrompt) return;

        // If inventory is full, still show prompt but with "Inventory Full".
        string action = FuelCollected >= maxFuelToCarry ? fullText : actionText;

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

        DrawStyledPrompt(center, action);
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
        keyStyle.normal.textColor = Color.black;

        // Show the interact key inside the white circle.
        GUI.Label(keyRect, interactKey.ToString(), keyStyle);

        float textX = keyRect.xMax + spacing;
        float textW = panelRect.xMax - padding - textX;
        float lineH = panelRect.height * 0.42f;

        var headerStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.LowerLeft,
            fontSize = Mathf.RoundToInt(lineH * 0.55f)
        };
        ApplyStyleColor(headerStyle, new Color(1f, 1f, 1f, 0.85f));

        var actionStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperLeft,
            fontSize = Mathf.RoundToInt(lineH * 0.75f),
            fontStyle = FontStyle.Bold
        };
        ApplyStyleColor(actionStyle, Color.white);

        GUI.Label(new Rect(textX, panelRect.y + 4 + textYOffset, textW, lineH), headerText, headerStyle);
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4 + textYOffset, textW, lineH), action, actionStyle);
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

    private void DrawFuelCounter()
    {
        int current = FuelCollected;
        int total = maxFuelToCarry;

        bool useRemaining = counterMode == CounterMode.GeneratorRemaining ||
                            (counterMode == CounterMode.Auto && Generator.InsertedFuelGlobal > 0);

        if (useRemaining)
        {
            current = Generator.RemainingFuelToPower;
            total = Generator.RequiredFuel;
        }

        string text = $"{current} / {total}";

        float scale = Mathf.Max(0.1f, counterScale);
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = Mathf.RoundToInt(counterFontSize * scale),
            fontStyle = FontStyle.Bold
        };
        ApplyStyleColor(style, counterTextColor);

        // Measure then draw a dark backdrop.
        Texture2D icon = _cachedCounterIcon != null ? _cachedCounterIcon : counterIcon;
        float iconW = (icon != null) ? counterIconSize.x * scale : 0f;
        float iconH = (icon != null) ? counterIconSize.y * scale : 0f;
        float spacing = (icon != null) ? counterIconSpacing * scale : 0f;
        Vector2 padding = counterPadding * scale;

        Vector2 textSize = style.CalcSize(new GUIContent(text));
        float contentW = iconW + spacing + textSize.x;
        float contentH = Mathf.Max(iconH, textSize.y);

        Rect rect = new Rect(counterOffset.x, counterOffset.y,
            contentW + padding.x * 2f,
            contentH + padding.y * 2f);

        Color prev = GUI.color;
        GUI.color = counterBackdropColor;
        GUI.DrawTexture(rect, _onePx);
        GUI.color = prev;

        float x = rect.x + padding.x;
        float y = rect.y + padding.y;

        // Draw icon if provided
        if (icon != null)
        {
            Rect iconRect = new Rect(x, y + (contentH - iconH) * 0.5f, iconW, iconH);
            GUI.DrawTexture(iconRect, icon);
            x += iconW + spacing;
        }

        Rect textRect = new Rect(x, y + (contentH - textSize.y) * 0.5f,
            rect.xMax - padding.x - x,
            textSize.y);

        GUI.Label(textRect, text, style);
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
}
