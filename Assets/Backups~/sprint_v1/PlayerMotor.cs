using UnityEngine;

public class PlayerMotor : MonoBehaviour
{
    private CharacterController controller;
    private Vector3 playerVelocity;
    private bool isGrounded;
    public float speed = 3f;
    public float gravity = -9.8f;
    public float jumpHeight = 3f;

    [Header("Crouch")]
    [Tooltip("CharacterController height while crouched.")]
    public float crouchHeight = 1f;
    [Range(0.1f, 1f)] public float crouchSpeedMultiplier = 0.5f;
    [Tooltip("How fast you go down and up. Higher is quicker.")]
    public float crouchTransitionSpeed = 6f;
    [Tooltip("Layers that can stop you standing up (ceilings, tables, vents).")]
    public LayerMask ceilingMask = ~0;
    [Tooltip("Extra headroom required above the standing height.")]
    public float headroomMargin = 0.05f;

    [Header("Walls")]
    [Tooltip("Walking into a wall more head-on than this (degrees) stops you dead instead of sliding along it.")]
    [Range(0f, 90f)] public float wallStopAngle = 45f;
    [Tooltip("What counts as a wall.")]
    public LayerMask wallMask = ~0;

    [HideInInspector] public float currentSpeed;
    /// <summary>How fast the player actually moved sideways this frame (0 when pressed against a wall).</summary>
    public float ActualSpeed { get; private set; }
    [HideInInspector] public float externalSpeedMultiplier = 1f; // e.g. slowed while aiming
    [HideInInspector] public float hitSlowMultiplier = 1f;       // slowed while recovering from a hit

    /// <summary>Where the player is trying to move this frame (world space, m/s), even if blocked.</summary>
    public Vector3 DesiredVelocity { get; private set; }

    /// <summary>0 = standing, 1 = fully crouched (eased).</summary>
    public float CrouchAmount { get; private set; }
    public bool IsCrouching => crouchRaw > 0.5f;
    /// <summary>True while something is directly above and the player can't stand.</summary>
    public bool IsBlockedAbove { get; private set; }
    /// <summary>Speed multiplier from crouching, 1 when standing.</summary>
    public float SpeedMultiplier => Mathf.Lerp(1f, crouchSpeedMultiplier, CrouchAmount);
    /// <summary>How far the top of the player has dropped from standing (negative when crouched).</summary>
    public float HeightOffset => controller ? controller.height - standHeight : 0f;

    private bool wantsCrouch;
    private float crouchRaw;
    private float standHeight;
    private Vector3 standCenter;
    private readonly RaycastHit[] ceilingHits = new RaycastHit[8];

    void Start()
    {
        controller = GetComponent<CharacterController>();
        standHeight = controller.height;
        standCenter = controller.center;
    }

    void Update()
    {
        isGrounded = controller.isGrounded;
        UpdateCrouch(Time.deltaTime);
    }

    // Toggle: pressing to stand does nothing while something is overhead.
    public void ToggleCrouch()
    {
        if (wantsCrouch)
        {
            if (CanStand()) wantsCrouch = false;
        }
        else
        {
            wantsCrouch = true;
        }
    }

    // Direct set (used for hold-to-crouch and when input is switched off).
    // If blocked, the player stays down and stands automatically once clear.
    public void SetCrouch(bool crouch) => wantsCrouch = crouch;

    // receive inputs for our InputManager.cs and apply them to our character controller
    public void ProcessMove(Vector2 input)
    {
        Vector3 moveDirection = Vector3.zero;
        moveDirection.x = input.x;
        moveDirection.z = input.y;

        float moveSpeed = speed * SpeedMultiplier * externalSpeedMultiplier * hitSlowMultiplier;

        // intended horizontal speed, independent of frame timing
        currentSpeed = Mathf.Clamp01(input.magnitude) * moveSpeed;
        DesiredVelocity = transform.TransformDirection(moveDirection) * moveSpeed;

        Vector3 move = transform.TransformDirection(moveDirection) * moveSpeed * Time.deltaTime;
        if (HeadOnIntoWall(move)) move = Vector3.zero; // stop dead rather than grinding along it

        Vector3 before = transform.position;
        controller.Move(move);
        Vector3 moved = transform.position - before;
        moved.y = 0f;
        ActualSpeed = Time.deltaTime > 0f ? moved.magnitude / Time.deltaTime : 0f;
        currentSpeed = Mathf.Min(currentSpeed, ActualSpeed); // bob and footsteps follow real movement

        playerVelocity.y += gravity * Time.deltaTime;
        if (isGrounded && playerVelocity.y < 0)
            playerVelocity.y = -2f;
        controller.Move(playerVelocity * Time.deltaTime);
    }

    private readonly RaycastHit[] wallHits = new RaycastHit[8];

    // Is this move pushing almost straight into a wall (forwards, backwards or sideways)?
    private bool HeadOnIntoWall(Vector3 move)
    {
        Vector3 flat = new Vector3(move.x, 0f, move.z);
        float len = flat.magnitude;
        if (len < 0.00001f) return false;
        Vector3 dir = flat / len;

        float r = controller.radius * 0.95f;
        Vector3 c = transform.TransformPoint(controller.center);
        float half = Mathf.Max(0f, controller.height * 0.5f - controller.radius);
        Vector3 top = c + Vector3.up * half;
        Vector3 bottom = c - Vector3.up * half + Vector3.up * controller.stepOffset; // ignore small steps and kerbs
        if (bottom.y > top.y) bottom.y = top.y;

        int n = Physics.CapsuleCastNonAlloc(bottom, top, r, dir, wallHits, len + controller.skinWidth + 0.03f,
                                            wallMask, QueryTriggerInteraction.Ignore);
        float cosStop = Mathf.Cos(wallStopAngle * Mathf.Deg2Rad);
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = wallHits[i];
            if (!h.collider || h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance <= 0f) continue;
            if (h.collider.GetComponentInParent<Door>()) continue;  // doors get pushed open, not stopped at
            if (Mathf.Abs(h.normal.y) > 0.5f) continue;              // floors and ramps aren't walls
            Vector3 nrm = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
            if (Vector3.Dot(-dir, nrm) >= cosStop) return true;
        }
        return false;
    }

    public void Jump()
    {
        if (isGrounded && !IsCrouching)
        {
            playerVelocity.y = Mathf.Sqrt(jumpHeight * -3.0f * gravity);
        }
    }

    private void UpdateCrouch(float dt)
    {
        IsBlockedAbove = crouchRaw > 0f && !CanStand();

        // stay down while anything is overhead
        bool crouched = wantsCrouch || IsBlockedAbove;

        crouchRaw = Mathf.MoveTowards(crouchRaw, crouched ? 1f : 0f, dt * crouchTransitionSpeed);
        CrouchAmount = Mathf.SmoothStep(0f, 1f, crouchRaw);

        // shrink from the top so feet stay on the floor
        float h = Mathf.Lerp(standHeight, crouchHeight, CrouchAmount);
        controller.height = h;
        controller.center = standCenter + Vector3.down * ((standHeight - h) * 0.5f);
    }

    // Sweeps a sphere up from the top of the current capsule to full standing height.
    private bool CanStand()
    {
        float radius = controller.radius * 0.95f;
        Vector3 top = transform.position + controller.center
                    + Vector3.up * (controller.height * 0.5f - controller.radius);
        float distance = standHeight - controller.height + headroomMargin;
        if (distance <= 0f) return true;

        int count = Physics.SphereCastNonAlloc(top, radius, Vector3.up, ceilingHits,
                                               distance, ceilingMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            // ignore the player's own colliders
            if (ceilingHits[i].collider.transform.IsChildOf(transform)) continue;
            return false;
        }
        return true;
    }

    void OnDrawGizmosSelected()
    {
        CharacterController cc = controller ? controller : GetComponent<CharacterController>();
        if (!cc) return;

        float fullHeight = Application.isPlaying ? standHeight : cc.height;
        Vector3 top = transform.position + cc.center + Vector3.up * (cc.height * 0.5f - cc.radius);
        float distance = fullHeight - cc.height + headroomMargin;

        Gizmos.color = IsBlockedAbove ? Color.red : Color.green;
        Gizmos.DrawWireSphere(top + Vector3.up * Mathf.Max(distance, 0f), cc.radius * 0.95f);
    }
}