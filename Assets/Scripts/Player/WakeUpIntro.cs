using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

// Opening shot for a new game: you wake up lying in bed, sit up, look around the room,
// swing your legs off the right side of the bed and stand up. Then you get control.
//
// Setup:
//  1. Make an empty object on the bed's pillow at about eye height when lying down.
//     Point its blue arrow toward the foot of the bed. Drag it into "Lying Head".
//  2. Optional: make an empty object on the floor where you want to end up standing and
//     point its blue arrow the way you should face. Drag it into "Stand Point".
//     Left empty, you stand up just to the right of the bed, facing away from it.
//  3. Dying puts you back at the stand point until something else (like a save) sets a new
//     respawn point on PlayerDeath.
//  4. Put this on any object in the scene. The Main Menu plays it when you pick New Game.
//     Tick "Play When Menu Is Off" to also see it when the main menu is turned off.
[DefaultExecutionOrder(1500)]   // after the player's own look script, so this wins
public class WakeUpIntro : MonoBehaviour
{
    public static bool IsPlaying { get; private set; }

    [Header("Where")]
    [Tooltip("Your eyes while lying down. Blue arrow points toward the foot of the bed.")]
    public Transform lyingHead;
    [Tooltip("Where you end up standing (on the floor), facing its blue arrow. Empty = right side of the bed.")]
    public Transform standPoint;
    [Tooltip("How far right of the bed you stand when there's no Stand Point.")]
    public float standOutFromBed = 0.8f;

    [Header("Sitting Up")]
    [Tooltip("How much higher your eyes are when sitting up.")]
    public float sitHeight = 0.55f;
    [Tooltip("How far your head moves toward the foot of the bed when sitting up.")]
    public float sitForward = 0.25f;

    [Header("Looking Around")]
    public float lookLeftAngle = 55f;
    public float lookRightAngle = 65f;

    [Header("Timing (seconds)")]
    public float eyesOpenTime = 3f;
    public float sitUpTime = 1.8f;
    public float lookAroundTime = 4.5f;
    public float swingLegsTime = 1.5f;
    public float standUpTime = 1.2f;

    [Header("Sounds (optional)")]
    public AudioClip wakeBreath;
    public AudioClip sitUpSound;
    public AudioClip getUpSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Testing")]
    [Tooltip("Play on start when the Main Menu is turned off (Unity testing mode).")]
    public bool playWhenMenuIsOff = false;

    // ---------------------------------------------------------------------------------

    GameObject player;
    Transform root;
    CharacterController cc;
    PlayerLook look;
    InputManager input;
    Transform cam;
    readonly List<Behaviour> frozen = new List<Behaviour>();
    readonly List<Renderer> hidden = new List<Renderer>();
    readonly List<ShadowCastingMode> hiddenShadows = new List<ShadowCastingMode>();
    Transform respawnMarker;

    Vector3 camPos;
    Quaternion camRot;
    Image blink;
    AudioSource sfx;

    void Start()
    {
        if (!playWhenMenuIsOff) return;
        MainMenu menu = FindFirstObjectByType<MainMenu>();
        if (!menu || !menu.enabled || !menu.useMainMenu) Play();
    }

    public void Play()
    {
        if (IsPlaying) return;
        if (!lyingHead) { Debug.LogWarning("WakeUpIntro: set Lying Head first.", this); return; }
        player = GameObject.FindGameObjectWithTag("Player");
        if (!player) return;
        look = player.GetComponentInChildren<PlayerLook>();
        input = player.GetComponentInChildren<InputManager>();
        cc = player.GetComponentInChildren<CharacterController>();
        root = cc ? cc.transform : player.transform;
        cam = look && look.cam ? look.cam.transform : (Camera.main ? Camera.main.transform : null);
        if (!cam) return;
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        IsPlaying = true;
        Freeze(true);
        HideBody(true);

        // ---- the bed's directions ----
        Vector3 fwd = Vector3.ProjectOnPlane(lyingHead.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.ProjectOnPlane(lyingHead.up, Vector3.up);
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        float bedYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;

        Vector3 lie = lyingHead.position;
        Vector3 sit = lie + Vector3.up * sitHeight + fwd * sitForward;
        Vector3 edge = sit + right * 0.3f - Vector3.up * 0.05f;

        // ---- where you end up ----
        Vector3 eyeLocal = root.InverseTransformPoint(cam.position);   // eye height while standing
        Vector3 standRoot;
        float standYaw;
        if (standPoint)
        {
            standRoot = RootAt(standPoint.position);
            standYaw = standPoint.eulerAngles.y;
        }
        else
        {
            standRoot = RootAt(FloorBelow(sit + right * standOutFromBed));
            standYaw = bedYaw + 90f;   // facing away from the bed, to your right
        }
        PlaceRoot(standRoot, standYaw);
        Vector3 stand = standRoot + Quaternion.Euler(0f, standYaw, 0f) * eyeLocal;
        SetRespawn(standRoot, standYaw);

        // ---- poses ----
        Quaternion lieRot = Quaternion.Euler(-78f, bedYaw - 8f, 4f);   // staring at the ceiling, head a bit to one side
        Quaternion sitRot = Quaternion.Euler(12f, bedYaw, 0f);
        camPos = lie; camRot = lieRot;

        MakeBlink();
        SetBlink(1f);
        yield return null;

        // 1. eyes open slowly, with a couple of heavy blinks
        Play(wakeBreath);
        float[] keys = { 1f, 1f, 0.55f, 0.95f, 0.25f, 0.8f, 0f };
        yield return Over(eyesOpenTime, t =>
        {
            float f = t * (keys.Length - 1);
            int i = Mathf.Min((int)f, keys.Length - 2);
            SetBlink(Mathf.Lerp(keys[i], keys[i + 1], Smooth(f - i)));
            camPos = lie + Vector3.up * Mathf.Sin(t * Mathf.PI * 2f) * 0.01f;   // breathing
        });
        SetBlink(0f);

        // 2. sit up: the head arcs up and forward
        Play(sitUpSound);
        yield return Over(sitUpTime, t =>
        {
            float s = Smooth(t);
            Vector3 p = Vector3.Lerp(lie, sit, s);
            p -= fwd * Mathf.Sin(s * Mathf.PI) * 0.12f;   // curl, so it isn't a straight slide
            camPos = p;
            camRot = Quaternion.Slerp(lieRot, sitRot, Mathf.SmoothStep(0f, 1f, s));
        });

        // 3. look around: left, right, then back to the front
        float leftYaw = bedYaw - lookLeftAngle, rightYaw = bedYaw + lookRightAngle;
        float part = lookAroundTime / 4f;
        yield return Turn(sitRot, Quaternion.Euler(4f, leftYaw, 0f), part * 1.1f);
        yield return Hold(part * 0.5f);
        yield return Turn(camRot, Quaternion.Euler(8f, rightYaw, -2f), part * 1.4f);
        yield return Hold(part * 0.4f);
        yield return Turn(camRot, Quaternion.Euler(18f, bedYaw + 15f, 0f), part * 0.6f);

        // 4. swing the legs off the right side: turn to face right and lean to the edge
        Play(getUpSound);
        Quaternion edgeRot = Quaternion.Euler(28f, bedYaw + 90f, 0f);
        Quaternion swingFrom = camRot;
        yield return Over(swingLegsTime, t =>
        {
            float s = Smooth(t);
            camPos = Vector3.Lerp(sit, edge, s);
            camRot = Quaternion.Slerp(swingFrom, edgeRot, s);
        });

        // 5. stand up and step off
        Quaternion standRot = Quaternion.Euler(0f, standYaw, 0f);
        yield return Over(standUpTime, t =>
        {
            float s = Smooth(t);
            Vector3 p = Vector3.Lerp(edge, stand, s);
            p += Vector3.down * Mathf.Sin(s * Mathf.PI) * 0.08f;   // dip as you push up
            camPos = p;
            camRot = Quaternion.Slerp(edgeRot, standRot, Smooth(Mathf.Clamp01(t * 1.2f)));
        });

        // hand control back
        camPos = stand; camRot = standRot;
        yield return null;
        if (look) look.SnapRotation(standYaw, 0f);
        if (blink) Destroy(blink.canvas.gameObject);
        HideBody(false);
        IsPlaying = false;
        Freeze(false);
    }

    // Puts the camera on the animated pose after the player's look script has moved it.
    void LateUpdate()
    {
        if (!IsPlaying || !cam) return;
        cam.position = camPos;
        cam.rotation = camRot;
    }

    void OnDisable()
    {
        if (!IsPlaying) return;
        StopAllCoroutines();
        if (blink) Destroy(blink.canvas.gameObject);
        HideBody(false);
        IsPlaying = false;
        Freeze(false);
    }

    // ---------------- helpers ----------------

    IEnumerator Over(float time, System.Action<float> step)
    {
        float t = 0f;
        while (t < time)
        {
            step(time > 0f ? t / time : 1f);
            yield return null;
            t += Time.deltaTime;   // stops while paused
        }
        step(1f);
    }

    IEnumerator Turn(Quaternion from, Quaternion to, float time)
    {
        yield return Over(time, t => camRot = Quaternion.Slerp(from, to, Smooth(t)));
    }

    IEnumerator Hold(float time)
    {
        yield return Over(time, t => { });
    }

    static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    void Freeze(bool on)
    {
        if (on)
        {
            frozen.Clear();
            if (!player) return;
            foreach (MonoBehaviour mb in player.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!mb.enabled) continue;
                string n = mb.GetType().Name;
                if (mb is InputManager || n == "PlayerInteract" || n == "WeaponSwitcher")
                {
                    mb.enabled = false;
                    frozen.Add(mb);
                }
            }
        }
        else
        {
            foreach (Behaviour b in frozen) if (b) b.enabled = true;
            frozen.Clear();
        }
    }

    // The camera leaves its normal spot during the scene, so the player's own body would show.
    // Its meshes stay hidden (shadows still cast). Things held in front of the camera stay.
    void HideBody(bool hide)
    {
        if (hide)
        {
            hidden.Clear(); hiddenShadows.Clear();
            if (!player) return;
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                if (cam && r.transform.IsChildOf(cam)) continue;
                hidden.Add(r);
                hiddenShadows.Add(r.shadowCastingMode);
                r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }
        else
        {
            for (int i = 0; i < hidden.Count; i++) if (hidden[i]) hidden[i].shadowCastingMode = hiddenShadows[i];
            hidden.Clear(); hiddenShadows.Clear();
        }
    }

    // Dying sends you back to where you got out of bed.
    void SetRespawn(Vector3 rootPos, float yaw)
    {
        PlayerDeath death = player ? player.GetComponentInChildren<PlayerDeath>() : null;
        if (!death) return;
        if (!respawnMarker) respawnMarker = new GameObject("WakeUp Respawn Point").transform;
        respawnMarker.SetPositionAndRotation(rootPos, Quaternion.Euler(0f, yaw, 0f));
        death.respawnPoint = respawnMarker;
    }

    // Root position that puts the player's feet on the given floor point.
    Vector3 RootAt(Vector3 floor)
    {
        if (!cc) return floor;
        float feet = cc.center.y - cc.height * 0.5f;
        return floor + Vector3.up * (0.02f - feet * root.lossyScale.y);
    }

    Vector3 FloorBelow(Vector3 from)
    {
        RaycastHit[] hits = Physics.RaycastAll(from + Vector3.up * 0.2f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        Vector3 point = from - Vector3.up * 1f;
        foreach (RaycastHit h in hits)
        {
            if (player && h.collider.transform.IsChildOf(player.transform)) continue;
            if (h.distance < best) { best = h.distance; point = h.point; }
        }
        return point;
    }

    void PlaceRoot(Vector3 pos, float yaw)
    {
        if (cc) cc.enabled = false;
        root.position = pos;
        if (cc) cc.enabled = true;
        if (look) look.SnapRotation(yaw, 0f);
        else root.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void MakeBlink()
    {
        Canvas c = UIUtil.NewCanvas("WakeUp Eyes", 900);
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.gameObject.AddComponent<KeepUICrisp>();
        blink = UIUtil.Image("Lids", c.transform, Color.black);
        UIUtil.Stretch(blink.rectTransform);
        blink.raycastTarget = false;
    }

    void SetBlink(float a)
    {
        if (blink) blink.color = new Color(0f, 0f, 0f, a);
    }

    void Play(AudioClip clip)
    {
        if (!clip) return;
        if (!sfx)
        {
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            sfx.spatialBlend = 0f;
        }
        sfx.PlayOneShot(clip, volume);
    }

    void OnDrawGizmosSelected()
    {
        if (!lyingHead) return;
        Vector3 fwd = Vector3.ProjectOnPlane(lyingHead.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 sit = lyingHead.position + Vector3.up * sitHeight + fwd * sitForward;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(lyingHead.position, 0.1f);
        Gizmos.DrawLine(lyingHead.position, lyingHead.position + fwd * 0.5f);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(sit, 0.1f);
        Gizmos.color = Color.green;
        Vector3 stand = standPoint ? standPoint.position : sit + right * standOutFromBed;
        Gizmos.DrawLine(sit, stand);
        Gizmos.DrawWireSphere(stand, 0.15f);
    }
}
