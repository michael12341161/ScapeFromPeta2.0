using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

public class JumpscarePeta : MonoBehaviour
{
    public static JumpscarePeta Instance { get; private set; }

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
    [Tooltip("Scene to load after the jumpscare finishes (e.g., main menu or game over scene).")]
    public string gameOverSceneName = "gameover";
    [Tooltip("Hold black screen briefly before scene switch (in seconds).")]
    public float blackHoldSeconds = 0.25f;

    // Runtime-created UI and playback components
    Canvas _canvas;
    RawImage _rawImage;
    Image _fallbackImage;
    AudioSource _audio;
    VideoPlayer _videoPlayer;

    // Cached refs to disable visuals/audio on game over
    DarkVision _darkVision;

    bool _isPlaying;
    bool _videoPrepared;
    bool _videoPrepareFailed;
    public bool IsPlaying => _isPlaying;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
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
        // Canvas root
        var canvasGO = new GameObject("JumpscareCanvas");
        canvasGO.transform.SetParent(transform, false);
        _canvas = canvasGO.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        // Fullscreen black background to hide everything and block input
        var bgGO = new GameObject("BG");
        bgGO.transform.SetParent(canvasGO.transform, false);
        var bgImg = bgGO.AddComponent<Image>();
        bgImg.color = Color.black;
        bgImg.raycastTarget = true;
        var bgRect = bgGO.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero; bgRect.anchorMax = Vector2.one; bgRect.offsetMin = Vector2.zero; bgRect.offsetMax = Vector2.zero;

        // Video surface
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

        // Audio
        _audio = videoGO.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.volume = volume;

        // Video
        _videoPlayer = videoGO.AddComponent<VideoPlayer>();
        _videoPlayer.playOnAwake = false;
        _videoPlayer.isLooping = false;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _audio);

        // Start hidden until triggered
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

    public static void TriggerJumpscareGameOver(VideoClip overrideClip = null)
    {
        if (Instance == null)
        {
            var go = new GameObject("JumpscareGameOver");
            Instance = go.AddComponent<JumpscarePeta>();
        }
        if (overrideClip != null)
        {
            Instance.jumpscareClip = overrideClip;
            Instance._videoPrepared = false;
            Instance._videoPrepareFailed = false;
        }
        if (!Instance._isPlaying) Instance.StartCoroutine(Instance.PlayRoutine());
    }

    IEnumerator PlayRoutine()
    {
        if (_isPlaying) yield break;
        _isPlaying = true;

        // Disable player input/movement if available
        var player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            var playerMovement = player.GetComponent<PlayerMovement>();
            if (playerMovement != null) playerMovement.enabled = false;
            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null) rb.velocity = Vector2.zero;
        }

        // Force darkness overlay to full black and keep it during jumpscare
        try
        {
            if (_darkVision == null)
            {
                _darkVision = FindObjectOfType<DarkVision>();
            }
            if (_darkVision != null)
            {
                _darkVision.EnableDarkness();
                _darkVision.SetDarkness(1f); // full black
                // Disable darkvision script to prevent it from changing the darkness back
                _darkVision.enabled = false;
            }
            // Also disable its overlay canvas if present so it can't reveal flashlight holes
            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null) overlay.SetActive(false);
        }
        catch { }

        // Stop all gameplay audio immediately (music, SFX, proximity sounds)
        try
        {
            // Stop SoundManager if present
            if (SoundManager.instance != null)
            {
                var smAs = SoundManager.instance.GetComponent<AudioSource>();
                if (smAs != null) smAs.Stop();
            }
            // Stop any other AudioSources in the scene except our jumpscare audio, and hard-mute them
            var allSources = FindObjectsOfType<AudioSource>();
            foreach (var src in allSources)
            {
                if (src == null) continue;
                if (_audio != null && ReferenceEquals(src, _audio)) continue;
                src.Stop();
                src.mute = true;
            }
        }
        catch { }

        _canvas.enabled = true;
        _audio.volume = volume;

        bool playedVisualSequence = false;
        if (WebGLVideoUtility.HasAnyConfiguredVideoSource(jumpscareVideoFileName, jumpscareClip, jumpscareExternalUrl))
        {
            if (!_videoPrepared && !_videoPrepareFailed)
                yield return CoPreloadJumpscareVideo();

            // Ensure the overlay stays above everything, and that any flashlight/extra lights on the player are disabled
            try
            {
                // Disable common light/flashlight-like components under the player hierarchy
                if (player != null)
                {
                    var behaviours = player.GetComponentsInChildren<Behaviour>(true);
                    foreach (var b in behaviours)
                    {
                        if (b == null || ReferenceEquals(b, _darkVision)) continue;
                        // Heuristic: disable typical light components or custom flashlight scripts by name
                        string bn = b.GetType().Name.ToLower();
                        if (bn.Contains("light") || bn.Contains("flash") || bn.Contains("torch"))
                        {
                            b.enabled = false;
                        }
                    }
                }

                // Globally disable Lights in scene (3D Light and URP 2D Light2D if present)
                var unityLights = FindObjectsOfType<Light>();
                foreach (var l in unityLights) if (l != null) l.enabled = false;

                System.Type light2DType = System.Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
                if (light2DType == null)
                    light2DType = System.Type.GetType("UnityEngine.Experimental.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
                if (light2DType != null)
                {
                    var objs = UnityEngine.Object.FindObjectsOfType(typeof(Behaviour));
                    foreach (var o in objs)
                    {
                        var beh = o as Behaviour;
                        if (beh == null) continue;
                        if (beh.GetType() == light2DType || beh.GetType().Name == "Light2D")
                        {
                            beh.enabled = false;
                        }
                    }
                }
            }
            catch { }

            // Disable gameplay scripts and animators to stop all updates behind the jumpscare
            try
            {
                // Disable common gameplay behaviours
                var toDisable = new System.Type[] { typeof(EnemyController), typeof(Touch), typeof(PlayerMovement), typeof(CameraController), typeof(GroundPhysicsOptimizer) };
                foreach (var typeToDisable in toDisable)
                {
                    var comps = UnityEngine.Object.FindObjectsOfType(typeToDisable) as UnityEngine.Object[];
                    if (comps == null) continue;
                    foreach (var c in comps)
                    {
                        var beh = c as Behaviour;
                        if (beh == null) continue;
                        if (_canvas != null && (beh.transform == _canvas.transform || beh.transform.IsChildOf(_canvas.transform))) continue;
                        beh.enabled = false;
                    }
                }
                // Disable all Animators except those under our jumpscare canvas
                var anims = FindObjectsOfType<Animator>();
                foreach (var an in anims)
                {
                    if (an == null) continue;
                    bool underCanvas = _canvas != null && (an.transform == _canvas.transform || an.transform.IsChildOf(_canvas.transform));
                    if (!underCanvas) an.enabled = false;
                }
            }
            catch { }

            if (_videoPrepared && WebGLVideoUtility.TryPlayPreparedVideo(_videoPlayer, "Peta jumpscare", HandleVideoFailure))
            {
                bool playbackStarted = false;
                yield return WebGLVideoUtility.ConfirmPlaybackStarted(
                    _videoPlayer,
                    playbackStartTimeoutSeconds,
                    "Peta jumpscare",
                    delegate { playbackStarted = true; },
                    HandleVideoFailure);

                if (playbackStarted)
                {
                    playedVisualSequence = true;
                    double length = _videoPlayer.length > 0 ? _videoPlayer.length : (jumpscareClip != null && jumpscareClip.length > 0 ? jumpscareClip.length : 1.5);
                    float timeElapsed = 0f;
                    while (timeElapsed < (float)length && _videoPlayer.isPlaying)
                    {
                        timeElapsed += Time.deltaTime;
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
                yield return new WaitForSeconds(blackHoldSeconds);
        }

        // Small post-hold
        yield return new WaitForSeconds(blackHoldSeconds);

        // Load Game Over / Main menu scene
        bool loaded = false;
        if (!string.IsNullOrEmpty(gameOverSceneName))
        {
            try
            {
                var sc = SceneController.instance;
                if (sc != null) sc.LoadScene(gameOverSceneName);
                else SceneManager.LoadScene(gameOverSceneName);
                loaded = true;
            }
            catch { /* ignore and fallback */ }
        }
        if (!loaded)
        {
            var current = SceneManager.GetActiveScene().name;
            SceneManager.LoadScene(current);
        }

        // Ensure darkness remains on black after loading game over
        try
        {
            if (_darkVision == null)
            {
                _darkVision = FindObjectOfType<DarkVision>();
            }
            if (_darkVision != null)
            {
                _darkVision.EnableDarkness();
                _darkVision.SetDarkness(1f);
            }
        }
        catch { }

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
            "Peta jumpscare",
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
            false);
    }
}
