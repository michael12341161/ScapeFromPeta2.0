using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

public class StartGame : MonoBehaviour
{
    [Header("Audio (optional)")]
    [Tooltip("AudioSource used to play button click SFX. If not assigned, will try GetComponent<AudioSource>() and then Camera.main.")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Sound played when the Play button is clicked.")]
    [SerializeField] private AudioClip clickSfx;

    [SerializeField, Range(0f, 1f)] private float clickSfxVolume = 1f;

    [Header("Background Audio (optional)")]
    [Tooltip("AudioSource used to play start menu background audio. If not assigned, will try GetComponent<AudioSource>() and then the click SFX AudioSource.")]
    [SerializeField] private AudioSource bgAudioSource;

    [Tooltip("Background audio clip for the start menu.")]
    [SerializeField] private AudioClip bgClip;

    [SerializeField, Range(0f, 1f)] private float bgVolume = 0.6f;
    [SerializeField] private bool bgLoop = true;
    [SerializeField] private bool bgPlayOnStart = true;

    [Header("Scene")]
    [SerializeField] private string sceneToLoad = "5th";

    [Header("Play Button Delay")]
    [Tooltip("Play button GameObject to reveal after a delay.")]
    [SerializeField] private GameObject playButton;

    [Tooltip("Seconds to wait before showing the Play button.")]
    [SerializeField, Min(0f)] private float playButtonDelay = 3f;

    [Header("Background Video (optional)")]
    [Tooltip("Legacy clip reference used only to infer the StreamingAssets file name when the field below is blank.")]
    [SerializeField] private VideoClip bgVideoClip;

    [Tooltip("MP4 file name inside Assets/StreamingAssets/Videos. If blank, the legacy clip name is used.")]
    [SerializeField] private string bgVideoFileName = string.Empty;
    [Tooltip("Optional HTTPS fallback URL used if hosted StreamingAssets playback fails.")]
    [SerializeField] private string bgVideoExternalUrl = string.Empty;

    [Tooltip("Optional VideoPlayer to reuse. If null, one is created at runtime.")]
    [SerializeField] private VideoPlayer bgVideoPlayer;

    [Tooltip("Optional RawImage target for the video. If null, a fullscreen background canvas will be created.")]
    [SerializeField] private RawImage bgVideoTarget;
    [Tooltip("Optional UI Text shown when the intro video cannot be loaded on the current host.")]
    [SerializeField] private Text bgVideoStatusText;

    [SerializeField] private bool bgVideoPlayOnStart = true;
    [SerializeField] private bool bgVideoLoop = true;
    [Tooltip("Try to start the intro video automatically when StartScene loads. Works best when video audio is disabled.")]
    [SerializeField] private bool bgVideoAutoplayOnSceneStart = true;

    [Tooltip("If enabled, video audio will play through the audio source below (or one created at runtime).")]
    [SerializeField] private bool bgVideoEnableAudio = false;

    [SerializeField, Range(0f, 1f)] private float bgVideoVolume = 0.6f;
    [SerializeField, Min(0.5f)] private float bgVideoPrepareTimeoutSeconds = 10f;
    [SerializeField, Min(0.1f)] private float bgVideoPlaybackStartTimeoutSeconds = 1.5f;


    private static bool s_clickConsumed;
    private Canvas _bgVideoCanvas;
    private RawImage _bgVideoRawImage;
    private bool _bgVideoPrepared;
    private bool _bgVideoPrepareStarted;
    private bool _bgVideoPrepareFailed;
    private bool _bgVideoPendingUserInteractionPlay;
    private bool _bgVideoAutoplayRequested;
    private bool _bgVideoPlaybackAttemptRunning;

    private void Awake()
    {
        s_clickConsumed = false;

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
        SetBackgroundVideoStatus(string.Empty);
        StartCoroutine(CoShowPlayButtonAfterDelay());
        PlayBackgroundAudio();
        if (bgVideoPlayOnStart)
            QueueBackgroundVideoPlayback(false, bgVideoAutoplayOnSceneStart);
    }

    private void Update()
    {
        TryPlayPreparedBackgroundVideo();
    }

    private void OnDestroy()
    {
        CleanupBackgroundVideoSurface();
    }

    public void PlayClick()
    {
        if (s_clickConsumed)
            return;

        s_clickConsumed = true;
        WebGLVideoUserInteractionGate.RegisterUserInteraction();

        if (audioSource != null && clickSfx != null)
            audioSource.PlayOneShot(clickSfx, clickSfxVolume);

        SceneManager.LoadScene(sceneToLoad);
    }

    private IEnumerator CoShowPlayButtonAfterDelay()
    {
        if (playButton == null || playButtonDelay <= 0f)
            yield break;

        playButton.SetActive(false);
        yield return new WaitForSeconds(playButtonDelay);
        playButton.SetActive(true);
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

    public void PlayBackgroundVideo()
    {
        QueueBackgroundVideoPlayback(true, false);
    }

    private void QueueBackgroundVideoPlayback(bool registerInteraction, bool allowAutoplay)
    {
        if (registerInteraction)
            WebGLVideoUserInteractionGate.RegisterUserInteraction();

        if (!WebGLVideoUtility.HasAnyConfiguredVideoSource(bgVideoFileName, bgVideoClip, bgVideoExternalUrl))
            return;

        SetBackgroundVideoStatus(string.Empty);
        EnsureBackgroundVideoObjects();
        if (bgVideoPlayer == null)
            return;

        _bgVideoPendingUserInteractionPlay = true;
        _bgVideoAutoplayRequested = _bgVideoAutoplayRequested || allowAutoplay;

        if (!_bgVideoPrepareStarted)
            StartCoroutine(CoPrepareBackgroundVideo());

        TryPlayPreparedBackgroundVideo();
    }

    private IEnumerator CoPrepareBackgroundVideo()
    {
        _bgVideoPrepareStarted = true;
        _bgVideoPrepareFailed = false;

        EnsureBackgroundVideoObjects();
        if (bgVideoPlayer == null)
            yield break;

        AudioSource videoAudioSource = GetBackgroundVideoAudioSource();
        yield return WebGLVideoUtility.PrepareVideo(
            bgVideoPlayer,
            _bgVideoRawImage,
            bgVideoFileName,
            bgVideoClip,
            bgVideoLoop,
            videoAudioSource,
            bgVideoPrepareTimeoutSeconds,
            "Start menu background video",
            delegate
            {
                SetBackgroundVideoStatus(string.Empty);
                _bgVideoPrepared = true;
                TryPlayPreparedBackgroundVideo();
            },
            HandleBackgroundVideoFailure,
            bgVideoExternalUrl);
    }

    private void EnsureBackgroundVideoObjects()
    {
        if (bgVideoTarget != null)
        {
            _bgVideoRawImage = bgVideoTarget;
            EnsureRawImageFullscreen(_bgVideoRawImage);
            WebGLVideoUtility.ClearTargetImage(_bgVideoRawImage);
        }

        if (bgVideoPlayer == null && _bgVideoRawImage != null)
            bgVideoPlayer = _bgVideoRawImage.GetComponent<VideoPlayer>();

        bool needsAutoCanvas = bgVideoPlayer == null && _bgVideoRawImage == null;
        if (needsAutoCanvas)
            BuildBackgroundVideoCanvas();

        if (bgVideoPlayer == null && _bgVideoRawImage != null)
            bgVideoPlayer = _bgVideoRawImage.GetComponent<VideoPlayer>();

        if (bgVideoPlayer == null && _bgVideoRawImage != null)
            bgVideoPlayer = _bgVideoRawImage.gameObject.AddComponent<VideoPlayer>();
    }

    private void BuildBackgroundVideoCanvas()
    {
        if (_bgVideoCanvas != null)
            return;

        var canvasGO = new GameObject("StartMenuVideoCanvas");
        canvasGO.transform.SetParent(transform, false);
        _bgVideoCanvas = canvasGO.AddComponent<Canvas>();
        _bgVideoCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _bgVideoCanvas.sortingOrder = -10;
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        var videoGO = new GameObject("Video");
        videoGO.transform.SetParent(canvasGO.transform, false);
        _bgVideoRawImage = videoGO.AddComponent<RawImage>();
        _bgVideoRawImage.raycastTarget = false;
        EnsureRawImageFullscreen(_bgVideoRawImage);
        WebGLVideoUtility.ClearTargetImage(_bgVideoRawImage);
    }

    private void EnsureRawImageFullscreen(RawImage rawImage)
    {
        if (rawImage == null)
            return;

        var rect = rawImage.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private AudioSource GetBackgroundVideoAudioSource()
    {
        if (!bgVideoEnableAudio || bgVideoPlayer == null)
            return null;

        var videoAudioSource = bgVideoPlayer.GetComponent<AudioSource>();
        if (videoAudioSource == null)
            videoAudioSource = bgVideoPlayer.gameObject.AddComponent<AudioSource>();

        videoAudioSource.playOnAwake = false;
        videoAudioSource.volume = bgVideoVolume;
        return videoAudioSource;
    }

    private void TryPlayPreparedBackgroundVideo()
    {
        if (!_bgVideoPendingUserInteractionPlay || !_bgVideoPrepared || _bgVideoPrepareFailed)
            return;

        if (bgVideoPlayer == null || bgVideoPlayer.isPlaying || _bgVideoPlaybackAttemptRunning)
            return;

        if (_bgVideoAutoplayRequested)
        {
            _bgVideoAutoplayRequested = false;
            StartCoroutine(CoTryAutoplayBackgroundVideo());
            return;
        }

        if (!WebGLVideoUserInteractionGate.HasUserInteracted)
            return;

        StartCoroutine(CoStartBackgroundVideoAfterInteraction());
    }

    private void HandleBackgroundVideoFailure(string message)
    {
        _bgVideoPrepareFailed = true;
        _bgVideoPendingUserInteractionPlay = false;
        CleanupBackgroundVideoSurface();

        if (WebGLVideoUtility.IsHostedOnUnityPlay() &&
            string.IsNullOrWhiteSpace(bgVideoExternalUrl) &&
            string.IsNullOrWhiteSpace(WebGLVideoUtility.GetConfiguredGlobalExternalBaseUrl()))
        {
            SetBackgroundVideoStatus("Unity Play is not serving hosted StreamingAssets videos. Set Bg Video External Url or fill Assets/Resources/WebGLVideoHostingSettings.json.");
        }
        else
            SetBackgroundVideoStatus("Intro video failed to load.");
    }

    private IEnumerator CoTryAutoplayBackgroundVideo()
    {
        _bgVideoPlaybackAttemptRunning = true;
        _bgVideoPendingUserInteractionPlay = false;

        bgVideoPlayer.Play();

        float deadline = Time.realtimeSinceStartup + bgVideoPlaybackStartTimeoutSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (bgVideoPlayer != null && bgVideoPlayer.isPlaying)
            {
                _bgVideoPlaybackAttemptRunning = false;
                yield break;
            }

            yield return null;
        }

        Debug.LogWarning("[WebGLVideo] Start menu background video: autoplay was blocked, waiting for user interaction.");
        if (bgVideoPlayer != null && bgVideoPlayer.isPlaying)
            bgVideoPlayer.Stop();

        _bgVideoPendingUserInteractionPlay = true;
        _bgVideoPlaybackAttemptRunning = false;
    }

    private IEnumerator CoStartBackgroundVideoAfterInteraction()
    {
        _bgVideoPlaybackAttemptRunning = true;
        _bgVideoPendingUserInteractionPlay = false;

        if (!WebGLVideoUtility.TryPlayPreparedVideo(bgVideoPlayer, "Start menu background video", HandleBackgroundVideoFailure))
        {
            _bgVideoPendingUserInteractionPlay = true;
            _bgVideoPlaybackAttemptRunning = false;
            yield break;
        }

        bool playbackStarted = false;
        yield return WebGLVideoUtility.ConfirmPlaybackStarted(
            bgVideoPlayer,
            bgVideoPlaybackStartTimeoutSeconds,
            "Start menu background video",
            delegate { playbackStarted = true; },
            HandleBackgroundVideoFailure);

        if (!playbackStarted)
            _bgVideoPendingUserInteractionPlay = true;

        _bgVideoPlaybackAttemptRunning = false;
    }

    private void CleanupBackgroundVideoSurface()
    {
        WebGLVideoUtility.ClearTargetImage(_bgVideoRawImage);

        if (bgVideoPlayer != null)
            bgVideoPlayer.targetTexture = null;
    }

    private void SetBackgroundVideoStatus(string message)
    {
        if (bgVideoStatusText == null)
            return;

        bool hasMessage = !string.IsNullOrWhiteSpace(message);
        bgVideoStatusText.text = hasMessage ? message : string.Empty;
        bgVideoStatusText.gameObject.SetActive(hasMessage);
    }
}
