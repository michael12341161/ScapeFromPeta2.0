using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Exit trigger.
/// Requires a key (any key or a specific key id). When the player exits:
/// - Plays a short video clip
/// - Then loads StartScene (victory)
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ExitToScape : MonoBehaviour
{

    [Header("Victory Video")]
    [Tooltip("Legacy clip reference used only to infer the StreamingAssets file name when the field below is blank.")]
    [SerializeField] private VideoClip victoryVideo;
    [Tooltip("MP4 file name inside Assets/StreamingAssets/Videos. If blank, the legacy clip name is used.")]
    [SerializeField] private string victoryVideoFileName = string.Empty;
    [Tooltip("Optional HTTPS fallback URL used if hosted StreamingAssets playback fails.")]
    [SerializeField] private string victoryVideoExternalUrl = string.Empty;

    [Range(0f, 1f)]
    [SerializeField] private float videoVolume = 1f;

    [Tooltip("Hold black screen briefly after the video finishes (in seconds).")]
    [SerializeField] private float blackHoldSeconds = 0.25f;

    [Tooltip("Safety timeout in seconds in case the video end event doesn't fire.")]
    [SerializeField] private float videoSafetyTimeoutSeconds = 60f;
    [SerializeField, Min(0.5f)] private float videoPrepareTimeoutSeconds = 10f;
    [SerializeField, Min(0.1f)] private float playbackStartTimeoutSeconds = 1.5f;

    [Header("Trigger")]
    [SerializeField] private string playerTag = "Player";

    [Header("Door Animation")]
    [Tooltip("Animator on the escape door. Will set bool parameter 'Open' to true when the player is in range AND has the key.")]
    [SerializeField] private Animator doorAnimator;

    [Tooltip("Animator bool parameter name to open the door.")]
    [SerializeField] private string openBoolName = "Open";

    [Header("Door Open Range")]
    [Tooltip("Player must be within this world-space distance to trigger door open. Used in addition to the trigger check.")]
    [SerializeField] private float openRange = 1.5f;

    [Tooltip("Optional: delay before loading the victory scene after door opens.")]
    [SerializeField] private float exitDelaySeconds = 0.75f;

    [Header("Scene")]
    [SerializeField] private string startSceneName = "StartScene";

    private bool _playerInRange;
    private bool _doorOpened;
    private bool _exiting;
    private bool _petaDisabled;

    private Transform _playerTransform;
    private Collider2D _doorCollider;

    // Runtime-created UI and playback components (same approach as JumpscarePeta)
    private Canvas _canvas;
    private RawImage _rawImage;
    private AudioSource _audio;
    private VideoPlayer _videoPlayer;

    private bool _videoCompleted;
    private bool _videoPrepared;
    private bool _videoPrepareFailed;

    private void Awake()
    {
        // Ensure trigger collider.
        _doorCollider = GetComponent<Collider2D>();
        _doorCollider.isTrigger = true;

        if (doorAnimator == null)
            doorAnimator = GetComponent<Animator>();

        // Note: don't rely only on FindGameObjectWithTag; we capture the actual entering player in OnTriggerEnter2D.
        var playerObj = GameObject.FindGameObjectWithTag(playerTag);
        if (playerObj != null)
            _playerTransform = playerObj.transform;
    }

    private void Start()
    {
        if (!WebGLVideoUtility.HasAnyConfiguredVideoSource(victoryVideoFileName, victoryVideo, victoryVideoExternalUrl))
            return;

        BuildOverlayIfNeeded();
        StartCoroutine(CoPreloadVictoryVideo());
    }

    private void Update()
    {
        if (_exiting || !_playerInRange)
            return;

        // Door should only open when the player is near it and has the key.
        // Picking up the key only unlocks (enables) this behavior.
        TryOpenDoor();

        // Once opened, proceed to exit.
        if (_doorOpened)
            TryExit();
    }

    private bool HasRequiredKey()
    {
        // No specific key id field anymore; exit requires any collected key.
        return Key.HasAnyKey();
    }

    private void TryOpenDoor()
    {
        if (_doorOpened) return;
        if (!HasRequiredKey()) return;

        // Require distance check (range) in addition to being inside trigger.
        // Use the closest point on the door collider for more accurate distance.
        if (openRange > 0f)
        {
            if (_playerTransform == null)
                return;

            Vector2 playerPos = _playerTransform.position;
            Vector2 closest = _doorCollider != null ? _doorCollider.ClosestPoint(playerPos) : (Vector2)transform.position;
            float dist = Vector2.Distance(playerPos, closest);

            if (dist > openRange)
                return;
        }

        if (doorAnimator != null && !string.IsNullOrWhiteSpace(openBoolName))
            doorAnimator.SetBool(openBoolName, true);

        _doorOpened = true;
    }

    public void TryExit()
    {
        if (_exiting)
            return;

        // Exit remains locked without the required key.
        if (!HasRequiredKey())
            return;

        // Require the door to be opened (via animator) while player is in range.
        if (!_doorOpened)
            return;

        StartCoroutine(VictoryFlow());
    }

    private IEnumerator VictoryFlow()
    {
        _exiting = true;

        // Disable Peta Peta immediately on exit so no game-over triggers during the victory flow.
        DisablePetaForVictory();

        if (exitDelaySeconds > 0f)
            yield return new WaitForSeconds(exitDelaySeconds);

        // Turn OFF flashlight / dark vision BEFORE switching scenes.
        // Otherwise the victory/start scene can appear dark.
        try
        {
            var playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                var pAnim = playerObj.GetComponent<Animator>();
                if (pAnim != null)
                {
                    pAnim.SetBool("idlef", false);
                    pAnim.SetBool("walkf", false);
                    pAnim.SetBool("runf", false);
                }

                var lights = playerObj.GetComponentsInChildren<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                    if (lights[i] != null) lights[i].enabled = false;
            }

            var dv = FindObjectOfType<DarkVision>();
            if (dv != null)
            {
                dv.DisableDarkness();
                dv.enabled = false;
            }

            var overlay = GameObject.Find("DarknessOverlayCanvas");
            if (overlay != null) overlay.SetActive(false);
        }
        catch { /* ignore cleanup failures */ }

        // Try fade out if available.
        var fade = FindObjectOfType<FadeController>();
        if (fade != null)
        {
            fade.FadeOut();
            yield return new WaitForSeconds(0.2f);
        }

        // Play victory video (if provided), then load the next scene.
        if (WebGLVideoUtility.HasAnyConfiguredVideoSource(victoryVideoFileName, victoryVideo, victoryVideoExternalUrl))
        {
            BuildOverlayIfNeeded();

            _canvas.enabled = true;
            _audio.volume = videoVolume;

            _videoCompleted = false;
            if (!_videoPrepared && !_videoPrepareFailed)
                yield return CoPreloadVictoryVideo();

            if (_videoPrepared)
            {
                if (!WebGLVideoUtility.TryPlayPreparedVideo(_videoPlayer, "Victory video", HandleVictoryVideoFailure))
                    _videoCompleted = true;
                else
                {
                    bool playbackStarted = false;
                    yield return WebGLVideoUtility.ConfirmPlaybackStarted(
                        _videoPlayer,
                        playbackStartTimeoutSeconds,
                        "Victory video",
                        delegate { playbackStarted = true; },
                        HandleVictoryVideoFailure);

                    if (!playbackStarted)
                        _videoCompleted = true;
                }
            }
            else
            {
                _videoCompleted = true;
            }

            float startT = Time.realtimeSinceStartup;
            while (!_videoCompleted)
            {
                if (videoSafetyTimeoutSeconds > 0f && (Time.realtimeSinceStartup - startT) >= videoSafetyTimeoutSeconds)
                    break;

                yield return null;
            }

            yield return new WaitForSeconds(blackHoldSeconds);
        }

        SceneManager.LoadScene(startSceneName);
    }

    private IEnumerator CoPreloadVictoryVideo()
    {
        BuildOverlayIfNeeded();
        if (_videoPlayer == null)
            yield break;

        yield return WebGLVideoUtility.PrepareVideo(
            _videoPlayer,
            _rawImage,
            victoryVideoFileName,
            victoryVideo,
            false,
            _audio,
            videoPrepareTimeoutSeconds,
            "Victory video",
            delegate
            {
                _videoPrepared = true;
                _videoPrepareFailed = false;
            },
            HandleVictoryVideoFailure,
            victoryVideoExternalUrl);
    }

    private void DisablePetaForVictory()
    {
        if (_petaDisabled)
            return;
        _petaDisabled = true;

        // WIN SHUTDOWN: Disable all Peta Peta behaviour (movement/AI/audio)
        // so nothing keeps running during the victory video / scene transition.
        try
        {
            // Disable known Peta Peta scripts if present.
            var controllers = FindObjectsOfType<EnemyController>();
            for (int i = 0; i < controllers.Length; i++)
                if (controllers[i] != null) controllers[i].enabled = false;

            var timers = FindObjectsOfType<EnemyTimerSpawn>();
            for (int i = 0; i < timers.Length; i++)
                if (timers[i] != null) timers[i].enabled = false;

            var shakes = FindObjectsOfType<EnemyMovementShake>();
            for (int i = 0; i < shakes.Length; i++)
                if (shakes[i] != null) shakes[i].enabled = false;

            var auras = FindObjectsOfType<RedAuraSurround>();
            for (int i = 0; i < auras.Length; i++)
                if (auras[i] != null) auras[i].enabled = false;

            var touches = FindObjectsOfType<Touch>();
            for (int i = 0; i < touches.Length; i++)
                if (touches[i] != null) touches[i].enabled = false;

            // Hard-stop any enemy audio (and other peta-audio) still playing.
            // We scope it to objects that have one of the above scripts so we don't silence global music.
            for (int i = 0; i < controllers.Length; i++)
            {
                var c = controllers[i];
                if (c == null) continue;
                var sources = c.GetComponentsInChildren<AudioSource>(true);
                for (int s = 0; s < sources.Length; s++)
                {
                    if (sources[s] == null) continue;
                    sources[s].Stop();
                    sources[s].enabled = false;
                }

                // Stop any residual physics motion so enemies stop chasing immediately.
                var bodies = c.GetComponentsInChildren<Rigidbody2D>(true);
                for (int b = 0; b < bodies.Length; b++)
                {
                    if (bodies[b] == null) continue;
                    bodies[b].velocity = Vector2.zero;
                    bodies[b].angularVelocity = 0f;
                }
            }
            for (int i = 0; i < timers.Length; i++)
            {
                var t = timers[i];
                if (t == null) continue;
                var sources = t.GetComponentsInChildren<AudioSource>(true);
                for (int s = 0; s < sources.Length; s++)
                {
                    if (sources[s] == null) continue;
                    sources[s].Stop();
                    sources[s].enabled = false;
                }
            }

            // Stop any locker jumpscare looping audio on victory.
            var lockers = FindObjectsOfType<lockerjumpscare>();
            for (int i = 0; i < lockers.Length; i++)
                if (lockers[i] != null) lockers[i].StopAudio();
        }
        catch { /* ignore win shutdown failures */ }
    }

    private void BuildOverlayIfNeeded()
    {
        if (_canvas != null)
            return;

        // Canvas root
        var canvasGO = new GameObject("VictoryVideoCanvas");
        canvasGO.transform.SetParent(transform, false);
        _canvas = canvasGO.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        // Fullscreen black background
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

        // Audio
        _audio = videoGO.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.volume = videoVolume;

        // Video
        _videoPlayer = videoGO.AddComponent<VideoPlayer>();
        _videoPlayer.playOnAwake = false;
        _videoPlayer.isLooping = false;
        _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        _videoPlayer.SetTargetAudioSource(0, _audio);

        _videoPlayer.loopPointReached -= OnVictoryVideoFinished;
        _videoPlayer.loopPointReached += OnVictoryVideoFinished;

        // Start hidden until triggered
        _canvas.enabled = false;
    }

    private void CleanupVideoSurface()
    {
        if (_rawImage != null)
            _rawImage.texture = null;

        if (_videoPlayer != null)
            _videoPlayer.targetTexture = null;
    }

    private void OnVictoryVideoFinished(VideoPlayer source)
    {
        _videoCompleted = true;
    }

    private void HandleVictoryVideoFailure(string message)
    {
        _videoPrepareFailed = true;
        _videoPrepared = false;
        _videoCompleted = true;
        CleanupVideoSurface();
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = true;

        // Capture the specific player that entered this trigger to make range checks reliable.
        _playerTransform = other.transform;

        // If the player can exit, they are now safe: disable all Peta Peta logic immediately.
        if (HasRequiredKey())
            DisablePetaForVictory();
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!other.CompareTag(playerTag))
            return;

        _playerInRange = false;

        if (_playerTransform == other.transform)
            _playerTransform = null;
    }

    private void OnDestroy()
    {
        CleanupVideoSurface();
    }

}
