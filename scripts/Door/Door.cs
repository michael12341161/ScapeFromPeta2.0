using UnityEngine;

/// <summary>
/// Door trigger which teleports the player ONLY when they press the interaction key while inside.
///
/// Requirements covered:
/// - Uses a trigger zone to detect if the player is near.
/// - Uses a boolean (isPlayerInside) set in OnTriggerEnter2D/OnTriggerExit2D.
/// - In Update(): if (isPlayerInside && Input.GetKeyDown(KeyCode.E)) => Teleport.
/// - Does NOT teleport just by entering the trigger.
/// - Same-scene teleport (no SceneManager).
/// - Optional small cooldown to prevent spam.
///
/// Setup (2D):
/// 1) Add this script to a GameObject which has a Collider2D set to "Is Trigger".
/// 2) Assign a Teleportation component (can be on the same object or another object).
/// 3) Ensure your player GameObject is tagged "Player" (or change Player Tag).
/// </summary>
[DisallowMultipleComponent]
public sealed class Door : MonoBehaviour
{
    [Header("Teleport Link")]
    [Tooltip("Teleportation component to invoke when the player presses the interaction key.")]
    [SerializeField] private Teleportation teleportation;

    [Header("Input")]
    [Tooltip("Key used to interact with the door.")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;

    [Header("Player Filtering")]
    [Tooltip("Only objects with this tag can interact with the door.")]
    [SerializeField] private string playerTag = "Player";

    [Header("Anti-spam")]
    [Tooltip("Minimum time (seconds) between teleports.")]
    [Min(0f)]
    [SerializeField] private float teleportCooldownSeconds = 0f;

    [Header("Styled Built-in Prompt (image-like)")]
    [Tooltip("Render a styled prompt similar to a keycap and label.")]
    [SerializeField] private bool useStyledBuiltInPrompt = true;
    [SerializeField] private Vector2 panelSize = new Vector2(240, 80);
    [SerializeField] private float panelCornerRadius = 14f;
    [SerializeField] private Color panelColor = new Color(0.16f, 0.12f, 0.08f, 0.95f);
    [SerializeField] private Vector2 keycapSize = new Vector2(48, 48);
    [SerializeField] private Color keycapColor = new Color(0.85f, 0.85f, 0.85f, 1f);
    [SerializeField] private string headerText = "Door";
    [SerializeField] private string actionText = "Open";

    [Tooltip("Screen-space offset from the center for the styled prompt panel.")]
    [SerializeField] private Vector2 promptScreenOffset = new Vector2(0f, -120f);

    [Tooltip("Vertical offset applied to the text within the prompt. Positive moves text downward.")]
    [SerializeField] private float textYOffset = 0f;

    [Header("World Anchoring")]
    [Tooltip("Render prompt anchored to a world transform (door) instead of screen center.")]
    [SerializeField] private bool anchorToWorld = true;
    [Tooltip("Optional anchor. If null, this object's transform is used.")]
    [SerializeField] private Transform anchorTransform;
    [Tooltip("World-space offset from the anchor, useful to move the prompt up/down near the floor.")]
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.8f, 0f);

    // Cached procedural textures for IMGUI rendering
    private static Texture2D _panelTex;
    private static Texture2D _keycapTex;

    // State
    private Transform _currentPlayer;
    private bool isPlayerInside;
    private float _nextAllowedTeleportTime;

    private void Reset()
    {
        // Ensure the collider is set as trigger (common setup mistake).
        var col = GetComponent<Collider2D>();
        if (col != null)
            col.isTrigger = true;

        // Convenience: if Teleportation is on the same GameObject, auto-wire it.
        if (teleportation == null)
            teleportation = GetComponent<Teleportation>();
    }

    private void OnValidate()
    {
        if (teleportCooldownSeconds < 0f)
            teleportCooldownSeconds = 0f;

        if (string.IsNullOrWhiteSpace(playerTag))
            playerTag = "Player";
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag))
            return;

        isPlayerInside = true;

        // Cache player transform (use rigidbody transform if collider is on a child).
        _currentPlayer = other.attachedRigidbody != null
            ? other.attachedRigidbody.transform
            : other.transform.root;

        // IMPORTANT: Do NOT teleport here.
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag))
            return;

        isPlayerInside = false;
        _currentPlayer = null;
    }

    private void Update()
    {
        // Never allow interaction while paused.
        if (PauseMenu.IsPaused)
            return;

        // Keep Update() extremely light.
        // Input is checked only when the player is inside the trigger.
        if (isPlayerInside && Input.GetKeyDown(interactKey))
            TryTeleport();
    }

    public void Interact(Transform interactor)
    {
        if (PauseMenu.IsPaused)
            return;

        Transform target = ResolvePlayerTransform(interactor);
        if (target == null)
            return;

        _currentPlayer = target;
        TryTeleport();
    }

    private void TryTeleport()
    {
        if (teleportation == null)
        {
            Debug.LogWarning($"[{nameof(Door)}] No Teleportation assigned on '{name}'.", this);
            return;
        }

        // Cooldown to avoid repeated key presses causing spam.
        if (Time.time < _nextAllowedTeleportTime)
            return;

        _nextAllowedTeleportTime = Time.time + teleportCooldownSeconds;

        // Door only *requests* the teleport; Teleportation handles destination/physics/camera.
        teleportation.TeleportTarget(_currentPlayer);
    }

    private Transform ResolvePlayerTransform(Transform interactor)
    {
        if (interactor == null)
            return null;

        if (interactor.CompareTag(playerTag))
            return interactor;

        Transform root = interactor.root;
        if (root != null && root.CompareTag(playerTag))
            return root;

        return null;
    }

    private void OnGUI()
    {
        // Only draw styled prompt
        if (!isPlayerInside)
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
            if (sp.z <= 0f) // behind camera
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

        // Position panel at provided center
        Rect panelRect = new Rect(center.x - panelSize.x * 0.5f, center.y - panelSize.y * 0.5f, panelSize.x, panelSize.y);

        // Draw rounded panel
        Color prev = GUI.color;
        GUI.color = panelColor;
        GUI.DrawTexture(panelRect, _panelTex);
        GUI.color = prev;

        // Layout: padding and spacing
        float padding = 12f;
        float spacing = 12f;

        // Keycap on the left
        Rect keyRect = new Rect(panelRect.x + padding,
                                panelRect.y + (panelRect.height - keycapSize.y) * 0.5f,
                                keycapSize.x, keycapSize.y);
        GUI.color = keycapColor;
        GUI.DrawTexture(keyRect, _keycapTex);
        GUI.color = prev;

        // Draw the letter 'E' centered in keycap
        var keyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(keycapSize.y * 0.5f),
            fontStyle = FontStyle.Bold
        };
        keyStyle.normal.textColor = Color.black;
        GUI.Label(keyRect, interactKey.ToString(), keyStyle);

        // Text block on the right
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

        GUI.Label(new Rect(textX, panelRect.y + 4 + textYOffset, textW, lineH), headerText, headerStyle);
        GUI.Label(new Rect(textX, panelRect.y + panelRect.height - lineH - 4 + textYOffset, textW, lineH), actionText, actionStyle);
    }

    private void EnsureTextures()
    {
        // Create/recreate textures if null or size mismatch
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
                // Distances to nearest corner circle centers
                if (x < r && y < r) // bottom-left
                {
                    alpha = (new Vector2(x - r, y - r)).magnitude <= r ? 1f : 0f;
                }
                else if (x > width - r - 1 && y < r) // bottom-right
                {
                    alpha = (new Vector2(x - (width - r - 1), y - r)).magnitude <= r ? 1f : 0f;
                }
                else if (x < r && y > height - r - 1) // top-left
                {
                    alpha = (new Vector2(x - r, y - (height - r - 1))).magnitude <= r ? 1f : 0f;
                }
                else if (x > width - r - 1 && y > height - r - 1) // top-right
                {
                    alpha = (new Vector2(x - (width - r - 1), y - (height - r - 1))).magnitude <= r ? 1f : 0f;
                }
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
