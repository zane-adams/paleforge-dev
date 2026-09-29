using UnityEngine;
using UnityEngine.InputSystem; // Added for the New Input System

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement Speeds")]
    public float walkSpeed = 5f;
    public float crouchSpeed = 2.5f;
    
    [Header("Crouch Settings")]
    public float standingHeight = 2f;
    public float crouchingHeight = 1f;

    [Header("Physics & Jump")]
    public float gravity = -9.81f;
    public float jumpHeight = 1.5f; // Added jump height in meters

    private CharacterController controller;
    private Vector3 velocity;
    private float currentSpeed;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        currentSpeed = walkSpeed;
        controller.height = standingHeight;
    }

    void Update()
    {
        // 1. Reset downward velocity when grounded
        if (controller.isGrounded && velocity.y < 0)
        {
            velocity.y = -2f; // Small constant downward force to stay stuck to slope/ground
        }

        // 2. Get WASD / Arrow Key input using the New Input System
        Vector2 inputMovement = Vector2.zero;
        if (Keyboard.current != null)
        {
            float moveX = 0f;
            float moveZ = 0f;

            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) moveZ = 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) moveZ = -1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) moveX = -1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) moveX = 1f;

            inputMovement = new Vector2(moveX, moveZ).normalized;
        }

        // 3. Handle Crouching
        if (Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed)
        {
            controller.height = crouchingHeight;
            currentSpeed = crouchSpeed;
        }
        else
        {
            controller.height = standingHeight;
            currentSpeed = walkSpeed;
        }

        // 4. Handle Jumping (Spacebar)
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && controller.isGrounded)
        {
            // Velocity formula: v = sqrt(height * -2 * gravity)
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        // 5. Calculate movement direction relative to player's facing direction
        Vector3 move = transform.right * inputMovement.x + transform.forward * inputMovement.y;

        // 6. Move horizontal
        controller.Move(move * currentSpeed * Time.deltaTime);

        // 7. Apply gravity & vertical movement
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}