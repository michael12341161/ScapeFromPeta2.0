using UnityEngine;

/// <summary>
/// Keycard system WITHOUT prefabs.
/// 
/// How to use:
/// - Place EXACTLY ONE keycard GameObject in the scene (the actual visible keycard).
/// - Place multiple empty transforms as spawn points.
/// - Add this script to the keycard GameObject itself.
/// - Assign spawnPoints in the inspector.
/// 
/// Behavior:
/// - At Start(), the keycard teleports to ONE random spawn point (randomized once).
/// - Player must press E while in trigger range to collect.
/// - On collect:
///   - Player is marked as having the keycard.
///   - A paper-style fullscreen notification can be shown.
///   - A counter UI can be shown (0/1 -> 1/1).
///   - The keycard is hidden immediately and destroyed after the notification finishes.
/// - Prevents double-collect.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CollectKeyCard : MonoBehaviour
{
    [Header("Random Spawn")]
    [SerializeField] private Transform[] spawnPoints;

    [Header("Interaction")]
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play pickup SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the keycard is collected.")]
    [SerializeField] private AudioClip pickupSfx;

    [SerializeField, Range(0f, 1f)] private float pickupSfxVolume = 1f;

    [Header("Styled Built-in Prompt (image-like)")]
    [SerializeField] private bool useStyledBuiltInPrompt = true;
    [SerializeField] private Vector2 panelSize = new Vector2(240, 80);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(48, 48);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    [SerializeField] private string headerText = "Keycard";
    [SerializeField] private string actionText = "Collect";
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);
    [SerializeField] private float textYOffset = 0f;

    [Header("World Anchoring")]
    [SerializeField] private bool anchorToWorld = true;
    [SerializeField] private Transform anchorTransform;
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    [Header("Horror UI - Counter (like Paper)")]
    [Tooltip("Draw a small on-screen keycard counter (top-left), similar to the paper/fuel counter.")]
    [SerializeField] private bool showKeycardCounterUI = true;

    [SerializeField] private Vector2 counterOffset = new Vector2(20f, 60f);
    [SerializeField] private Vector2 counterPadding = new Vector2(14f, 10f);
    [SerializeField] private float counterFontSize = 22f;
    [Tooltip("Scale multiplier for the counter UI (icon + text + padding).")]
    [SerializeField, Min(0.1f)] private float counterScale = 1.35f;
    [SerializeField] private Color counterTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color counterBackdropColor = new Color(0f, 0f, 0f, 0.70f);

    [Tooltip("Optional icon shown on the counter (e.g., keycard sprite).")]
    [SerializeField] private Texture2D counterIcon;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 counterIconSize = new Vector2(26f, 26f);

    [Tooltip("Space between icon and text.")]
    [SerializeField] private float counterIconSpacing = 10f;

    [Header("Horror UI - Keycard Notification (like Paper)")]
    [Tooltip("Show a fullscreen paper-style message when the keycard is collected.")]
    [SerializeField] private bool showCollectedMessage = true;

    [SerializeField] private string collectedMessageText = "Find the door. Use this card to open it�";

    [Header("Horror UI - Notification Timing")]
    [SerializeField] private float fadeInSeconds = 0.6f;
    [SerializeField] private float holdSeconds = 2.0f;
    [SerializeField] private float fadeOutSeconds = 0.8f;

    [SerializeField] private Color messageTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color messageBackdropColor = new Color(0f, 0f, 0f, 0.75f);

    // 1x1 texture used for backdrops/counter background (tinted with GUI.color)
    private static Texture2D _onePx;

    private bool _collected;
    private bool _playerInRange;

    private void Reset()
    {
        // Ensure the keycard collider is a trigger.
        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;

        // Ensure triggers fire reliably (at least one Rigidbody2D between colliders).
        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
        }
    }

    private void Awake()
    {
        // Defensive setup.
        Collider2D col = GetComponent<Collider2D>();
        if (col != null && !col.isTrigger)
            col.isTrigger = true;

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        if (rb == null)
        {
            rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
        }
        else
        {
            rb.gravityScale = 0f;
        }

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Camera.main != null)
                audioSource = Camera.main.GetComponent<AudioSource>();
        }
    }

    private void Start()
    {
        // Randomize location once per game start.
        if (CardKey.HasKeycard)
        {
            Destroy(gameObject);
            return;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogWarning("CollectKeyCard: No spawnPoints assigned.", this);
            return;
        }

        // Shuffle-like behavior for a single-scene game:
        // avoid repeating the same spawn point as last run (stored in PlayerPrefs).
        const string LastIndexKey = "Keycard_LastSpawnIndex";
        int lastIndex = PlayerPrefs.GetInt(LastIndexKey, -1);

        int index = Random.Range(0, spawnPoints.Length);
        if (spawnPoints.Length > 1)
        {
            int guard = 0;
            while (index == lastIndex && guard < 10)
            {
                index = Random.Range(0, spawnPoints.Length);
                guard++;
            }
        }

        PlayerPrefs.SetInt(LastIndexKey, index);
        PlayerPrefs.Save();

        Transform chosen = spawnPoints[index];
        if (chosen == null)
        {
            Debug.LogWarning("CollectKeyCard: Selected spawn point is null.", this);
            return;
        }

        transform.position = chosen.position;
    }

    private void Update()
    {
        // Disable interaction while the game is paused.
        if (InputLock.IsLocked)
            return;

        if (_collected || CardKey.HasKeycard || !_playerInRange)
            return;

        if (Input.GetKeyDown(interactKey))
            Collect();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_collected || CardKey.HasKeycard)
            return;

        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = true;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (_collected || CardKey.HasKeycard)
            return;

        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = false;
    }

    private void Collect()
    {
        if (_collected || CardKey.HasKeycard)
            return;

        _collected = true;
        _playerInRange = false;

        CardKey.GiveKeycard();
        PlayPickupSfx();
        if (showCollectedMessage)
        {
            KeycardNotificationUI.Show(
                collectedMessageText,
                fadeInSeconds,
                holdSeconds,
                fadeOutSeconds,
                messageTextColor,
                messageBackdropColor);
        }

        // Hide immediately so it looks collected.
        SetVisible(false);

        // Destroy immediately (do not wait for audio or message to finish).
        Destroy(gameObject);
    }

    public void Interact()
    {
        if (_collected || CardKey.HasKeycard)
            return;

        Collect();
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
        GameObject temp = new GameObject("KeycardPickupSFX");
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
        // 1) Keycard counter (top-left)
        if (showKeycardCounterUI)
        {
            EnsureOnePx();
            DrawKeycardCounter();
        }
        // 2) Prompt while in range
        if (_collected || !_playerInRange)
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
            if (sp.z <= 0f)
                return;

            center = new Vector2(sp.x, Screen.height - sp.y) + promptScreenOffset;
        }
        else
        {
            center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) + promptScreenOffset;
        }

        DrawStyledPrompt(center);
    }
    private void DrawKeycardCounter()
    {
        string text = CardKey.HasKeycard ? "1 / 1" : "0 / 1";

        float scale = Mathf.Max(0.1f, counterScale);
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = Mathf.RoundToInt(counterFontSize * scale),
            fontStyle = FontStyle.Bold
        };
        ApplyStyleColor(style, counterTextColor);

        float iconW = (counterIcon != null) ? counterIconSize.x * scale : 0f;
        float iconH = (counterIcon != null) ? counterIconSize.y * scale : 0f;
        float spacing = (counterIcon != null) ? counterIconSpacing * scale : 0f;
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

        if (counterIcon != null)
        {
            Rect iconRect = new Rect(x, y + (contentH - iconH) * 0.5f, iconW, iconH);
            GUI.DrawTexture(iconRect, counterIcon);
            x += iconW + spacing;
        }

        Rect textRect = new Rect(x, y + (contentH - textSize.y) * 0.5f,
            rect.xMax - padding.x - x,
            textSize.y);

        GUI.Label(textRect, text, style);
    }

    private void SetVisible(bool visible)
    {
        var srs = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < srs.Length; i++)
            srs[i].enabled = visible;

        var cols = GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < cols.Length; i++)
            cols[i].enabled = visible;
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

    private void DrawStyledPrompt(Vector2 center)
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
        ApplyStyleColor(keyStyle, Color.black);
        GUI.Label(keyRect, "E", keyStyle);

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
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4 + textYOffset, textW, lineH), actionText, actionStyle);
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


public class KeycardNotificationUI : MonoBehaviour
{
    private static KeycardNotificationUI _active;
    private static Texture2D _onePx;

    private string _message;
    private float _fadeIn;
    private float _hold;
    private float _fadeOut;
    private Color _textColor;
    private Color _backdropColor;
    private float _startTime;

    public static void Show(string message, float fadeIn, float hold, float fadeOut, Color textColor, Color backdropColor)
    {
        if (_active != null)
        {
            Destroy(_active.gameObject);
            _active = null;
        }

        var go = new GameObject("KeycardNotification");
        _active = go.AddComponent<KeycardNotificationUI>();
        _active.Init(message, fadeIn, hold, fadeOut, textColor, backdropColor);
    }

    private void Init(string message, float fadeIn, float hold, float fadeOut, Color textColor, Color backdropColor)
    {
        _message = message;
        _fadeIn = Mathf.Max(0f, fadeIn);
        _hold = Mathf.Max(0f, hold);
        _fadeOut = Mathf.Max(0f, fadeOut);
        _textColor = textColor;
        _backdropColor = backdropColor;
        _startTime = Time.unscaledTime;
    }


    private void OnGUI()
    {
        float total = Mathf.Max(0.01f, _fadeIn + _hold + _fadeOut);
        float t = Time.unscaledTime - _startTime;

        if (t >= total)
        {
            Destroy(gameObject);
            return;
        }

        float a;
        if (t < _fadeIn)
            a = Mathf.InverseLerp(0f, Mathf.Max(0.01f, _fadeIn), t);
        else if (t < _fadeIn + _hold)
            a = 1f;
        else
            a = 1f - Mathf.InverseLerp(_fadeIn + _hold, total, t);

        EnsureOnePx();

        Color prev = GUI.color;

        // Backdrop
        GUI.color = new Color(_backdropColor.r, _backdropColor.g, _backdropColor.b, _backdropColor.a * a);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _onePx);
        GUI.color = Color.white;

        // Message
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.06f, 26f, 54f)),
            fontStyle = FontStyle.Bold
        };

        var shadowStyle = new GUIStyle(style);
        ApplyStyleColor(shadowStyle, new Color(0f, 0f, 0f, a * 0.85f));
        ApplyStyleColor(style, new Color(_textColor.r, _textColor.g, _textColor.b, a));

        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), _message, shadowStyle);
        GUI.Label(r, _message, style);

        GUI.color = prev;
    }

    private void OnDestroy()
    {
        if (_active == this)
            _active = null;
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
}



