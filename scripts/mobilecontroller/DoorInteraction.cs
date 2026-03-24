using UnityEngine;
using UnityEngine.Events;

[DisallowMultipleComponent]
public class DoorInteraction : MonoBehaviour
{
    [Header("Door State")]
    [Tooltip("If true, the door begins open.")]
    [SerializeField] private bool startsOpen;

    [Tooltip("If true, interacting can open and close the door. If false, the door only opens once.")]
    [SerializeField] private bool allowToggle = true;

    [Header("Optional References")]
    [Tooltip("Collider used to block the player. It will be disabled when the door opens.")]
    [SerializeField] private Collider2D blockingCollider;

    [Tooltip("Optional animator for door animations.")]
    [SerializeField] private Animator doorAnimator;

    [Tooltip("Animator bool used to control the open state.")]
    [SerializeField] private string openBoolName = "IsOpen";

    [Tooltip("Optional closed door visual.")]
    [SerializeField] private GameObject closedVisual;

    [Tooltip("Optional opened door visual.")]
    [SerializeField] private GameObject openedVisual;

    [Header("Events")]
    [Tooltip("Called every time the door is interacted with.")]
    [SerializeField] private UnityEvent onDoorInteracted = new UnityEvent();

    [Tooltip("Called when the door opens.")]
    [SerializeField] private UnityEvent onDoorOpened = new UnityEvent();

    [Tooltip("Called when the door closes.")]
    [SerializeField] private UnityEvent onDoorClosed = new UnityEvent();

    private bool isOpen;

    public bool IsOpen
    {
        get { return isOpen; }
    }

    private void Reset()
    {
        blockingCollider = GetComponent<Collider2D>();
        doorAnimator = GetComponent<Animator>();
    }

    private void Awake()
    {
        ApplyDoorState(startsOpen, true);
    }

    public void Interact()
    {
        bool nextState = allowToggle ? !isOpen : true;

        if (!allowToggle && isOpen)
            return;

        SetDoorState(nextState);
        onDoorInteracted.Invoke();
    }

    public void SetDoorState(bool open)
    {
        if (isOpen == open)
            return;

        ApplyDoorState(open, false);
    }

    private void ApplyDoorState(bool open, bool isStartingState)
    {
        isOpen = open;

        if (blockingCollider != null)
            blockingCollider.enabled = !isOpen;

        if (closedVisual != null)
            closedVisual.SetActive(!isOpen);

        if (openedVisual != null)
            openedVisual.SetActive(isOpen);

        if (doorAnimator != null && !string.IsNullOrEmpty(openBoolName))
            doorAnimator.SetBool(openBoolName, isOpen);

        if (isStartingState)
            return;

        if (isOpen)
            onDoorOpened.Invoke();
        else
            onDoorClosed.Invoke();
    }
}
