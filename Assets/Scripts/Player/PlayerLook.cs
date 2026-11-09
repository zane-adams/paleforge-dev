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

    [Header("Wall Clipping")]
    [Tooltip("Keeps the camera at least this far from walls so it never sees through them.")]
    public float cameraWallClearance = 0.2f;
    [Tooltip("The camera's near clip plane is kept at or below this. A big near plane (the default 0.3) " +
             "pokes its corners through walls at the sides of the screen.")]
    public float maxNearClip = 0.03f;
    [Tooltip("What the camera is kept out of (walls, doors, scenery).")]
    public LayerMask cameraBlockers = ~0;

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

    [Header("Sprint Bob")]
    [Tooltip("Bob size while sprinting, relative to walking.")]
    public float sprintBobMultiplier = 2f;
    [Tooltip("Step rate while sprinting, relative to walking.")]
    public float sprintBobFrequency = 1.35f;
    [Tooltip("Extra side-to-side head roll while sprinting.")]
    public float sprintRollMultiplier = 1.8f;
    [Tooltip("The view tips forward a little while sprinting (degrees).")]
    public float sprintLean = 1.5f;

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
    [Header("Getting Hit")]
    [Tooltip("How far the view pitches down when hit, like stumbling and catching yourself (degrees).")]
    public float hitStumblePitch = 16f;
    [Tooltip("How far the camera drops when hit (metres).")]
    public float hitStumbleDip = 0.18f;
    [Tooltip("Extra knock in the direction of the blow (degrees).")]
    public float hitKnockAngle = 5f;
    [Tooltip("How far the camera is jolted (metres) in the direction of the blow.")]
    public float hitKnockOffset = 0.1f;
    [Tooltip("How far the player is actually pushed (metres).")]
    public float hitPushDistance = 0.35f;
    [Tooltip("How quickly the view recovers. Higher = snappier.")]
    public float hitRecoverStiffness = 70f;
    [Tooltip("Lower = the view wobbles a little as it settles.")]
    public float hitRecoverDamping = 11f;
    [Tooltip("A small tremor on top (degrees). 0 = none.")]
    public float hitShakeAngle = 0.8f;
    [Tooltip("Movement speed right after a hit (fraction of normal).")]
    [Range(0.05f, 1f)] public float hitSlowFactor = 0.3f;
    [Tooltip("Seconds to get back to full speed.")]
    public float hitSlowDuration = 1.6f;
    public float recoilStiffness = 120f;
    public float recoilDamping = 14f;
    private Vector2 recoil, recoilVel;                     // x = up (degrees), y = right
    private float shakeTrauma;                             // 0..1, fades out
    private Vector3 knockRot, knockRotVel;                 // degrees: pitch, yaw, roll
    private Vector3 knockPos, knockPosVel;                 // metres, camera-local
    private Vector3 pushVelocity;                          // world, decays
    private float slowTimer;

    private PlayerMotor motor;
    private PlayerHealth health;
    private float unsteady;
    private float wobblePhase;
    private float breathPhase;
    private CharacterController controller;
    private Vector3 camRestPos;

    private float yaw, pitch, targetYaw, targetPitch;

    private float bobTimer, bobBlend;

    /// <summary>The footstep cycle (one step every PI). Weapons use it to swing in time with the camera.</summary>
    public float BobPhase => bobTimer;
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

    // Jolts the camera when the player is hit. strength: about 0.5 light, 1 heavy.
    // blowDirection (optional): the way the blow travels; the view snaps along it.
    // The player is knocked a little in the direction of the blow, slowed for a moment, then recovers.
    public void AddShake(float strength, Vector3 blowDirection = default, bool slowDown = true)
    {
        strength = Mathf.Clamp(strength, 0f, 1.5f);
        shakeTrauma = Mathf.Clamp01(shakeTrauma + strength * 0.6f);

        Vector3 dir = blowDirection; dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) dir = -transform.forward; // unknown: assume from the front
        dir.Normalize();
        float back = Vector3.Dot(dir, transform.forward);  // +1 = shoved forward (hit from behind)
        float side = Vector3.Dot(dir, transform.right);    // +1 = shoved to the right

        // a stumble: the view lurches down as if you tripped and caught yourself,
        // plus a smaller knock in the direction of the blow
        float spring = Mathf.Sqrt(Mathf.Max(1f, hitRecoverStiffness)) * 1.7f; // impulse that peaks near the set amounts
        Vector3 rot = new Vector3(hitStumblePitch + back * hitKnockAngle,
                                  side * hitKnockAngle * 0.5f,
                                  -side * hitKnockAngle * 0.9f + Random.Range(-3f, 3f));
        knockRotVel += rot * strength * spring;

        Vector3 pos = new Vector3(side * hitKnockOffset, -hitStumbleDip, back * hitKnockOffset + 0.04f);
        knockPosVel += pos * strength * spring;

        // actually pushed a bit (spread over a fraction of a second)
        pushVelocity += dir * hitPushDistance * 6f * strength;

        if (slowDown) slowTimer = hitSlowDuration;
    }

    // Just shakes the view (nearby impacts, rumbling). No stumble, no push, no slowdown,
    // so it never interrupts walking or sprinting.
    public void AddTremor(float strength)
    {
        shakeTrauma = Mathf.Clamp01(shakeTrauma + Mathf.Clamp(strength, 0f, 1.5f) * 0.6f);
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
    public float Yaw => yaw;
    public float Pitch => pitch;

    public void SnapRotation(float newYaw, float newPitch = 0f)
    {
        yaw = targetYaw = newYaw;
        pitch = targetPitch = Mathf.Clamp(newPitch, -maxPitch, maxPitch);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        bobTimer = bobBlend = 0f;
        landOffset = landVel = 0f;
        strafeTilt = 0f;
        recoil = recoilVel = Vector2.zero;
        knockRot = knockRotVel = knockPos = knockPosVel = pushVelocity = Vector3.zero;
        shakeTrauma = slowTimer = 0f;
        if (motor) motor.hitSlowMultiplier = 1f;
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
        float sprint = motor != null ? motor.SprintAmount : 0f;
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
                        * Mathf.Lerp(1f, sprintBobFrequency, sprint)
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
                          * Mathf.Lerp(1f, sprintBobMultiplier, sprint)
                          * Mathf.Lerp(1f, dangerBobMultiplier, unsteady);

        Vector3 bobPos = new Vector3(c * bobHorizontalAmount, s * bobVerticalAmount, 0f) * bobStrength;
        float bobRoll = -c * bobRollAmount * bobStrength * Mathf.Lerp(1f, sprintRollMultiplier, sprint);
        float bobPitch = -s * bobPitchAmount * bobStrength + sprintLean * sprint * sprint;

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

        // ---- Shake ----
        // knock: springs back to rest
        knockRotVel += (-knockRot * hitRecoverStiffness - knockRotVel * hitRecoverDamping) * sdt;
        knockRot += knockRotVel * sdt;
        knockPosVel += (-knockPos * hitRecoverStiffness - knockPosVel * hitRecoverDamping) * sdt;
        knockPos += knockPosVel * sdt;

        // pushed a little way, easing off quickly
        if (pushVelocity.sqrMagnitude > 0.0001f)
        {
            if (controller && controller.enabled) controller.Move(pushVelocity * dt);
            pushVelocity *= Mathf.Exp(-6f * dt);
        }

        // slowed, then back to normal
        if (motor)
        {
            if (slowTimer > 0f)
            {
                slowTimer -= dt;
                float t = 1f - Mathf.Clamp01(slowTimer / Mathf.Max(0.05f, hitSlowDuration));
                motor.hitSlowMultiplier = Mathf.Lerp(hitSlowFactor, 1f, t * t);
            }
            else motor.hitSlowMultiplier = 1f;
        }

        // small tremor
        shakeTrauma = Mathf.MoveTowards(shakeTrauma, 0f, dt * 2.5f);
        float st = Time.time * 28f;
        Vector3 shake = new Vector3(Mathf.PerlinNoise(st, 0.1f) - 0.5f,
                                    Mathf.PerlinNoise(0.3f, st) - 0.5f,
                                    Mathf.PerlinNoise(st, 0.7f) - 0.5f) * (2f * shakeTrauma * hitShakeAngle);
        shake += knockRot;
        Vector3 jolt = knockPos;

        // ---- Apply ----
        float crouchDrop = motor != null ? motor.HeightOffset : 0f; // camera follows the shrinking capsule
        if (cam.nearClipPlane > maxNearClip) cam.nearClipPlane = maxNearClip; // stops the screen edges seeing through walls
        Vector3 camLocal = camRestPos + bobPos + Vector3.up * (breath + landOffset + crouchDrop) + externalPosOffset + jolt;
        cam.transform.localPosition = KeepOutOfWalls(camLocal);
        cam.transform.localRotation = Quaternion.Euler(
            pitch + bobPitch + landPitch + wobblePitch - recoil.x + externalRotOffset.x + shake.x,
            externalRotOffset.y + recoil.y + shake.y,
            bobRoll + strafeTilt + wobbleRoll + externalRotOffset.z + shake.z);
    }

    private readonly RaycastHit[] wallHits = new RaycastHit[8];

    // Bob, sway, tilt and knocks can push the camera outside the body. Sweep a small sphere from the
    // middle of the body (at camera height) to where the camera wants to be, and stop it short of any wall.
    Vector3 KeepOutOfWalls(Vector3 local)
    {
        Transform parent = cam.transform.parent;
        if (!parent || cameraWallClearance <= 0f) return local;

        Vector3 desired = parent.TransformPoint(local);
        Vector3 centre = controller ? transform.TransformPoint(controller.center) : transform.position;
        Vector3 anchor = new Vector3(centre.x, desired.y, centre.z);
        Vector3 offset = desired - anchor;
        float dist = offset.magnitude;
        if (dist < 0.0001f) return local;
        Vector3 dir = offset / dist;

        int n = Physics.SphereCastNonAlloc(anchor, cameraWallClearance, dir, wallHits, dist,
                                           cameraBlockers, QueryTriggerInteraction.Ignore);
        float allowed = dist;
        for (int i = 0; i < n; i++)
        {
            Collider c = wallHits[i].collider;
            if (!c || c.transform.IsChildOf(transform) || c.attachedRigidbody) continue; // self, bodies, loose props
            if (wallHits[i].distance <= 0f) continue; // started inside it: nothing sensible to do
            allowed = Mathf.Min(allowed, wallHits[i].distance);
        }
        if (allowed >= dist) return local;
        return parent.InverseTransformPoint(anchor + dir * allowed);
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