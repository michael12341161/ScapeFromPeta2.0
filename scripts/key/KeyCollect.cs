using UnityEngine;

/// <summary>
/// Key pickup behavior similar to CollectKeyCard:
/// - Optional random spawn from a list of spawn points
/// - Press E while in range to collect
/// - Shows an IMGUI styled prompt
/// - Optionally shows a fullscreen message on collect
/// - Hides immediately and destroys after message finishes
/// - Marks key collected via Key static functions
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class KeyCollect : MonoBehaviour
{
    [Header("Key")]
    [SerializeField] private Key key;

    [Header("Random Spawn (optional)")]
    [SerializeField] private Transform[] spawnPoints;

    [Header("Interaction")]
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play pickup SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the key is collected.")]
    [SerializeField] private AudioClip pickupSfx;

    [SerializeField, Range(0f, 1f)] private float pickupSfxVolume = 1f;

    [Header("Styled Built-in Prompt (image-like)")]
    [SerializeField] private bool useStyledBuiltInPrompt = true;
    [SerializeField] private Vector2 panelSize = new Vector2(240, 80);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(48, 48);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    [SerializeField] private string headerText = "Key";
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
    [Tooltip("Draw a small on-screen key counter (top-left), similar to the keycard counter.")]
    [SerializeField] private bool showKeyCounterUI = true;

    [SerializeField] private Vector2 counterOffset = new Vector2(20f, 60f);
    [SerializeField] private Vector2 counterPadding = new Vector2(14f, 10f);
    [SerializeField] private float counterFontSize = 22f;
    [Tooltip("Scale multiplier for the counter UI (icon + text + padding).")]
    [SerializeField, Min(0.1f)] private float counterScale = 1.35f;
    [SerializeField] private Color counterTextColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color counterBackdropColor = new Color(0f, 0f, 0f, 0.70f);

    [Tooltip("Optional icon shown on the counter (e.g., key sprite).")]
    [SerializeField] private Texture2D counterIcon;

    [Tooltip("Icon size in pixels.")]
    [SerializeField] private Vector2 counterIconSize = new Vector2(26f, 26f);

    [Tooltip("Space between icon and text.")]
    [SerializeField] private float counterIconSpacing = 10f;

    [Header("Horror UI - Key Notification (like Paper)")]
    [Tooltip("Show a fullscreen paper-style message when the key is collected.")]
    [SerializeField] private bool showCollectedMessage = true;
    [SerializeField] private string collectedMessageText = "You got a key…";

    [Header("Peta Peta Spawn (optional)")]
    [Tooltip("If enabled, forces the Peta Peta spawn timer to 0 when this key is collected.")]
    [SerializeField] private bool forcePetaSpawnOnCollect = false;

    [Tooltip("Optional: specific EnemyTimerSpawn to trigger. If empty, all EnemyTimerSpawn in the scene will be triggered.")]
    [SerializeField] private EnemyTimerSpawn petaTimer;

    [Header("Horror UI - Notification Timing")]
    [SerializeField] private float fadeInSeconds = 0.6f;
    [SerializeField] private float holdSeconds = 2.0f;
    [SerializeField] private float fadeOutSeconds = 0.8f;

    [SerializeField] private Color messageTextColor = new Color(1f, 0f, 0f, 1f);
    [SerializeField] private Color messageBackdropColor = new Color(0f, 0f, 0f, 0.75f);

    // 1x1 texture used for backdrops (tinted with GUI.color)
    private static Texture2D _onePx;

    private bool _showingMessage;
    private float _messageStartTime;
    private string _currentMessageText;

    private bool _collected;
    private bool _playerInRange;

    private void Reset()
    {
        // Ensure trigger collider.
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
        if (key == null) key = GetComponent<Key>();

        Collider2D col = GetComponent<Collider2D>();
        if (col != null && !col.isTrigger) col.isTrigger = true;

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

        // If already collected, remove from scene.
        if (key != null && Key.HasKey(key.keyId))
        {
            Destroy(gameObject);
            return;
        }

        // Random spawn at start (optional)
        TryRandomSpawnOnce();
    }

    private void TryRandomSpawnOnce()
    {
        if (spawnPoints == null || spawnPoints.Length == 0) return;
        if (key == null || string.IsNullOrWhiteSpace(key.keyId)) return;

        // Avoid repeating the same spawn point as last run.
        string lastIndexKey = $"Key_{key.keyId}_LastSpawnIndex";
        int lastIndex = PlayerPrefs.GetInt(lastIndexKey, -1);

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

        PlayerPrefs.SetInt(lastIndexKey, index);
        PlayerPrefs.Save();

        Transform chosen = spawnPoints[index];
        if (chosen == null) return;

        transform.position = chosen.position;
    }

    private void Update()
    {
        // Disable interaction while the game is paused.
        if (InputLock.IsLocked)
            return;

        if (_collected || !_playerInRange) return;

        if (Input.GetKeyDown(interactKey))
            Collect();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_collected) return;
        if (!other.CompareTag(playerTag)) return;

        _playerInRange = true;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (_collected) return;
        if (!other.CompareTag(playerTag)) return;

        _playerInRange = false;
    }

    private void Collect()
    {
        if (_collected) return;

        if (key == null)
        {
            Debug.LogWarning("KeyCollect: No Key component assigned/found.", this);
            return;
        }

        _collected = true;
        _playerInRange = false;

        Key.GiveKey(key.keyId);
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

        if (forcePetaSpawnOnCollect)
        {
            if (petaTimer != null)
            {
                petaTimer.ForceSpawnNow();
            }
            else
            {
                var timers = FindObjectsOfType<EnemyTimerSpawn>();
                for (int i = 0; i < timers.Length; i++)
                {
                    if (timers[i] != null)
                        timers[i].ForceSpawnNow();
                }
            }
        }

        // Hide immediately so it looks collected.
        SetVisible(false);
        // Destroy immediately (do not wait for audio or message to finish).
        Destroy(gameObject);
    }

    public void Interact()
    {
        if (_collected)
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
        GameObject temp = new GameObject("KeyPickupSFX");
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
        // 1) Key counter (top-left)
        if (showKeyCounterUI)
        {
            EnsureOnePx();
            DrawKeyCounter();
        }

        // 2) Fullscreen message after collecting
        if (_showingMessage)
        {
            EnsureOnePx();
            DrawCollectedMessage();
        }

        // 3) Prompt while in range
        if (_collected || !_playerInRange) return;
        if (!useStyledBuiltInPrompt) return;

        Vector2 center;
        if (anchorToWorld)
        {
            Camera cam = Camera.main != null ? Camera.main : Camera.current;
            if (cam == null) return;

            Transform t = anchorTransform != null ? anchorTransform : transform;
            Vector3 worldPos = t.position + worldOffset;
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f) return;

            center = new Vector2(sp.x, Screen.height - sp.y) + promptScreenOffset;
        }
        else
        {
            center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) + promptScreenOffset;
        }

        DrawStyledPrompt(center);
    }

    private void StartMessage(string message)
    {
        _currentMessageText = message;
        _showingMessage = true;
        _messageStartTime = Time.unscaledTime;
    }

    private void DrawCollectedMessage()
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

        Color prev = GUI.color;

        // Backdrop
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

        var shadowStyle = new GUIStyle(style);
        ApplyStyleColor(shadowStyle, new Color(0f, 0f, 0f, a * 0.85f));
        ApplyStyleColor(style, new Color(messageTextColor.r, messageTextColor.g, messageTextColor.b, a));

        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), _currentMessageText, shadowStyle);
        GUI.Label(r, _currentMessageText, style);

        GUI.color = prev;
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

    private void DrawKeyCounter()
    {
        // Show 1/1 if this specific key is collected, else 0/1.
        // This mirrors the keycard behavior (single item), but per-key-id.
        string text = "0 / 1";
        if (key != null && Key.HasKey(key.keyId))
            text = "1 / 1";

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

    private static void EnsureOnePx()
    {
        if (_onePx != null) return;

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
