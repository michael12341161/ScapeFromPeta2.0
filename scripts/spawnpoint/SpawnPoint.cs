using UnityEngine;

[AddComponentMenu("Gameplay/Spawn Point")]
[DisallowMultipleComponent]
public class SpawnPoint : MonoBehaviour
{
    [Tooltip("If enabled, this object will be renamed to 'PlayerSpawn' so existing code can find it by name.")]
    public bool autoSetPlayerSpawnName = true;

    [Header("Adjustment")]
    [Tooltip("Positive value moves the spawn point downwards in world units.")]
    [SerializeField] private float moveDown = 0f;
    [Tooltip("Apply the moveDown offset to the transform in the editor so you can see the final position while editing.")]
    [SerializeField] private bool adjustInEditor = true;
    [HideInInspector]
    [SerializeField] private Vector3 _appliedEditorOffset = Vector3.zero;

    private void Awake()
    {
        if (autoSetPlayerSpawnName)
        {
            gameObject.name = "PlayerSpawn";
        }

        // If not adjusting in editor, apply the vertical offset at runtime
        if (Application.isPlaying && !adjustInEditor && Mathf.Abs(moveDown) > 0f)
        {
            transform.position += Vector3.down * moveDown;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (autoSetPlayerSpawnName)
        {
            gameObject.name = "PlayerSpawn";
        }

        // Apply/remove editor-time offset without stacking
        // This runs only in the editor and lets you preview the final spawn position
        if (adjustInEditor)
        {
            // remove previously applied offset, then apply the new one
            transform.position -= _appliedEditorOffset;
            Vector3 newOffset = Vector3.down * moveDown;
            transform.position += newOffset;
            _appliedEditorOffset = newOffset;
        }
        else
        {
            // ensure editor offset is cleared when not using adjustInEditor
            if (_appliedEditorOffset != Vector3.zero)
            {
                transform.position -= _appliedEditorOffset;
                _appliedEditorOffset = Vector3.zero;
            }
        }
    }
#endif

    private void OnDrawGizmos()
    {
        var pos = transform.position;
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.6f);
        Gizmos.DrawSphere(pos, 0.15f);
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.9f);
        Gizmos.DrawWireSphere(pos, 0.35f);
        Gizmos.DrawLine(pos, pos + Vector3.up * 0.6f);
    }

    private void OnDrawGizmosSelected()
    {
        var pos = transform.position;
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.25f);
        Gizmos.DrawWireSphere(pos, 0.8f);
    }
}
