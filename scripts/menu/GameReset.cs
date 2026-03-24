using UnityEngine;
using UnityEngine.SceneManagement;

// Centralized reset to make a "Play Again" start as a fresh boot.
// Safe to call from any scene (e.g., GameOver screen) before loading the main gameplay scene.
public static class GameReset
{
    // Call this to reset all gameplay systems/state.
    public static void FullReset()
    {
        // 0) Pre-flight: ensure unpaused, arm light reset, stop coroutines/invokes
        try { Time.timeScale = 1f; } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        try { CancelAllInvokesAndCoroutines(); } catch {}

        // 1) Clear gameplay persistence/state (last exit spawn)
        // Key/keycard reset removed.
        try
        {
            // Also clear all PlayerPrefs to mimic first launch
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
        }
        catch {}

        try
        {
            // Clear SceneController one-shot exit spawn and ids so the player uses normal spawn
            SceneController.SetLastExitDoorId("");
        }
        catch {}

        // 2) Tear down jumpscare/overlays so they don't leak into the next run
        try
        {
            if (JumpscarePeta.Instance != null)
            {
                Object.Destroy(JumpscarePeta.Instance.gameObject);
            }
        }
        catch {}

        try
        {
            // Remove Darkness overlay canvas if it was created and persisted
            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null) Object.Destroy(overlay);
        }
        catch {}

        // 2.5) Purge DontDestroyOnLoad singletons so next run is a clean boot
        try { PurgeDontDestroyOnLoadExceptLightReset(); } catch {}

        // 3) Audio reset
        try
        {
            // Unmute and re-enable all sources
            var allSources = Object.FindObjectsOfType<AudioSource>();
            foreach (var src in allSources)
            {
                if (src == null) continue;
                src.mute = false;
                if (!src.enabled) src.enabled = true;
                // Do not play immediately; just ensure clean state
                src.Stop();
            }
            // If there is a persistent music/SFX manager, stop and remove it to mimic cold start
            if (SoundManager.instance != null)
            {
                var go = SoundManager.instance.gameObject;
                var asrc = go.GetComponent<AudioSource>();
                if (asrc != null) asrc.Stop();
                Object.Destroy(go);
            }
        }
        catch {}

        // 4) Despawn other persistent runtime helpers so they rebuild cleanly on next scene load
        try
        {
            // Ground physics optimizer (runtime) is created with a specific name
            var gpo = GameObject.Find("GroundPhysicsOptimizer (Runtime)");
            if (gpo != null) Object.Destroy(gpo);
        }
        catch {}

        // 5) Reset player common components if already present (useful when reloading into same process)
        try
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
            if (player != null)
            {
                // Re-enable typical scripts and physics in case they were disabled
                var pm = player.GetComponent<PlayerMovement>();
                if (pm != null)
                {
                    pm.enabled = true;
                    // Flashlight will remain OFF: animator flags cleared below and all player lights disabled.
                }
                var anim = player.GetComponent<Animator>();
                if (anim != null)
                {
                    anim.enabled = true;
                    // Reset common movement booleans for a neutral idle state
                    anim.SetBool("walk", false);
                    anim.SetBool("run", false);
                    anim.SetBool("walkf", false);
                    anim.SetBool("runf", false);
                    anim.SetBool("idlef", false);
                    anim.SetBool("grounded", true);
                }
                var rb = player.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.simulated = true;
                    rb.velocity = Vector2.zero;
                    rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                }
                // Restore any lights/flashlight-like components under the player
                try
                {
                    // Re-enable built-in Light components
                    var unityLights = player.GetComponentsInChildren<Light>(true);
                    foreach (var l in unityLights) if (l != null) l.enabled = false;

                    // Re-enable URP 2D Light2D if present without hard dependency
                    System.Type light2DType = System.Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
                    if (light2DType == null)
                        light2DType = System.Type.GetType("UnityEngine.Experimental.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
                    if (light2DType != null)
                    {
                        var behaviours = player.GetComponentsInChildren<Behaviour>(true);
                        foreach (var b in behaviours)
                        {
                            if (b == null) continue;
                            if (b.GetType() == light2DType || b.GetType().Name == "Light2D")
                                b.enabled = false;
                        }
                    }

                    // Heuristic: re-enable custom flashlight/torch scripts by name
                    var behs = player.GetComponentsInChildren<Behaviour>(true);
                    foreach (var b in behs)
                    {
                        if (b == null) continue;
                        string n = b.GetType().Name.ToLowerInvariant();
                        if (n.Contains("flash") || n.Contains("torch") || n.Contains("lamp") || n.Contains("light"))
                        {
                            b.enabled = false;
                        }
                    }
                }
                catch {}
                // Re-enable colliders
                var pCols = player.GetComponentsInChildren<Collider2D>(true);
                foreach (var c in pCols) if (c != null) c.enabled = true;
            }
        }
        catch {}

        // 6) Optionally force-release unused assets to dodge any stale refs
        try { Resources.UnloadUnusedAssets(); } catch {}
        try { System.GC.Collect(); } catch {}

        // 7) Ensure time scale isn't paused
        try { Time.timeScale = 1f; } catch {}
    }

    // Stop all invokes and coroutines on behaviours in loaded scenes and DontDestroyOnLoad.
    static void CancelAllInvokesAndCoroutines()
    {
        var behaviours = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
        foreach (var mb in behaviours)
        {
            if (mb == null) continue;
            var go = mb.gameObject;
            var sc = go.scene;
            if ((sc.IsValid() && sc.isLoaded) || sc.name == "DontDestroyOnLoad")
            {
                try { mb.CancelInvoke(); } catch {}
                try { mb.StopAllCoroutines(); } catch {}
            }
        }
    }

    // Destroy all DontDestroyOnLoad scene GameObjects except LightResetEnforcer so next run is a clean boot.
    static void PurgeDontDestroyOnLoadExceptLightReset()
    {
        var all = Resources.FindObjectsOfTypeAll<GameObject>();
        foreach (var go in all)
        {
            if (go == null) continue;
            var sc = go.scene;
            if (!sc.IsValid() || sc.name != "DontDestroyOnLoad") continue;
            if (go.GetComponent<LightResetEnforcer>() != null) continue;
            Object.Destroy(go);
        }
    }
}
