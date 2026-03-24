using UnityEngine;

/// <summary>
/// Attach this to EACH code digit paper.
/// 
/// Flow:
/// - Player enters trigger -> prompt appears.
/// - Player presses E -> digit is collected and sent to Code.cs.
/// 
/// This mirrors the style used by Paper.cs (styled built-in prompt).
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class GetCode : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Reference to the Code state-holder in the scene.")]
    [SerializeField] private Code codeState;

    [Header("Digit")]
    [Tooltip("The single digit this paper gives (0-9). Set this per-paper in the Inspector (example: 3 / 2 / 5 / 1).")]
    [Range(0, 9)]
    [SerializeField] private int paperDigit = 0;

    [Header("Interaction")]
    [Tooltip("Tag used by the player GameObject.")]
    [SerializeField] private string playerTag = "Player";

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play pickup SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the digit paper is collected.")]
    [SerializeField] private AudioClip pickupSfx;

    [SerializeField, Range(0f, 1f)] private float pickupSfxVolume = 1f;

    [Tooltip("Key used to collect the digit paper.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("Styled Built-in Prompt (image-like)")]
    [Tooltip("Render a styled prompt similar to a keycap and label.")]
    [SerializeField] private bool useStyledBuiltInPrompt = true;

    [SerializeField] private Vector2 panelSize = new Vector2(280, 80);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);

    [SerializeField] private Vector2 keycapSize = new Vector2(48, 48);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);

    [Tooltip("Top line text.")]
    [SerializeField] private string headerText = "Code";

    [Tooltip("Bottom line text.")]
    [SerializeField] private string actionText = "Pick up digit";

    [Tooltip("Screen-space offset from the center for the styled prompt panel.")]
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);

    [Header("World Anchoring")]
    [Tooltip("Render prompt anchored to a world transform (paper) instead of screen center.")]
    [SerializeField] private bool anchorToWorld = true;

    [Tooltip("Optional anchor. If null, this object's transform is used.")]
    [SerializeField] private Transform anchorTransform;

    [Tooltip("World-space offset from the anchor, useful to move the prompt up/down near the floor.")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    [Header("Behavior")]
    [Tooltip("If true, the paper object will be destroyed after collection.")]
    [SerializeField] private bool destroyOnCollect = true;

    [Tooltip("If enabled, warn in the Console when this paper digit is left at 0.")]
    [SerializeField] private bool warnIfZeroDigit = true;

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    private bool _collected;
    private bool _playerInRange;

    private void Reset()
    {
        // Ensure the collider is set up as a trigger.
        var col = GetComponent<Collider2D>();
        if (col != null) col.isTrigger = true;
    }

    private void Awake()
    {
        // Defensive: digit papers must be triggers.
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

    private void OnValidate()
    {
        paperDigit = Mathf.Clamp(paperDigit, 0, 9);

        // Helpful editor-time warning to avoid accidentally leaving digits at 0.
        if (warnIfZeroDigit && paperDigit == 0)
            Debug.LogWarning($"[GetCode] '{name}' paperDigit is 0. If your intended code digits are 3,2,5,1, set this paper to one of those.", this);
    }

    private void Update()
    {
        // Disable interaction while the game is paused.
        if (InputLock.IsLocked)
            return;

        if (_collected || !_playerInRange)
            return;

        if (Input.GetKeyDown(interactKey))
            Collect();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_collected)
            return;

        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = true;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (_collected)
            return;

        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = false;
    }

    private void Collect()
    {
        if (_collected)
            return;

        if (codeState == null)
        {
            Debug.LogWarning("[GetCode] No Code reference set. Cannot store digit.");
            return;
        }

        bool accepted = codeState.AddDigit(paperDigit);
        if (!accepted)
            return;

        _collected = true;
        _playerInRange = false;

        PlayPickupSfx();

        if (destroyOnCollect)
        {
            // Destroy immediately (do not wait for audio to finish).
            Destroy(gameObject);
        }
        else
        {
            gameObject.SetActive(false);
        }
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
        GameObject temp = new GameObject("CodePickupSFX");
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

        // Keycap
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
        GUI.Label(keyRect, interactKey.ToString().ToUpperInvariant(), keyStyle);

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

        GUI.Label(new Rect(textX, panelRect.y + 4, textW, lineH), headerText, headerStyle);
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4, textW, lineH), actionText, actionStyle);
    }

    private void EnsureTextures()
    {
        // Panel
        int pw = Mathf.RoundToInt(panelSize.x);
        int ph = Mathf.RoundToInt(panelSize.y);
        if (_panelTex == null || _panelTex.width != pw || _panelTex.height != ph)
        {
            if (_panelTex != null) Destroy(_panelTex);
            _panelTex = MakeRoundedRectTexture(pw, ph, panelCornerRadius);
        }

        // Keycap
        int kw = Mathf.RoundToInt(keycapSize.x);
        int kh = Mathf.RoundToInt(keycapSize.y);
        if (_keycapTex == null || _keycapTex.width != kw || _keycapTex.height != kh)
        {
            if (_keycapTex != null) Destroy(_keycapTex);
            _keycapTex = MakeCircleTexture(kw, kh);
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
