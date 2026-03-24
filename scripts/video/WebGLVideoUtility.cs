using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

public static class WebGLVideoUtility
{
    [Serializable]
    private class GlobalHostingConfig
    {
        public string externalBaseUrl = string.Empty;
    }

    public const string DefaultVideoFolder = "Videos";
    public const int RecommendedMaxWidth = 1280;
    public const int RecommendedMaxHeight = 720;
    public const int RecommendedMaxFrameRate = 30;
    private const string GlobalHostingConfigResourcePath = "WebGLVideoHostingSettings";
    private static readonly Regex HostedStreamingAssetsUrlRegex = new Regex(@"streamingAssetsUrl""?\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool s_globalHostingConfigLoaded;
    private static string s_globalExternalBaseUrl;
    private static bool s_loggedStreamingAssetsBaseUrl;
    private static bool s_attemptedHostedStreamingAssetsDiscovery;
    private static string s_discoveredHostedStreamingAssetsBaseUrl;

    public static string ResolveVideoFileName(string configuredFileName, VideoClip legacyClip = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredFileName))
            return EnsureMp4Extension(configuredFileName.Trim());

        if (legacyClip != null && !string.IsNullOrWhiteSpace(legacyClip.name))
            return legacyClip.name.Trim() + ".mp4";

        return string.Empty;
    }

    public static bool HasAnyConfiguredVideoSource(string configuredFileName, VideoClip legacyClip, string externalFallbackUrl)
    {
        string resolvedFileName = ResolveVideoFileName(configuredFileName, legacyClip);
        return !string.IsNullOrEmpty(resolvedFileName)
            || !string.IsNullOrWhiteSpace(ResolveEffectiveExternalUrl(externalFallbackUrl, resolvedFileName));
    }

    public static string EnsureMp4Extension(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return string.Empty;

        string normalized = fileName.Trim().Replace("\\", "/");
        string extension = Path.GetExtension(normalized);
        if (string.IsNullOrEmpty(extension))
            return normalized + ".mp4";

        if (!extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
            return normalized.Substring(0, normalized.Length - extension.Length) + ".mp4";

        return normalized;
    }

    public static string BuildStreamingAssetsVideoUrl(string fileName, string subfolder = DefaultVideoFolder)
    {
        string normalizedFileName = EnsureMp4Extension(fileName).TrimStart('/');
        string basePath = ResolveStreamingAssetsBaseUrl();
        string normalizedFolder = string.IsNullOrWhiteSpace(subfolder)
            ? string.Empty
            : subfolder.Trim().Replace("\\", "/").Trim('/');

        if (string.IsNullOrEmpty(normalizedFolder))
            return basePath + "/" + normalizedFileName;

        return basePath + "/" + normalizedFolder + "/" + normalizedFileName;
    }

    public static bool IsHostedOnUnityPlay()
    {
        if (string.IsNullOrWhiteSpace(Application.absoluteURL))
            return false;

        Uri pageUri;
        if (!Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out pageUri))
            return false;

        return pageUri.Host.IndexOf("play.unity.com", StringComparison.OrdinalIgnoreCase) >= 0
            || pageUri.Host.IndexOf("struckd.com", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static string GetConfiguredGlobalExternalBaseUrl()
    {
        EnsureGlobalHostingConfigLoaded();
        return s_globalExternalBaseUrl;
    }

    public static void ConfigureForUrlPlayback(VideoPlayer videoPlayer, AudioSource audioSource, bool isLooping)
    {
        if (videoPlayer == null)
            return;

        videoPlayer.playOnAwake = false;
        videoPlayer.source = VideoSource.Url;
        videoPlayer.renderMode = VideoRenderMode.APIOnly;
        videoPlayer.targetTexture = null;
        videoPlayer.isLooping = isLooping;
        videoPlayer.waitForFirstFrame = true;
        videoPlayer.skipOnDrop = false;

        if (audioSource == null)
        {
            videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
            return;
        }

        audioSource.playOnAwake = false;
        audioSource.loop = false;

        // WebGL video playback is backed by the browser media pipeline.
        // Direct audio output is the most reliable mode for hosted playback there.
        if (Application.platform == RuntimePlatform.WebGLPlayer)
        {
            videoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
            videoPlayer.controlledAudioTrackCount = 1;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetDirectAudioMute(0, audioSource.mute);
            videoPlayer.SetDirectAudioVolume(0, Mathf.Clamp01(audioSource.volume));
            return;
        }

        videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
        videoPlayer.controlledAudioTrackCount = 1;
        videoPlayer.EnableAudioTrack(0, true);
        videoPlayer.SetTargetAudioSource(0, audioSource);
    }

    public static IEnumerator PrepareVideo(
        VideoPlayer videoPlayer,
        RawImage targetImage,
        string configuredFileName,
        VideoClip legacyClip,
        bool isLooping,
        AudioSource audioSource,
        float timeoutSeconds,
        string logContext,
        Action onPrepared,
        Action<string> onFailure,
        string externalFallbackUrl = null,
        string subfolder = DefaultVideoFolder)
    {
        if (videoPlayer == null)
        {
            ReportFailure(logContext, "VideoPlayer is missing.", onFailure);
            yield break;
        }

        yield return EnsureHostedStreamingAssetsBaseUrlResolved(timeoutSeconds, logContext);

        string resolvedFileName = ResolveVideoFileName(configuredFileName, legacyClip);
        List<string> candidateUrls = BuildCandidateUrls(resolvedFileName, externalFallbackUrl, subfolder);
        if (candidateUrls.Count == 0)
        {
            ReportFailure(logContext, "No video URL candidates were configured.", onFailure);
            yield break;
        }

        ConfigureForUrlPlayback(videoPlayer, audioSource, isLooping);
        ClearTargetImage(targetImage);

        string lastFailureMessage = null;
        for (int i = 0; i < candidateUrls.Count; i++)
        {
            string url = candidateUrls[i];

            if (videoPlayer.isPlaying)
                videoPlayer.Stop();

            if (videoPlayer.isPrepared && string.Equals(videoPlayer.url, url, StringComparison.OrdinalIgnoreCase))
            {
                BindPreparedTexture(targetImage, videoPlayer);
                if (onPrepared != null)
                    onPrepared();
                yield break;
            }

            if (IsStreamingAssetsCandidate(url, resolvedFileName, subfolder))
            {
                string localPath = TryBuildLocalStreamingAssetsPath(resolvedFileName, subfolder);
                if (!string.IsNullOrEmpty(localPath) && !File.Exists(localPath))
                {
                    lastFailureMessage = "Missing StreamingAssets video: " + localPath;
                    Debug.LogWarning("[WebGLVideo] " + logContext + ": " + lastFailureMessage);
                    continue;
                }
            }

            bool shouldSkipCandidate = false;
            string validationFailureMessage = null;
            yield return ValidateVideoUrlCandidate(url, logContext, timeoutSeconds, delegate(bool skip, string validationMessage)
            {
                shouldSkipCandidate = skip;
                validationFailureMessage = validationMessage;
            });

            if (shouldSkipCandidate)
            {
                lastFailureMessage = validationFailureMessage;
                Debug.LogWarning("[WebGLVideo] " + logContext + ": candidate rejected before prepare: " + url + " | " + validationFailureMessage);
                continue;
            }

            videoPlayer.url = url;

            bool prepared = false;
            bool failed = false;
            string failureMessage = null;

            VideoPlayer.EventHandler onPrepareCompleted = delegate(VideoPlayer source)
            {
                prepared = true;
                BindPreparedTexture(targetImage, source);
            };

            VideoPlayer.ErrorEventHandler onErrorReceived = delegate(VideoPlayer source, string message)
            {
                failed = true;
                failureMessage = message;
            };

            videoPlayer.prepareCompleted += onPrepareCompleted;
            videoPlayer.errorReceived += onErrorReceived;
            videoPlayer.Prepare();

            float deadline = timeoutSeconds > 0f
                ? Time.realtimeSinceStartup + timeoutSeconds
                : float.PositiveInfinity;

            while (!prepared && !failed && Time.realtimeSinceStartup < deadline)
                yield return null;

            videoPlayer.prepareCompleted -= onPrepareCompleted;
            videoPlayer.errorReceived -= onErrorReceived;

            if (prepared)
            {
                BindPreparedTexture(targetImage, videoPlayer);
                if (onPrepared != null)
                    onPrepared();
                yield break;
            }

            if (string.IsNullOrEmpty(failureMessage))
                failureMessage = "Timed out while preparing " + url + ".";

            lastFailureMessage = failureMessage;
            Debug.LogWarning("[WebGLVideo] " + logContext + ": candidate failed: " + url + " | " + failureMessage);
        }

        ClearTargetImage(targetImage);
        ReportFailure(logContext, string.IsNullOrEmpty(lastFailureMessage) ? "All video URL candidates failed." : lastFailureMessage, onFailure);
    }

    public static bool TryPlayPreparedVideo(VideoPlayer videoPlayer, string logContext, Action<string> onFailure)
    {
        if (videoPlayer == null)
        {
            ReportFailure(logContext, "VideoPlayer is missing.", onFailure);
            return false;
        }

        if (!videoPlayer.isPrepared)
        {
            ReportFailure(logContext, "Video was not prepared before playback.", onFailure);
            return false;
        }

        if (!WebGLVideoUserInteractionGate.HasUserInteracted)
        {
            ReportFailure(logContext, "Playback is blocked until the player clicks, taps, or presses a key.", onFailure);
            return false;
        }

        videoPlayer.Play();
        return true;
    }

    public static IEnumerator ConfirmPlaybackStarted(
        VideoPlayer videoPlayer,
        float timeoutSeconds,
        string logContext,
        Action onStarted,
        Action<string> onFailure)
    {
        if (videoPlayer == null)
        {
            ReportFailure(logContext, "VideoPlayer is missing.", onFailure);
            yield break;
        }

        float deadline = timeoutSeconds > 0f
            ? Time.realtimeSinceStartup + timeoutSeconds
            : Time.realtimeSinceStartup + 1f;

        while (Time.realtimeSinceStartup < deadline)
        {
            if (videoPlayer.isPlaying)
            {
                if (onStarted != null)
                    onStarted();
                yield break;
            }

            yield return null;
        }

        ReportFailure(logContext, "Playback never started after Play() was called.", onFailure);
    }

    public static void BindPreparedTexture(RawImage targetImage, VideoPlayer videoPlayer)
    {
        if (targetImage == null || videoPlayer == null)
            return;

        targetImage.enabled = true;
        targetImage.color = Color.white;
        targetImage.texture = videoPlayer.texture;
    }

    public static void ClearTargetImage(RawImage targetImage)
    {
        if (targetImage == null)
            return;

        targetImage.texture = null;
        Color color = targetImage.color;
        color.a = 0f;
        targetImage.color = color;
        targetImage.enabled = false;
    }

    private static string TryBuildLocalStreamingAssetsPath(string fileName, string subfolder)
    {
        string basePath = Application.streamingAssetsPath;
        if (string.IsNullOrEmpty(basePath) || basePath.Contains("://"))
            return null;

        string root = string.IsNullOrWhiteSpace(subfolder)
            ? basePath
            : Path.Combine(basePath, subfolder);

        return Path.Combine(root, EnsureMp4Extension(fileName).Replace("/", Path.DirectorySeparatorChar.ToString()));
    }

    private static string ResolveStreamingAssetsBaseUrl()
    {
        if (!string.IsNullOrWhiteSpace(s_discoveredHostedStreamingAssetsBaseUrl))
        {
            LogStreamingAssetsBaseUrlOnce(s_discoveredHostedStreamingAssetsBaseUrl);
            return s_discoveredHostedStreamingAssetsBaseUrl;
        }

        string runtimeBaseUrl = WebGLVideoPlatformBridge.TryGetStreamingAssetsBaseUrl();
        if (!string.IsNullOrWhiteSpace(runtimeBaseUrl))
        {
            string normalizedRuntimeBaseUrl = NormalizeStreamingAssetsBaseUrl(runtimeBaseUrl);
            if (!string.IsNullOrWhiteSpace(normalizedRuntimeBaseUrl))
            {
                LogStreamingAssetsBaseUrlOnce(normalizedRuntimeBaseUrl);
                return normalizedRuntimeBaseUrl;
            }
        }

        string fallbackBaseUrl = Application.streamingAssetsPath.Replace("\\", "/").TrimEnd('/');
        LogStreamingAssetsBaseUrlOnce(fallbackBaseUrl);
        return fallbackBaseUrl;
    }

    private static void LogStreamingAssetsBaseUrlOnce(string baseUrl)
    {
        if (s_loggedStreamingAssetsBaseUrl || string.IsNullOrWhiteSpace(baseUrl))
            return;

        s_loggedStreamingAssetsBaseUrl = true;
        Debug.Log("[WebGLVideo] Using streaming assets base URL: " + baseUrl);
    }

    private static IEnumerator EnsureHostedStreamingAssetsBaseUrlResolved(float timeoutSeconds, string logContext)
    {
        if (!IsHostedOnUnityPlay())
            yield break;

        if (!string.IsNullOrWhiteSpace(s_discoveredHostedStreamingAssetsBaseUrl))
            yield break;

        if (s_attemptedHostedStreamingAssetsDiscovery)
            yield break;

        s_attemptedHostedStreamingAssetsDiscovery = true;

        string bridgeBaseUrl = NormalizeStreamingAssetsBaseUrl(WebGLVideoPlatformBridge.TryGetStreamingAssetsBaseUrl());
        if (!string.IsNullOrWhiteSpace(bridgeBaseUrl))
        {
            s_discoveredHostedStreamingAssetsBaseUrl = bridgeBaseUrl;
            LogStreamingAssetsBaseUrlOnce(s_discoveredHostedStreamingAssetsBaseUrl);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(Application.absoluteURL))
            yield break;

        using (UnityWebRequest request = UnityWebRequest.Get(Application.absoluteURL))
        {
            request.timeout = Mathf.Clamp(Mathf.CeilToInt(timeoutSeconds), 2, 10);
            yield return request.SendWebRequest();

#if UNITY_2020_2_OR_NEWER
            bool hasRequestError = request.result == UnityWebRequest.Result.ConnectionError
                || request.result == UnityWebRequest.Result.ProtocolError;
#else
            bool hasRequestError = request.isNetworkError || request.isHttpError;
#endif

            if (hasRequestError)
            {
                Debug.LogWarning("[WebGLVideo] " + logContext + ": failed to query the hosted frame page for streaming assets discovery.");
                yield break;
            }

            string discoveredBaseUrl = ExtractStreamingAssetsBaseUrlFromHtml(request.downloadHandler != null ? request.downloadHandler.text : null);
            if (string.IsNullOrWhiteSpace(discoveredBaseUrl))
            {
                Debug.LogWarning("[WebGLVideo] " + logContext + ": hosted frame page did not expose a streaming assets URL.");
                yield break;
            }

            s_discoveredHostedStreamingAssetsBaseUrl = discoveredBaseUrl;
            LogStreamingAssetsBaseUrlOnce(s_discoveredHostedStreamingAssetsBaseUrl);
        }
    }

    private static List<string> BuildCandidateUrls(string resolvedFileName, string externalFallbackUrl, string subfolder)
    {
        var urls = new List<string>();
        string normalizedExternalUrl = ResolveEffectiveExternalUrl(externalFallbackUrl, resolvedFileName);
        bool preferExternalUrl = IsHostedOnUnityPlay() && !string.IsNullOrWhiteSpace(normalizedExternalUrl);

        if (preferExternalUrl)
            AppendUnique(urls, normalizedExternalUrl);

        if (!string.IsNullOrEmpty(resolvedFileName))
        {
            AppendUnique(urls, BuildStreamingAssetsVideoUrl(resolvedFileName, subfolder));

            if (!IsHostedOnUnityPlay())
                AppendUnique(urls, BuildHostedRelativeStreamingAssetsUrl(resolvedFileName, subfolder));
        }

        if (!preferExternalUrl)
            AppendUnique(urls, normalizedExternalUrl);

        return urls;
    }

    private static string BuildHostedRelativeStreamingAssetsUrl(string fileName, string subfolder)
    {
        if (string.IsNullOrWhiteSpace(Application.absoluteURL))
            return null;

        Uri pageUri;
        if (!Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out pageUri))
            return null;

        string baseUrl = Application.absoluteURL;
        if (!baseUrl.EndsWith("/") && string.IsNullOrEmpty(Path.GetExtension(pageUri.AbsolutePath)))
            baseUrl += "/";

        Uri hostedBaseUri;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out hostedBaseUri))
            return null;

        string normalizedFileName = EnsureMp4Extension(fileName).TrimStart('/');
        string relativePath = string.IsNullOrWhiteSpace(subfolder)
            ? "StreamingAssets/" + normalizedFileName
            : "StreamingAssets/" + subfolder.Trim().Replace("\\", "/").Trim('/') + "/" + normalizedFileName;

        return new Uri(hostedBaseUri, relativePath).AbsoluteUri;
    }

    private static string NormalizeWebUrl(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        string trimmed = candidate.Trim();
        Uri absoluteUri;
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out absoluteUri))
            return absoluteUri.AbsoluteUri;

        if (!string.IsNullOrWhiteSpace(Application.absoluteURL))
        {
            Uri pageUri;
            if (Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out pageUri))
            {
                string baseUrl = Application.absoluteURL;
                if (!baseUrl.EndsWith("/") && string.IsNullOrEmpty(Path.GetExtension(pageUri.AbsolutePath)))
                    baseUrl += "/";

                Uri baseUri;
                if (Uri.TryCreate(baseUrl, UriKind.Absolute, out baseUri))
                    return new Uri(baseUri, trimmed).AbsoluteUri;
            }
        }

        return null;
    }

    private static string NormalizeStreamingAssetsBaseUrl(string candidate)
    {
        string normalizedUrl = NormalizeWebUrl(candidate);
        if (string.IsNullOrWhiteSpace(normalizedUrl))
            return null;

        normalizedUrl = normalizedUrl.Replace("\\", "/").TrimEnd('/');

        if (IsHostedOnUnityPlay() && normalizedUrl.EndsWith("/build/StreamingAssets", StringComparison.OrdinalIgnoreCase))
            return null;

        return normalizedUrl;
    }

    private static string ExtractStreamingAssetsBaseUrlFromHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;

        Match match = HostedStreamingAssetsUrlRegex.Match(html);
        if (!match.Success || match.Groups.Count < 2)
            return null;

        return NormalizeStreamingAssetsBaseUrl(match.Groups[1].Value);
    }

    private static string ResolveEffectiveExternalUrl(string configuredExternalUrl, string resolvedFileName)
    {
        string normalizedConfiguredUrl = NormalizeWebUrl(configuredExternalUrl);
        if (!string.IsNullOrWhiteSpace(normalizedConfiguredUrl))
            return normalizedConfiguredUrl;

        string globalBaseUrl = GetConfiguredGlobalExternalBaseUrl();
        if (string.IsNullOrWhiteSpace(globalBaseUrl) || string.IsNullOrWhiteSpace(resolvedFileName))
            return null;

        string trimmedBaseUrl = globalBaseUrl.Trim();
        if (!trimmedBaseUrl.EndsWith("/"))
            trimmedBaseUrl += "/";

        return NormalizeWebUrl(trimmedBaseUrl + EnsureMp4Extension(resolvedFileName).TrimStart('/'));
    }

    private static void EnsureGlobalHostingConfigLoaded()
    {
        if (s_globalHostingConfigLoaded)
            return;

        s_globalHostingConfigLoaded = true;
        s_globalExternalBaseUrl = string.Empty;

        TextAsset configAsset = Resources.Load<TextAsset>(GlobalHostingConfigResourcePath);
        if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            return;

        try
        {
            GlobalHostingConfig config = JsonUtility.FromJson<GlobalHostingConfig>(configAsset.text);
            if (config == null)
                return;

            s_globalExternalBaseUrl = NormalizeWebUrl(config.externalBaseUrl) ?? string.Empty;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[WebGLVideo] Failed to parse global hosting config: " + exception.Message);
            s_globalExternalBaseUrl = string.Empty;
        }
    }

    private static bool IsStreamingAssetsCandidate(string candidateUrl, string resolvedFileName, string subfolder)
    {
        string streamingAssetsUrl = BuildStreamingAssetsVideoUrl(resolvedFileName, subfolder);
        return string.Equals(candidateUrl, streamingAssetsUrl, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerator ValidateVideoUrlCandidate(string candidateUrl, string logContext, float timeoutSeconds, Action<bool, string> onComplete)
    {
        if (string.IsNullOrWhiteSpace(candidateUrl))
        {
            onComplete(true, "Video URL is empty.");
            yield break;
        }

        Uri candidateUri;
        if (!Uri.TryCreate(candidateUrl, UriKind.Absolute, out candidateUri))
        {
            onComplete(false, null);
            yield break;
        }

        if (!candidateUri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !candidateUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            onComplete(false, null);
            yield break;
        }

        using (UnityWebRequest request = UnityWebRequest.Head(candidateUrl))
        {
            request.timeout = Mathf.Clamp(Mathf.CeilToInt(timeoutSeconds), 1, 8);
            yield return request.SendWebRequest();

#if UNITY_2020_2_OR_NEWER
            bool hasConnectionError = request.result == UnityWebRequest.Result.ConnectionError;
            bool hasProtocolError = request.result == UnityWebRequest.Result.ProtocolError;
#else
            bool hasConnectionError = request.isNetworkError;
            bool hasProtocolError = request.isHttpError;
#endif

            long responseCode = request.responseCode;
            if (responseCode == 404)
            {
                onComplete(true, "URL returned HTTP 404.");
                yield break;
            }

            if (responseCode >= 400 && responseCode != 405)
            {
                onComplete(true, "URL returned HTTP " + responseCode + ".");
                yield break;
            }

            string contentType = request.GetResponseHeader("Content-Type");
            if (!string.IsNullOrEmpty(contentType))
            {
                string normalizedContentType = contentType.Trim().ToLowerInvariant();
                if (normalizedContentType.Contains("text/html"))
                {
                    onComplete(true, "URL returned HTML instead of a video file.");
                    yield break;
                }
            }

            if (hasProtocolError)
            {
                Debug.LogWarning("[WebGLVideo] " + logContext + ": HEAD probe reported an HTTP error for " + candidateUrl + ", but playback will still be attempted.");
            }
            else if (hasConnectionError)
            {
                Debug.LogWarning("[WebGLVideo] " + logContext + ": HEAD probe could not confirm " + candidateUrl + ", so playback will still be attempted.");
            }
        }

        onComplete(false, null);
    }

    private static void AppendUnique(List<string> urls, string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return;

        for (int i = 0; i < urls.Count; i++)
        {
            if (string.Equals(urls[i], candidate, StringComparison.OrdinalIgnoreCase))
                return;
        }

        urls.Add(candidate);
    }

    private static void ReportFailure(string logContext, string message, Action<string> onFailure)
    {
        Debug.LogError("[WebGLVideo] " + logContext + ": " + message);

        if (onFailure != null)
            onFailure(message);
    }
}
