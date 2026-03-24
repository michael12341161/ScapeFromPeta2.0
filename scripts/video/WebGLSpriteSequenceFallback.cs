using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public static class WebGLSpriteSequenceFallback
{
    public static IEnumerator Play(
        Image targetImage,
        Sprite[] frames,
        float frameRate,
        AudioSource audioSource,
        AudioClip audioClip,
        float minimumDuration,
        bool useUnscaledTime)
    {
        int frameCount = frames != null ? frames.Length : 0;
        float safeFrameRate = frameRate > 0f ? frameRate : 12f;
        float animationDuration = frameCount > 0 ? frameCount / safeFrameRate : 0f;
        float audioDuration = audioClip != null ? audioClip.length : 0f;
        float totalDuration = Mathf.Max(minimumDuration, animationDuration, audioDuration);

        if (targetImage != null)
        {
            targetImage.enabled = true;
            targetImage.color = Color.white;
            if (frameCount > 0)
                targetImage.sprite = frames[0];
        }

        if (audioSource != null)
        {
            audioSource.Stop();
            audioSource.clip = audioClip;
            audioSource.loop = false;
            if (audioClip != null)
                audioSource.Play();
        }

        float elapsed = 0f;
        while (elapsed < totalDuration)
        {
            if (targetImage != null && frameCount > 0)
            {
                int index = Mathf.Clamp((int)(elapsed * safeFrameRate), 0, frameCount - 1);
                targetImage.sprite = frames[index];
            }

            yield return null;
            elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        }

        if (targetImage != null && frameCount > 0)
            targetImage.sprite = frames[frameCount - 1];
    }
}
