using UnityEngine;

[DisallowMultipleComponent]
public class haftbody : MonoBehaviour
{
    [Header("Ghost/Piercing")]
    [SerializeField] private bool piercing = true;
    [SerializeField] private bool affectChildColliders = true;
    [SerializeField] private bool disableRigidBodyForces = true;

    [Tooltip("Optional override; if empty uses this transform.")]
    [SerializeField] private Transform target;

    private void Awake()
    {
        if (target == null) target = transform;
        if (piercing)
            ApplyPiercing();
    }

    // Make the haft body non-blocking by converting colliders to triggers and optionally dampening physics
    private void ApplyPiercing()
    {
        if (target == null) return;

        // 2D colliders
        var cols2D = affectChildColliders ? target.GetComponentsInChildren<Collider2D>(true) : target.GetComponents<Collider2D>();
        foreach (var c in cols2D)
            c.isTrigger = true;

        // 3D colliders (in case the project uses 3D components)
        var cols3D = affectChildColliders ? target.GetComponentsInChildren<Collider>(true) : target.GetComponents<Collider>();
        foreach (var c in cols3D)
            c.isTrigger = true;

        if (disableRigidBodyForces)
        {
            var rbs2D = target.GetComponentsInChildren<Rigidbody2D>(true);
            foreach (var rb in rbs2D)
            {
                rb.velocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.gravityScale = 0f;
                rb.constraints |= RigidbodyConstraints2D.FreezeRotation;
            }

            var rbs3D = target.GetComponentsInChildren<Rigidbody>(true);
            foreach (var rb in rbs3D)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.useGravity = false;
                rb.constraints |= RigidbodyConstraints.FreezeRotation;
            }
        }
    }
}
