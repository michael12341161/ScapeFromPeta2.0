using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Elevator : MonoBehaviour
{
    [Header("Setup")]
    [Tooltip("Tag assigned to the player GameObject")]
    [SerializeField] private string playerTag = "Player";

    [Tooltip("Animator bool parameter used to open/close the elevator doors")]
    [SerializeField] private string animatorBoolName = "IsOpen"; // Default matches common convention

    [Tooltip("Animator bool parameter set to true when player is out of range (elevator closed)")]
    [SerializeField] private string animatorClosedBoolName = "closed";

    private Animator anim;
    private int animatorBoolHash;
    private int animatorClosedBoolHash;

    private void Awake()
    {
        anim = GetComponent<Animator>();
        if (anim == null)
        {
            Debug.LogWarning("[elevetor] No Animator found on this GameObject. Elevator doors will not animate.", this);
        }
        UpdateAnimatorHash();
        // Ensure starts closed by default
        SetClosedState(true);
        SetDoorState(false);
    }

    private void OnValidate()
    {
        // Keep hash updated when editing values in Inspector
        UpdateAnimatorHash();
    }

    private void UpdateAnimatorHash()
    {
        animatorBoolHash = Animator.StringToHash(animatorBoolName ?? string.Empty);
        animatorClosedBoolHash = Animator.StringToHash(animatorClosedBoolName ?? string.Empty);
    }

    private bool HasAnimatorBool(string boolName)
    {
        if (anim == null) return false;
        foreach (var p in anim.parameters)
        {
            if (p.name == boolName && p.type == AnimatorControllerParameterType.Bool)
                return true;
        }
        return false;
    }

    private void SetDoorState(bool open)
    {
        if (anim == null) return;
        if (!HasAnimatorBool(animatorBoolName))
        {
            Debug.LogWarning($"[elevetor] Animator bool parameter '{animatorBoolName}' not found. Check Animator parameters.", this);
            return;
        }
        anim.SetBool(animatorBoolHash, open);
    }

    private void SetClosedState(bool closed)
    {
        if (anim == null) return;
        if (!HasAnimatorBool(animatorClosedBoolName))
        {
            Debug.LogWarning($"[elevetor] Animator bool parameter '{animatorClosedBoolName}' not found. Check Animator parameters.", this);
            return;
        }
        anim.SetBool(animatorClosedBoolHash, closed);
    }

    // 3D trigger callbacks
    private void OnTriggerEnter(Collider other)
    {
        if (other != null && other.CompareTag(playerTag))
        {
            SetClosedState(false);
            SetDoorState(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other != null && other.CompareTag(playerTag))
        {
            SetDoorState(false);
            SetClosedState(true);
        }
    }

    // 2D trigger callbacks (in case the project uses 2D physics)
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other != null && other.CompareTag(playerTag))
        {
            SetClosedState(false);
            SetDoorState(true);
        }
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other != null && other.CompareTag(playerTag))
        {
            SetDoorState(false);
            SetClosedState(true);
        }
    }       
}
