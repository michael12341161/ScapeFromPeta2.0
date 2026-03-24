using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Elevator door logic (SecondDoor):
/// - Stays locked until the Generator is powered ON.
/// - Player presses E once to "open" the elevator.
/// - Player presses E again to teleport/load the next scene.
///
/// Attach this to an elevator trigger collider (2D trigger).
///
/// Notes:
/// - Avoids heavy Update usage by polling input only while the player is inside the trigger.
/// - Scene loading is blocked until generator is ON.
/// </summary>
public class SecondDoor : MonoBehaviour
{
    [Header("Player Detection")]
    [SerializeField] private string playerTag = "Player";

    [Header("Interaction")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Tooltip("If true: first E opens elevator, second E loads next scene.")]
    [SerializeField] private bool requireTwoPresses = true;

    [Header("Scene")]
    [Tooltip("Name of the scene to load after unlocking.")]
    [SerializeField] private string nextSceneName = "";

    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play door SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Played when the elevator door is opened (first press).")]
    [SerializeField] private AudioClip openDoorSfx;

    [SerializeField, Range(0f, 1f)] private float openDoorSfxVolume = 1f;

    [Header("Elevator Open (optional)")]
    [Tooltip("Animator to play open animation (optional).")]
    [SerializeField] private Animator elevatorAnimator;

    [Tooltip("Trigger name to open the elevator (optional).")]
    [SerializeField] private string openTriggerName = "Open";

    [Tooltip("Objects to enable when elevator is opened (optional) (e.g., opened door sprite).")]
    [SerializeField] private GameObject[] enableOnOpen;

    [Header("UI Prompts (optional)")]
    [Tooltip("Shown when generator is ON and elevator is CLOSED: 'Press E to open'.")]
    [SerializeField] private GameObject openPrompt;

    [Tooltip("Shown when generator is ON and elevator is OPEN: 'Press E to enter'.")]
    [SerializeField] private GameObject enterPrompt;

    [Header("Styled Built-in Prompt (image-like)")]
    [Tooltip("If enabled, draw a Paper-like styled prompt using OnGUI instead of using UI GameObjects.")]
    [SerializeField] private bool useStyledBuiltInPrompt = false;

    [SerializeField] private Vector2 panelSize = new Vector2(320, 90);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(54, 54);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);

    [SerializeField] private string headerText = "Elevator";
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);
    [SerializeField] private float textYOffset = 0f;

    [Header("World Anchoring")]
    [SerializeField] private bool anchorToWorld = true;
    [SerializeField] private Transform anchorTransform;
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    private bool _playerInRange;
    private bool _elevatorOpened;

    private void Awake()
    {
        SetPromptActive(openPrompt, false);
        SetPromptActive(enterPrompt, false);

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Camera.main != null)
                audioSource = Camera.main.GetComponent<AudioSource>();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;

        _playerInRange = true;
        RefreshPrompts();

        // Reset state each time player approaches elevator.
        _elevatorOpened = false;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag)) return;

        _playerInRange = false;
        _elevatorOpened = false;
        SetPromptActive(openPrompt, false);
        SetPromptActive(enterPrompt, false);
    }

    private void Update()
    {
        // Never allow interaction / scene load while paused.
        if (PauseMenu.IsPaused) return;

        if (!_playerInRange) return;

        RefreshPrompts();

        if (!Input.GetKeyDown(interactKey)) return;

        // Hard gate: never allow open/enter before electricity is ON.
        if (!Generator.IsPoweredOn) return;

        if (!requireTwoPresses)
        {
            // Single press behavior: just enter.
            TryLoadNextScene();
            return;
        }

        // Two-step behavior.
        if (!_elevatorOpened)
        {
            OpenElevator();
        }
        else
        {
            TryLoadNextScene();
        }
    }

    private void OpenElevator()
    {
        _elevatorOpened = true;

        if (audioSource != null && openDoorSfx != null)
            audioSource.PlayOneShot(openDoorSfx, openDoorSfxVolume);

        if (elevatorAnimator != null && !string.IsNullOrEmpty(openTriggerName))
        {
            elevatorAnimator.ResetTrigger(openTriggerName);
            elevatorAnimator.SetTrigger(openTriggerName);
        }

        if (enableOnOpen != null)
        {
            for (int i = 0; i < enableOnOpen.Length; i++)
            {
                if (enableOnOpen[i] != null)
                    enableOnOpen[i].SetActive(true);
            }
        }

        RefreshPrompts();
    }

    private void TryLoadNextScene()
    {
        // Hard gate: never load any scene before electricity is ON.
        if (!Generator.IsPoweredOn) return;

        if (string.IsNullOrEmpty(nextSceneName))
        {
            Debug.LogWarning("SecondDoor: nextSceneName is empty; assign it in the Inspector.");
            return;
        }

        SceneManager.LoadScene(nextSceneName);
    }

    private void RefreshPrompts()
    {
        if (!_playerInRange)
        {
            SetPromptActive(openPrompt, false);
            SetPromptActive(enterPrompt, false);
            return;
        }

        // If generator is OFF, keep everything hidden.
        if (!Generator.IsPoweredOn)
        {
            SetPromptActive(openPrompt, false);
            SetPromptActive(enterPrompt, false);
            return;
        }

        if (!requireTwoPresses)
        {
            // Single step: show enter prompt.
            SetPromptActive(openPrompt, false);
            SetPromptActive(enterPrompt, true);
            return;
        }

        // Two-step: show open prompt until opened, then show enter prompt.
        SetPromptActive(openPrompt, !_elevatorOpened);
        SetPromptActive(enterPrompt, _elevatorOpened);
    }

    private void OnGUI()
    {
        if (!useStyledBuiltInPrompt) return;
        if (!_playerInRange) return;
        if (!Generator.IsPoweredOn) return;

        string actionText;
        if (!requireTwoPresses)
            actionText = "Press E to enter";
        else
            actionText = !_elevatorOpened ? "Press E to open" : "Press E to enter";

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

    private static void SetPromptActive(GameObject prompt, bool active)
    {
        if (prompt == null) return;
        if (prompt.activeSelf != active)
            prompt.SetActive(active);
    }
}