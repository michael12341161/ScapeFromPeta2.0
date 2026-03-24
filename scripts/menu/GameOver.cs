using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOver : MonoBehaviour
{
    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play button click SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the Play button is clicked.")]
    [SerializeField] private AudioClip playClickSfx;

    [Tooltip("Sound played when the Exit button is clicked. If not set, Play click SFX will be used.")]
    [SerializeField] private AudioClip exitClickSfx;

    [SerializeField, Range(0f, 1f)] private float clickSfxVolume = 1f;

    [Tooltip("Delay scene loading slightly so the click SFX can be heard.")]
    [SerializeField] private bool delaySceneLoadForClick = true;

    [SerializeField, Range(0f, 0.5f)] private float clickDelaySeconds = 0.15f;

    private Coroutine _pendingLoad;
    private bool _clickConsumed;

    [Header("Background Audio (optional)")]
    [Tooltip("AudioSource used to play game over background audio. If not assigned, will try GetComponent<AudioSource>() and then the click SFX AudioSource.")]
    [SerializeField] private AudioSource bgAudioSource;

    [Tooltip("Background audio clip for the game over screen.")]
    [SerializeField] private AudioClip bgClip;

    [SerializeField, Range(0f, 1f)] private float bgVolume = 0.6f;
    [SerializeField] private bool bgLoop = true;
    [SerializeField] private bool bgPlayOnStart = true;

    [Header("Scenes")]
    [Tooltip("Main gameplay scene to load when the Play button is clicked.")]
    [SerializeField] private string mainSceneName = "502";

    [Tooltip("Start menu scene to load when the Exit button is clicked.")]
    [SerializeField] private string startMenuSceneName = "startscene";

    private void Awake()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null && Camera.main != null)
                audioSource = Camera.main.GetComponent<AudioSource>();
        }

        if (bgAudioSource == null)
        {
            bgAudioSource = GetComponent<AudioSource>();
            if (bgAudioSource == null)
                bgAudioSource = audioSource;
        }
    }

    private void Start()
    {
        PlayBackgroundAudio();
    }

    // New method for UI: call this from the Play button
    public void Play()
    {
        if (!ConsumeClickOnce())
            return;

        if (delaySceneLoadForClick && clickDelaySeconds > 0f && isActiveAndEnabled)
        {
            QueueLoadAfterClick(playClickSfx, LoadMainScene);
            return;
        }

        PlayClickSfx(playClickSfx);
        if (string.IsNullOrEmpty(mainSceneName))
            mainSceneName = SceneManager.GetActiveScene().name;

        // Reset game-wide state so the new run starts fresh
        try { GameReset.FullReset(); } catch {}
        // Arm lights-off enforcement for the next scene load and purge persistent singletons
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        try { PurgeDontDestroyOnLoadExceptLightReset(); } catch {}
        // As an extra safety, also clean up blackout/overlays
        CleanupBlackoutAndOverlays();
        PlayAgainspawn.RequestPlayAgainSpawn();

        // Prefer central scene controller if present
        var sc = FindObjectOfType<SceneController>();
        if (sc != null) sc.LoadScene(mainSceneName);
        else SceneManager.LoadScene(mainSceneName);
    }

    // Backward compatibility with existing UI bindings
    public void PlayAgainButton()
    {
        Play();
    }

    // Cleanup any persistent blackout/overlays from jumpscare before reloading scenes
    void CleanupBlackoutAndOverlays()
    {
        try
        {
            // Destroy jumpscare overlay if present
            if (JumpscarePeta.Instance != null)
            {
                Destroy(JumpscarePeta.Instance.gameObject);
            }
        }
        catch {}

        try
        {
            // Restore darkness/flashlight systems
            var dv = FindObjectOfType<DarkVision>();
            if (dv != null)
            {
                dv.enabled = true;
            }
            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null) overlay.SetActive(true);
        }
        catch {}

        // Intentionally do not force-enable scene or player lights here.
        // We want the player to re-activate their own flashlight after restart.

        try
        {
            // Unmute audio sources globally and re-enable typical movement scripts
            var allSources = FindObjectsOfType<AudioSource>();
            foreach (var src in allSources)
            {
                if (src == null) continue;
                src.mute = false;
                if (!src.enabled) src.enabled = true;
            }

            // Re-enable common gameplay scripts that might have been disabled by jumpscare
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) player = GameObject.Find("Player");
            if (player != null)
            {
                var pm = player.GetComponent<PlayerMovement>();
                if (pm != null) pm.enabled = true;
                var anim = player.GetComponent<Animator>();
                if (anim != null) anim.enabled = true;
                var rb = player.GetComponent<Rigidbody2D>();
                if (rb != null)
                {
                    rb.simulated = true;
                    if (rb.constraints != RigidbodyConstraints2D.None)
                    {
                        // ensure not frozen vertically or completely
                        rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                    }
                }
            }
        }
        catch {}
    }

    // Destroy all DontDestroyOnLoad scene GameObjects except LightResetEnforcer so next run is a clean boot.
    static void PurgeDontDestroyOnLoadExceptLightReset()
    {
        try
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
        catch {}
    }

    
    public void ExitButton()
    {
        if (!ConsumeClickOnce())
            return;

        if (delaySceneLoadForClick && clickDelaySeconds > 0f && isActiveAndEnabled)
        {
            QueueLoadAfterClick(exitClickSfx, LoadStartMenuScene);
            return;
        }

        PlayClickSfx(exitClickSfx);

        // Reset state so returning to start menu is also clean
        try { GameReset.FullReset(); } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        try { PurgeDontDestroyOnLoadExceptLightReset(); } catch {}
        CleanupBlackoutAndOverlays();

        LoadStartMenuScene();
    }

    private void PlayClickSfx(AudioClip clip)
    {
        if (audioSource == null)
            return;

        if (clip == null)
            clip = playClickSfx;

        if (clip != null)
            audioSource.PlayOneShot(clip, clickSfxVolume);
    }

    private void PlayBackgroundAudio()
    {
        if (!bgPlayOnStart || bgAudioSource == null || bgClip == null)
            return;

        bgAudioSource.clip = bgClip;
        bgAudioSource.loop = bgLoop;
        bgAudioSource.volume = bgVolume;

        if (!bgAudioSource.isPlaying)
            bgAudioSource.Play();
    }

    private bool ConsumeClickOnce()
    {
        if (_clickConsumed)
            return false;

        _clickConsumed = true;
        return true;
    }

    private void QueueLoadAfterClick(AudioClip clip, System.Action loadAction)
    {
        if (_pendingLoad != null)
            return;

        _pendingLoad = StartCoroutine(CoClickThenLoad(clip, loadAction));
    }

    private System.Collections.IEnumerator CoClickThenLoad(AudioClip clip, System.Action loadAction)
    {
        PlayClickSfx(clip);
        yield return new WaitForSeconds(clickDelaySeconds);
        _pendingLoad = null;
        loadAction?.Invoke();
    }

    private void LoadMainScene()
    {
        if (string.IsNullOrEmpty(mainSceneName))
            mainSceneName = SceneManager.GetActiveScene().name;

        // Reset game-wide state so the new run starts fresh
        try { GameReset.FullReset(); } catch {}
        // Arm lights-off enforcement for the next scene load and purge persistent singletons
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        try { PurgeDontDestroyOnLoadExceptLightReset(); } catch {}
        // As an extra safety, also clean up blackout/overlays
        CleanupBlackoutAndOverlays();
        PlayAgainspawn.RequestPlayAgainSpawn();

        // Prefer central scene controller if present
        var sc = FindObjectOfType<SceneController>();
        if (sc != null) sc.LoadScene(mainSceneName);
        else SceneManager.LoadScene(mainSceneName);
    }

    private void LoadStartMenuScene()
    {
        // Reset state so returning to start menu is also clean
        try { GameReset.FullReset(); } catch {}
        try { LightResetEnforcer.ArmForNextLoad(); } catch {}
        try { PurgeDontDestroyOnLoadExceptLightReset(); } catch {}
        CleanupBlackoutAndOverlays();

        var sc = FindObjectOfType<SceneController>();
        if (sc != null) sc.LoadScene(startMenuSceneName);
        else SceneManager.LoadScene(startMenuSceneName);
    }
}
