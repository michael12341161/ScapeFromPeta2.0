using UnityEngine;

[DisallowMultipleComponent]
public class GroundDetector2D : MonoBehaviour
{
    [Header("Ground Check")]
    [Tooltip("Point used to check for the ground. Usually this is placed at the player's feet.")]
    [SerializeField] private Transform groundCheckPoint;

    [Tooltip("Radius of the ground check circle.")]
    [SerializeField] private float groundCheckRadius = 0.2f;

    [Tooltip("Layer(s) that count as ground.")]
    [SerializeField] private LayerMask groundLayers;

    [Tooltip("Optional tag check for ground objects. Leave as Ground for the requested setup.")]
    [SerializeField] private string groundTag = "Ground";

    [Tooltip("Draw the ground check circle in the Scene view.")]
    [SerializeField] private bool showGroundGizmo = true;

    public bool IsGrounded { get; private set; }

    private void Reset()
    {
        groundCheckPoint = transform;
    }

    private void Awake()
    {
        if (groundCheckPoint == null)
            groundCheckPoint = transform;
    }

    private void FixedUpdate()
    {
        RefreshGroundedState();
    }

    public void RefreshGroundedState()
    {
        Vector2 checkPosition = groundCheckPoint != null ? groundCheckPoint.position : transform.position;
        Collider2D[] hits = Physics2D.OverlapCircleAll(checkPosition, groundCheckRadius, groundLayers);
        IsGrounded = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null)
                continue;

            if (string.IsNullOrEmpty(groundTag) || HasTagInHierarchy(hit.transform, groundTag))
            {
                IsGrounded = true;
                return;
            }
        }
    }

    public bool IsGroundCollider(Collider2D collider)
    {
        if (collider == null)
            return false;

        int colliderLayerMask = 1 << collider.gameObject.layer;
        if ((groundLayers.value & colliderLayerMask) == 0)
            return false;

        return string.IsNullOrEmpty(groundTag) || HasTagInHierarchy(collider.transform, groundTag);
    }

    private void OnValidate()
    {
        if (groundCheckRadius < 0f)
            groundCheckRadius = 0f;
    }

    private void OnDrawGizmosSelected()
    {
        if (!showGroundGizmo)
            return;

        Vector3 checkPosition = groundCheckPoint != null ? groundCheckPoint.position : transform.position;
        Gizmos.color = IsGrounded ? Color.green : Color.red;
        Gizmos.DrawWireSphere(checkPosition, groundCheckRadius);
    }

    private bool HasTagInHierarchy(Transform startTransform, string targetTag)
    {
        if (startTransform == null || string.IsNullOrEmpty(targetTag))
            return false;

        Transform current = startTransform;
        while (current != null)
        {
            if (current.tag == targetTag)
                return true;

            current = current.parent;
        }

        return false;
    }
}
