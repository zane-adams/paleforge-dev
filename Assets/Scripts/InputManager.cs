using UnityEngine;
using UnityEngine.InputSystem;

public class InputManager : MonoBehaviour
{
    private PlayerInput playerInput;
    public PlayerInput.OnFootActions onFoot;

    [Tooltip("On: press once to crouch, again to stand. Off: hold to crouch.")]
    public bool toggleCrouch = true;

    [Header("Sprint")]
    [Tooltip("Hold to sprint.")]
    public InputAction sprintHoldAction = new InputAction("SprintHold", InputActionType.Button, "<Keyboard>/leftShift");
    [Tooltip("Press to start sprinting, press again (or stop moving) to stop.")]
    public InputAction sprintToggleAction = new InputAction("SprintToggle", InputActionType.Button, "<Gamepad>/leftStickPress");

    [Header("Controller")]
    [Tooltip("How fast the right stick turns the camera at full tilt (degrees per second).")]
    public float stickLookSpeed = 170f;
    [Tooltip("Up/down turn speed compared to left/right.")]
    public float stickVerticalScale = 0.7f;
    [Tooltip("Small stick movements below this are ignored (stops drift).")]
    [Range(0f, 0.5f)] public float stickDeadzone = 0.15f;
    public bool invertStickY = false;
    [Tooltip("Mouse up looks down (set from the Settings menu).")]
    public bool invertMouseY = false;

    private PlayerMotor motor;
    private PlayerLook look;

    void Awake()
    {
        playerInput = new PlayerInput();
        onFoot = playerInput.OnFoot;

        motor = GetComponent<PlayerMotor>();
        look = GetComponent<PlayerLook>();

        onFoot.Jump.performed += ctx => motor.Jump();

        onFoot.Crouch.performed += ctx =>
        {
            motor.sprintToggled = false; // crouching ends an L3 sprint
            if (toggleCrouch) motor.ToggleCrouch();
            else motor.SetCrouch(true);
        };
        onFoot.Crouch.canceled += ctx =>
        {
            if (!toggleCrouch) motor.SetCrouch(false);
        };
    }

    // Movement runs every rendered frame so it lines up with the camera (no stutter).
    void Update()
    {
        // sprint: hold shift, or click L3 to toggle (ends when you stop moving)
        bool active = onFoot.enabled;
        if (!active) motor.sprintToggled = false;
        else if (sprintToggleAction.WasPressedThisFrame()) motor.sprintToggled = !motor.sprintToggled;
        motor.sprintInput = active && (sprintHoldAction.IsPressed() || motor.sprintToggled);

        motor.ProcessMove(onFoot.Movement.ReadValue<Vector2>());
    }

    private void LateUpdate()
    {
        Vector2 input = onFoot.Look.ReadValue<Vector2>();
        if (invertMouseY) input.y = -input.y;
        if (onFoot.enabled) input += StickLook();
        look.ProcessLook(input);
    }

    // The mouse gives movement per frame, the stick gives a held direction,
    // so the stick is turned into the same "per frame" amount here.
    Vector2 StickLook()
    {
        Gamepad pad = Gamepad.current;
        if (pad == null || !look || look.sensitivityX <= 0f || look.sensitivityY <= 0f) return Vector2.zero;

        Vector2 s = pad.rightStick.ReadValue();
        float m = s.magnitude;
        if (m <= stickDeadzone) return Vector2.zero;

        float k = Mathf.Clamp01((m - stickDeadzone) / (1f - stickDeadzone));
        s = s / m * (k * k);              // gentle near the middle, fast at the edge
        if (invertStickY) s.y = -s.y;

        float deg = stickLookSpeed * Time.deltaTime;
        return new Vector2(s.x * deg / look.sensitivityX, s.y * deg * stickVerticalScale / look.sensitivityY);
    }

    // Changes a gamepad button on an action (used to move bindings on weapons already in a scene).
    public static void SwapBinding(InputAction action, string from, string to)
    {
        if (action == null || action.enabled) return;
        for (int i = 0; i < action.bindings.Count; i++)
            if (action.bindings[i].path == from) action.ChangeBinding(i).WithPath(to);
    }

    private void OnEnable()
    {
        onFoot.Enable();
        sprintHoldAction.Enable();
        sprintToggleAction.Enable();
    }

    private void OnDisable()
    {
        onFoot.Disable();
        sprintHoldAction.Disable();
        sprintToggleAction.Disable();
        if (motor) motor.StopSprint();
        if (motor) motor.SetCrouch(false); // stand back up if input is switched off (knockdown)
    }
}
