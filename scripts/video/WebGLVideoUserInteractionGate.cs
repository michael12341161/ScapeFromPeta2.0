using UnityEngine;

public static class WebGLVideoUserInteractionGate
{
    public static bool HasUserInteracted { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        HasUserInteracted = false;

        var existingWatcher = Object.FindObjectOfType<WebGLVideoUserInteractionWatcher>();
        if (existingWatcher != null)
            return;

        var watcherObject = new GameObject("WebGLVideoUserInteractionGate");
        Object.DontDestroyOnLoad(watcherObject);
        watcherObject.AddComponent<WebGLVideoUserInteractionWatcher>();
    }

    public static void RegisterUserInteraction()
    {
        HasUserInteracted = true;
    }
}

public sealed class WebGLVideoUserInteractionWatcher : MonoBehaviour
{
    private void Update()
    {
        if (WebGLVideoUserInteractionGate.HasUserInteracted)
            return;

        if (Input.anyKeyDown ||
            Input.GetMouseButtonDown(0) ||
            Input.GetMouseButtonDown(1) ||
            Input.GetMouseButtonDown(2))
        {
            WebGLVideoUserInteractionGate.RegisterUserInteraction();
            return;
        }

        for (int i = 0; i < Input.touchCount; i++)
        {
            UnityEngine.Touch touch = Input.GetTouch(i);
            if (touch.phase != TouchPhase.Began)
                continue;

            WebGLVideoUserInteractionGate.RegisterUserInteraction();
            return;
        }
    }
}
