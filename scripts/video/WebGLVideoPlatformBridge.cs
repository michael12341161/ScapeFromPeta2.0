using System;
using System.Runtime.InteropServices;
using UnityEngine;

public static class WebGLVideoPlatformBridge
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern string GetWebGLStreamingAssetsBaseUrl();
#endif

    public static string TryGetStreamingAssetsBaseUrl()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        try
        {
            return GetWebGLStreamingAssetsBaseUrl();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[WebGLVideo] Failed to query the browser streaming assets URL: " + exception.Message);
            return null;
        }
#else
        return null;
#endif
    }
}
