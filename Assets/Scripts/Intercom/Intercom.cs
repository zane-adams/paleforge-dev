using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The cell intercom for the opening scene.
// - A white arrow in a circle floats over it when you're close; press E (your Interact key) to use it.
// - The view moves to look at the intercom from the right, its red light comes on, and a dialogue
//   box opens with the security guard on the other end.
// - Talk him into trusting you and, when the conversation ends, the cell door slides open and you
//   get your view back. Come back any time to ask him more.
//
// Put it on the intercom object (it needs a collider). Drag in the red Light and the SlidingDoor.
// The whole conversation is editable under Dialogue in the Inspector (it starts filled in).
public class Intercom : Interactable
{
    public enum Speaker { Guard, Player, None }

    [System.Serializable]
    public class Line
    {
        public Speaker speaker = Speaker.Guard;
        [TextArea(2, 4)] public string text;
        [Tooltip("Optional recorded voice for this line (plays instead of the talking blips).")]
        public AudioClip voice;
        public Line() { }
        public Line(string text, Speaker speaker = Speaker.Guard) { this.text = text; this.speaker = speaker; }
    }

    [System.Serializable]
    public class Choice
    {
        public string text;
        [Tooltip("Node to go to when picked.")]
        public string next;
        [Tooltip("How much the guard's trust changes when you pick this.")]
        public int trust;
        public Choice() { }
        public Choice(string text, string next, int trust = 0) { this.text = text; this.next = next; this.trust = trust; }
    }

    [System.Serializable]
    public class Node
    {
        [Tooltip("A name other nodes and choices point to.")]
        public string id;
        public List<Line> lines = new List<Line>();
        [Tooltip("Shown after the lines. Leave empty to go straight to 'Next'.")]
        public List<Choice> choices = new List<Choice>();
        [Tooltip("Where to go when there are no choices. Empty = conversation ends.")]
        public string next;
        [Tooltip("If 0 or more: after the lines, go to 'Trust Pass' if trust is at least this, otherwise 'Trust Fail'.")]
        public int trustCheck = -1;
        public string trustPass;
        public string trustFail;
        [Tooltip("The guard now trusts you: the cell door opens when the conversation ends, and later visits use the 'revisit' start.")]
        public bool earnsTrust;
        [Tooltip("End the conversation after this node.")]
        public bool endConversation;
        public Node() { }
    }

    [Header("References")]
    [Tooltip("An object marking where the red light is on the box (e.g. your hidden cube). " +
             "A small red light and glow are created there, switched off until you use the intercom.")]
    public Transform redLightPoint;
    public Color lightColor = new Color(1f, 0.08f, 0.05f);
    [Tooltip("Brightness of the light it casts on the box.")]
    public float redLightBrightness = 0.3f;
    [Tooltip("How far the red light reaches (metres). Keep it small so it only tints the box around the bulb.")]
    public float redLightReach = 0.12f;
    [Tooltip("Size of the glowing dot itself (metres).")]
    public float redDotSize = 0.012f;
    [Tooltip("The cell door that opens once the guard trusts you.")]
    public Transform cellDoor;
    [Tooltip("Which way the cell door slides, using the door's own axes (Forward = its Z axis, Back = minus Z). " +
             "Select the door to see a yellow arrow showing the slide.")]
    public SlidingDoor.Direction doorSlideDirection = SlidingDoor.Direction.Forward;
    [Tooltip("Optional: an empty object placed where the camera should be (it looks along its blue Z arrow). " +
             "Empty = automatic view from the right side.")]
    public Transform cameraPoint;
    [Tooltip("Font for the dialogue box (e.g. your Resident Evil font). Empty = Unity's default.")]
    public Font dialogueFont;

    [Header("Using It")]
    [Tooltip("How close you need to be for the arrow to appear and E to work.")]
    public float useDistance = 1.8f;
    [Tooltip("You must be facing it within this angle.")]
    [Range(10f, 180f)] public float useAngle = 80f;

    [Header("Camera")]
    [Tooltip("Automatic view: how far the camera sits from the intercom.")]
    public float viewDistance = 0.85f;
    [Tooltip("Automatic view: how far round to the right of the intercom (degrees from straight on).")]
    [Range(0f, 80f)] public float viewSideAngle = 38f;
    [Tooltip("Automatic view: height above the intercom's centre.")]
    public float viewHeight = 0.05f;
    [Tooltip("Seconds to move the camera in and out.")]
    public float cameraBlendTime = 0.7f;
    [Tooltip("Field of view while looking at the intercom.")]
    public float viewFov = 50f;

    [Header("Dialogue")]
    [Tooltip("Name shown on the guard's lines.")]
    public string guardLabel = "Security Office";
    [Tooltip("Name shown on your lines and choices.")]
    public string playerLabel = "Rodin";
    [Tooltip("How far you move the mouse (in pixels) to step to the next choice.")]
    public float mouseChoiceStep = 45f;
    [Tooltip("Letters per second for the typed text.")]
    public float typeSpeed = 38f;
    [Tooltip("First time you use it.")]
    public string startNode = "intro";
    [Tooltip("Coming back before the guard trusts you.")]
    public string retryNode = "retry";
    [Tooltip("Coming back after he opened the door.")]
    public string revisitNode = "revisit";
    [Tooltip("Seconds after the conversation ends before the door starts opening.")]
    public float doorOpenDelay = 0.6f;
    [Tooltip("The whole conversation. Right-click the component header > Reset Conversation to restore the default.")]
    public List<Node> conversation = DefaultConversation();

    [Header("Sounds (optional)")]
    [Tooltip("Pressing the call button / the line connecting.")]
    public AudioClip connectSound;
    [Tooltip("Loops quietly while the line is open.")]
    public AudioClip staticLoop;
    [Range(0f, 1f)] public float staticVolume = 0.25f;
    [Tooltip("Short sounds played as the guard's words type out (picked at random). Used when a line has no voice clip.")]
    public AudioClip[] talkBlips;
    [Range(0f, 1f)] public float talkBlipVolume = 0.5f;
    [Tooltip("A burst of static at the start of each guard line.")]
    public AudioClip lineStartSound;
    [Tooltip("Moving between choices.")]
    public AudioClip choiceMoveSound;
    [Tooltip("Picking a choice / continuing.")]
    public AudioClip choiceSelectSound;
    [Tooltip("The line cutting off when you leave.")]
    public AudioClip hangUpSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool InUse { get; private set; }
    public bool Trusted { get; private set; }

    private Transform player;
    private Camera cam;
    private InteractArrow arrow;
    private DialogueBox box;
    private AudioSource sfx, staticSource;
    private InputManager inputManager;

    private readonly List<Behaviour> frozen = new List<Behaviour>();
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    private Vector3 camLocalPos;
    private Quaternion camLocalRot;
    private float camFov;
    private Vector3 viewPos;
    private Quaternion viewRot;

    private int trust;
    private bool talkedBefore, guardTalking;
    private float baseLightIntensity;
    private Light redLight;
    private SpriteRenderer glow;
    private static Sprite glowSprite;
    private int startedFrame = -1;

    private InputAction confirmAction, upAction, downAction, cancelAction;

    void Reset()
    {
        promptMessage = ""; // shown in the world as an arrow instead of on screen
    }

    void Awake()
    {
        promptMessage = ""; // no on-screen prompt

        arrow = GetComponent<InteractArrow>();
        if (!arrow) arrow = gameObject.AddComponent<InteractArrow>();

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0.6f;
        sfx.minDistance = 1f;
        sfx.maxDistance = 15f;

        staticSource = gameObject.AddComponent<AudioSource>();
        staticSource.playOnAwake = false;
        staticSource.loop = true;
        staticSource.spatialBlend = 0.6f;

        BuildRedLight();

        confirmAction = Bind("Confirm", "<Keyboard>/e", "<Keyboard>/space", "<Keyboard>/enter", "<Keyboard>/numpadEnter",
                             "<Mouse>/leftButton", "<Gamepad>/buttonSouth");
        upAction = Bind("Up", "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/dpad/up", "<Gamepad>/leftStick/up", "<Gamepad>/rightStick/up");
        downAction = Bind("Down", "<Keyboard>/s", "<Keyboard>/downArrow", "<Gamepad>/dpad/down", "<Gamepad>/leftStick/down", "<Gamepad>/rightStick/down");
        cancelAction = Bind("Cancel", "<Keyboard>/escape", "<Keyboard>/backspace", "<Gamepad>/buttonEast");
    }

    static InputAction Bind(string name, params string[] paths)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (string p in paths) a.AddBinding(p);
        return a;
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            inputManager = p.GetComponent<InputManager>();
            PlayerLook look = p.GetComponent<PlayerLook>();
            if (look) cam = look.cam;
        }
        if (!cam) cam = Camera.main;
        if (arrow) arrow.viewCamera = cam;
    }

    void OnDestroy()
    {
        confirmAction?.Dispose();
        upAction?.Dispose();
        downAction?.Dispose();
        cancelAction?.Dispose();
    }

    // ======================================================================
    // Approaching and using it
    // ======================================================================

    void Update()
    {
        bool canUse = !InUse && CanUse();
        arrow.visible = canUse;

        // press E nearby (doesn't need the crosshair exactly on it)
        if (canUse && inputManager && inputManager.enabled && inputManager.onFoot.Interact.triggered)
            Begin();

        // the light pulses while the guard is talking
        if (redLight && redLight.enabled)
        {
            float pulse = guardTalking ? 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(Time.time * 18f)) * Random.Range(0.8f, 1.1f) : 0.6f;
            redLight.intensity = baseLightIntensity * pulse;
            if (glow)
            {
                Color c = lightColor;
                c.a = Mathf.Lerp(0.6f, 1f, pulse);
                glow.color = c;
                if (cam && redLightPoint)
                {
                    // sit just in front of the marker, toward the viewer, so the box itself never hides it
                    Vector3 toCam = (cam.transform.position - redLightPoint.position).normalized;
                    glow.transform.position = redLightPoint.position + toCam * 0.004f;
                    glow.transform.rotation = Quaternion.LookRotation(glow.transform.position - cam.transform.position, cam.transform.up);
                }
            }
        }
    }

    bool CanUse()
    {
        if (!player || !cam) return false;
        Vector3 centre = Centre();
        Vector3 to = centre - player.position; to.y = 0f;
        if (to.magnitude > useDistance) return false;
        Vector3 look = cam.transform.forward; look.y = 0f;
        return Vector3.Angle(look, to) <= useAngle * 0.5f;
    }

    // Also works through your existing interaction raycast.
    protected override void Interact()
    {
        if (!InUse) Begin();
    }

    void Begin()
    {
        if (InUse || Time.frameCount == startedFrame || !cam) return;
        startedFrame = Time.frameCount;
        StartCoroutine(UseIntercom());
    }

    IEnumerator UseIntercom()
    {
        InUse = true;
        arrow.visible = false;
        if (!box) box = DialogueBox.Create(dialogueFont);

        FreezePlayer(true);
        ComputeView();

        // press the button: light on, line opens
        Play(connectSound);
        yield return BlendCamera(true);
        SetLight(true);
        if (staticLoop)
        {
            staticSource.clip = staticLoop;
            staticSource.volume = staticVolume;
            staticSource.Play();
        }
        yield return new WaitForSeconds(0.25f);

        EnableDialogueInput(true);
        box.Show();

        string start = Trusted ? revisitNode : (talkedBefore ? retryNode : startNode);
        talkedBefore = true;
        bool openDoorAfter = false;
        bool wasTrusted = Trusted;
        yield return RunConversation(start);
        if (Trusted && !wasTrusted) openDoorAfter = true;

        // hang up
        box.Hide();
        EnableDialogueInput(false);
        guardTalking = false;
        Play(hangUpSound);
        staticSource.Stop();
        SetLight(false);

        if (openDoorAfter && cellDoor) StartCoroutine(OpenDoorLater());
        yield return BlendCamera(false);

        FreezePlayer(false);
        InUse = false;
    }

    IEnumerator OpenDoorLater()
    {
        yield return new WaitForSeconds(doorOpenDelay);
        SlidingDoor door = DoorComponent();
        if (door) door.Open();
    }

    // ======================================================================
    // Conversation
    // ======================================================================

    IEnumerator RunConversation(string startId)
    {
        Node node = Find(startId);
        int safety = 0;
        while (node != null && safety++ < 200)
        {
            // lines
            foreach (Line line in node.lines)
            {
                bool hungUp = false;
                yield return ShowLine(line, () => hungUp = true);
                if (hungUp) yield break;
            }
            guardTalking = false;

            if (node.earnsTrust) Trusted = true;

            string next = node.next;
            if (node.trustCheck >= 0)
                next = trust >= node.trustCheck ? node.trustPass : node.trustFail;
            else if (node.choices != null && node.choices.Count > 0)
            {
                int picked = -1;
                yield return Choose(node.choices, i => picked = i);
                if (picked < 0) yield break; // hung up
                Choice c = node.choices[picked];
                trust += c.trust;
                next = c.next;
            }

            if (node.endConversation || string.IsNullOrEmpty(next)) yield break;
            node = Find(next);
        }
    }

    IEnumerator ShowLine(Line line, System.Action onHangUp)
    {
        box.ShowContinue(false);
        box.ClearChoices();
        box.SetSpeaker(line.speaker == Speaker.Guard ? guardLabel : line.speaker == Speaker.Player ? playerLabel : "");
        guardTalking = line.speaker == Speaker.Guard;

        bool hasVoice = line.voice;
        if (line.speaker == Speaker.Guard) Play(lineStartSound);
        if (hasVoice) sfx.PlayOneShot(line.voice, volume);

        string text = line.text ?? "";
        float shown = 0f;
        int lastCount = -1;
        yield return null; // don't let the key that opened this also skip it
        while (shown < text.Length)
        {
            if (confirmAction.WasPressedThisFrame()) { shown = text.Length; break; }
            if (cancelAction.WasPressedThisFrame()) { onHangUp(); yield break; }

            shown += Time.deltaTime * typeSpeed;
            int count = Mathf.Min(text.Length, Mathf.FloorToInt(shown));
            if (count != lastCount)
            {
                box.SetText(text.Substring(0, count));
                // talking blips every couple of letters (not on spaces)
                if (!hasVoice && guardTalking && count > 0 && count % 2 == 0 && text[count - 1] != ' ')
                    PlayBlip();
                lastCount = count;
            }
            yield return null;
        }
        box.SetText(text);
        guardTalking = false;

        // wait for the player
        box.ShowContinue(true);
        yield return null;
        while (true)
        {
            if (confirmAction.WasPressedThisFrame()) { Play(choiceSelectSound); break; }
            if (cancelAction.WasPressedThisFrame()) { onHangUp(); yield break; }
            yield return null;
        }
        box.ShowContinue(false);
    }

    IEnumerator Choose(List<Choice> choices, System.Action<int> result)
    {
        var labels = new List<string>();
        foreach (Choice c in choices) labels.Add(c.text);
        box.SetSpeaker(playerLabel);
        box.SetText("");
        box.ShowChoices(labels);
        yield return null;
        float mouseTravel = 0f;

        while (true)
        {
            if (upAction.WasPressedThisFrame()) { box.MoveSelection(-1); Play(choiceMoveSound); }
            if (downAction.WasPressedThisFrame()) { box.MoveSelection(1); Play(choiceMoveSound); }

            // drag the mouse up/down (or roll the wheel) to move through the choices, click to pick
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                mouseTravel += mouse.delta.ReadValue().y;
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll > 0.01f) mouseTravel += mouseChoiceStep;
                else if (scroll < -0.01f) mouseTravel -= mouseChoiceStep;

                while (mouseTravel <= -mouseChoiceStep)
                {
                    mouseTravel += mouseChoiceStep;
                    if (box.Selected < choices.Count - 1) { box.MoveSelection(1); Play(choiceMoveSound); }
                    else mouseTravel = 0f;
                }
                while (mouseTravel >= mouseChoiceStep)
                {
                    mouseTravel -= mouseChoiceStep;
                    if (box.Selected > 0) { box.MoveSelection(-1); Play(choiceMoveSound); }
                    else mouseTravel = 0f;
                }
            }

            // number keys pick directly
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                for (int i = 0; i < Mathf.Min(choices.Count, 9); i++)
                {
                    if (kb[Key.Digit1 + i].wasPressedThisFrame || kb[Key.Numpad1 + i].wasPressedThisFrame)
                    {
                        box.SetSelection(i);
                        Play(choiceSelectSound);
                        box.ClearChoices();
                        result(i);
                        yield break;
                    }
                }
            }

            if (confirmAction.WasPressedThisFrame())
            {
                int picked = box.Selected;
                Play(choiceSelectSound);
                box.ClearChoices();
                result(picked);
                yield break;
            }
            if (cancelAction.WasPressedThisFrame())
            {
                box.ClearChoices();
                result(-1);
                yield break;
            }
            yield return null;
        }
    }

    Node Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (Node n in conversation) if (n.id == id) return n;
        Debug.LogWarning($"Intercom: no dialogue node called '{id}'.", this);
        return null;
    }

    void EnableDialogueInput(bool on)
    {
        foreach (InputAction a in new[] { confirmAction, upAction, downAction, cancelAction })
            if (on) a.Enable(); else a.Disable();
    }

    // ======================================================================
    // Camera and player
    // ======================================================================

    // Where the camera goes: your Camera Point, or automatically off to the right of the intercom.
    void ComputeView()
    {
        Vector3 centre = Centre();
        if (cameraPoint)
        {
            viewPos = cameraPoint.position;
            viewRot = cameraPoint.rotation;
            return;
        }

        // "front" is the side the player is standing on
        Vector3 front = cam.transform.position - centre; front.y = 0f;
        if (front.sqrMagnitude < 0.0001f) front = -player.forward;
        front.Normalize();
        Vector3 playerRight = Vector3.Cross(Vector3.up, -front); // the player's right as they face it
        Vector3 dir = Quaternion.AngleAxis(viewSideAngle, Vector3.up) * front;
        if (Vector3.Dot(dir, playerRight) < 0f) dir = Quaternion.AngleAxis(-viewSideAngle, Vector3.up) * front;

        viewPos = centre + dir * viewDistance + Vector3.up * viewHeight;
        // aim a little toward the red light if there is one, so it's in shot
        Vector3 aim = redLightPoint ? Vector3.Lerp(centre, redLightPoint.position, 0.3f) : centre;
        viewRot = Quaternion.LookRotation(aim - viewPos, Vector3.up);
    }

    IEnumerator BlendCamera(bool goingIn)
    {
        Transform ct = cam.transform;
        Transform parent = ct.parent;
        Vector3 fromPos = ct.position;
        Quaternion fromRot = ct.rotation;
        float fromFov = cam.fieldOfView;
        float t = 0f, dur = Mathf.Max(0.01f, cameraBlendTime);

        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / dur);
            // the player's own view, wherever their head currently is
            Vector3 homePos = parent ? parent.TransformPoint(camLocalPos) : camLocalPos;
            Quaternion homeRot = parent ? parent.rotation * camLocalRot : camLocalRot;

            Vector3 toPos = goingIn ? viewPos : homePos;
            Quaternion toRot = goingIn ? viewRot : homeRot;
            float toFov = goingIn ? viewFov : camFov;

            ct.SetPositionAndRotation(Vector3.Lerp(fromPos, toPos, k), Quaternion.Slerp(fromRot, toRot, k));
            cam.fieldOfView = Mathf.Lerp(fromFov, toFov, k);
            yield return null;
        }

        if (!goingIn)
        {
            ct.localPosition = camLocalPos;
            ct.localRotation = camLocalRot;
            cam.fieldOfView = camFov;
        }
        else
        {
            ct.SetPositionAndRotation(viewPos, viewRot);
            cam.fieldOfView = viewFov;
        }
    }

    // Stops moving, looking, shooting and the normal interact prompt while using the intercom,
    // and hides the gun (it's attached to the camera).
    void FreezePlayer(bool freeze)
    {
        if (!player) return;
        if (freeze)
        {
            frozen.Clear();
            foreach (MonoBehaviour mb in player.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!mb.enabled) continue;
                string n = mb.GetType().Name;
                if (n == "InputManager" || n == "PlayerLook" || n == "PlayerInteract" || n == "WeaponSwitcher" ||
                    n == "Pistol" || n == "Shotgun")
                {
                    mb.enabled = false;
                    frozen.Add(mb);
                }
            }

            // hide the player's body and anything they're holding
            hiddenRenderers.Clear();
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
            if (!cam.transform.IsChildOf(player))
                foreach (Renderer r in cam.GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }

            camLocalPos = cam.transform.localPosition;
            camLocalRot = cam.transform.localRotation;
            camFov = cam.fieldOfView;
        }
        else
        {
            foreach (Renderer r in hiddenRenderers) if (r) r.enabled = true;
            hiddenRenderers.Clear();
            foreach (Behaviour b in frozen) if (b) b.enabled = true;
            frozen.Clear();
        }
    }

    Vector3 Centre()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b.center;
    }

    // A small red point light plus a glowing dot, at the marker you placed.
    void BuildRedLight()
    {
        if (!redLightPoint) return;

        // hide the marker if it has a visible mesh
        foreach (Renderer r in redLightPoint.GetComponents<Renderer>()) r.enabled = false;

        var go = new GameObject("Intercom Red Light");
        go.transform.SetParent(redLightPoint, false);
        redLight = go.AddComponent<Light>();
        redLight.type = LightType.Point;
        redLight.color = lightColor;
        redLight.range = redLightReach;
        redLight.intensity = redLightBrightness;
        redLight.shadows = LightShadows.None;
        redLight.enabled = false;
        baseLightIntensity = redLightBrightness;

        var dot = new GameObject("Glow");
        dot.transform.SetParent(go.transform, false);
        glow = dot.AddComponent<SpriteRenderer>();
        glow.sprite = GlowSprite();
        glow.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        glow.color = lightColor;
        glow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        glow.enabled = false;

        // same size in the world whatever the marker is scaled to
        Vector3 ls = redLightPoint.lossyScale;
        float spriteSize = glow.sprite.bounds.size.x;
        dot.transform.localScale = new Vector3(redDotSize / (spriteSize * Mathf.Max(0.0001f, Mathf.Abs(ls.x))),
                                               redDotSize / (spriteSize * Mathf.Max(0.0001f, Mathf.Abs(ls.y))),
                                               redDotSize / (spriteSize * Mathf.Max(0.0001f, Mathf.Abs(ls.z))));
    }

    void SetLight(bool on)
    {
        // nudge the light out of the box, toward where the camera is, so it lights the front and not the inside
        if (on && redLight && redLightPoint && cam)
            redLight.transform.position = redLightPoint.position + (cam.transform.position - redLightPoint.position).normalized * 0.01f;
        if (redLight) redLight.enabled = on;
        if (glow) glow.enabled = on;
    }

    // A soft round dot.
    static Sprite GlowSprite()
    {
        if (glowSprite) return glowSprite;
        const int n = 16;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        float c = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                a = a > 0.55f ? 1f : a * 1.3f; // solid core, soft edge
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        glowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return glowSprite;
    }

    // The SlidingDoor on the cell door (added automatically if you only dragged in the door object).
    SlidingDoor DoorComponent()
    {
        if (!cellDoor) return null;
        SlidingDoor d = cellDoor.GetComponent<SlidingDoor>();
        if (!d)
        {
            d = cellDoor.gameObject.AddComponent<SlidingDoor>();
            d.slideDirection = doorSlideDirection;
        }
        return d;
    }

#if UNITY_EDITOR
    // Dragging a door in gives it a SlidingDoor straight away, so its sound slots and slide arrow
    // show up in the Inspector and Scene view.
    void OnValidate()
    {
        if (!cellDoor || Application.isPlaying) return;
        Transform door = cellDoor;
        SlidingDoor.Direction dir = doorSlideDirection;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (!door) return;
            SlidingDoor d = door.GetComponent<SlidingDoor>();
            if (!d)
            {
                d = UnityEditor.Undo.AddComponent<SlidingDoor>(door.gameObject);
                d.slideDirection = dir;
            }
            else if (d.slideDirection != dir)
            {
                UnityEditor.Undo.RecordObject(d, "Door Slide Direction");
                d.slideDirection = dir;
            }
            UnityEditor.EditorUtility.SetDirty(d);
        };
    }
#endif

    void Play(AudioClip clip)
    {
        if (clip && sfx) sfx.PlayOneShot(clip, volume);
    }

    void PlayBlip()
    {
        if (talkBlips == null || talkBlips.Length == 0 || !sfx) return;
        AudioClip c = talkBlips[Random.Range(0, talkBlips.Length)];
        if (!c) return;
        sfx.pitch = Random.Range(0.9f, 1.1f);
        sfx.PlayOneShot(c, talkBlipVolume);
        sfx.pitch = 1f;
    }

    [ContextMenu("Reset Conversation")]
    void ResetConversation()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Reset Conversation");
#endif
        conversation = DefaultConversation();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 1f, 1f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, useDistance);
        if (cameraPoint)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(cameraPoint.position, cameraPoint.position + cameraPoint.forward * 0.5f);
            Gizmos.DrawWireSphere(cameraPoint.position, 0.05f);
        }
    }

    // ======================================================================
    // The default conversation (edit it in the Inspector)
    // ======================================================================

    static List<Node> DefaultConversation()
    {
        // Asylum Zero opening. Rodin Reverie has woken in a locked room in the Patient Wing with no memory.
        // Emile Garde, night security, is sealed in the main security office. He knows about the lockdown
        // and that people are acting wrong, but nothing about the cult, the ritual or Rodin's part in it.
        var list = new List<Node>();

        // ---- first contact ----
        var intro = N(list, "intro");
        intro.lines.Add(Fx("*static*"));
        intro.lines.Add(G("Hello? Is anyone alive in there? Anyone at all?"));
        intro.lines.Add(G("I can see the call light on your panel. Patient Wing. If you can hear me, hold the button and talk."));
        intro.choices.Add(new Choice("I'm here. Where am I?", "where", 1));
        intro.choices.Add(new Choice("Who is this?", "who", 1));
        intro.choices.Add(new Choice("Open this door.", "demand", 0));

        var where = N(list, "where");
        where.lines.Add(G("You're in the Patient Wing. Jaune Asylum. You... don't know that?"));
        where.lines.Add(G("Okay. Okay, you're alive. That's what matters right now."));
        where.next = "name";

        var who = N(list, "who");
        who.lines.Add(G("Emile Garde. Night security. I'm locked in the main security office."));
        who.lines.Add(G("I've been watching the cameras all night. You're the first one who's actually answered me."));
        who.next = "name";

        var demand = N(list, "demand");
        demand.lines.Add(G("Easy. I'm not popping doors just because somebody asks. Not tonight."));
        demand.lines.Add(G("First tell me who I'm talking to."));
        demand.next = "name";

        // ---- who are you? ----
        var name = N(list, "name");
        name.lines.Add(G("What's your name? Are you staff, or a patient?"));
        name.choices.Add(new Choice("I don't know. I can't remember anything.", "amnesia", 1));
        name.choices.Add(new Choice("There's an ID card in my pocket.", "card", 1));
        name.choices.Add(new Choice("Does it matter?", "matter", -1));

        var amnesia = N(list, "amnesia");
        amnesia.lines.Add(G("You can't remember? Did you hit your head?"));
        amnesia.lines.Add(G("Check your pockets. Staff carry ID. Patients don't."));
        amnesia.next = "card";

        var card = N(list, "card");
        card.lines.Add(new Line("...It says Rodin Reverie. Clinical Researcher. The photo's smeared with something yellow.", Speaker.Player));
        card.lines.Add(G("Reverie... Research staff. I've seen that name on the roster."));
        card.lines.Add(G("So what's a researcher doing locked inside a patient room?"));
        card.choices.Add(new Choice("I wish I knew. I just woke up here.", "honest", 1));
        card.choices.Add(new Choice("Maybe someone put me here.", "someone", 1));
        card.choices.Add(new Choice("Ask me that again and I stop talking.", "hostile", -2));

        var matter = N(list, "matter");
        matter.lines.Add(G("It matters to me. Everyone in this building is either locked up for a reason or acting like they should be."));
        matter.next = "name";

        var honest = N(list, "honest");
        honest.lines.Add(G("...Yeah. Nobody's making sense tonight. Why should you be any different."));
        honest.next = "lockdown";

        var someone = N(list, "someone");
        someone.lines.Add(G("Wouldn't surprise me. Nothing about last night would surprise me anymore."));
        someone.next = "lockdown";

        var hostile = N(list, "hostile");
        hostile.lines.Add(G("Fine. Sit in there and think it over. I don't open doors for people who threaten me."));
        hostile.endConversation = true;

        // ---- what he knows (not much) ----
        var lockdown = N(list, "lockdown");
        lockdown.lines.Add(G("Around midnight every alarm in the place went off at once. The lights went yellow."));
        lockdown.lines.Add(G("Then every door and window in the building sealed itself. Full lockdown. Phones are dead."));
        lockdown.lines.Add(G("Nobody outside knows a thing. And the people in here... they're not right."));
        lockdown.lines.Add(G("Staff, patients, doctors. Wandering the halls like sleepwalkers. They don't answer. They don't stop."));
        lockdown.next = "trust";

        // ---- the question that matters ----
        var trustQ = N(list, "trust");
        trustQ.lines.Add(G("I can force the release on your door. One door. The system might not let me do it twice."));
        trustQ.lines.Add(G("So tell me straight. If I let you out, what are you going to do?"));
        trustQ.choices.Add(new Choice("Help you. You're the only other sane voice in here.", "check", 2));
        trustQ.choices.Add(new Choice("Find out what happened to me.", "me", 1));
        trustQ.choices.Add(new Choice("Get out of this place. With or without you.", "selfish", 0));
        trustQ.choices.Add(new Choice("What's wrong with the people out there?", "wrong", 0));

        var me = N(list, "me");
        me.lines.Add(G("Fair enough. I'd want to know too."));
        me.lines.Add(G("Just remember who opened the door for you."));
        me.next = "check";

        var selfish = N(list, "selfish");
        selfish.lines.Add(G("There is no out. Every exit sealed itself. Nobody leaves until that lockdown lifts."));
        selfish.lines.Add(G("And I can't lift it from in here. I need somebody on the floor."));
        selfish.next = "trust";

        var wrong = N(list, "wrong");
        wrong.lines.Add(G("I don't know. Some kind of sickness? Something in the air?"));
        wrong.lines.Add(G("There's yellow paint on everything. Walls, floors, the camera lenses. I never see who's doing it."));
        wrong.lines.Add(G("Some of them are dragging things toward the West Wing. Paintings. Furniture. People."));
        wrong.lines.Add(G("And there's singing over the PA. It comes and goes. I can't find where it's coming from."));
        wrong.next = "trust";

        var check = N(list, "check");
        check.trustCheck = 4;
        check.trustPass = "open";
        check.trustFail = "unsure";

        var unsure = N(list, "unsure");
        unsure.lines.Add(G("I don't know, Reverie. You being in that room doesn't sit right with me."));
        unsure.lines.Add(G("Give me a reason to trust you."));
        unsure.next = "trust";

        var open = N(list, "open");
        open.lines.Add(G("...Alright. Alright. I'm doing this."));
        open.lines.Add(G("Releasing your door now. I'll be watching you on the cameras."));
        open.lines.Add(G("And listen. If you see something big coming down the hall, don't stop to look at it. Just run."));
        open.lines.Add(Fx("*clunk*"));
        open.earnsTrust = true;
        open.endConversation = true;

        // ---- coming back before he trusts you ----
        var retry = N(list, "retry");
        retry.lines.Add(Fx("*static*"));
        retry.lines.Add(G("You again. Ready to talk like a reasonable person?"));
        retry.next = "name";

        // ---- coming back after he opened the door ----
        var revisit = N(list, "revisit");
        revisit.lines.Add(Fx("*static*"));
        revisit.lines.Add(G("Reverie. I've got you on camera. What do you need?"));
        revisit.next = "hub";

        var hub = N(list, "hub");
        hub.choices.Add(new Choice("What happened last night?", "r_what"));
        hub.choices.Add(new Choice("Where should I go?", "r_where"));
        hub.choices.Add(new Choice("Do you know anything about me?", "r_me"));
        hub.choices.Add(new Choice("Nothing. I'm going.", "r_bye"));

        var rWhat = N(list, "r_what");
        rWhat.lines.Add(G("I told you what I know. Alarms, yellow lights, lockdown."));
        rWhat.lines.Add(G("Before that it was quiet. Half the staff were over in the West Wing for some late session. Didn't think anything of it."));
        rWhat.lines.Add(G("Anything else?"));
        rWhat.next = "hub";

        var rWhere = N(list, "r_where");
        rWhere.lines.Add(G("You need to get out of the Patient Wing. The orderly station should have a keycard for the wing doors."));
        rWhere.lines.Add(G("Stay away from anyone wandering. They don't stop when you tell them to."));
        rWhere.lines.Add(G("Anything else?"));
        rWhere.next = "hub";

        var rMe = N(list, "r_me");
        rMe.lines.Add(G("Just a name on the roster. Research staff. Signed in late last night."));
        rMe.lines.Add(G("Which is strange. Researchers don't work nights here."));
        rMe.lines.Add(G("Anything else?"));
        rMe.next = "hub";

        var rBye = N(list, "r_bye");
        rBye.lines.Add(G("Keep your head down. I'll be watching. Garde out."));
        rBye.endConversation = true;

        return list;
    }

    static Node N(List<Node> list, string id) { var n = new Node { id = id }; list.Add(n); return n; }
    static Line G(string t) => new Line(t, Speaker.Guard);
    static Line Fx(string t) => new Line(t, Speaker.None);
}
