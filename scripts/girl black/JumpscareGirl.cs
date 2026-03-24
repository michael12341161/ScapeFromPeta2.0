using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

public class JumpscareGirl : MonoBehaviour
{
    public static JumpscareGirl Instance { get; private set; }

    [Header("Video")]
    [Tooltip("Legacy clip reference used only to infer the StreamingAssets file name when the field below is blank.")]
    public VideoClip jumpscareClip;
    [Tooltip("MP4 file name inside Assets/StreamingAssets/Videos. If blank, the legacy clip name is used.")]
    [SerializeField] private string jumpscareVideoFileName = string.Empty;
    [Tooltip("Optional HTTPS fallback URL used if hosted StreamingAssets playback fails.")]
    [SerializeField] private string jumpscareExternalUrl = string.Empty;
    [Range(0f, 1f)] public float volume = 1f;
    [SerializeField, Min(0.5f)] private float videoPrepareTimeoutSeconds = 10f;
    [SerializeField, Min(0.1f)] private float playbackStartTimeoutSeconds = 1.5f;

    [Header("Jumpscare Fallback")]
    [SerializeField] private Sprite[] fallbackSprites;
    [SerializeField] private AudioClip fallbackAudioClip;
    [SerializeField, Min(1f)] private float fallbackFrameRate = 12f;
    [SerializeField, Min(0.1f)] private float fallbackMinimumDuration = 1.5f;

    [Header("Flow")]
    [Tooltip("Hold black screen briefly before and after the jumpscare (in seconds). Uses unscaled time.")]
    public float blackHoldSeconds = 0.15f;
    [Tooltip("If true, pauses the game (Time.timeScale=0) during the jumpscare.")]
    public bool pauseGameTime = true;

    [Header("Vanish Girl After Jumpscare")]
    [Tooltip("Optional: assign the girl GameObject to destroy after the jumpscare. If left empty, use the Trigger overload to supply it at runtime.")]
    public GameObject girlToVanish;

    [Header("Disable During Jumpscare")] 
    [Tooltip("Optional behaviours to disable during the jumpscare (e.g., player movement, enemy AI). If empty, common ones will be auto-detected.")]
    public Behaviour[] behavioursToDisable;

    // Runtime-created UI and playback components
    Canvas _canvas;
    RawImage _rawImage;
    Image _fallbackImage;
    AudioSource _audio;
    VideoPlayer _videoPlayer;

    // Cache to restore state
    bool _wasTimePaused;
    float _prevTimeScale;
    bool _isPlaying;
    bool _videoPrepared;
    bool _videoPrepareFailed;
    public bool IsPlaying => _isPlaying;

    GameObject _pendingVanishGO;
    readonly List<Behaviour> _disabledBehaviours = new List<Behaviour>();

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        // Ensure this object is a root GameObject before marking as DontDestroyOnLoad
        if (transform.parent != null) transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
        BuildOverlay();
    }

    void Start()
    {
        if (!WebGLVideoUtility.HasAnyConfiguredVideoSource(jumpscareVideoFileName, jumpscareClip, jumpscareExternalUrl))
            return;

        StartCoroutine(CoPreloadJumpscareVideo());
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        CleanupVideoSurface();
    }

    void BuildOverlay()
    {
        var canvasGO = new GameObject("JumpscareGirlCanvas");
        canvasGO.transform.SetParent(transform, false);
        _canvas = canvasGO.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        var bgGO = new GameObject("BG");
        bgGO.transform.SetParent(canvasGO.transform, false);
        var bgImg = bgGO.AddComponent<Image>();
        bgImg.color = Color.black;
        bgImg.raycastTarget = true;
        var bgRect = bgGO.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero; bgRect.anchorMax = Vector2.one; bgRect.offsetMin = Vector2.zero; bgRect.offsetMax = Vector2.zero;

        var videoGO = new GameObject("Video");
        videoGO.transform.SetParent(canvasGO.transform, false);
        _rawImage = videoGO.AddComponent<RawImage>();
        var vidRect = videoGO.GetComponent<RectTransform>();
        vidRect.anchorMin = Vector2.zero; vidRect.anchorMax = Vector2.one; vidRect.offsetMin = Vector2.zero; vidRect.offsetMax = Vector2.zero;

        var fallbackGO = new GameObject("Fallback");
        fallbackGO.transform.SetParent(canvasGO.transform, false);
        _fallbackImage = fallbackGO.AddComponent<Image>();
        _fallbackImage.enabled = false;
        var fallbackRect = fallbackGO.GetComponent<RectTransform>();
        fallbackRect.anchorMin = Vector2.zero; fallbackRect.anchorMax = Vector2.one; fallbackRect.offsetMin = Vector2.zero; fallbackRect.offsetMax = Vector2.zero;

        _audio = videoGO.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.volume = volume;

        _videoPlayer = videoGO.AddComponent<VideoPlayer>();
        _videoPlayer.playOnAwake = false;
        _videoPlayer.isLooping = false;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _audio);

        _canvas.enabled = false;
    }

    void CleanupVideoSurface()
    {
        if (_rawImage != null)
        {
            _rawImage.enabled = true;
            _rawImage.texture = null;
        }

        if (_fallbackImage != null)
        {
            _fallbackImage.enabled = false;
            _fallbackImage.sprite = null;
        }

        if (_videoPlayer != null)
            _videoPlayer.targetTexture = null;
    }

    public static void Trigger(VideoClip overrideClip = null)
    {
        if (Instance == null)
        {
            var go = new GameObject("JumpscareGirl");
            Instance = go.AddComponent<JumpscareGirl>();
        }
        if (overrideClip != null)
        {
            Instance.jumpscareClip = overrideClip;
            Instance._videoPrepared = false;
            Instance._videoPrepareFailed = false;
        }
        if (!Instance._isPlaying) Instance.StartCoroutine(Instance.PlayRoutine());
    }

    // Overload: trigger and mark a target to vanish when the jumpscare completes
    public static void Trigger(GameObject toVanish)
    {
        if (Instance == null)
        {
            var go = new GameObject("JumpscareGirl");
            Instance = go.AddComponent<JumpscareGirl>();
        }
        Instance._pendingVanishGO = toVanish != null ? toVanish : Instance.girlToVanish;
        if (!Instance._isPlaying) Instance.StartCoroutine(Instance.PlayRoutine());
    }

    // Overload: trigger with clip and a target to vanish
    public static void Trigger(VideoClip overrideClip, GameObject toVanish)
    {
        if (Instance == null)
        {
            var go = new GameObject("JumpscareGirl");
            Instance = go.AddComponent<JumpscareGirl>();
        }
        if (overrideClip != null)
        {
            Instance.jumpscareClip = overrideClip;
            Instance._videoPrepared = false;
            Instance._videoPrepareFailed = false;
        }
        Instance._pendingVanishGO = toVanish != null ? toVanish : Instance.girlToVanish;
        if (!Instance._isPlaying) Instance.StartCoroutine(Instance.PlayRoutine());
    }

    IEnumerator PlayRoutine()
    {
        if (_isPlaying) yield break;
        _isPlaying = true;

        // Cache time settings
        _prevTimeScale = Time.timeScale;
        _wasTimePaused = Mathf.Approximately(Time.timeScale, 0f);

        // Pause gameplay time if configured
        if (pauseGameTime)
            Time.timeScale = 0f;

        // Mute global audio except this audio source
        AudioListener.pause = true;
        _audio.ignoreListenerPause = true;

        // Disable target behaviours during jumpscare
        DisableBehaviours(true);

        // Show overlay
        _canvas.enabled = true;
        _audio.volume = volume;

        bool playedVisualSequence = false;
        if (WebGLVideoUtility.HasAnyConfiguredVideoSource(jumpscareVideoFileName, jumpscareClip, jumpscareExternalUrl))
        {
            if (!_videoPrepared && !_videoPrepareFailed)
                yield return CoPreloadJumpscareVideo();

            // Short pre-hold on black
            yield return new WaitForSecondsRealtime(blackHoldSeconds);

            if (_videoPrepared && WebGLVideoUtility.TryPlayPreparedVideo(_videoPlayer, "Girl jumpscare", HandleVideoFailure))
            {
                bool playbackStarted = false;
                yield return WebGLVideoUtility.ConfirmPlaybackStarted(
                    _videoPlayer,
                    playbackStartTimeoutSeconds,
                    "Girl jumpscare",
                    delegate { playbackStarted = true; },
                    HandleVideoFailure);

                if (playbackStarted)
                {
                    playedVisualSequence = true;
                    double length = _videoPlayer.length > 0 ? _videoPlayer.length : (jumpscareClip != null && jumpscareClip.length > 0 ? jumpscareClip.length : 1.5);
                    float timeElapsed = 0f;
                    while (timeElapsed < (float)length && _videoPlayer.isPlaying)
                    {
                        timeElapsed += Time.unscaledDeltaTime;
                        yield return null;
                    }
                }
            }
        }

        if (!playedVisualSequence)
        {
            if (HasFallbackSequence())
                yield return PlayFallbackSequence();
            else
                yield return new WaitForSecondsRealtime(blackHoldSeconds);
        }

        // Small post-hold
        yield return new WaitForSecondsRealtime(blackHoldSeconds);

        if (_videoPlayer != null && _videoPlayer.isPlaying)
            _videoPlayer.Stop();

        if (_audio != null)
            _audio.Stop();

        CleanupVideoSurface();

        // Hide overlay and restore audio
        _canvas.enabled = false;
        RestoreAudio();

        // Re-enable behaviours and resume gameplay time
        DisableBehaviours(false);
        EnsurePlayerControlsEnabled();
        // Always restore timescale to normal gameplay
        Time.timeScale = 1f;

        // Vanish the girl after the jumpscare completes
        if (_pendingVanishGO != null)
        {
            Destroy(_pendingVanishGO);
            _pendingVanishGO = null;
        }

        _isPlaying = false;
    }

    IEnumerator CoPreloadJumpscareVideo()
    {
        yield return WebGLVideoUtility.PrepareVideo(
            _videoPlayer,
            _rawImage,
            jumpscareVideoFileName,
            jumpscareClip,
            false,
            _audio,
            videoPrepareTimeoutSeconds,
            "Girl jumpscare",
            delegate
            {
                _videoPrepared = true;
                _videoPrepareFailed = false;
            },
            HandleVideoFailure,
            jumpscareExternalUrl);
    }

    void HandleVideoFailure(string message)
    {
        _videoPrepared = false;
        _videoPrepareFailed = true;
        CleanupVideoSurface();
    }

    bool HasFallbackSequence()
    {
        return (fallbackSprites != null && fallbackSprites.Length > 0) || fallbackAudioClip != null;
    }

    IEnumerator PlayFallbackSequence()
    {
        CleanupVideoSurface();
        if (_rawImage != null)
            _rawImage.enabled = false;

        yield return WebGLSpriteSequenceFallback.Play(
            _fallbackImage,
            fallbackSprites,
            fallbackFrameRate,
            _audio,
            fallbackAudioClip,
            fallbackMinimumDuration,
            true);
    }

    void DisableBehaviours(bool disable)
    {
        if (disable)
        {
            // Build target list
            var targets = new List<Behaviour>();
            if (behavioursToDisable != null && behavioursToDisable.Length > 0)
            {
                foreach (var b in behavioursToDisable)
                {
                    if (b == null) continue;
                    if (IsUnderCanvas(b)) continue;
                    targets.Add(b);
                }
            }
            else
            {
                AddFoundBehavioursOfType<EnemyController>(targets);
                AddFoundBehavioursOfType<Touch>(targets);
                AddFoundBehavioursOfType<PlayerMovement>(targets);
                AddFoundBehavioursOfType<CameraController>(targets);
                AddFoundBehavioursOfType<GroundPhysicsOptimizer>(targets);
            }

            foreach (var beh in targets)
            {
                if (beh == null) continue;
                if (beh.enabled)
                {
                    beh.enabled = false;
                    if (!_disabledBehaviours.Contains(beh)) _disabledBehaviours.Add(beh);
                }
            }

            // Also stop player rigidbody motion while disabled
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                var rb = player.GetComponent<Rigidbody2D>();
                if (rb != null) rb.velocity = Vector2.zero;
            }
        }
        else
        {
            // Re-enable only the ones we disabled
            for (int i = 0; i < _disabledBehaviours.Count; i++)
            {
                var beh = _disabledBehaviours[i];
                if (beh != null) beh.enabled = true;
            }
            _disabledBehaviours.Clear();
        }
    }

    bool IsUnderCanvas(Behaviour b)
    {
        return _canvas != null && (b.transform == _canvas.transform || b.transform.IsChildOf(_canvas.transform));
    }

    void AddFoundBehavioursOfType<T>(List<Behaviour> list) where T : Behaviour
    {
        var comps = FindObjectsOfType<T>();
        foreach (var c in comps)
        {
            if (c == null) continue;
            if (IsUnderCanvas(c)) continue;
            list.Add(c);
        }
    }

    void RestoreAudio()
    {
        try { AudioListener.pause = false; } catch {}
        // Unmute any AudioSources that might have been muted by other systems
        try
        {
            var allSources = FindObjectsOfType<AudioSource>();
            foreach (var src in allSources)
            {
                if (src == null) continue;
                src.mute = false;
            }
        }
        catch {}
    }

    void EnsurePlayerControlsEnabled()
    {
        try
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player == null) return;
            var pm = player.GetComponent<PlayerMovement>();
            if (pm != null) pm.enabled = true;
            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.simulated = true;
                // leave velocity untouched; it will be updated by gameplay
            }
        }
        catch {}
    }
}
