using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Creates a red, soft, billboarded aura that surrounds the entire enemy.
// Attach to the enemy root GameObject. It generates a child SpriteRenderer with
// a procedurally created radial gradient texture sized to the enemy's bounds.
[DisallowMultipleComponent]
public class RedAuraSurround : MonoBehaviour
{
    [Header("Aura Appearance")]
    [Tooltip("Aura color (alpha controls transparency).")]
    public Color auraColor = new Color(1f, 0f, 0f, 0.6f);

    [Tooltip("Overall size multiplier relative to the enemy bounds.")]
    [Range(0.5f, 3f)] public float sizeMultiplier = 1.4f;

    [Tooltip("Softness of the edge (0 = hard edge, 1 = very soft).")]
    [Range(0.1f, 0.99f)] public float edgeSoftness = 0.9f;

    [Tooltip("Texture resolution for the radial gradient. Higher = smoother but more memory.")]
    [Range(64, 1024)] public int textureSize = 256;

    [Header("Behavior")]
    [Tooltip("Continuously re-evaluate enemy bounds to keep aura size accurate.")]
    public bool continuouslyRecalculate = true;

    [Tooltip("Include inactive children when calculating bounds.")]
    public bool includeInactiveChildren = true;

    [Tooltip("Keep the aura facing the main camera.")]
    public bool billboardToCamera = true;

    [Tooltip("Offset for sorting order relative to a parent SpriteRenderer (if any). Negative puts aura behind.")]
    public int sortingOrderOffset = -1;

    [Header("Pulse")]
    [Tooltip("Enable a gentle pulsing effect on the aura size.")]
    public bool pulse = false;

    [Tooltip("Pulsing speed in cycles per second.")]
    [Range(0f, 10f)] public float pulseSpeed = 1.5f;

    [Tooltip("Pulsing amplitude as a fraction of base size.")]
    [Range(0f, 0.5f)] public float pulseAmplitude = 0.08f;

    [Header("Visibility by Player Distance")]
    [Tooltip("Transform of the player. If null, will try to find a GameObject tagged 'Player'.")]
    public Transform player;

    [Tooltip("Distance at which the aura starts to fade out. Between fadeMinDistance and fadeMaxDistance it linearly fades.")]
    public float fadeMinDistance = 8f;

    [Tooltip("Maximum distance at which the aura is fully visible. Beyond fadeMaxDistance it is hidden.")]
    public float fadeMaxDistance = 15f;

    [Tooltip("If no player is found, keep aura visible instead of forcing it hidden.")]
    public bool showWhenPlayerMissing = true;

    [Tooltip("Smoothly interpolate alpha changes over time.")]
    public bool smoothFade = true;

    [Tooltip("Speed of smoothing toward target alpha.")]
    public float fadeLerpSpeed = 10f;

    [Header("Optimization")]
    [Tooltip("How often to recalculate distance (seconds). Higher = less CPU, lower = more responsive.")]
    public float distanceCheckInterval = 0.08f;

    [Tooltip("Extra buffer to prevent flicker near fadeMaxDistance (hysteresis).")]
    public float hideHysteresis = 0.5f;

    [Header("Integration")]
    [Tooltip("If true, aura visibility follows EnemyController's active state and ignores start/duration timers.")]
    public bool followEnemyController = true;

    private GameObject _auraGO;
    private Transform _auraT;
    private SpriteRenderer _auraSR;
    private Sprite _auraSprite;
    private Texture2D _auraTex;
    private Camera _cam;
    private Vector3 _baseScale = Vector3.one;
    private float _currentAlpha = -1f; // sentinel to force initial apply

    // Cached / throttled distance state
    private float _nextDistanceCheckTime;
    private float _targetAlpha;
    private float _fadeMinSqr;
    private float _fadeMaxSqr;
    private float _hideMaxSqr;

    // Cache our RB once to avoid repeated GetComponent calls
    private Rigidbody2D _rb2d;

    private void Awake()
    {
        _rb2d = GetComponent<Rigidbody2D>();
        EnsureAuraObject();
        RebuildAuraNow();
        TryAssignPlayerIfNull();

        RecomputeDistanceCache();
        _nextDistanceCheckTime = 0f;
        _targetAlpha = 0f;
    }

    private void Start()
    {
        if (_cam == null) _cam = Camera.main;
        TryAssignPlayerIfNull();
        RecomputeDistanceCache();
    }

    private void OnEnable()
    {
        // Ensure references are valid after scene/area transitions
        if (_cam == null) _cam = Camera.main;
        TryAssignPlayerIfNull();
        RecomputeDistanceCache();

        _nextDistanceCheckTime = 0f;
        _targetAlpha = 0f;

        // Force initial alpha recompute on next update
        _currentAlpha = -1f;

        // Start hidden; we will fade in smoothly.
        SetAuraAlphaImmediate(0f);
        if (_auraSR != null) _auraSR.enabled = false;
    }

    private void LateUpdate()
    {
        // If configured to follow EnemyController, hide aura whenever enemy is despawned.
        // (We cache Rigidbody2D in Awake to avoid GetComponent in the hot path.)
        if (followEnemyController)
        {
            if (_rb2d != null && !_rb2d.simulated)
            {
                // Ensure it never stays visible after the enemy vanishes.
                _targetAlpha = 0f;
                ApplyFade(Time.deltaTime);
                return;
            }
        }

        if (billboardToCamera)
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam != null && _auraT != null)
            {
                _auraT.rotation = Quaternion.LookRotation(_cam.transform.forward, Vector3.up);
            }
        }

        if (pulse && _auraT != null)
        {
            float p = 1f + Mathf.Sin(Time.time * Mathf.PI * 2f * pulseSpeed) * pulseAmplitude;
            _auraT.localScale = _baseScale * p;
        }

        if (continuouslyRecalculate)
        {
            ResizeToBounds();
        }

        UpdateVisibilityByDistance();
    }

#if UNITY_EDITOR
    private bool _editorRebuildQueued;

    private void OnValidate()
    {
        // Queue the rebuild to the next editor update to avoid invalid operations during validation
        if (_editorRebuildQueued) return;
        _editorRebuildQueued = true;
        UnityEditor.EditorApplication.delayCall += EditorRebuild;
    }

    private void EditorRebuild()
    {
        // Component may have been destroyed before the delayed call executes
        if (this == null) return;
        _editorRebuildQueued = false;

        EnsureAuraObject();
        BuildOrUpdateTexture();
        ApplyColor();
        ResizeToBounds();

        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(gameObject);
        }
    }
#endif

    // Public API to force an immediate rebuild
    public void RebuildAuraNow()
    {
        EnsureAuraObject();
        BuildOrUpdateTexture();
        ApplyColor();
        ResizeToBounds();
    }

    private void EnsureAuraObject()
    {
        if (_auraGO != null) return;

        _auraGO = new GameObject("RedAura_Surround");
        _auraGO.hideFlags = HideFlags.DontSaveInBuild | HideFlags.DontSaveInEditor;
        _auraT = _auraGO.transform;

#if UNITY_EDITOR
        // If editing a prefab asset in the editor, do not parent to the prefab asset root
        if (!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabAsset(gameObject))
        {
            // Leave it unparented to avoid data corruption; it will be cleaned up by OnDestroy
            _auraT.SetParent(null, false);
        }
        else
#endif
        {
            _auraT.SetParent(transform, false);
        }

        _auraT.localPosition = Vector3.zero;
        _auraT.localRotation = Quaternion.identity;
        _auraT.localScale = Vector3.one;

        _auraSR = _auraGO.AddComponent<SpriteRenderer>();
        _auraSR.drawMode = SpriteDrawMode.Simple;
        _auraSR.sortingOrder = 0;
        _auraSR.enabled = false; // start disabled to avoid any initial frame flash

        // Try to inherit sorting layer/order from a parent SpriteRenderer if present
        var parentSR = GetComponentInChildren<SpriteRenderer>(includeInactiveChildren);
        if (parentSR != null && parentSR.gameObject != _auraGO)
        {
            _auraSR.sortingLayerID = parentSR.sortingLayerID;
            _auraSR.sortingOrder = parentSR.sortingOrder + sortingOrderOffset;
        }
    }

    private void BuildOrUpdateTexture()
    {
        textureSize = Mathf.Clamp(textureSize, 64, 2048);
        if (_auraTex == null || _auraTex.width != textureSize || _auraTex.height != textureSize)
        {
            if (_auraTex != null)
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) DestroyImmediate(_auraTex);
                else Destroy(_auraTex);
#else
                Destroy(_auraTex);
#endif
            }
            _auraTex = new Texture2D(textureSize, textureSize, TextureFormat.ARGB32, mipChain: true, linear: false);
            _auraTex.wrapMode = TextureWrapMode.Clamp;
            _auraTex.filterMode = FilterMode.Bilinear;
        }

        // Generate radial alpha gradient: alpha = 1 at center, -> 0 at edges with softness
        float center = (textureSize - 1) * 0.5f;
        float maxR = center; // normalized to texture radius
        float soft = Mathf.Clamp01(edgeSoftness);

        var cols = new Color32[textureSize * textureSize];
        for (int y = 0; y < textureSize; y++)
        {
            float dy = (y - center) / maxR;
            for (int x = 0; x < textureSize; x++)
            {
                float dx = (x - center) / maxR;
                float r = Mathf.Sqrt(dx * dx + dy * dy); // 0..~1
                // Fade starts at soft radius and goes to 0 at edge
                float a = Mathf.Clamp01(1f - Mathf.InverseLerp(soft, 1f, r));
                byte alpha = (byte)Mathf.RoundToInt(a * 255f);
                cols[y * textureSize + x] = new Color32(255, 255, 255, alpha);
            }
        }

        _auraTex.SetPixels32(cols);
        _auraTex.Apply(updateMipmaps: true, makeNoLongerReadable: false);

        // Create/update sprite
        if (_auraSprite == null)
        {
            _auraSprite = Sprite.Create(_auraTex, new Rect(0, 0, textureSize, textureSize), new Vector2(0.5f, 0.5f), pixelsPerUnit: textureSize);
        }
        else
        {
            // Recreate to update PPU if texture size changed
            _auraSprite = Sprite.Create(_auraTex, new Rect(0, 0, textureSize, textureSize), new Vector2(0.5f, 0.5f), pixelsPerUnit: textureSize);
        }

        _auraSR.sprite = _auraSprite;
    }

    private void ApplyColor()
    {
        if (_auraSR != null)
        {
            // Preserve current runtime alpha; default to 0 to avoid flashes during setup
            var c = auraColor;
            float preserved = (_currentAlpha >= 0f) ? _currentAlpha : 0f;
            c.a = preserved;
            _auraSR.color = c;
        }
    }

    private void ResizeToBounds()
    {
        if (_auraT == null) return;

        var hasBounds = TryGetCombinedBounds(out Bounds bounds);
        if (!hasBounds)
        {
            _auraT.localScale = Vector3.zero;
            return;
        }

        // Position the aura in the center of all renderers
        Vector3 localCenter = transform.InverseTransformPoint(bounds.center);
        _auraT.localPosition = new Vector3(localCenter.x, localCenter.y, 0f);

        // Sprite is 1 unit in size at scale = 1 (since PPU == textureSize and sprite size == 1x1 world unit)
        float radiusXY = Mathf.Max(bounds.extents.x, bounds.extents.y);
        float diameter = Mathf.Max(0.001f, radiusXY * 2f * sizeMultiplier);

        _baseScale = new Vector3(diameter, diameter, 1f);
        _auraT.localScale = _baseScale;
    }

    private bool TryGetCombinedBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool hasAny = false;

        var renderers = GetComponentsInChildren<Renderer>(includeInactiveChildren);
        foreach (var r in renderers)
        {
            if (r == null) continue;
            if (_auraGO != null && r.gameObject == _auraGO) continue; // ignore our own aura sprite

            if (!hasAny)
            {
                bounds = r.bounds;
                hasAny = true;
            }
            else
            {
                bounds.Encapsulate(r.bounds);
            }
        }

        // If no 3D renderers found, try 2D sprites specifically
        if (!hasAny)
        {
            var srs = GetComponentsInChildren<SpriteRenderer>(includeInactiveChildren);
            foreach (var sr in srs)
            {
                if (sr == null) continue;
                if (_auraSR != null && sr == _auraSR) continue;

                if (!hasAny)
                {
                    bounds = sr.bounds;
                    hasAny = true;
                }
                else
                {
                    bounds.Encapsulate(sr.bounds);
                }
            }
        }

        return hasAny;
    }

    private void TryAssignPlayerIfNull()
    {
        if (player != null) return;

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p == null) p = GameObject.Find("Player");

        if (p == null)
        {
            var pm = FindObjectOfType<PlayerMovement>();
            if (pm != null) p = pm.gameObject;
        }

        if (p != null) player = p.transform;
    }

    private void UpdateVisibilityByDistance()
    {
        if (_auraSR == null) return;

        // Resolve player if needed (tag-based, but not every frame once set)
        if (player == null)
            TryAssignPlayerIfNull();

        // If no player, either stay visible (fallback) or hide, based on setting.
        if (player == null)
        {
            _targetAlpha = showWhenPlayerMissing ? auraColor.a : 0f;
            ApplyFade(Time.deltaTime);
            return;
        }

        // Throttle distance checks to reduce CPU.
        // Still fade every frame for smooth visuals.
        if (Time.time >= _nextDistanceCheckTime)
        {
            _nextDistanceCheckTime = Time.time + Mathf.Max(0.02f, distanceCheckInterval);

            // Use squared distance (avoids sqrt)
            Vector2 a = transform.position;
            Vector2 b = player.position;
            float sqrDist = (a - b).sqrMagnitude;

            // Hysteresis: once hidden, require a little closer than fadeMaxDistance to show again.
            // This prevents flicker when hovering near the boundary.
            if (_currentAlpha <= 0.01f)
            {
                if (sqrDist >= _hideMaxSqr)
                {
                    _targetAlpha = 0f;
                }
                else
                {
                    _targetAlpha = ComputeTargetAlphaFromSqrDistance(sqrDist);
                }
            }
            else
            {
                _targetAlpha = ComputeTargetAlphaFromSqrDistance(sqrDist);
            }
        }

        ApplyFade(Time.deltaTime);
    }

    private void SetAuraAlphaImmediate(float a)
    {
        _currentAlpha = a;
        if (_auraSR != null)
        {
            var c = _auraSR.color;
            c.a = a;
            _auraSR.color = c;
        }
    }

    private void RecomputeDistanceCache()
    {
        fadeMinDistance = Mathf.Max(0f, fadeMinDistance);
        fadeMaxDistance = Mathf.Max(fadeMinDistance + 0.001f, fadeMaxDistance);
        distanceCheckInterval = Mathf.Clamp(distanceCheckInterval, 0.02f, 0.5f);
        hideHysteresis = Mathf.Max(0f, hideHysteresis);

        _fadeMinSqr = fadeMinDistance * fadeMinDistance;
        _fadeMaxSqr = fadeMaxDistance * fadeMaxDistance;
        float hideMax = fadeMaxDistance + hideHysteresis;
        _hideMaxSqr = hideMax * hideMax;
    }

    private float ComputeTargetAlphaFromSqrDistance(float sqrDist)
    {
        // Hidden beyond fadeMax
        if (sqrDist >= _fadeMaxSqr)
            return 0f;

        // Full visible at/inside fadeMin
        if (sqrDist <= _fadeMinSqr)
            return auraColor.a;

        // Linear fade between min and max based on real distance.
        // We keep sqrt only in this narrow band; the expensive part is avoided at far distances.
        float dist = Mathf.Sqrt(sqrDist);
        float t = Mathf.InverseLerp(fadeMaxDistance, fadeMinDistance, dist);
        return Mathf.Lerp(0f, auraColor.a, t);
    }

    private void ApplyFade(float dt)
    {
        if (_auraSR == null) return;

        if (_currentAlpha < 0f)
            _currentAlpha = 0f;

        float newAlpha = smoothFade
            ? Mathf.Lerp(_currentAlpha, _targetAlpha, dt * Mathf.Max(0.01f, fadeLerpSpeed))
            : _targetAlpha;

        if (!Mathf.Approximately(newAlpha, _currentAlpha))
        {
            var c = _auraSR.color;
            c.a = newAlpha;
            _auraSR.color = c;
            _currentAlpha = newAlpha;
        }

        // Only toggle renderer when crossing the threshold (prevents constant enable/disable flicker)
        bool shouldEnable = _currentAlpha > 0.01f;
        if (_auraSR.enabled != shouldEnable)
            _auraSR.enabled = shouldEnable;
    }

    private void OnDestroy()
    {
        // Clean up generated assets
        if (_auraGO != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) DestroyImmediate(_auraGO);
            else Destroy(_auraGO);
#else
            Destroy(_auraGO);
#endif
        }
        if (_auraSprite != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) DestroyImmediate(_auraSprite);
            else Destroy(_auraSprite);
#else
            Destroy(_auraSprite);
#endif
        }
        if (_auraTex != null)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) DestroyImmediate(_auraTex);
            else Destroy(_auraTex);
#else
            Destroy(_auraTex);
#endif
        }
    }
}
