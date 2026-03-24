using UnityEngine;
using System.Collections;

[RequireComponent(typeof(SpriteRenderer))]
public class ElevatorLight : MonoBehaviour
{
    [Header("Settings")]
    public Color lightColor = new Color(1f, 1f, 0.8f, 1f); // Yellowish white
    [Range(0.1f, 10f)] public float lightSize = 3f;
    
    [Header("Flashlight Flicker")]
    public bool enableFlicker = true;
    [Range(0f, 1f)] public float onBrightness = 0.8f;  // Brightness when "on"
    [Range(0f, 0.2f)] public float offBrightness = 0.05f; // Almost off
    [Range(0.01f, 0.5f)] public float flickerSpeed = 0.1f; // Time between flickers
    [Range(0f, 1f)] public float chanceToStayOn = 0.7f; // Probability to stay on
    
    [Header("Flicker Pattern")]
    public bool useRandomPattern = true;
    public float minOnTime = 0.5f;  // Minimum time to stay on
    public float maxOnTime = 3f;     // Maximum time to stay on
    public float minOffTime = 0.05f; // Quick flash off
    public float maxOffTime = 0.3f;  // Longer off period

    private SpriteRenderer _sr;
    private Texture2D _texture;
    private bool _isOn = true;

    void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        
        // 1. Generate the light image via code (FREE!)
        GenerateLightTexture();
        
        // 2. Setup the sprite renderer to look like light
        _sr.color = lightColor;
        // "Additive" blending make it look glowing
        Material material = new Material(Shader.Find("Sprites/Default"));
        _sr.material = material;
        
        // 3. Set Size
        transform.localScale = new Vector3(lightSize, lightSize, 1f);
        
        // 4. Put it in front of everything
        _sr.sortingOrder = 5; 
    }

    void OnEnable()
    {
        if (enableFlicker) 
        {
            if (useRandomPattern)
                StartCoroutine(RealisticFlickerLoop());
            else
                StartCoroutine(SimpleFlickerLoop());
        }
    }

    // Simple on/off flickering like a broken flashlight
    IEnumerator SimpleFlickerLoop()
    {
        while (true)
        {
            // Randomly decide if light should be on or off
            bool shouldBeOn = Random.value < chanceToStayOn;
            
            if (shouldBeOn)
            {
                SetLightBrightness(onBrightness);
            }
            else
            {
                // Quick flicker off
                SetLightBrightness(offBrightness);
            }
            
            yield return new WaitForSeconds(flickerSpeed);
        }
    }

    // More realistic flashlight flickering with variable timing
    IEnumerator RealisticFlickerLoop()
    {
        while (true)
        {
            if (_isOn)
            {
                // Light is ON
                SetLightBrightness(onBrightness);
                
                // Stay on for a random duration
                float onDuration = Random.Range(minOnTime, maxOnTime);
                yield return new WaitForSeconds(onDuration);
                
                // Chance for a quick flicker while on
                if (Random.value > 0.8f)
                {
                    // Quick flicker
                    SetLightBrightness(offBrightness);
                    yield return new WaitForSeconds(0.02f);
                    SetLightBrightness(onBrightness);
                    yield return new WaitForSeconds(0.05f);
                }
                
                _isOn = false;
            }
            else
            {
                // Light is OFF (or very dim)
                SetLightBrightness(offBrightness);
                
                // Stay off for a shorter random duration
                float offDuration = Random.Range(minOffTime, maxOffTime);
                yield return new WaitForSeconds(offDuration);
                
                // Sometimes do a failed start (quick flash then off again)
                if (Random.value > 0.7f)
                {
                    SetLightBrightness(onBrightness * 0.3f);
                    yield return new WaitForSeconds(0.03f);
                    SetLightBrightness(offBrightness);
                    yield return new WaitForSeconds(0.1f);
                }
                
                _isOn = true;
            }
        }
    }

    void SetLightBrightness(float brightness)
    {
        Color c = lightColor;
        c.a = brightness;
        _sr.color = c;
    }

    // Optional: Public method to force the light on or off
    public void SetLight(bool on)
    {
        _isOn = on;
        SetLightBrightness(on ? onBrightness : offBrightness);
    }

    // This creates a blurry circle texture instantly
    void GenerateLightTexture()
    {
        int res = 64; // resolution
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
                // Make it curve nicely for flashlight beam effect
                alpha = alpha * alpha * alpha; // More focused beam
                
                _texture.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
        }
        _texture.Apply();

        Sprite lightSprite = Sprite.Create(_texture, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
        _sr.sprite = lightSprite;
    }

    void OnDestroy()
    {
        if (_texture != null)
            Destroy(_texture);
    }
}