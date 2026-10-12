using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The "you picked something up" screen: the game pauses, the view behind blurs,
// and the item floats in the middle so you can turn it over and look at it.
// Also used by the inventory's Examine. Created automatically.
public class ExamineView : MonoBehaviour
{
    public static bool IsOpen => instance && instance.open;
    public static bool IsBusy => instance && instance.busy;
    private static ExamineView instance;

    // Sounds are set from the ItemPickup / Inventory that opens it.
    public static AudioClip openSound, closeSound;

    private Canvas canvas;
    private CanvasGroup group;
    private RawImage backdrop, view;
    private Text title, found, description;
    private HintLine hints;   // can show controller button icons
    private bool open, busy;
    private AudioSource audioSource;

    // onClosed gets true if the player pressed F (equip) to leave.
    public static void Open(InventoryItem item, bool justFound, Action<bool> onClosed)
    {
        if (!instance)
        {
            var go = new GameObject("Examine View");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ExamineView>();
            instance.Build();
        }
        if (instance.busy) return;
        instance.StartCoroutine(instance.Run(item, justFound, onClosed));
    }

    void Build()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerPause = true;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Examine Canvas", 210);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        backdrop = UIUtil.Raw("Blurred Background", canvas.transform);
        UIUtil.Stretch(backdrop.rectTransform);
        backdrop.color = new Color(0.55f, 0.55f, 0.55f, 1f);
        Image tint = UIUtil.Image("Tint", canvas.transform, new Color(0f, 0f, 0f, 0.35f));
        UIUtil.Stretch(tint.rectTransform);

        view = UIUtil.Raw("Item", canvas.transform);
        RectTransform vr = view.rectTransform;
        vr.anchorMin = vr.anchorMax = vr.pivot = new Vector2(0.5f, 0.5f);
        vr.anchoredPosition = new Vector2(0f, 40f);
        vr.sizeDelta = new Vector2(620f, 620f);
        view.material = ChromaKey.Material;

        found = UIUtil.Text("Found", canvas.transform, font, 26, new Color(0.75f, 0.75f, 0.72f), TextAnchor.MiddleCenter);
        Top(found.rectTransform, 70f, 40f);
        title = UIUtil.Text("Name", canvas.transform, font, 48, new Color(0.95f, 0.93f, 0.88f), TextAnchor.MiddleCenter);
        UIUtil.Bold(title);
        Top(title.rectTransform, 115f, 60f);

        description = UIUtil.Text("Description", canvas.transform, font, 26, new Color(0.88f, 0.87f, 0.83f), TextAnchor.UpperCenter);
        RectTransform dr = description.rectTransform;
        dr.anchorMin = new Vector2(0.2f, 0f);
        dr.anchorMax = new Vector2(0.8f, 0f);
        dr.pivot = new Vector2(0.5f, 0f);
        dr.anchoredPosition = new Vector2(0f, 110f);
        dr.sizeDelta = new Vector2(0f, 110f);

        hints = HintLine.Create("Hints", canvas.transform, font, 22, new Color(0.7f, 0.7f, 0.66f), TextAnchor.MiddleCenter);
        RectTransform hr = hints.Rect;
        hr.anchorMin = new Vector2(0f, 0f);
        hr.anchorMax = new Vector2(1f, 0f);
        hr.pivot = new Vector2(0.5f, 0f);
        hr.anchoredPosition = new Vector2(0f, 40f);
        hr.sizeDelta = new Vector2(0f, 40f);

        canvas.gameObject.SetActive(false);
    }

    static void Top(RectTransform r, float y, float h)
    {
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(0f, -y);
        r.sizeDelta = new Vector2(0f, h);
    }

    IEnumerator Run(InventoryItem item, bool justFound, Action<bool> onClosed)
    {
        busy = true;
        GameMenu.Push(true);
        try
        {
        // blur whatever is on screen right now
        RenderTexture blur = null;
        yield return ScreenBlur.Capture(1.5f, rt => blur = rt);
        backdrop.texture = blur;

        string key = ItemActions.EquipKey(item.kind);   // F for the flashlight, 1 for the pistol...
        found.text = justFound ? "You picked up" : "";
        title.text = item.displayName.ToUpperInvariant();
        description.text = item.description + (key != null ? "\n\nPress " + InputHints.Plain(key) + " to take it out. Press " + InputHints.Plain(key) + " again to put it away." : "");
        hints.Content = (InputHints.UsingGamepad
                        ? "{RStick}  Turn        {L2}{R2}  Zoom        {Cross}  Done"
                        : "Drag / WASD  Turn        Scroll  Zoom        E  Done")
                   + (key != null ? "        " + key + "  Equip" : "");

        ExamineStage stage = ExamineStage.Instance;
        stage.Show(item.model, item.viewRotation, true);
        view.texture = stage.View;

        canvas.gameObject.SetActive(true);
        open = true;
        if (openSound) audioSource.PlayOneShot(openSound);

        bool equip = false;
        float t = 0f;
        while (true)
        {
            float dt = Time.unscaledDeltaTime;
            t += dt;
            group.alpha = Mathf.MoveTowards(group.alpha, 1f, dt * 5f);

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;

            // turn it over: drag with the mouse, or WASD / arrows / stick
            Vector2 turn = Vector2.zero;
            if (mouse != null && mouse.leftButton.isPressed) turn += mouse.delta.ReadValue() * 0.35f;
            if (kb != null)
            {
                float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
                float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
                turn += new Vector2(x, y) * 140f * dt;
            }
            if (pad != null) turn += pad.rightStick.ReadValue() * 160f * dt + pad.leftStick.ReadValue() * 160f * dt;
            if (turn.sqrMagnitude > 0f) stage.Rotate(turn.x, turn.y);

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) stage.Zoom(Mathf.Sign(scroll) * 0.1f);
            }
            if (pad != null)
            {
                float zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();   // R2 in, L2 out
                if (Mathf.Abs(zoom) > 0.1f) stage.Zoom(zoom * 1.2f * dt);
            }

            // a short pause first so the E that picked it up doesn't close it straight away
            if (t > 0.35f)
            {
                if (key != null && ItemActions.EquipKeyPressed(item.kind))
                {
                    equip = true;
                    break;
                }
                bool done = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame
                                            || kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                         || (mouse != null && mouse.rightButton.wasPressedThisFrame)
                         || (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame));
                if (done) break;
            }
            yield return null;
        }

        if (closeSound) audioSource.PlayOneShot(closeSound);
        while (group.alpha > 0f)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, 0f, Time.unscaledDeltaTime * 7f);
            yield return null;
        }
        canvas.gameObject.SetActive(false);
        open = false;
        stage.Hide();
        backdrop.texture = null;
        if (blur) { blur.Release(); Destroy(blur); }

        GameMenu.Pop();
        busy = false;
        // let this frame's key press finish before anything else reads it
        yield return null;
        onClosed?.Invoke(equip);
        }
        finally
        {
            // if something went wrong part way, never leave the game paused or this screen stuck
            if (busy)
            {
                if (canvas) canvas.gameObject.SetActive(false);
                open = false;
                if (group) group.alpha = 0f;
                if (ExamineStage.Instance) ExamineStage.Instance.Hide();
                GameMenu.Pop();
                busy = false;
            }
        }
    }
}
