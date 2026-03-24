
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneController : MonoBehaviour
{
    public static SceneController instance;
    public static bool UseExitSpawn { get; private set; }

    // Stores the last used door id so the destination scene can choose matching SpawnExitPoint(s)
    private static string _lastExitDoorId = "";

    private void Awake ()
    {
        if(instance==null)
        {
        instance=this;
        if (transform.parent != null)
        transform.SetParent(null); // Ensure this object is a root before persisting
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
        }
        else if (instance != this)
        {
        Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    public static void SetLastExitDoorId(string id)
    {
        _lastExitDoorId = id ?? "";
        UseExitSpawn = !string.IsNullOrEmpty(_lastExitDoorId);
    }

    public void NextLevel()
    {
        // If advancing normally, do not use exit spawns unless explicitly set via SetLastExitDoorId
        SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().buildIndex + 1);
    }

    public void PreviousLevel()
    {
        int current = SceneManager.GetActiveScene().buildIndex;
        int target = Mathf.Max(0, current - 1);
        if (target != current)
        {
            // UseExitSpawn already controlled by SetLastExitDoorId; keep behavior for backward compatibility
            if (string.IsNullOrEmpty(_lastExitDoorId))
                UseExitSpawn = true;
            SceneManager.LoadSceneAsync(target);
        }
    }

    public void LoadScene(string sceneName)
    {
        SceneManager.LoadSceneAsync(sceneName);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Reposition first (if using exit spawns), then fade in.
        // Fading before reposition can show a 1-frame pop in some setups.

        if (UseExitSpawn)
        {
            // Try to find a matching exit spawn and move the player
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                // SpawnExitPoint system removed: always use the original single exit spawn by name.
                Transform t = null;

                var fallback = GameObject.Find("PlayerExitSpawn");
                if (fallback != null) t = fallback.transform;

                if (t != null)
                {
                    player.transform.position = t.position;
                }
            }

            // Clear one-shot flag and id after use
            UseExitSpawn = false;
            _lastExitDoorId = "";
        }

        // Now fade in (if a FadeController exists in the loaded scene).
        var fade = FindObjectOfType<FadeController>();
        if (fade != null)
        {
            // If the overlay starts already-transparent in the new scene,
            // a FadeIn() alone won't be visible. Force black first, then fade in.
            fade.SetAlpha(1f);
            fade.FadeIn();
        }
    }
}
