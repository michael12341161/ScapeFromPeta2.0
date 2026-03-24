using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class caught : MonoBehaviour
{
    [Header("Caught Parameters")]
    [Tooltip("Cooldown after a catch to avoid multiple triggers.")]
    [SerializeField] private float catchCooldown = 0.5f;
    [Tooltip("Detection range multiplier relative to collider size.")]
    [SerializeField] private float range = 1.0f;

    [Header("Collider Parameters")]
    [Tooltip("Forward offset as a fraction of range in facing direction.")]
    [SerializeField] private float colliderDistance = 0.5f;
    [SerializeField] private BoxCollider2D boxCollider;

    [Header("Player Layer")]
    [SerializeField] private LayerMask playerLayer;

    
    private bool onCooldown = false;
    private Coroutine cooldownRoutine;

    private void Awake()
    {
        if (boxCollider == null)
            boxCollider = GetComponent<BoxCollider2D>();
            }

    private void Update()
    {
        if (onCooldown) return;
        if (PlayerInCatchRange())
        {
            onCooldown = true; // guard
            // Trigger girl's jumpscare (no game over) and vanish this girl when done
            JumpscareGirl.Trigger(gameObject);
            StartCooldown();
        }
    }

    private void StartCooldown()
    {
        if (catchCooldown <= 0f) return;
        onCooldown = true;
        if (cooldownRoutine != null)
            StopCoroutine(cooldownRoutine);
        cooldownRoutine = StartCoroutine(CooldownCR());
    }

    private IEnumerator CooldownCR()
    {
        yield return new WaitForSeconds(catchCooldown);
        onCooldown = false;
    }

    private bool PlayerInCatchRange()
    {
        if (boxCollider == null) return false;
        float facing = Mathf.Sign(transform.localScale.x == 0 ? 1f : transform.localScale.x);
        Vector3 center = boxCollider.bounds.center + (Vector3)(Vector2.right * facing) * range * colliderDistance;
        Vector2 size = new Vector2(boxCollider.bounds.size.x * range, boxCollider.bounds.size.y);
        Collider2D hit = Physics2D.OverlapBox(center, size, 0f, playerLayer);
        return hit != null;
    }

    private void OnDrawGizmosSelected()
    {
        if (boxCollider == null) return;
        Gizmos.color = Color.yellow;
        float facing = Mathf.Sign(transform.localScale.x == 0 ? 1f : transform.localScale.x);
        Vector3 center = boxCollider.bounds.center + (Vector3)(Vector2.right * facing) * range * colliderDistance;
        Vector3 size = new Vector3(boxCollider.bounds.size.x * range, boxCollider.bounds.size.y, boxCollider.bounds.size.z);
        Gizmos.DrawWireCube(center, size);
    }
}
