using UnityEngine;

public class PlayerLook : MonoBehaviour
{
    public Camera cam;
    private float xRotation = 0f;

    public float xSensitivity = 30f;
    public float ySensitivity = 30f;

    [Header("View Bob")]
    public bool bobEnabled = true;
    public float bobSpeed = 14f;            // oscillation rate, radians/sec
    public float bobVerticalAmount = 0.08f; // metres
    public float bobHorizontalAmount = 0.04f;
    public float bobSettleSpeed = 8f;       // envelope fade in/out per second
    public float fullBobAtSpeed = 5f;       // player speed giving 100% bob

    private PlayerMotor motor;
    private Vector3 camRestPos;
    private float bobTimer;
    private float bobBlend;

    void Start()
    {
        motor = GetComponent<PlayerMotor>();
        camRestPos = cam.transform.localPosition;
    }

    public void ProcessLook(Vector2 input)
    {
        float mouseX = input.x;
        float mouseY = input.y;

        // calculate camera rotation for looking up and down
        xRotation -= (mouseY * Time.deltaTime) * ySensitivity;
        xRotation = Mathf.Clamp(xRotation, -80f, 80f);

        // apply to cam transform
        cam.transform.localRotation = Quaternion.Euler(xRotation, 0, 0);

        // rotate player to look left and right
        transform.Rotate(Vector3.up * (mouseX * Time.deltaTime) * xSensitivity);

        HandleBob();
    }

    private void HandleBob()
    {
        // read intended speed straight from the motor
        float speed = motor.currentSpeed;

        bool moving = bobEnabled && speed > 0.1f;
        float targetBlend = moving ? Mathf.Clamp01(speed / fullBobAtSpeed) : 0f;

        // smooth only the strength, never the wave itself
        bobBlend = Mathf.MoveTowards(bobBlend, targetBlend, Time.deltaTime * bobSettleSpeed);

        if (moving)
        {
            // constant rate so footstep rhythm stays steady as the envelope fades
            bobTimer += Time.deltaTime * bobSpeed;
        }
        else if (bobBlend <= 0f)
        {
            bobTimer = 0f; // sin(0) == 0, so restarting never pops
        }

        float y = Mathf.Sin(bobTimer) * bobVerticalAmount * bobBlend;
        float x = Mathf.Cos(bobTimer * 0.5f) * bobHorizontalAmount * bobBlend;

        cam.transform.localPosition = camRestPos + new Vector3(x, y, 0f);
    }
}