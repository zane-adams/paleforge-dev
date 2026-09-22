using UnityEngine;
using UnityEngine.InputSystem;

public class InputManager : MonoBehaviour
{
    private PlayerInput playerInput;
    public PlayerInput.OnFootActions onFoot;

    [Tooltip("On: press once to crouch, again to stand. Off: hold to crouch.")]
    public bool toggleCrouch = true;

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
        motor.ProcessMove(onFoot.Movement.ReadValue<Vector2>());
    }

    private void LateUpdate()
    {
        look.ProcessLook(onFoot.Look.ReadValue<Vector2>());
    }

    private void OnEnable()
    {
        onFoot.Enable();
    }

    private void OnDisable()
    {
        onFoot.Disable();
        if (motor) motor.SetCrouch(false); // stand back up if input is switched off (knockdown)
    }
}