using UnityEngine;

// Runs after default scripts, so the InputManager has already called ProcessLook this frame
// and the motor has already moved the player before the camera is placed.
[DefaultExecutionOrder(100)]
public class PlayerLook : MonoBehaviour
{
    public Camera cam;

    [Header("Look")]
    [Tooltip("Degrees per pixel of mouse movement. Mouse delta is already per-frame, so no deltaTime is applied.")]
    public float sensitivityX = 0.12f;
    public float sensitivityY = 0.12f;
    public float maxPitch = 80f;
    [Tooltip("How fast the view catches up to input. Higher is snappier, 0 is raw input.")]
    public float lookSmoothing = 30f;

    [Header("View Bob")]
    public bool bobEnabled = true;
    public float bobSpeed = 14f;              // base step rate, radians/sec
    public float bobVerticalAmount = 0.06f;   // metres
    public float bobHorizontalAmount = 0.035f;
    public float bobRollAmount = 0.8f;        // degrees of side-to-side head roll
    public float bobPitchAmount = 0.5f;       // degrees of nod on each footfall
    public float fullBobAtSpeed = 5f;         // player speed giving 100% bob
    public float maxBobScale = 1.4f;          // cap when sprinting above fullBobAtSpeed
    public float bobSettleSpeed = 10f;        // how fast bob strength fades in/out

    [Header("Crouch")]
    [Tooltip("Bob size while crouched, relative to walking.")]
    public float crouchBobMultiplier = 1.6f;
    [Tooltip("Step rate while crouched, relative to walking. Lower is a slower, heavier sway.")]
    public float crouchBobFrequency = 0.8f;

    [Header("Unsteady (Danger)")]
    public bool unsteadyInDanger = true;
    [Tooltip("How much deeper the bob gets in Danger (2.2 = over twice as deep).")]
    public float dangerBobMultiplier = 2.2f;
    [Tooltip("Step rate in Danger relative to normal. Lower = heavier, dragging steps.")]
    public float dangerBobFrequency = 0.8f;
    [Tooltip("Degrees of slow, drifting sway, like struggling to keep balance.")]
    public float dangerWobble = 2f;
    public float dangerWobbleSpeed = 0.6f;
    [Tooltip("Heavier, faster breathing when standing still in Danger.")]
    public float dangerBreathMultiplier = 2.5f;
    [Tooltip("How quickly the unsteadiness fades in and out.")]
    public float dangerBlendSpeed = 1.5f;

    [Header("Strafe Tilt")]
    public float strafeTiltAngle = 1.5f;      // degrees at full strafe speed
    public float strafeTiltSpeed = 8f;

    [Header("Idle Breathing")]
    public float breathSpeed = 1.6f;
    public float breathAmount = 0.008f;

    [Header("Landing")]
    public float landMinFallSpeed = 4f;       // ignore tiny drops (stairs, slopes)
    public float landImpactScale = 0.12f;
    public float maxLandImpulse = 2.5f;
    public float maxLandDip = 0.15f;          // metres
    public float landStiffness = 140f;
    public float landDamping = 14f;           // lower = bouncier
    public float landPitchScale = 18f;        // degrees of nod per metre of dip

    // Set by other scripts (like PlayerKnockdown) to layer extra motion on the camera.
    [HideInInspector] public Vector3 externalPosOffset;
    [HideInInspector] public Vector3 externalRotOffset;   // euler degrees
    [HideInInspector] public bool bobSuppressed;
    [HideInInspector] public bool lookLocked;              // ignore mouse input (knockdown)
    [HideInInspector] public float sensitivityMultiplier = 1f; // lowered while aiming down sights
    [HideInInspector] public float bobScale = 1f;              // reduced while aiming down sights

    [Header("Camera Recoil")]
    public float recoilStiffness = 120f;
    public float recoilDamping = 14f;
    private Vector2 recoil, recoilVel;                     // x = up (degrees), y = right

    private PlayerMotor motor;
    private PlayerHealth health;
    private float unsteady;
    private float wobblePhase;
    private float breathPhase;
    private CharacterController controller;
    private Vector3 camRestPos;

    private float yaw, pitch, targetYaw, targetPitch;

    private float bobTimer, bobBlend;
    private float strafeTilt;

    private float groundedTimer;
    private bool wasGrounded = true;
    private float airVelY;
    private float landOffset, landVel;

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked; // keeps the mouse centered in the Game view
        Cursor.visible = false;                   // hides it (press Esc in the editor to get it back)

        motor = GetComponent<PlayerMotor>();
        health = GetComponent<PlayerHealth>();
        controller = GetComponent<CharacterController>();
        camRestPos = cam.transform.localPosition;

        yaw = targetYaw = transform.eulerAngles.y;
        float p = cam.transform.localEulerAngles.x;
        pitch = targetPitch = p > 180f ? p - 360f : p;
    }

    // Only records input. Rotation is applied smoothly in LateUpdate.
    public void ProcessLook(Vector2 input)
    {
        if (lookLocked) return;

        targetYaw += input.x * sensitivityX * sensitivityMultiplier;
        targetPitch = Mathf.Clamp(targetPitch - input.y * sensitivityY * sensitivityMultiplier, -maxPitch, maxPitch);
    }

    // Kicks the view up (and slightly sideways) in degrees; it springs back on its own.
    public void AddRecoil(float up, float side)
    {
        recoilVel += new Vector2(up, side) * 18f;
    }

    // Smoothly turns the view to face a world point (used when knocked down).
    public void FaceTowards(Vector3 worldPoint)
    {
        Vector3 dir = worldPoint - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;

        float desired = Quaternion.LookRotation(dir).eulerAngles.y;
        targetYaw = yaw + Mathf.DeltaAngle(yaw, desired);
        targetPitch = 0f;
    }

    // Instantly face a direction with no smoothing (used on respawn).
    public void SnapRotation(float newYaw, float newPitch = 0f)
    {
        yaw = targetYaw = newYaw;
        pitch = targetPitch = Mathf.Clamp(newPitch, -maxPitch, maxPitch);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        bobTimer = bobBlend = 0f;
        landOffset = landVel = 0f;
        strafeTilt = 0f;
        recoil = recoilVel = Vector2.zero;
        wasGrounded = true;
        airVelY = 0f;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        UpdateLook(dt);
        bool grounded = UpdateGrounded(dt);

        // ---- View bob ----
        float speed = motor != null ? motor.currentSpeed : 0f;
        float crouch = motor != null ? motor.CrouchAmount : 0f;
        bool moving = bobEnabled && !bobSuppressed && grounded && speed > 0.1f;

        // unsteadiness eases in when entering Danger
        bool hurt = unsteadyInDanger && health != null && !health.IsDead
                    && health.State == PlayerHealth.Condition.Danger;
        unsteady = Mathf.Lerp(unsteady, hurt ? 1f : 0f, 1f - Mathf.Exp(-dangerBlendSpeed * dt));

        // measure speed against crouch speed while crouched, so slow crouch-walking still bobs fully
        float fullSpeed = fullBobAtSpeed * (motor != null ? motor.SpeedMultiplier : 1f);
        float speedScale = Mathf.Min(speed / fullSpeed, maxBobScale);
        float targetBlend = moving ? speedScale : 0f;

        // exponential smoothing: frame-rate independent and eases in/out instead of linear ramps
        bobBlend = Mathf.Lerp(bobBlend, targetBlend, 1f - Mathf.Exp(-bobSettleSpeed * dt));

        if (moving)
        {
            // faster steps when moving faster, accumulated so frequency changes never pop
            bobTimer += dt * bobSpeed * (0.7f + 0.3f * speedScale)
                        * Mathf.Lerp(1f, crouchBobFrequency, crouch)
                        * Mathf.Lerp(1f, dangerBobFrequency, unsteady);
        }
        else if (bobBlend < 0.001f)
        {
            bobBlend = 0f;
            bobTimer = 0f; // sin(0) == 0, so restarting never pops
        }

        float s = Mathf.Sin(bobTimer);          // one dip per footstep
        float c = Mathf.Cos(bobTimer * 0.5f);   // one sway per left+right pair (figure 8)

        float bobStrength = bobBlend * bobScale
                          * Mathf.Lerp(1f, crouchBobMultiplier, crouch)
                          * Mathf.Lerp(1f, dangerBobMultiplier, unsteady);

        Vector3 bobPos = new Vector3(c * bobHorizontalAmount, s * bobVerticalAmount, 0f) * bobStrength;
        float bobRoll = -c * bobRollAmount * bobStrength;
        float bobPitch = -s * bobPitchAmount * bobStrength;

        // slow drifting sway in Danger, stronger while walking, faint when standing
        wobblePhase += dt * dangerWobbleSpeed;
        float wobbleWeight = unsteady * Mathf.Lerp(0.4f, 1f, Mathf.Clamp01(bobBlend));
        float wobbleRoll = (Mathf.PerlinNoise(wobblePhase, 0.37f) - 0.5f) * 2f * dangerWobble * wobbleWeight;
        float wobblePitch = (Mathf.PerlinNoise(0.71f, wobblePhase) - 0.5f) * dangerWobble * wobbleWeight;
        bobPos.x += -wobbleRoll * 0.008f; // drift sideways with the tilt

        // ---- Idle breathing, fades out as walking bob fades in ----
        breathPhase += dt * breathSpeed * Mathf.Lerp(1f, 1.8f, unsteady);
        float breath = Mathf.Sin(breathPhase) * breathAmount * Mathf.Lerp(1f, dangerBreathMultiplier, unsteady)
                       * (1f - Mathf.Clamp01(bobBlend));

        // ---- Strafe tilt ----
        float lateral = controller != null && !bobSuppressed ? Vector3.Dot(controller.velocity, transform.right) : 0f;
        float targetTilt = -Mathf.Clamp(lateral / fullBobAtSpeed, -1f, 1f) * strafeTiltAngle;
        strafeTilt = Mathf.Lerp(strafeTilt, targetTilt, 1f - Mathf.Exp(-strafeTiltSpeed * dt));

        // ---- Landing spring ----
        float sdt = Mathf.Min(dt, 0.05f); // keep the spring stable on frame hitches
        float accel = -landStiffness * landOffset - landDamping * landVel;
        landVel += accel * sdt;
        landOffset = Mathf.Max(landOffset + landVel * sdt, -maxLandDip);
        float landPitch = -landOffset * landPitchScale;

        // ---- Recoil spring ----
        recoilVel += (-recoil * recoilStiffness - recoilVel * recoilDamping) * sdt;
        recoil += recoilVel * sdt;

        // ---- Apply ----
        float crouchDrop = motor != null ? motor.HeightOffset : 0f; // camera follows the shrinking capsule
        cam.transform.localPosition = camRestPos + bobPos + Vector3.up * (breath + landOffset + crouchDrop) + externalPosOffset;
        cam.transform.localRotation = Quaternion.Euler(
            pitch + bobPitch + landPitch + wobblePitch - recoil.x + externalRotOffset.x,
            externalRotOffset.y + recoil.y,
            bobRoll + strafeTilt + wobbleRoll + externalRotOffset.z);
    }

    private void UpdateLook(float dt)
    {
        if (lookSmoothing > 0f)
        {
            float t = 1f - Mathf.Exp(-lookSmoothing * dt);
            yaw = Mathf.Lerp(yaw, targetYaw, t);
            pitch = Mathf.Lerp(pitch, targetPitch, t);
        }
        else
        {
            yaw = targetYaw;
            pitch = targetPitch;
        }

        // keep yaw from growing forever
        if (Mathf.Abs(targetYaw) > 360f)
        {
            float wrap = 360f * Mathf.Sign(targetYaw);
            targetYaw -= wrap;
            yaw -= wrap;
        }

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private bool UpdateGrounded(float dt)
    {
        if (controller == null) return true;

        bool rawGrounded = controller.isGrounded;

        if (!rawGrounded)
        {
            airVelY = controller.velocity.y;
        }
        else if (!wasGrounded && airVelY < -landMinFallSpeed)
        {
            landVel -= Mathf.Min(-airVelY * landImpactScale, maxLandImpulse);
            airVelY = 0f;
        }
        wasGrounded = rawGrounded;

        // CharacterController.isGrounded flickers on slopes and steps, so hold it briefly
        groundedTimer = rawGrounded ? 0.1f : groundedTimer - dt;
        return groundedTimer > 0f;
    }
}