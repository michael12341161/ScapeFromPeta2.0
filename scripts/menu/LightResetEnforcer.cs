using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

// Ensures all lights start OFF after a restart until gameplay explicitly enables them (e.g., flashlight toggle).
// Disables built-in Light and URP 2D Light2D components globally for a short settling period after each scene load
// when armed via ArmForNextLoad().
[DefaultExecutionOrder(-10000)]
public class LightResetEnforcer : MonoBehaviour
{
    private static LightResetEnforcer _instance;
    private static bool _armed;
    [Tooltip("How many frames to enforce disabling lights after a scene load.")]
    [SerializeField] private int enforceFrames = 10;

    [Tooltip("Disable all Light/Light2D components globally when armed.")]
    [SerializeField] private bool disableGlobalLights = true;

    public static void ArmForNextLoad()
    {
        _armed = true;
        EnsureInstance();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (_instance != null) return;
        var go = new GameObject("LightResetEnforcer (Runtime)");
        _instance = go.AddComponent<LightResetEnforcer>();
        DontDestroyOnLoad(go);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!_armed) return;
        StopAllCoroutines();
        StartCoroutine(EnforceCR());
    }

    private IEnumerator EnforceCR()
    {
        // Enforce for a few frames to defeat scripts that enable lights in Awake/Start
        for (int i = 0; i < Mathf.Max(1, enforceFrames); i++)
        {
            if (disableGlobalLights)
            {
                DisableAllLightsGlobal();
            }
            else
            {
                DisablePlayerLightsOnly();
            }
            yield return null;
        }
        _armed = false;
    }

    private void DisablePlayerLightsOnly()
    {
        var player = FindPlayer();
        if (player == null) return;
        // Built-in Light
        var lights = player.GetComponentsInChildren<Light>(true);
        foreach (var l in lights) if (l != null) l.enabled = false;
        // URP Light2D via reflection
        var behs = player.GetComponentsInChildren<Behaviour>(true);
        foreach (var b in behs)
        {
            if (b == null) continue;
            string n = b.GetType().Name;
            if (n == "Light2D") b.enabled = false;
            var nl = n.ToLowerInvariant();
            if (nl.Contains("flash") || nl.Contains("torch") || nl.Contains("lamp") || nl.Contains("light"))
                b.enabled = false;
        }
    }

    private void DisableAllLightsGlobal()
    {
        // Built-in Light
        var all = FindSceneObjectsOfType<Light>(true);
        foreach (var l in all) if (l != null) l.enabled = false;
        // URP Light2D via reflection (scan behaviours)
        var objs = FindSceneObjectsOfType<Behaviour>(true);
        foreach (var b in objs)
        {
            if (b == null) continue;
            var t = b.GetType();
            if (t.Name == "Light2D") b.enabled = false;
        }
    }

    // Cross-version helper: find scene objects with optional includeInactive support in older Unity.
    private static T[] FindSceneObjectsOfType<T>(bool includeInactive) where T : Object
    {
#if UNITY_2020_1_OR_NEWER
        return Object.FindObjectsOfType<T>(includeInactive);
#else
        if (!includeInactive)
            return Object.FindObjectsOfType<T>();
        var results = new System.Collections.Generic.List<T>();
        var all = Resources.FindObjectsOfTypeAll<T>();
        foreach (var obj in all)
        {
            var comp = obj as Component;
            GameObject go = comp != null ? comp.gameObject : obj as GameObject;
            if (go == null) continue;
            var sc = go.scene;
            if (sc.IsValid() && sc.isLoaded)
                results.Add(obj);
        }
        return results.ToArray();
#endif
    }

    private GameObject FindPlayer()
    {
        GameObject player = null;
        try { player = GameObject.FindGameObjectWithTag("Player"); } catch { }
        if (player == null) player = GameObject.Find("Player");
        return player;
    }
}
