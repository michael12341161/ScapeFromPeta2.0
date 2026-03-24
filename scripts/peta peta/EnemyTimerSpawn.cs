using UnityEngine;
using UnityEngine.UI;

public class EnemyTimerSpawn : MonoBehaviour
{
    [Header("Enemy Spawn Settings")]
    [Tooltip("Enemy GameObject to spawn/activate when the timer hits 0.")]
    [SerializeField] private GameObject enemy;

    [Tooltip("Where the enemy should appear.")]
    [SerializeField] private Transform spawnPoint;

    [Tooltip("Time (in seconds) before the enemy spawns.")]
    [Min(0f)]
    [SerializeField] private float spawnDelay = 10f;

    [Header("(Legacy) Minutes/Seconds Fields")]
    [Tooltip("Legacy: kept for backward compatibility. If non-zero, it will be converted into Spawn Delay on play.")]
    [Min(0)]
    [SerializeField] private int spawnDelayMinutes = 0;

    [Tooltip("Legacy: kept for backward compatibility. If non-zero, it will be converted into Spawn Delay on play.")]
    [Min(0f)]
    [SerializeField] private float spawnDelaySeconds = 0f;

    [Header("On-Screen Timer")]
    [Tooltip("Optional: Assign a UI Text here. If not assigned, a simple OnGUI timer will be shown.")]
    [SerializeField] private Text timerText;

    [Tooltip("When remaining time is <= this value, the timer display will warn the player.")]
    [SerializeField] private float warningThresholdSeconds = 3f;

    [Tooltip("Text shown before the time. Example: 'Peta Peta is coming in..'")]
    [SerializeField] private string label = "Peta Peta is coming in..";

    [Tooltip("If true, the timer resets and spawns again repeatedly.")]
    [SerializeField] private bool repeat = false;

    [Tooltip("Time (in seconds) between repeated spawns.")]
    [Min(0f)]
    [SerializeField] private float repeatDelay = 10f;

    [Header("After Spawn Behaviour")]
    [Tooltip("If true, once the enemy spawns, it stays active permanently (timer UI stops and no despawn logic runs here).")]
    [SerializeField] private bool keepEnemyActivePermanently = true;

    private float _timeRemaining;
    private bool _timerRunning;
    private bool _spawned;

    private void Awake()
    {
        // Ensure values edited in the Inspector are clamped.
        spawnDelay = Mathf.Max(0f, spawnDelay);
        repeatDelay = Mathf.Max(0f, repeatDelay);
        warningThresholdSeconds = Mathf.Max(0f, warningThresholdSeconds);

        // Backward-compatibility migration:
        // If the legacy minutes/seconds fields were used in older versions of this script,
        // convert them into the new single "spawnDelay" seconds value.
        float legacyTotal = Mathf.Max(0f, (spawnDelayMinutes * 60f) + spawnDelaySeconds);
        if (legacyTotal > 0f)
        {
            spawnDelay = legacyTotal;
            // Reset legacy fields so they don't keep overriding your new setting.
            spawnDelayMinutes = 0;
            spawnDelaySeconds = 0f;
        }
    }

    private void Start()
    {
        StartSpawnTimer();
    }

    private void OnValidate()
    {
        spawnDelay = Mathf.Max(0f, spawnDelay);
        repeatDelay = Mathf.Max(0f, repeatDelay);
        warningThresholdSeconds = Mathf.Max(0f, warningThresholdSeconds);

        spawnDelayMinutes = Mathf.Max(0, spawnDelayMinutes);
        spawnDelaySeconds = Mathf.Max(0f, spawnDelaySeconds);
    }

    /// <summary>
    /// Timer function that controls the enemy spawn countdown.
    /// Starts automatically when the scene begins (called from Start).
    /// </summary>
    public void StartSpawnTimer()
    {
        // Always re-read current Inspector values.
        spawnDelay = Mathf.Max(0f, spawnDelay);

        _timeRemaining = spawnDelay;
        _timerRunning = true;
        _spawned = false;

        Debug.Log($"[EnemyTimerSpawn] Starting timer. Spawn delay = {spawnDelay:0.###}s");

        if (enemy != null)
            enemy.SetActive(false);

        UpdateTimerUI(_timeRemaining);
    }

    private void Update()
    {
        if (!_timerRunning)
            return;

        _timeRemaining -= Time.deltaTime;
        if (_timeRemaining < 0f)
            _timeRemaining = 0f;

        UpdateTimerUI(_timeRemaining);

        if (_timeRemaining <= 0f)
        {
            SpawnOrActivateEnemy();

            if (keepEnemyActivePermanently)
            {
                _timerRunning = false;
                return;
            }

            if (repeat)
            {
                _spawned = false;
                _timeRemaining = repeatDelay;
                _timerRunning = true;
                UpdateTimerUI(_timeRemaining);
            }
            else
            {
                _timerRunning = false;
            }
        }
    }

    /// <summary>
    /// Forces the timer to 0 and immediately spawns the enemy (if not already spawned).
    /// </summary>
    public void ForceSpawnNow()
    {
        _timeRemaining = 0f;
        UpdateTimerUI(_timeRemaining);
        SpawnOrActivateEnemy();

        if (keepEnemyActivePermanently)
        {
            _timerRunning = false;
            return;
        }

        if (repeat)
        {
            _spawned = false;
            _timeRemaining = repeatDelay;
            _timerRunning = true;
            UpdateTimerUI(_timeRemaining);
        }
        else
        {
            _timerRunning = false;
        }
    }

    private void SpawnOrActivateEnemy()
    {
        if (_spawned)
            return;

        _spawned = true;

        if (enemy == null)
            return;

        if (spawnPoint != null)
        {
            enemy.transform.position = spawnPoint.position;
            enemy.transform.rotation = spawnPoint.rotation;
        }

        enemy.SetActive(true);

        EnemyController controller = enemy.GetComponent<EnemyController>();
        if (controller != null)
            controller.SpawnNow(keepEnemyActivePermanently);

        if (timerText != null)
            timerText.text = string.Empty;
    }

    private void UpdateTimerUI(float remainingSeconds)
    {
        string timeString = FormatTime(remainingSeconds);

        bool warn = remainingSeconds <= warningThresholdSeconds && remainingSeconds > 0f;
        string prefix = warn ? "WARNING! " : "";
        string message = $"{prefix}{label} {timeString}";

        if (timerText != null)
        {
            timerText.text = message;
            timerText.color = warn ? Color.red : Color.white;
        }
    }

    private void OnGUI()
    {
        if (!_timerRunning)
            return;

        bool warn = _timeRemaining <= warningThresholdSeconds && _timeRemaining > 0f;

        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = 28,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.UpperLeft,
            normal = { textColor = warn ? Color.red : Color.white }
        };

        var oldColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.Box(new Rect(12, 12, 520, 56), GUIContent.none);
        GUI.color = oldColor;

        GUI.Label(new Rect(20, 20, 900, 60), $"{(warn ? "WARNING! " : "")}{label} {FormatTime(_timeRemaining)}", style);
    }

    private string FormatTime(float seconds)
    {
        int totalTenths = Mathf.Max(0, Mathf.CeilToInt(seconds * 10f));
        int minutes = totalTenths / 600;
        float secondsPart = (totalTenths % 600) / 10f;

        return $": {minutes:00}:{secondsPart:00.0}";
    }
}
