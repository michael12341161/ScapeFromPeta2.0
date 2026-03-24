using System.Collections;
using UnityEngine;

// Draws a red glow without hijacking the door's SpriteRenderer
// It creates/uses a dedicated child SpriteRenderer so the door stays visible.
[DisallowMultipleComponent]
public class ExitRedLight : MonoBehaviour
{
    [Header("Light Settings")]
    public Color redColor = new Color(1f, 0f, 0f, 1f); // Pure red
    [Range(0.1f, 10f)] public float lightSize = 2f;

    [Header("Glow Effect")]
    public bool enableGlow = true;
    [Range(0.3f, 1f)] public float minBrightness = 0.6f;
    [Range(0.3f, 1f)] public float maxBrightness = 1f;
    [Range(0.5f, 3f)] public float glowSpeed = 1.5f; // Speed of breathing effect

    [Header("Emergency Flicker (Optional)")]
    public bool emergencyMode = false; // Set true for alarm/emergency flickering
    [Range(0.05f, 0.3f)] public float emergencyFlickerSpeed = 0.1f;

    [Header("Rendering")]
    [Tooltip("How much higher the glow should render above the base renderer (door)")]
    public int sortingOrderOffset = 10;
    [Tooltip("Name of the child object that holds the glow SpriteRenderer")]
    public string glowObjectName = "ExitRedGlow";

    private SpriteRenderer _baseRenderer;   // Optional: existing renderer on this GO (e.g., door)
    private SpriteRenderer _glowRenderer;   // Renderer used for the glow
    private Texture2D _texture;
    private float _glowTimer = 0f;

    void Start()
    {
        // If there's a SpriteRenderer on this GameObject (e.g., a door sprite), we won't touch it.
        _baseRenderer = GetComponent<SpriteRenderer>();

        EnsureGlowRenderer();

        // Generate the red light texture and assign it to the glow renderer
        GenerateExitLightTexture();

        // Initial color setup
        _glowRenderer.color = redColor;

        // Set size on the glow child, not on the door/parent
        _glowRenderer.transform.localScale = new Vector3(lightSize, lightSize, 1f);

        // Start the glow effect
        if (enableGlow)
        {
            if (emergencyMode)
                StartCoroutine(EmergencyFlickerLoop());
            else
                StartCoroutine(SmoothGlowLoop());
        }
    }

    // Ensure a dedicated child SpriteRenderer exists for the glow and is sorted above the base renderer.
    void EnsureGlowRenderer()
    {
        Transform child = transform.Find(glowObjectName);
        if (child == null)
        {
            GameObject go = new GameObject(glowObjectName);
            go.transform.SetParent(transform, false);
            _glowRenderer = go.AddComponent<SpriteRenderer>();
        }
        else
        {
            _glowRenderer = child.GetComponent<SpriteRenderer>();
            if (_glowRenderer == null)
                _glowRenderer = child.gameObject.AddComponent<SpriteRenderer>();
        }

        // Sort above the base renderer if present; otherwise just use the offset order.
        if (_baseRenderer != null)
        {
            _glowRenderer.sortingLayerID = _baseRenderer.sortingLayerID;
            _glowRenderer.sortingOrder = _baseRenderer.sortingOrder + sortingOrderOffset;
        }
        else
        {
            _glowRenderer.sortingOrder = sortingOrderOffset;
        }

        // Use simple sprite material (alpha blended)
        _glowRenderer.material = new Material(Shader.Find("Sprites/Default"));
    }

    // Smooth breathing glow effect (normal exit sign)
    IEnumerator SmoothGlowLoop()
    {
        while (true)
        {
            _glowTimer += Time.deltaTime * glowSpeed;

            // Use sine wave for smooth breathing effect
            float brightness = Mathf.Lerp(minBrightness, maxBrightness,
                (Mathf.Sin(_glowTimer) + 1f) / 2f);

            SetLightBrightness(brightness);

            yield return null;
        }
    }

    // Emergency alarm flickering (rapid on/off)
    IEnumerator EmergencyFlickerLoop()
    {
        while (true)
        {
            // Quick flash on
            SetLightBrightness(maxBrightness);
            yield return new WaitForSeconds(emergencyFlickerSpeed);

            // Quick flash off
            SetLightBrightness(minBrightness * 0.3f);
            yield return new WaitForSeconds(emergencyFlickerSpeed);

            // Sometimes double flash
            if (Random.value > 0.7f)
            {
                SetLightBrightness(maxBrightness);
                yield return new WaitForSeconds(emergencyFlickerSpeed * 0.5f);
                SetLightBrightness(minBrightness * 0.3f);
                yield return new WaitForSeconds(emergencyFlickerSpeed * 0.5f);
            }
        }
    }

    void SetLightBrightness(float brightness)
    {
        if (_glowRenderer == null) return;
        Color c = redColor;
        c.a = brightness;
        _glowRenderer.color = c;
    }

    // Creates a red exit light texture with gradient and assigns it to the glow renderer
    void GenerateExitLightTexture()
    {
        int res = 64;
        _texture = new Texture2D(res, res);
        _texture.wrapMode = TextureWrapMode.Clamp;
        _texture.filterMode = FilterMode.Bilinear;

        Vector2 center = new Vector2(res / 2f, res / 2f);
        float radius = res / 2f;

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float alpha = 1f - Mathf.Clamp01(dist / radius);

                // Softer gradient for exit sign glow
                alpha = Mathf.Pow(alpha, 1.5f);

                _texture.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
        }
        _texture.Apply();

        Sprite lightSprite = Sprite.Create(_texture,
            new Rect(0, 0, res, res),
            new Vector2(0.5f, 0.5f), 100f);

        if (_glowRenderer != null)
            _glowRenderer.sprite = lightSprite;
    }

    // Public methods to control the light
    public void SetEmergencyMode(bool isEmergency)
    {
        if (emergencyMode != isEmergency)
        {
            emergencyMode = isEmergency;
            StopAllCoroutines();

            if (enableGlow)
            {
                if (emergencyMode)
                    StartCoroutine(EmergencyFlickerLoop());
                else
                    StartCoroutine(SmoothGlowLoop());
            }
        }
    }

    public void TurnOff()
    {
        StopAllCoroutines();
        SetLightBrightness(0f);
    }

    public void TurnOn()
    {
        if (enableGlow)
        {
            if (emergencyMode)
                StartCoroutine(EmergencyFlickerLoop());
            else
                StartCoroutine(SmoothGlowLoop());
        }
        else
        {
            SetLightBrightness(maxBrightness);
        }
    }

    void OnDestroy()
    {
        if (_texture != null)
            Destroy(_texture);
    }
}