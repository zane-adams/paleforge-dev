// PuzzleKit — GrabScreen.cs: The red 'MASH E' screen used by GrabScare. Asylum wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>The red "MASH E" overlay used by GrabScare.</summary>
    public class GrabScreen : MonoBehaviour
    {
        static GrabScreen instance;
        TMPro.TextMeshProUGUI label;
        UnityEngine.UI.Image flash;
        int left;
        public static bool Active => instance && instance.gameObject.activeSelf;

        public static void Begin(int presses)
        {
            if (!instance)
            {
                var root = PuzzleModal.Canvas("PuzzleKit Grab", 640);
                instance = root.AddComponent<GrabScreen>();
                instance.flash = PuzzleModal.Fullscreen(root.transform, new Color(0.6f, 0f, 0f, 0.45f));
                instance.label = PuzzleModal.Label(root.transform, "", new Vector2(0, -40), new Vector2(800, 120), 64, Color.white);
            }
            instance.left = presses;
            instance.gameObject.SetActive(true);
            PuzzleBridge.Freeze(true);
        }

        void Update()
        {
            label.text = $"MASH  E\n<size=50%>{left}</size>";
            flash.color = new Color(0.6f, 0f, 0f, 0.3f + 0.2f * Mathf.Sin(Time.time * 20f));
            if (PuzzleInput.InteractPressed())
            {
                left--;
                PuzzleAudio.Play(null, "squelch", ArrowFocus.Cam ? ArrowFocus.Cam.position : Vector3.zero, 0.5f);
                if (left <= 0)
                {
                    gameObject.SetActive(false);
                    PuzzleBridge.Freeze(false);
                    PuzzleMessages.Show("You tore free.");
                }
            }
        }
    }
}
