using UnityEngine;

public class Input_Manager : MonoBehaviour
{
    private PlayerMotor motor;

    void Awake()
    {
        motor = GetComponent<PlayerMotor>();
    }

    void Update()
    {
        // 1. Get WASD / Arrow Key Inputs
        float x = Input.GetAxisRaw("Horizontal"); // A/D or Left/Right
        float y = Input.GetAxisRaw("Vertical");   // W/S or Up/Down

        Vector2 input = new Vector2(x, y);

        // 2. Pass movement input to PlayerMotor
        motor.ProcessMove(input);

        // 3. Jump Input (Spacebar)
        if (Input.GetButtonDown("Jump"))
        {
            motor.Jump();
        }

        // 4. Crouch Input (Left Control)
        if (Input.GetKeyDown(KeyCode.LeftControl))
        {
            motor.ToggleCrouch();
        }
    }
}