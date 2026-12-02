// PuzzleKit — PuzzleMessages.cs: Short on-screen messages ('The cabinet unlocked.'). In the game they go
//   through HintToast. Used by the Puzzle Test Room.

using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>Short on-screen messages ("The cabinet unlocked."). Call PuzzleMessages.Show(text).</summary>
    public class PuzzleMessages : MonoBehaviour
    {
        static PuzzleMessages instance;
        TextMeshProUGUI label;
        float hideAt;

        public static void Show(string text, float seconds = 3f)
        {
            if (string.IsNullOrEmpty(text)) return;
            // In Asylum Zero, messages use the game's own hint line so they look like everything else.
            PuzzleBridge.Message(text, seconds);
        }

        /// <summary>PuzzleKit's own message line (unused in the game; kept for reference).</summary>
        public static void ShowOwn(string text, float seconds = 3f)
        {
            if (!instance) Create();
            instance.label.text = text;
            instance.label.alpha = 1f;
            instance.hideAt = Time.unscaledTime + seconds;
        }

        static void Create()
        {
            var go = new GameObject("PuzzleKit Messages");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 550;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            instance = go.AddComponent<PuzzleMessages>();

            var t = new GameObject("Message", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.transform.SetParent(go.transform, false);
            t.alignment = TextAlignmentOptions.Center;
            t.fontSize = 26;
            t.color = new Color(0.92f, 0.88f, 0.78f);
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            var r = t.rectTransform;
            r.anchorMin = new Vector2(0.15f, 0f); r.anchorMax = new Vector2(0.85f, 0f);
            r.pivot = new Vector2(0.5f, 0f);
            r.anchoredPosition = new Vector2(0, 90); r.sizeDelta = new Vector2(0, 80);
            t.alpha = 0f;
            instance.label = t;
        }

        void Update()
        {
            if (label.alpha > 0f && Time.unscaledTime > hideAt)
                label.alpha = Mathf.MoveTowards(label.alpha, 0f, Time.unscaledDeltaTime * 2f);
        }
    }
}
