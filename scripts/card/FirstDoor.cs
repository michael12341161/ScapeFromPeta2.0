using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// First floor door interaction.
/// - Locked until CardKey.HasKeycard is true.
/// - When player is in range and presses E, opens door and loads next scene.
/// 
/// Optimized:
/// - No heavy Update logic; only checks input while player is in range.
/// - Caches animator reference.
/// </summary>
public class FirstDoor : MonoBehaviour
{
    [Header("Interaction")]
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("Prompt")]
    [SerializeField] private bool showPrompt = true;
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);
    [SerializeField] private string lockedMessage = "Use the keycard to open";
    [SerializeField] private string readyMessage = "Open";

    [Header("World Anchoring")]
    [SerializeField] private bool anchorToWorld = true;
    [SerializeField] private Transform anchorTransform;
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    // Prompt styling (kept lightweight)
    private static readonly Vector2 _panelSize = new Vector2(280, 80);
    private static readonly Vector2 _keycapSize = new Vector2(48, 48);
    private static readonly Color _panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    private static readonly Color _keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    private const float _panelCornerRadius = 14f;
    private const float _textYOffset = 0f;

    [Header("Scene")]
    [Tooltip("If empty, loads the next scene in Build Settings.")]
    [SerializeField] private string nextSceneName;

    [Header("Animation")]
    [Tooltip("Optional: Animator to play door open animation.")]
    [SerializeField] private Animator doorAnimator;
    [SerializeField] private string openTriggerName = "Open";

    private bool _playerInRange;
    private bool _opened;

    private void Awake()
    {
        if (doorAnimator == null)
        {
            doorAnimator = GetComponent<Animator>();
        }
    }

    private void Update()
    {
        // Never allow interaction / scene load while paused.
        if (PauseMenu.IsPaused)
            return;

        if (_opened || !_playerInRange)
        {
            return;
        }

        // Door remains locked without keycard.
        if (!CardKey.HasKeycard)
        {
            return;
        }

        if (Input.GetKeyDown(interactKey))
        {
            OpenAndProceed();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag(playerTag))
        {
            _playerInRange = true;
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag(playerTag))
        {
            _playerInRange = false;
        }
    }

    private void OpenAndProceed()
    {
        _opened = true;

        if (doorAnimator != null && !string.IsNullOrEmpty(openTriggerName))
        {
            doorAnimator.SetTrigger(openTriggerName);
        }

        // Load next scene (either explicit name or next build index).
        if (!string.IsNullOrEmpty(nextSceneName))
        {
            SceneManager.LoadScene(nextSceneName);
            return;
        }

        int currentIndex = SceneManager.GetActiveScene().buildIndex;
        int nextIndex = currentIndex + 1;
        if (nextIndex < SceneManager.sceneCountInBuildSettings)
        {
            SceneManager.LoadScene(nextIndex);
        }
        else
        {
            Debug.LogWarning("FirstDoor: Next scene index is out of range. Check Build Settings.", this);
        }
    }

    private void OnGUI()
    {
        if (!showPrompt || _opened || !_playerInRange)
            return;

        // Show prompt even if locked.
        string actionText = CardKey.HasKeycard ? readyMessage : lockedMessage;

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

    private void DrawStyledPrompt(Vector2 center, string actionText)
    {
        EnsureTextures();

        Rect panelRect = new Rect(center.x - _panelSize.x * 0.5f, center.y - _panelSize.y * 0.5f, _panelSize.x, _panelSize.y);

        Color prev = GUI.color;
        GUI.color = _panelColor;
        GUI.DrawTexture(panelRect, _panelTex);
        GUI.color = prev;

        float padding = 12f;
        float spacing = 12f;

        Rect keyRect = new Rect(panelRect.x + padding,
                                panelRect.y + (panelRect.height - _keycapSize.y) * 0.5f,
                                _keycapSize.x, _keycapSize.y);
        GUI.color = _keycapColor;
        GUI.DrawTexture(keyRect, _keycapTex);
        GUI.color = prev;

        var keyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(_keycapSize.y * 0.5f),
            fontStyle = FontStyle.Bold
        };
        keyStyle.normal.textColor = Color.black;
        GUI.Label(keyRect, "E", keyStyle);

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

        GUI.Label(new Rect(textX, panelRect.y + 4 + _textYOffset, textW, lineH), "Door", headerStyle);
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4 + _textYOffset, textW, lineH), actionText, actionStyle);
    }

    private void EnsureTextures()
    {
        if (_panelTex == null || _panelTex.width != Mathf.RoundToInt(_panelSize.x) || _panelTex.height != Mathf.RoundToInt(_panelSize.y))
        {
            if (_panelTex != null) Destroy(_panelTex);
            _panelTex = MakeRoundedRectTexture(Mathf.RoundToInt(_panelSize.x), Mathf.RoundToInt(_panelSize.y), _panelCornerRadius);
        }
        if (_keycapTex == null || _keycapTex.width != Mathf.RoundToInt(_keycapSize.x) || _keycapTex.height != Mathf.RoundToInt(_keycapSize.y))
        {
            if (_keycapTex != null) Destroy(_keycapTex);
            _keycapTex = MakeCircleTexture(Mathf.RoundToInt(_keycapSize.x), Mathf.RoundToInt(_keycapSize.y));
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
