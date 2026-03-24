using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Automatically optimizes 2D ground collisions without modifying existing scripts.
// - Applies a zero-friction PhysicsMaterial2D to all colliders on objects tagged "ground"
//   (and heuristically to names containing "ground" or "floor").
// - Optionally tunes the player's Rigidbody2D and collider materials to reduce sticking.
// Drop-in: no scene setup required; it auto-spawns and runs each scene load.
[DefaultExecutionOrder(-10000)]
public class GroundPhysicsOptimizer : MonoBehaviour
{
    private static GroundPhysicsOptimizer _instance;
    private static PhysicsMaterial2D _noFrictionMat;

    [Header("Material settings")] 
    [SerializeField] private float friction = 0f;
    [SerializeField] private float bounciness = 0f;

    [Header("Targets")] 
    [SerializeField] private bool affectGroundTaggedObjects = true;
    [SerializeField] private string groundTag = "ground"; // matches PlayerMovement
    [SerializeField] private bool alsoAffectPlayer = true;

    [Header("Player Rigidbody2D tweaks")] 
    [SerializeField] private bool tunePlayerRigidbody = true;
    [SerializeField] private RigidbodyInterpolation2D interpolation = RigidbodyInterpolation2D.Interpolate;
    [SerializeField] private CollisionDetectionMode2D collisionDetection = CollisionDetectionMode2D.Continuous;
    [SerializeField] private float linearDrag = 0f;
    [SerializeField] private bool freezePlayerRotationZ = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (_instance != null) return;
        var go = new GameObject("GroundPhysicsOptimizer (Runtime)");
        _instance = go.AddComponent<GroundPhysicsOptimizer>();
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        DontDestroyOnLoad(gameObject);

        EnsureMaterial();
        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplyToActiveScene();
    }

    private void OnDestroy()
    {
        if (_instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private static void EnsureMaterial()
    {
        if (_noFrictionMat == null)
        {
            _noFrictionMat = new PhysicsMaterial2D("NoFrictionRuntime")
            {
                friction = 0f,
                bounciness = 0f
            };
        }
    }

    private void OnValidate()
    {
        if (_noFrictionMat != null)
        {
            _noFrictionMat.friction = friction;
            _noFrictionMat.bounciness = bounciness;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyToActiveScene();
    }

    private void ApplyToActiveScene()
    {
        EnsureMaterial();

        // 1) Apply to all objects tagged as ground
        if (affectGroundTaggedObjects && !string.IsNullOrEmpty(groundTag))
        {
            try
            {
                var groundRoots = GameObject.FindGameObjectsWithTag(groundTag);
                for (int i = 0; i < groundRoots.Length; i++)
                    ApplyMaterialToAllColliders(groundRoots[i]);
            }
            catch (UnityException)
            {
                // Tag may not exist in this project; ignore.
            }
        }

        // 2) Heuristic: also apply to names containing "ground" or "floor" if not already done
        var allCols = FindObjectsOfType<Collider2D>();
        foreach (var col in allCols)
        {
            var go = col.gameObject;
            bool alreadyHandled = false;
            if (!string.IsNullOrEmpty(groundTag))
            {
                alreadyHandled = (go.CompareTag(groundTag));
            }
            if (alreadyHandled) continue;

            var n = go.name.ToLowerInvariant();
            if (n.Contains("ground") || n.Contains("floor"))
            {
                col.sharedMaterial = _noFrictionMat;
                // Force physics to refresh contacts so new material is considered immediately.
                col.enabled = false; col.enabled = true;
            }
        }

        // 3) Optionally tune player's rigidbody and colliders
        if (alsoAffectPlayer)
            TryTunePlayer();
    }

    private void ApplyMaterialToAllColliders(GameObject root)
    {
        var cols = root.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            cols[i].sharedMaterial = _noFrictionMat;
            cols[i].enabled = false; cols[i].enabled = true;
        }
    }

    private void TryTunePlayer()
    {
        var player = FindObjectOfType<PlayerMovement>();
        if (player == null) return;

        var rb = player.GetComponent<Rigidbody2D>();
        if (rb != null && tunePlayerRigidbody)
        {
            rb.interpolation = interpolation;
            rb.collisionDetectionMode = collisionDetection;
            rb.drag = linearDrag;
            if (freezePlayerRotationZ) rb.freezeRotation = true;
        }

        // Ensure player's colliders also use the no-friction material
        var cols = player.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            cols[i].sharedMaterial = _noFrictionMat;
            cols[i].enabled = false; cols[i].enabled = true;
        }
    }
}
