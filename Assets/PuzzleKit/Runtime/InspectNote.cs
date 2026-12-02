// PuzzleKit — InspectNote.cs: A readable note. In the game it opens the game's reading screen and goes in the
//   Files tab. Used by the Puzzle Test Room.

using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// A note, book or sign the player can read. Interact opens a full-screen page; Interact again closes it.
    /// While a note is open, PlayerInteractor and the demo player stop moving and looking.
    /// </summary>
    public class InspectNote : Interactable
    {
        public string title = "Note";
        [TextArea(4, 12)] public string body = "Write the note here.";
        public AudioClip readSound;

        static GameObject overlay;
        static TextMeshProUGUI overlayText;
        public static bool IsOpen => overlay && overlay.activeSelf;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Inspect;
        }

        protected override bool ArrowByDefault => true;

        public override string GetPrompt(PlayerInteractor p) => string.IsNullOrEmpty(prompt) || prompt == "Interact" ? "Read " + title : prompt;

        public override void Interact(PlayerInteractor player)
        {
            // In the game: the same reading screen as every other document, and it's kept in the Files tab.
            // (*words between stars* show in yellow; a line with --- starts a new page.)
            if (PuzzleBridge.GameMode || !PuzzleBridge.KitPlayer)
            {
                PuzzleAudio.Play(readSound, "pickup", transform.position, 0.6f);
                PuzzleBridge.ShowNote(title, body, gameObject);
                onInteract?.Invoke();
                return;
            }
            if (!overlay) BuildOverlay();
            overlayText.text = $"<size=130%><b>{title}</b></size>\n\n{body}\n\n<size=70%><alpha=#88>[E] close</size>";
            overlay.SetActive(true);
            PuzzleAudio.Play(readSound, "pickup", transform.position, 0.6f);
            base.Interact(player);
        }

        public static void CloseOpen()
        {
            if (overlay) overlay.SetActive(false);
        }

        static void BuildOverlay()
        {
            overlay = new GameObject("PuzzleKit Note Overlay");
            var canvas = overlay.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 600;
            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);

            var dim = new GameObject("Dim", typeof(RectTransform)).AddComponent<Image>();
            dim.transform.SetParent(overlay.transform, false);
            dim.color = new Color(0, 0, 0, 0.78f);
            Stretch(dim.rectTransform);

            var paper = new GameObject("Paper", typeof(RectTransform)).AddComponent<Image>();
            paper.transform.SetParent(overlay.transform, false);
            paper.color = new Color(0.80f, 0.75f, 0.60f);
            paper.rectTransform.sizeDelta = new Vector2(520, 600);

            overlayText = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            overlayText.transform.SetParent(paper.transform, false);
            overlayText.color = new Color(0.16f, 0.11f, 0.07f);
            overlayText.fontSize = 24;
            overlayText.alignment = TextAlignmentOptions.TopLeft;
            overlayText.textWrappingMode = TextWrappingModes.Normal;
            Stretch(overlayText.rectTransform);
            overlayText.rectTransform.offsetMin = new Vector2(40, 40);
            overlayText.rectTransform.offsetMax = new Vector2(-40, -40);
            overlay.SetActive(false);
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }
    }
}
