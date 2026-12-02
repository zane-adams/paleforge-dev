// PuzzleKit — PuzzleModal.cs: Opens/closes the on-screen puzzle panels, frees the cursor, freezes the player,
//   and builds their UI in the game's font. Used by the Puzzle Test Room.

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Tracks the on-screen puzzle panel (keypad, number lock). While one is open the player can't move or look,
    /// the cursor is free for clicking, and the world interact key is ignored.
    /// Also holds small helpers for building the panels' UI in code.
    /// </summary>
    public static class PuzzleModal
    {
        static GameObject current;
        static int closedFrame = -10;

        public static bool IsOpen => current && current.activeSelf;
        /// <summary>True for a frame after closing, so the click/Esc that closed it isn't reused.</summary>
        public static bool JustClosed => Time.frameCount - closedFrame <= 1;
        public static bool AnyOpen => IsOpen || InspectNote.IsOpen;

        public static void Open(GameObject panel)
        {
            bool wasOpen = IsOpen;
            if (current && current != panel) current.SetActive(false);
            EnsureEventSystem();
            current = panel;
            panel.SetActive(true);
            if (!wasOpen) PuzzleBridge.Freeze(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public static void Close()
        {
            bool wasOpen = IsOpen;
            if (current) current.SetActive(false);
            current = null;
            closedFrame = Time.frameCount;
            if (wasOpen) PuzzleBridge.Freeze(false);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { current = null; closedFrame = -10; font = null; fontSearched = false; }

        static TMP_FontAsset font;
        static bool fontSearched;
        /// <summary>The game's font (Resources/residentevildirectorscut SDF), so panels match the game's menus.</summary>
        public static TMP_FontAsset GameFont
        {
            get
            {
                if (!font && !fontSearched)
                {
                    fontSearched = true;
                    font = Resources.Load<TMP_FontAsset>("residentevildirectorscut SDF");
                }
                return font;
            }
        }

        static void EnsureEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>()) return;
            var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        // ------------------------------------------------------------ UI helpers

        public static readonly Color Panel = new Color(0.10f, 0.10f, 0.11f, 1f);
        public static readonly Color Bezel = new Color(0.18f, 0.18f, 0.19f, 1f);
        public static readonly Color Key = new Color(0.62f, 0.62f, 0.58f, 1f);
        public static readonly Color KeyText = new Color(0.08f, 0.08f, 0.08f, 1f);
        public static readonly Color Screen = new Color(0.03f, 0.10f, 0.05f, 1f);
        public static readonly Color ScreenText = new Color(0.45f, 1f, 0.55f, 1f);
        public static readonly Color Brass = new Color(0.78f, 0.62f, 0.3f, 1f);

        public static GameObject Canvas(string name, int order)
        {
            var go = new GameObject(name);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.AddComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1280, 720);
            s.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
            Object.DontDestroyOnLoad(go);
            return go;
        }

        public static Image Box(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            var img = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            img.transform.SetParent(parent, false);
            img.color = color;
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = size;
            return img;
        }

        public static Image Fullscreen(Transform parent, Color color)
        {
            var img = Box(parent, "Dim", Vector2.zero, Vector2.zero, color);
            var r = img.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            return img;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, Vector2 pos, Vector2 size, float fontSize, Color color)
        {
            var t = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent, false);
            if (GameFont) t.font = GameFont;
            t.text = text; t.fontSize = fontSize; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = size;
            return t;
        }

        public static Button Button(Transform parent, string text, Vector2 pos, Vector2 size, Color bg, Color fg, float fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var img = Box(parent, "Button_" + text, pos, size, bg);
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.1f);
            colors.pressedColor = new Color(0.6f, 0.6f, 0.6f);
            colors.fadeDuration = 0.04f;
            b.colors = colors;
            b.onClick.AddListener(onClick);
            Label(img.transform, text, Vector2.zero, size, fontSize, fg);
            return b;
        }
    }
}
