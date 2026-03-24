using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(GroundDetector2D))]
public class MobilePlayerController : MonoBehaviour
{
    [Header("Joystick Movement")]
    [Tooltip("Drag the FixedJoystick script component from Joystick Pack here.")]
    [SerializeField] private MonoBehaviour movementJoystick;

    [Tooltip("Normal walking speed.")]
    [SerializeField] private float walkSpeed = 4f;

    [Tooltip("Sprint speed while the sprint button is being held.")]
    [SerializeField] private float sprintSpeed = 7f;

    [Tooltip("How quickly the player follows the joystick input.")]
    [SerializeField] private float inputSmoothing = 12f;

    [Tooltip("Flip the player to face the direction of movement.")]
    [SerializeField] private bool faceMovementDirection = true;

    [Header("Jump")]
    [Tooltip("How strong the jump is.")]
    [SerializeField] private float jumpForce = 8f;

    [Tooltip("Keeps the jump animation in its airborne state long enough for shorter mobile jumps to play fully.")]
    [SerializeField] private float minimumJumpAirTime = 0.35f;

    [Tooltip("Ground checker used to know when jumping is allowed.")]
    [SerializeField] private GroundDetector2D groundDetector;

    [Header("Audio")]
    [Tooltip("AudioSource used for footsteps. If not assigned, will use an AudioSource on this GameObject.")]
    [SerializeField] private AudioSource footstepSource;

    [Tooltip("Footstep clip to loop while walking.")]
    [SerializeField] private AudioClip walkFootstepClip;

    [Tooltip("Footstep clip to loop while sprinting.")]
    [SerializeField] private AudioClip runFootstepClip;

    [SerializeField, Range(0f, 1f)] private float footstepVolume = 1f;

    [Tooltip("If true, footsteps play only when grounded.")]
    [SerializeField] private bool footstepsRequireGrounded = true;

    [Header("Jump SFX")]
    [Tooltip("Played when the player jumps.")]
    [SerializeField] private AudioClip jumpSfx;

    [SerializeField, Range(0f, 1f)] private float jumpSfxVolume = 1f;

    [Tooltip("Optional AudioSource for jump SFX. If null, uses a dedicated source like PlayerMovement.")]
    [SerializeField] private AudioSource jumpSfxSource;

    [Header("Flashlight")]
    [Tooltip("Optional light GameObject. Leave this empty if your project uses DarkVision and animator flashlight states instead.")]
    [SerializeField] private GameObject flashlightObject;

    [Tooltip("Optional animator. If empty, the script will use the Animator on this player.")]
    [SerializeField] private Animator playerAnimator;

    [Tooltip("If true, the flashlight starts enabled.")]
    [SerializeField] private bool flashlightStartsOn;

    [Tooltip("If enabled, the script will drive the same flashlight animation states used by your current PlayerMovement and DarkVision setup.")]
    [SerializeField] private bool useAnimatorFlashlightStates = true;

    [Tooltip("Optional AudioSource for flashlight SFX. If empty, the player's AudioSource will be used.")]
    [SerializeField] private AudioSource flashlightSfxSource;

    [Tooltip("Played when the flashlight is turned on.")]
    [SerializeField] private AudioClip flashlightOnSfx;

    [Tooltip("Played when the flashlight is turned off.")]
    [SerializeField] private AudioClip flashlightOffSfx;

    [SerializeField, Range(0f, 1f)] private float flashlightSfxVolume = 1f;

    [Header("UI Visibility")]
    [Tooltip("Optional DarkVision reference used to keep the mobile buttons above the darkness overlay.")]
    [SerializeField] private DarkVision darkVision;

    [Tooltip("Optional mobile controls canvas. If empty, the script will try to find the canvas that contains the mobile buttons.")]
    [SerializeField] private Canvas mobileControlsCanvas;

    [Tooltip("If enabled, the mobile controls canvas will be forced above DarkVision.")]
    [SerializeField] private bool keepMobileUiOnTopOfDarkVision = true;

    [Tooltip("Fallback sorting order used if DarkVision is not found.")]
    [SerializeField] private int mobileUiFallbackSortingOrder = 6000;

    [Header("Interaction")]
    [Tooltip("Optional point used as the center of the interaction circle. If empty, the player position is used.")]
    [SerializeField] private Transform interactionPoint;

    [Tooltip("How far the player can interact with nearby items and doors.")]
    [SerializeField] private float interactionRadius = 1.2f;

    [Tooltip("Optional layer filter for interactable objects. Leave as Everything if you are unsure.")]
    [SerializeField] private LayerMask interactionLayers = Physics2D.AllLayers;

    [Tooltip("Moves the interaction circle slightly in front of the player.")]
    [SerializeField] private float interactionForwardOffset = 0.6f;

    [Tooltip("Objects with this tag will be destroyed when interacted with.")]
    [SerializeField] private string itemTag = "Item";

    [Tooltip("Objects with this tag will be treated as doors by OpenDoor().")]
    [SerializeField] private string doorTag = "Door";

    private Rigidbody2D body;
    private Joystick cachedJoystick;
    private float smoothedHorizontalInput;
    private float absoluteScaleX;
    private bool isSprinting;
    private bool isFacingRight = true;
    private bool flashlightOn;
    private bool hasLoggedJoystickWarning;
    private bool jumpInProgress;
    private bool jumpConsumed;
    private bool hasLeftGroundSinceJump;
    private float jumpAirTimer;
    private bool footstepsPlaying;
    private bool lastFootstepWasRun;

    public bool IsGrounded
    {
        get { return groundDetector != null && groundDetector.IsGrounded && !jumpInProgress; }
    }

    public bool IsSprinting
    {
        get { return isSprinting; }
    }

    private void Reset()
    {
        body = GetComponent<Rigidbody2D>();
        groundDetector = GetComponent<GroundDetector2D>();
        playerAnimator = GetComponent<Animator>();
        interactionPoint = transform;
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();

        if (groundDetector == null)
            groundDetector = GetComponent<GroundDetector2D>();

        if (interactionPoint == null)
            interactionPoint = transform;

        if (playerAnimator == null)
            playerAnimator = GetComponent<Animator>();

        if (footstepSource == null)
            footstepSource = GetComponent<AudioSource>();

        if (footstepSource == null)
        {
            footstepSource = gameObject.AddComponent<AudioSource>();
            footstepSource.playOnAwake = false;
        }

        if (flashlightSfxSource == null)
            flashlightSfxSource = footstepSource;

        if (jumpSfxSource == null)
        {
            jumpSfxSource = gameObject.AddComponent<AudioSource>();
            jumpSfxSource.playOnAwake = false;
            jumpSfxSource.loop = false;

            if (footstepSource != null)
            {
                jumpSfxSource.outputAudioMixerGroup = footstepSource.outputAudioMixerGroup;
                jumpSfxSource.spatialBlend = footstepSource.spatialBlend;
                jumpSfxSource.rolloffMode = footstepSource.rolloffMode;
                jumpSfxSource.minDistance = footstepSource.minDistance;
                jumpSfxSource.maxDistance = footstepSource.maxDistance;
            }
        }

        absoluteScaleX = Mathf.Abs(transform.localScale.x);
        if (absoluteScaleX <= 0f)
            absoluteScaleX = 1f;

        isFacingRight = transform.localScale.x >= 0f;
        flashlightOn = flashlightStartsOn;

        CacheJoystickReference();
        ApplyFlashlightState();
        UpdateAnimationStates(0f);
    }

    private void Start()
    {
        EnsureMobileUiOnTop();
    }

    private void OnEnable()
    {
        EnsureMobileUiOnTop();
    }

    private void OnDisable()
    {
        StopFootsteps();
    }

    private void OnValidate()
    {
        if (walkSpeed < 0f)
            walkSpeed = 0f;

        if (sprintSpeed < walkSpeed)
            sprintSpeed = walkSpeed;

        if (inputSmoothing < 0f)
            inputSmoothing = 0f;

        if (jumpForce < 0f)
            jumpForce = 0f;

        if (minimumJumpAirTime < 0f)
            minimumJumpAirTime = 0f;

        if (interactionRadius < 0f)
            interactionRadius = 0f;

        if (interactionForwardOffset < 0f)
            interactionForwardOffset = 0f;
    }

    private void FixedUpdate()
    {
        if (groundDetector != null)
            groundDetector.RefreshGroundedState();

        if (jumpInProgress)
        {
            jumpAirTimer += Time.fixedDeltaTime;

            if (body.velocity.y > 0.01f || (groundDetector != null && !groundDetector.IsGrounded))
                hasLeftGroundSinceJump = true;

            if (hasLeftGroundSinceJump &&
                jumpAirTimer >= minimumJumpAirTime &&
                groundDetector != null &&
                groundDetector.IsGrounded &&
                body.velocity.y <= 0.01f)
            {
                jumpInProgress = false;
                hasLeftGroundSinceJump = false;
                jumpAirTimer = 0f;
            }
        }

        if (!CanReceiveInput())
        {
            smoothedHorizontalInput = 0f;
            body.velocity = new Vector2(0f, body.velocity.y);
            StopFootsteps();
            UpdateAnimationStates(0f);
            return;
        }

        float targetHorizontalInput = GetJoystickHorizontalInput();
        float smoothingStep = Mathf.Max(0.01f, inputSmoothing) * Time.fixedDeltaTime;
        smoothedHorizontalInput = Mathf.MoveTowards(smoothedHorizontalInput, targetHorizontalInput, smoothingStep);

        float currentSpeed = isSprinting ? sprintSpeed : walkSpeed;
        body.velocity = new Vector2(smoothedHorizontalInput * currentSpeed, body.velocity.y);

        UpdateFacingDirection(smoothedHorizontalInput);
        UpdateFootsteps(Mathf.Abs(smoothedHorizontalInput) > 0.01f, isSprinting);
        UpdateAnimationStates(smoothedHorizontalInput);
    }

    public void Jump()
    {
        if (!CanReceiveInput())
            return;

        if (groundDetector != null)
            groundDetector.RefreshGroundedState();

        if (!IsGrounded)
            return;

        jumpConsumed = true;
        jumpInProgress = true;
        hasLeftGroundSinceJump = false;
        jumpAirTimer = 0f;
        body.velocity = new Vector2(body.velocity.x, jumpForce);
        PlayJumpSfx();

        if (flashlightOn)
            SetAnimatorTriggerIfExists("jumpf");
        else
            SetAnimatorTriggerIfExists("jump");

        UpdateAnimationStates(smoothedHorizontalInput);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        RestoreJumpOnLanding(collision.collider);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        RestoreJumpOnLanding(collision.collider);
    }

    public void StartSprint()
    {
        if (!CanReceiveInput())
            return;

        isSprinting = true;
    }

    public void StopSprint()
    {
        isSprinting = false;
    }

    public void ToggleFlashlight()
    {
        if (!CanReceiveInput())
            return;

        flashlightOn = !flashlightOn;
        ApplyFlashlightState();
        PlayFlashlightToggleSfx(flashlightOn);
        UpdateAnimationStates(smoothedHorizontalInput);
    }

    public void Interact()
    {
        PickupItem();
    }

    public void PickupItem()
    {
        if (!CanReceiveInput())
            return;

        Collider2D closestItem = FindClosestPickupTarget(GetPickupCenter());

        if (closestItem == null)
            return;

        Paper paper = FindPaper(closestItem.transform);
        if (paper != null)
        {
            paper.Interact();
            return;
        }

        CollectFuel fuel = FindFuel(closestItem.transform);
        if (fuel != null)
        {
            fuel.Interact();
            return;
        }

        CollectKeyCard keycard = FindKeyCard(closestItem.transform);
        if (keycard != null)
        {
            keycard.Interact();
            return;
        }

        KeyCollect key = FindKey(closestItem.transform);
        if (key != null)
        {
            key.Interact();
            return;
        }

        GetCode code = FindCodePaper(closestItem.transform);
        if (code != null)
        {
            code.Interact();
            return;
        }

        Transform itemTransform = FindTaggedTransform(closestItem.transform, itemTag);
        if (itemTransform != null)
            Destroy(itemTransform.gameObject);
    }

    public void OpenDoor()
    {
        if (!CanReceiveInput())
            return;

        Vector2 center = GetInteractionCenter();
        Collider2D[] hits = Physics2D.OverlapCircleAll(center, interactionRadius, interactionLayers);
        Collider2D closestDoor = FindClosestDoorTarget(hits, center);

        if (closestDoor == null)
            return;

        DoorInteraction animatedDoor = FindDoorInteraction(closestDoor.transform);
        if (animatedDoor != null)
        {
            animatedDoor.Interact();
            return;
        }

        Door teleportDoor = FindDoor(closestDoor.transform);
        if (teleportDoor != null)
            teleportDoor.Interact(transform);
    }

    private bool CanReceiveInput()
    {
        return enabled && gameObject.activeInHierarchy && Time.timeScale > 0f && !InputLock.IsLocked;
    }

    private void CacheJoystickReference()
    {
        cachedJoystick = null;

        if (movementJoystick == null)
            return;

        cachedJoystick = movementJoystick as Joystick;

        if (cachedJoystick == null)
            cachedJoystick = movementJoystick.GetComponent<Joystick>();

        if (cachedJoystick != null)
        {
            hasLoggedJoystickWarning = false;
            return;
        }

        if (hasLoggedJoystickWarning)
            return;

        hasLoggedJoystickWarning = true;
        Debug.LogWarning(
            "MobilePlayerController could not find a Joystick component on the assigned movement joystick. " +
            "Assign the FixedJoystick script from Joystick Pack, not the Image component.",
            this);
    }

    private float GetJoystickHorizontalInput()
    {
        if (movementJoystick == null)
            return 0f;

        if (cachedJoystick == null)
            CacheJoystickReference();

        if (cachedJoystick == null)
            return 0f;

        return Mathf.Clamp(cachedJoystick.Horizontal, -1f, 1f);
    }

    private void UpdateFacingDirection(float horizontalInput)
    {
        if (!faceMovementDirection)
            return;

        if (horizontalInput > 0.01f)
            isFacingRight = true;
        else if (horizontalInput < -0.01f)
            isFacingRight = false;
        else
            return;

        Vector3 localScale = transform.localScale;
        localScale.x = isFacingRight ? absoluteScaleX : -absoluteScaleX;
        transform.localScale = localScale;
    }

    private void ApplyFlashlightState()
    {
        if (flashlightObject != null)
            flashlightObject.SetActive(flashlightOn);

        if (!useAnimatorFlashlightStates)
            return;

        SetAnimatorBoolIfExists("flashlight", flashlightOn);
    }

    private void UpdateAnimationStates(float horizontalInput)
    {
        if (playerAnimator == null)
            return;

        bool grounded = IsGrounded;
        bool moving = Mathf.Abs(horizontalInput) > 0.01f;

        SetAnimatorBoolIfExists("grounded", grounded);
        SetAnimatorBoolIfExists("flashlight", flashlightOn);

        if (!useAnimatorFlashlightStates)
            return;

        SetAnimatorBoolIfExists("walk", !flashlightOn && moving);
        SetAnimatorBoolIfExists("run", !flashlightOn && isSprinting && moving);
        SetAnimatorBoolIfExists("walkf", flashlightOn && moving && !isSprinting);
        SetAnimatorBoolIfExists("runf", flashlightOn && moving && isSprinting);
        SetAnimatorBoolIfExists("idlef", flashlightOn && !moving && grounded);
    }

    private void PlayFlashlightToggleSfx(bool isOn)
    {
        AudioSource source = flashlightSfxSource != null ? flashlightSfxSource : footstepSource;
        if (source == null)
            return;

        AudioClip clip = isOn ? flashlightOnSfx : flashlightOffSfx;
        if (clip == null)
            return;

        source.PlayOneShot(clip, flashlightSfxVolume);
    }

    private void EnsureMobileUiOnTop()
    {
        if (!keepMobileUiOnTopOfDarkVision)
            return;

        if (mobileControlsCanvas == null)
            mobileControlsCanvas = FindMobileControlsCanvas();

        if (mobileControlsCanvas == null)
            return;

        int targetSortingOrder = mobileUiFallbackSortingOrder;

        if (darkVision == null)
            darkVision = FindObjectOfType<DarkVision>();

        if (darkVision != null)
            targetSortingOrder = Mathf.Max(targetSortingOrder, darkVision.overlaySortingOrder + 10);

        mobileControlsCanvas.overrideSorting = true;
        mobileControlsCanvas.sortingOrder = targetSortingOrder;
    }

    private Canvas FindMobileControlsCanvas()
    {
        Canvas[] canvases = FindObjectsOfType<Canvas>();

        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null)
                continue;

            if (canvas.name == "mobile")
                return canvas;

            int matchedButtonCount = 0;

            if (FindNamedDescendant(canvas.transform, "JumpButton") != null)
                matchedButtonCount++;

            if (FindNamedDescendant(canvas.transform, "SprintButton") != null)
                matchedButtonCount++;

            if (FindNamedDescendant(canvas.transform, "FlashlightButton") != null)
                matchedButtonCount++;

            if (FindNamedDescendant(canvas.transform, "PickUpItem") != null)
                matchedButtonCount++;

            if (FindNamedDescendant(canvas.transform, "Door") != null)
                matchedButtonCount++;

            if (matchedButtonCount >= 2)
                return canvas;
        }

        return null;
    }

    private Transform FindNamedDescendant(Transform root, string targetName)
    {
        if (root == null || string.IsNullOrEmpty(targetName))
            return null;

        if (root.name == targetName)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform match = FindNamedDescendant(root.GetChild(i), targetName);
            if (match != null)
                return match;
        }

        return null;
    }

    private void PlayJumpSfx()
    {
        if (jumpSfx == null)
            return;

        AudioSource source = jumpSfxSource != null ? jumpSfxSource : footstepSource;
        if (source == null)
            return;

        source.PlayOneShot(jumpSfx, jumpSfxVolume);
    }

    private void UpdateFootsteps(bool moving, bool sprinting)
    {
        if (footstepSource == null)
            return;

        bool shouldPlay = moving;
        if (footstepsRequireGrounded)
            shouldPlay &= IsGrounded;

        if (!shouldPlay)
        {
            StopFootsteps();
            return;
        }

        AudioClip desiredClip = sprinting
            ? (runFootstepClip != null ? runFootstepClip : walkFootstepClip)
            : walkFootstepClip;
        bool isRun = sprinting;

        if (desiredClip == null)
        {
            StopFootsteps();
            return;
        }

        if (!footstepsPlaying || footstepSource.clip != desiredClip || lastFootstepWasRun != isRun)
        {
            footstepSource.clip = desiredClip;
            footstepSource.loop = true;
            footstepSource.volume = footstepVolume;
            footstepSource.Play();
            footstepsPlaying = true;
            lastFootstepWasRun = isRun;
        }
        else
        {
            footstepSource.volume = footstepVolume;
        }
    }

    private void StopFootsteps()
    {
        if (footstepSource != null && footstepsPlaying)
            footstepSource.Stop();

        footstepsPlaying = false;
    }

    private void SetAnimatorBoolIfExists(string parameterName, bool value)
    {
        if (playerAnimator == null || string.IsNullOrEmpty(parameterName))
            return;

        if (!HasAnimatorParameter(parameterName, AnimatorControllerParameterType.Bool))
            return;

        playerAnimator.SetBool(parameterName, value);
    }

    private void SetAnimatorTriggerIfExists(string parameterName)
    {
        if (playerAnimator == null || string.IsNullOrEmpty(parameterName))
            return;

        if (!HasAnimatorParameter(parameterName, AnimatorControllerParameterType.Trigger))
            return;

        playerAnimator.SetTrigger(parameterName);
    }

    private bool HasAnimatorParameter(string parameterName, AnimatorControllerParameterType parameterType)
    {
        if (playerAnimator == null)
            return false;

        AnimatorControllerParameter[] parameters = playerAnimator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            AnimatorControllerParameter parameter = parameters[i];
            if (parameter.type == parameterType && parameter.name == parameterName)
                return true;
        }

        return false;
    }

    private Vector2 GetInteractionCenter()
    {
        Vector2 center = interactionPoint != null ? interactionPoint.position : transform.position;
        float direction = isFacingRight ? 1f : -1f;
        center += Vector2.right * direction * interactionForwardOffset;
        return center;
    }

    private Vector2 GetPickupCenter()
    {
        return interactionPoint != null ? interactionPoint.position : transform.position;
    }

    private Collider2D FindClosestTaggedTarget(Collider2D[] hits, Vector2 center, string targetTag)
    {
        Collider2D closestTarget = null;
        float closestDistance = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null)
                continue;

            if (FindTaggedTransform(hit.transform, targetTag) == null)
                continue;

            Vector2 closestPoint = hit.ClosestPoint(center);
            float distance = (closestPoint - center).sqrMagnitude;

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestTarget = hit;
            }
        }

        return closestTarget;
    }

    private Collider2D FindClosestPickupTarget(Vector2 center)
    {
        Collider2D closestTarget = null;
        float closestDistance = float.MaxValue;
        float maxDistance = Mathf.Max(interactionRadius, 0f);
        Collider2D[] playerColliders = GetComponents<Collider2D>();

        UpdateClosestPickupFromComponent(FindObjectsOfType<Paper>(), playerColliders, center, maxDistance, ref closestTarget, ref closestDistance);
        UpdateClosestPickupFromComponent(FindObjectsOfType<CollectFuel>(), playerColliders, center, maxDistance, ref closestTarget, ref closestDistance);
        UpdateClosestPickupFromComponent(FindObjectsOfType<CollectKeyCard>(), playerColliders, center, maxDistance, ref closestTarget, ref closestDistance);
        UpdateClosestPickupFromComponent(FindObjectsOfType<KeyCollect>(), playerColliders, center, maxDistance, ref closestTarget, ref closestDistance);
        UpdateClosestPickupFromComponent(FindObjectsOfType<GetCode>(), playerColliders, center, maxDistance, ref closestTarget, ref closestDistance);

        if (!string.IsNullOrEmpty(itemTag))
        {
            try
            {
                GameObject[] taggedItems = GameObject.FindGameObjectsWithTag(itemTag);
                for (int i = 0; i < taggedItems.Length; i++)
                {
                    UpdateClosestPickupCandidate(
                        taggedItems[i] != null ? taggedItems[i].transform : null,
                        playerColliders,
                        center,
                        maxDistance,
                        ref closestTarget,
                        ref closestDistance);
                }
            }
            catch (UnityException)
            {
            }
        }

        return closestTarget;
    }

    private void UpdateClosestPickupFromComponent<T>(T[] components, Collider2D[] playerColliders, Vector2 center, float maxDistance, ref Collider2D closestTarget, ref float closestDistance)
        where T : Component
    {
        for (int i = 0; i < components.Length; i++)
        {
            UpdateClosestPickupCandidate(
                components[i] != null ? components[i].transform : null,
                playerColliders,
                center,
                maxDistance,
                ref closestTarget,
                ref closestDistance);
        }
    }

    private void UpdateClosestPickupCandidate(Transform candidateTransform, Collider2D[] playerColliders, Vector2 center, float maxDistance, ref Collider2D closestTarget, ref float closestDistance)
    {
        if (candidateTransform == null)
            return;

        Collider2D candidateCollider = FindColliderInHierarchy(candidateTransform);
        if (candidateCollider == null)
            return;

        float distance = GetPickupDistance(candidateCollider, playerColliders, center);

        if (distance > maxDistance || distance >= closestDistance)
            return;

        closestDistance = distance;
        closestTarget = candidateCollider;
    }

    private float GetPickupDistance(Collider2D pickupCollider, Collider2D[] playerColliders, Vector2 center)
    {
        if (pickupCollider != null && playerColliders != null)
        {
            float closestPlayerDistance = float.MaxValue;

            for (int i = 0; i < playerColliders.Length; i++)
            {
                Collider2D playerCollider = playerColliders[i];
                if (playerCollider == null || !playerCollider.enabled || playerCollider.isTrigger)
                    continue;

                ColliderDistance2D separation = pickupCollider.Distance(playerCollider);
                float currentDistance = separation.isOverlapped ? 0f : separation.distance;

                if (currentDistance < closestPlayerDistance)
                    closestPlayerDistance = currentDistance;
            }

            if (closestPlayerDistance < float.MaxValue)
                return closestPlayerDistance;
        }

        Vector2 closestPoint = pickupCollider != null ? pickupCollider.ClosestPoint(center) : center;
        return Vector2.Distance(closestPoint, center);
    }

    private Collider2D FindClosestDoorTarget(Collider2D[] hits, Vector2 center)
    {
        Collider2D closestTarget = null;
        float closestDistance = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null)
                continue;

            bool isDoor = FindTaggedTransform(hit.transform, doorTag) != null ||
                          FindDoorInteraction(hit.transform) != null ||
                          FindDoor(hit.transform) != null;

            if (!isDoor)
                continue;

            Vector2 closestPoint = hit.ClosestPoint(center);
            float distance = (closestPoint - center).sqrMagnitude;

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestTarget = hit;
            }
        }

        return closestTarget;
    }

    private Transform FindTaggedTransform(Transform startTransform, string targetTag)
    {
        if (startTransform == null || string.IsNullOrEmpty(targetTag))
            return null;

        Transform current = startTransform;
        while (current != null)
        {
            if (current.tag == targetTag)
                return current;

            current = current.parent;
        }

        return null;
    }

    private DoorInteraction FindDoorInteraction(Transform startTransform)
    {
        return FindComponentInHierarchy<DoorInteraction>(startTransform);
    }

    private Door FindDoor(Transform startTransform)
    {
        return FindComponentInHierarchy<Door>(startTransform);
    }

    private Paper FindPaper(Transform startTransform)
    {
        return FindComponentInHierarchy<Paper>(startTransform);
    }

    private CollectFuel FindFuel(Transform startTransform)
    {
        return FindComponentInHierarchy<CollectFuel>(startTransform);
    }

    private CollectKeyCard FindKeyCard(Transform startTransform)
    {
        return FindComponentInHierarchy<CollectKeyCard>(startTransform);
    }

    private KeyCollect FindKey(Transform startTransform)
    {
        return FindComponentInHierarchy<KeyCollect>(startTransform);
    }

    private GetCode FindCodePaper(Transform startTransform)
    {
        return FindComponentInHierarchy<GetCode>(startTransform);
    }

    private Collider2D FindColliderInHierarchy(Transform startTransform)
    {
        return FindComponentInHierarchy<Collider2D>(startTransform);
    }

    private T FindComponentInHierarchy<T>(Transform startTransform) where T : Component
    {
        if (startTransform == null)
            return null;

        T component = startTransform.GetComponent<T>();
        if (component != null)
            return component;

        component = startTransform.GetComponentInChildren<T>();
        if (component != null)
            return component;

        return startTransform.GetComponentInParent<T>();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(GetInteractionCenter(), interactionRadius);
    }

    private void RestoreJumpOnLanding(Collider2D collider)
    {
        if (!jumpConsumed || groundDetector == null || collider == null)
            return;

        if (!groundDetector.IsGroundCollider(collider))
            return;

        if (body != null && body.velocity.y > 0.01f)
            return;

        jumpConsumed = false;
    }
}
