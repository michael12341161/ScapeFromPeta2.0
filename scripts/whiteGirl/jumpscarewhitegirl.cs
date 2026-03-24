using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

[DisallowMultipleComponent]
public class jumpscarewhitegirl : MonoBehaviour
{
    private struct AudioSourceState
    {
        public AudioSource Source;
        public bool WasMuted;
        public bool WasPlaying;
    }

    public static jumpscarewhitegirl Instance { get; private set; }

    [Header("Video Settings")]
    [Tooltip("Legacy clip reference used only to infer the StreamingAssets file name when the field below is blank.")]
    public VideoClip jumpscareClip;
    [Tooltip("MP4 file name inside Assets/StreamingAssets/Videos. If blank, the legacy clip name is used.")]
    [SerializeField] private string jumpscareVideoFileName = string.Empty;
    [Tooltip("Optional HTTPS fallback URL used if hosted StreamingAssets playback fails.")]
    [SerializeField] private string jumpscareExternalUrl = string.Empty;

    [Range(0f, 1f)] public float volume = 1f;
    [SerializeField, Min(0.5f)] private float videoPrepareTimeoutSeconds = 10f;
    [SerializeField, Min(0.1f)] private float playbackStartTimeoutSeconds = 1.5f;

    [Header("Timing")]
    [Tooltip("Hold black screen briefly before returning to gameplay (seconds).")]
    public float blackHoldSeconds = 0.3f;

    [Header("Jumpscare Fallback")]
    [SerializeField] private Sprite[] fallbackSprites;
    [SerializeField] private AudioClip fallbackAudioClip;
    [SerializeField, Min(1f)] private float fallbackFrameRate = 12f;
    [SerializeField, Min(0.1f)] private float fallbackMinimumDuration = 1.5f;

    private Canvas _canvas;
    private RawImage _rawImage;
    private Image _fallbackImage;
    private AudioSource _audio;
    private VideoPlayer _videoPlayer;

    private DarkVision _darkVision;
    private bool _isPlaying;
    private bool _videoPrepared;
    private bool _videoPrepareFailed;
    private readonly List<AudioSourceState> _audioStates = new List<AudioSourceState>();

    public bool IsPlaying => _isPlaying;

    private const string DarknessOverlayCanvasName = "DarknessOverlayCanvas";

    private void Awake()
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

    private void Start()
    {
        if (!WebGLVideoUtility.HasAnyConfiguredVideoSource(jumpscareVideoFileName, jumpscareClip, jumpscareExternalUrl))
            return;

        StartCoroutine(CoPreloadJumpscareVideo());
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        CleanupVideoSurface();
    }

    private void BuildOverlay()
    {
        if (_canvas != null)
            return;

        var canvasGO = new GameObject("JumpscareWhiteGirlCanvas", typeof(RectTransform));
        canvasGO.transform.SetParent(transform, false);

        _canvas = canvasGO.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        var bgGO = new GameObject("BG", typeof(RectTransform));
        bgGO.transform.SetParent(canvasGO.transform, false);
        var bgImage = bgGO.AddComponent<Image>();
        bgImage.color = Color.black;
        var bgRect = bgGO.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        var vidGO = new GameObject("Video", typeof(RectTransform));
        vidGO.transform.SetParent(canvasGO.transform, false);
        _rawImage = vidGO.AddComponent<RawImage>();
        var vidRect = vidGO.GetComponent<RectTransform>();
        vidRect.anchorMin = Vector2.zero;
        vidRect.anchorMax = Vector2.one;
        vidRect.offsetMin = Vector2.zero;
        vidRect.offsetMax = Vector2.zero;

        var fallbackGO = new GameObject("Fallback", typeof(RectTransform));
        fallbackGO.transform.SetParent(canvasGO.transform, false);
        _fallbackImage = fallbackGO.AddComponent<Image>();
        _fallbackImage.enabled = false;
        var fallbackRect = fallbackGO.GetComponent<RectTransform>();
        fallbackRect.anchorMin = Vector2.zero;
        fallbackRect.anchorMax = Vector2.one;
        fallbackRect.offsetMin = Vector2.zero;
        fallbackRect.offsetMax = Vector2.zero;

        _audio = vidGO.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.volume = volume;

        _videoPlayer = vidGO.AddComponent<VideoPlayer>();
        _videoPlayer.playOnAwake = false;
        _videoPlayer.isLooping = false;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _audio);

        _canvas.enabled = false;
    }

    private void CleanupVideoSurface()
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
        TriggerJumpscare(overrideClip);
    }

    public static void TriggerJumpscareOnly(VideoClip overrideClip = null)
    {
        TriggerJumpscare(overrideClip);
    }

    private static void TriggerJumpscare(VideoClip overrideClip)
    {
        if (Instance == null)
        {
            var go = new GameObject("JumpscareWhiteGirl");
            Instance = go.AddComponent<jumpscarewhitegirl>();
        }

        if (overrideClip != null)
        {
            Instance.jumpscareClip = overrideClip;
            Instance._videoPrepared = false;
            Instance._videoPrepareFailed = false;
        }

        if (!Instance._isPlaying)
        {
            Instance.StartCoroutine(Instance.PlayRoutine());
        }
    }

    private IEnumerator PlayRoutine()
    {
        if (_isPlaying) yield break;
        _isPlaying = true;
        bool shouldEnableDarkVision = !Generator.IsPoweredOn;

        var player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            var pm = player.GetComponent<PlayerMovement>();
            if (pm != null) pm.enabled = false;

            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null) rb.velocity = Vector2.zero;
        }

        try
        {
            PrepareDarkVisionForJumpscare(shouldEnableDarkVision);
        }
        catch { }

        try
        {
            CacheAndMuteAudio();
        }
        catch { }

        _canvas.enabled = true;
        _audio.volume = volume;

        bool playedVisualSequence = false;
        if (WebGLVideoUtility.HasAnyConfiguredVideoSource(jumpscareVideoFileName, jumpscareClip, jumpscareExternalUrl))
        {
            if (!_videoPrepared && !_videoPrepareFailed)
                yield return CoPreloadJumpscareVideo();

            if (_videoPrepared && WebGLVideoUtility.TryPlayPreparedVideo(_videoPlayer, "White Girl jumpscare", HandleVideoFailure))
            {
                bool playbackStarted = false;
                yield return WebGLVideoUtility.ConfirmPlaybackStarted(
                    _videoPlayer,
                    playbackStartTimeoutSeconds,
                    "White Girl jumpscare",
                    delegate { playbackStarted = true; },
                    HandleVideoFailure);

                if (playbackStarted)
                {
                    playedVisualSequence = true;
                    double len = _videoPlayer.length > 0 ? _videoPlayer.length : (jumpscareClip != null && jumpscareClip.length > 0 ? jumpscareClip.length : 1.5d);
                    float timer = 0f;
                    while (timer < (float)len && _videoPlayer.isPlaying)
                    {
                        timer += Time.deltaTime;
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

        yield return new WaitForSeconds(blackHoldSeconds);

        CleanupAfterJumpscare();
        RestoreGameplay(player, shouldEnableDarkVision);

        _isPlaying = false;
    }

    private IEnumerator CoPreloadJumpscareVideo()
    {
        yield return WebGLVideoUtility.PrepareVideo(
            _videoPlayer,
            _rawImage,
            jumpscareVideoFileName,
            jumpscareClip,
            false,
            _audio,
            videoPrepareTimeoutSeconds,
            "White Girl jumpscare",
            delegate
            {
                _videoPrepared = true;
                _videoPrepareFailed = false;
            },
            HandleVideoFailure,
            jumpscareExternalUrl);
    }

    private void HandleVideoFailure(string message)
    {
        _videoPrepared = false;
        _videoPrepareFailed = true;
        CleanupVideoSurface();
    }

    private bool HasFallbackSequence()
    {
        return (fallbackSprites != null && fallbackSprites.Length > 0) || fallbackAudioClip != null;
    }

    private IEnumerator PlayFallbackSequence()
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

    private void CacheAndMuteAudio()
    {
        _audioStates.Clear();

        foreach (var src in FindObjectsOfType<AudioSource>())
        {
            if (src == null) continue;
            if (_audio != null && src == _audio) continue;

            _audioStates.Add(new AudioSourceState
            {
                Source = src,
                WasMuted = src.mute,
                WasPlaying = src.isPlaying
            });

            if (src.isPlaying)
                src.Pause();

            src.mute = true;
        }
    }

    private void CleanupAfterJumpscare()
    {
        if (_videoPlayer != null && _videoPlayer.isPlaying)
            _videoPlayer.Stop();

        if (_audio != null)
            _audio.Stop();

        if (_rawImage != null)
            _rawImage.texture = null;

        CleanupVideoSurface();

        if (_canvas != null)
            _canvas.enabled = false;

        RestoreAudio();
    }

    private void RestoreGameplay(GameObject player, bool shouldEnableDarkVision)
    {
        if (player == null)
            player = GameObject.FindGameObjectWithTag("Player");

        if (player != null)
        {
            var pm = player.GetComponent<PlayerMovement>();
            if (pm != null)
                pm.enabled = true;

            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
                rb.velocity = Vector2.zero;
        }

        RestoreDarkVision(shouldEnableDarkVision);
    }

    private void RestoreAudio()
    {
        for (int i = 0; i < _audioStates.Count; i++)
        {
            var state = _audioStates[i];
            if (state.Source == null)
                continue;

            state.Source.mute = state.WasMuted;

            if (state.WasPlaying)
                state.Source.UnPause();
        }

        _audioStates.Clear();
    }

    private void PrepareDarkVisionForJumpscare(bool shouldEnableDarkVision)
    {
        if (_darkVision == null)
            _darkVision = FindObjectOfType<DarkVision>();

        var overlay = FindDarknessOverlayCanvas();

        if (_darkVision != null)
        {
            if (shouldEnableDarkVision)
            {
                _darkVision.EnableDarkness();
                _darkVision.SetDarkness(1f);
            }
            else
            {
                _darkVision.DisableDarkness();
            }

            _darkVision.enabled = false;
        }

        if (overlay != null)
            overlay.SetActive(false);
    }

    private void RestoreDarkVision(bool shouldEnableDarkVision)
    {
        try
        {
            if (_darkVision == null)
                _darkVision = FindObjectOfType<DarkVision>();

            var overlay = FindDarknessOverlayCanvas();

            if (_darkVision != null)
            {
                if (shouldEnableDarkVision)
                {
                    _darkVision.enabled = true;
                    _darkVision.EnableDarkness();
                }
                else
                {
                    _darkVision.DisableDarkness();
                    _darkVision.enabled = false;
                }
            }

            if (overlay != null)
                overlay.SetActive(shouldEnableDarkVision);
        }
        catch { }
    }

    private GameObject FindDarknessOverlayCanvas()
    {
        var canvases = Resources.FindObjectsOfTypeAll<Canvas>();
        for (int i = 0; i < canvases.Length; i++)
        {
            var canvas = canvases[i];
            if (canvas == null)
                continue;

            if (canvas.name != DarknessOverlayCanvasName)
                continue;

            if (!canvas.gameObject.scene.IsValid())
                continue;

            return canvas.gameObject;
        }

        return null;
    }
}
