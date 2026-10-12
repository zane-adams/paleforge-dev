using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Locked doors, Resident Evil style. Tick Locked on a Door and pick its Key Item.
// Pressing E on a locked door: the game pauses, the view moves to an angled close-up of the lock,
// the handle rattles, then the inventory opens with everything blacked out except the key.
// Using the key unlocks the door (and the other half of a double door).

// Lets a locked door be "used" with the normal interact button.
public class DoorInteract : Interactable
{
    [HideInInspector] public Door door;
    void Reset() => promptMessage = "";
    protected override void Interact()
    {
        if (door) door.Inspect();
    }
}

// Shows a dropdown of the items in the scene (from Item Pickups) instead of a text box.
public class KeyItemAttribute : PropertyAttribute { }

#if UNITY_EDITOR
[UnityEditor.CustomPropertyDrawer(typeof(KeyItemAttribute))]
public class KeyItemDrawer : UnityEditor.PropertyDrawer
{
    public override void OnGUI(Rect position, UnityEditor.SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != UnityEditor.SerializedPropertyType.String)
        {
            UnityEditor.EditorGUI.PropertyField(position, property, label);
            return;
        }
        var names = new List<string>();
        foreach (ItemPickup p in UnityEngine.Object.FindObjectsByType<ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (p && !string.IsNullOrEmpty(p.itemName) && !names.Contains(p.itemName)) names.Add(p.itemName);
        foreach (ItemCombos c in UnityEngine.Object.FindObjectsByType<ItemCombos>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (ItemCombos.Recipe r in c.recipes)
                if (r != null && !string.IsNullOrEmpty(r.resultName) && !names.Contains(r.resultName)) names.Add(r.resultName);   // items made by combining
        names.Sort();

        string current = property.stringValue ?? "";
        if (current.Length > 0 && !names.Contains(current)) names.Insert(0, current);   // keep a name that isn't in this scene
        names.Insert(0, "(none)");
        int index = Mathf.Max(0, names.IndexOf(current.Length > 0 ? current : "(none)"));
        int picked = UnityEditor.EditorGUI.Popup(position, label.text, index, names.ToArray());
        if (picked != index) property.stringValue = picked == 0 ? "" : names[picked];
    }
}
#endif

// The close-up "it's locked" moment. Created automatically.
public class DoorLockView : MonoBehaviour
{
    public static bool IsBusy => instance && instance.busy;
    private static DoorLockView instance;

    private bool busy;
    private Canvas canvas;
    private CanvasGroup group;
    private Text message;
    private HintLine hint;
    private AudioSource audioSource;
    private static AudioClip rattleClip, unlockClip;

    public static void Show(Door door)
    {
        if (!instance)
        {
            var go = new GameObject("Door Lock View");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DoorLockView>();
            instance.Build();
        }
        if (instance.busy || !door || GameMenu.Open) return;
        instance.StartCoroutine(instance.Run(door));
    }

    void Build()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerPause = true;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Door Lock Canvas", 190);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        Image back = UIUtil.Image("Back", canvas.transform, new Color(0f, 0f, 0f, 0.65f));
        RectTransform r = back.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0f, 140f);
        r.sizeDelta = new Vector2(1000f, 64f);
        message = UIUtil.Text("Message", r, font, 30, new Color(0.95f, 0.93f, 0.88f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(message.rectTransform, 6f);
        hint = HintLine.Create("Hint", canvas.transform, font, 20, new Color(0.7f, 0.7f, 0.66f), TextAnchor.MiddleCenter);
        hint.Rect.anchorMin = hint.Rect.anchorMax = hint.Rect.pivot = new Vector2(0.5f, 0f);
        hint.Rect.anchoredPosition = new Vector2(0f, 90f);
        hint.Rect.sizeDelta = new Vector2(1000f, 36f);
        canvas.gameObject.SetActive(false);
    }

    IEnumerator Run(Door door)
    {
        busy = true;
        GameMenu.Push(false);

        PlayerLook look = FindFirstObjectByType<PlayerLook>();
        Camera cam = look && look.cam ? look.cam : Camera.main;
        Transform ct = cam ? cam.transform : null;
        Vector3 homeLocalPos = ct ? ct.localPosition : Vector3.zero;
        Quaternion homeLocalRot = ct ? ct.localRotation : Quaternion.identity;
        var hidden = new List<Renderer>();
        try
        {
            door.AddToMap();
            if (!ct) yield break;

            // hide the player for the close-up: body, gun and flashlight
            Transform body = look ? look.transform : ct;
            foreach (Renderer rend in body.GetComponentsInChildren<Renderer>())
                if (rend.enabled) { rend.enabled = false; hidden.Add(rend); }
            if (!ct.IsChildOf(body))
                foreach (Renderer rend in ct.GetComponentsInChildren<Renderer>())
                    if (rend.enabled) { rend.enabled = false; hidden.Add(rend); }

            Vector3 fromPos = ct.position;
            Quaternion fromRot = ct.rotation;
            door.LockView(fromPos, out Vector3 camPos, out Quaternion camRot);

            // move in to the lock
            yield return Move(ct, fromPos, fromRot, camPos, camRot, 0.45f);

            // try the handle: the door rattles in its frame
            audioSource.PlayOneShot(door.lockedSound ? door.lockedSound : RattleClip(), 0.9f);
            float t = 0f;
            while (t < 0.7f)
            {
                t += Time.unscaledDeltaTime;
                float fade = 1f - t / 0.7f;
                door.SetRattle(Mathf.Sin(t * 60f) * 1.6f * fade);
                ct.position = camPos + UnityEngine.Random.insideUnitSphere * 0.004f * fade;
                yield return null;
            }
            door.SetRattle(0f);
            ct.position = camPos;

            canvas.gameObject.SetActive(true);
            string key = door.KeyItem;
            if (string.IsNullOrEmpty(key))
            {
                yield return Say("It's locked.", true);
            }
            else
            {
                yield return Say("It's locked.", false);
                yield return Wait(0.7f);
                group.alpha = 0f;

                // pick an item: everything but the right key is blacked out
                InventoryItem picked = null;
                bool done = false;
                Inventory inv = Inventory.Instance;
                if (inv) inv.OpenForUse(door.Fits, p => { picked = p; done = true; });
                else done = true;
                while (!done) yield return null;

                if (picked != null)
                {
                    yield return InsertKey(door, picked, ct.position);   // the key goes in and turns (plays the unlock sound)
                    door.Unlock();
                    if (door.useUpKey && inv) inv.Remove(picked);
                    yield return Say("You used the " + picked.displayName + ".", false);
                    yield return Wait(1.2f);
                }
            }
            group.alpha = 0f;

            // back to the player's view
            yield return Move(ct, ct.position, ct.rotation, ct.parent ? ct.parent.TransformPoint(homeLocalPos) : homeLocalPos,
                              ct.parent ? ct.parent.rotation * homeLocalRot : homeLocalRot, 0.3f);
        }
        finally
        {
            if (door) door.SetRattle(0f);
            if (ct) { ct.localPosition = homeLocalPos; ct.localRotation = homeLocalRot; }
            foreach (Renderer rend in hidden) if (rend) rend.enabled = true;
            if (group) group.alpha = 0f;
            if (canvas) canvas.gameObject.SetActive(false);
            GameMenu.Pop();
            busy = false;
        }
    }

    // The key slides into the lock, turns, and is pulled out of sight.
    IEnumerator InsertKey(Door door, InventoryItem key, Vector3 viewer)
    {
        AudioClip unlock = door.unlockSound ? door.unlockSound : UnlockClip();
        if (!key.model) { audioSource.PlayOneShot(unlock, 0.9f); yield return Wait(0.4f); yield break; }

        const float size = 0.14f;   // how long the key is on screen (metres)
        door.LockSpot(viewer, out Vector3 lockPos, out Vector3 outward);

        // turn the model so its long side points into the lock
        Bounds b = ModelUtil.LocalBounds(key.model.transform, key.model.transform);
        Vector3 s = b.size;
        Vector3 axis = s.x >= s.y && s.x >= s.z ? Vector3.right : (s.y >= s.z ? Vector3.up : Vector3.forward);
        if (door.flipKeyModel) axis = -axis;
        GameObject k = ModelUtil.Spawn(key.model, null, size, Quaternion.FromToRotation(axis, Vector3.forward));
        try
        {
            Transform kt = k.transform;
            Quaternion into = Quaternion.LookRotation(-outward, Vector3.up);
            Vector3 start = lockPos + outward * 0.26f + Vector3.down * 0.02f;
            Vector3 end = lockPos + outward * (0.03f + size * 0.2f);

            // in
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.9f);
                float e = 1f - (1f - t) * (1f - t);
                kt.SetPositionAndRotation(Vector3.Lerp(start, end, e), into * Quaternion.Euler(0f, 0f, 15f * (1f - e)) * Quaternion.Euler(door.keyRotation));
                yield return null;
            }
            yield return Wait(0.25f);

            // turn
            audioSource.PlayOneShot(unlock, 0.9f);
            t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.7f);
                float e = t * t * (3f - 2f * t);
                kt.rotation = into * Quaternion.Euler(0f, 0f, -90f * e) * Quaternion.Euler(door.keyRotation);
                yield return null;
            }
            yield return Wait(0.6f);

            // back out
            t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.5f);
                kt.position = Vector3.Lerp(end, start, t * t);
                yield return null;
            }
        }
        finally
        {
            if (k) Destroy(k);
        }
    }

    static IEnumerator Move(Transform ct, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float time)
    {
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / time);
            float e = t * t * (3f - 2f * t);
            ct.SetPositionAndRotation(Vector3.Lerp(p0, p1, e), Quaternion.Slerp(r0, r1, e));
            yield return null;
        }
    }

    // Shows a line of text. waitForPress: stays until the player presses a button.
    IEnumerator Say(string text, bool waitForPress)
    {
        message.text = text;
        hint.Content = waitForPress ? (InputHints.UsingGamepad ? "{Cross}  OK" : "E  OK") : "";
        group.alpha = 1f;
        if (!waitForPress) yield break;
        yield return Wait(0.25f);
        while (!Pressed()) yield return null;
    }

    static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    static bool Pressed()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
            || (mouse != null && mouse.leftButton.wasPressedThisFrame)
            || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame));
    }

    // ---- default sounds, made in code (set your own on the Door to replace them) ----

    static AudioClip RattleClip()
    {
        if (rattleClip) return rattleClip;
        const int rate = 22050;
        int n = (int)(rate * 0.6f);
        var data = new float[n];
        var rng = new System.Random(7);
        float[] hits = { 0f, 0.07f, 0.15f, 0.24f, 0.31f, 0.4f };
        foreach (float h in hits)
        {
            int start = (int)(h * rate);
            float pitch = 1500f + (float)rng.NextDouble() * 900f;
            for (int i = start; i < Mathf.Min(n, start + rate / 12); i++)
            {
                float k = (i - start) / (float)rate;
                float env = Mathf.Exp(-k * 70f);
                data[i] += (Mathf.Sin(k * pitch * 6.283f) * 0.6f + ((float)rng.NextDouble() * 2f - 1f) * 0.5f) * env * 0.5f;
            }
        }
        rattleClip = AudioClip.Create("Door Rattle", n, 1, rate, false);
        rattleClip.SetData(data, 0);
        return rattleClip;
    }

    static AudioClip UnlockClip()
    {
        if (unlockClip) return unlockClip;
        const int rate = 22050;
        int n = (int)(rate * 0.45f);
        var data = new float[n];
        var rng = new System.Random(3);
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)rate;
            float turn = Mathf.Sin(k * 900f * 6.283f) * Mathf.Exp(-k * 40f) * 0.3f;                    // key turning
            float k2 = Mathf.Max(0f, k - 0.18f);
            float clunk = (Mathf.Sin(k2 * 140f * 6.283f) * 0.8f + ((float)rng.NextDouble() * 2f - 1f) * 0.3f)
                        * (k >= 0.18f ? Mathf.Exp(-k2 * 30f) : 0f) * 0.7f;                                 // bolt sliding back
            data[i] = turn + clunk;
        }
        unlockClip = AudioClip.Create("Door Unlock", n, 1, rate, false);
        unlockClip.SetData(data, 0);
        return unlockClip;
    }
}
