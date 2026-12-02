// PuzzleKit — KeypadScreenUI.cs: The big on-screen keypad (click or type the numbers). Used by the Puzzle Test
//   Room.

using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Big on-screen keypad. Opens when the player uses a keypad (KeypadPuzzle.useScreenUI).
    /// Click the keys, or type: 0-9, Enter = submit, Backspace = clear, Esc / right-click = close.
    /// </summary>
    public class KeypadScreenUI : MonoBehaviour
    {
        static KeypadScreenUI instance;
        KeypadPuzzle target;
        TextMeshProUGUI screen, title;
        Image led;
        readonly Image[] keyImages = new Image[12];
        readonly float[] flashUntil = new float[12];
        float closeAt = -1f;
        const string Keys = "123456789C0E";

        public static void Open(KeypadPuzzle keypad)
        {
            if (!instance) Build();
            instance.target = keypad;
            instance.closeAt = -1f;
            instance.title.text = string.IsNullOrEmpty(keypad.puzzleName) ? "KEYPAD" : keypad.puzzleName.ToUpperInvariant();
            PuzzleModal.Open(instance.gameObject);
        }

        static void Build()
        {
            var root = PuzzleModal.Canvas("PuzzleKit Keypad Screen", 620);
            instance = root.AddComponent<KeypadScreenUI>();
            var t = root.transform;
            PuzzleModal.Fullscreen(t, new Color(0, 0, 0, 0.7f));
            var body = PuzzleModal.Box(t, "Body", Vector2.zero, new Vector2(330, 520), PuzzleModal.Bezel).transform;
            PuzzleModal.Box(body, "Inner", Vector2.zero, new Vector2(310, 500), PuzzleModal.Panel);
            instance.title = PuzzleModal.Label(body, "KEYPAD", new Vector2(0, 222), new Vector2(300, 30), 20, new Color(0.7f, 0.7f, 0.65f));
            PuzzleModal.Box(body, "Screen", new Vector2(0, 170), new Vector2(270, 64), PuzzleModal.Screen);
            instance.screen = PuzzleModal.Label(body, "----", new Vector2(0, 170), new Vector2(260, 60), 44, PuzzleModal.ScreenText);
            instance.screen.characterSpacing = 18;
            instance.led = PuzzleModal.Box(body, "Led", new Vector2(125, 222), new Vector2(14, 14), Color.red);

            for (int i = 0; i < 12; i++)
            {
                int r = i / 3, c = i % 3;
                char k = Keys[i];
                string label = k == 'C' ? "CLR" : k == 'E' ? "ENT" : k.ToString();
                var bg = k == 'C' ? new Color(0.62f, 0.35f, 0.3f) : k == 'E' ? new Color(0.35f, 0.55f, 0.35f) : PuzzleModal.Key;
                int idx = i;
                var b = PuzzleModal.Button(body, label, new Vector2(-88 + c * 88, 80 - r * 78), new Vector2(76, 66), bg, PuzzleModal.KeyText,
                    k == 'C' || k == 'E' ? 22 : 34, () => instance.Press(idx));
                instance.keyImages[i] = b.GetComponent<Image>();
            }
            PuzzleModal.Label(body, "type numbers  ·  Enter  ·  Backspace clears  ·  Esc closes", new Vector2(0, -236), new Vector2(320, 20), 12,
                new Color(0.55f, 0.55f, 0.5f));
            var close = PuzzleModal.Button(body, "X", new Vector2(150, 245), new Vector2(30, 30), new Color(0.3f, 0.3f, 0.3f), Color.white, 18, PuzzleModal.Close);
            close.name = "Close";
            root.SetActive(false);
        }

        void Press(int idx)
        {
            if (!target || target.IsSolved) return;
            flashUntil[idx] = Time.unscaledTime + 0.1f;
            keyImages[idx].CrossFadeColor(new Color(0.55f, 0.55f, 0.55f), 0f, true, true);
            target.Press(Keys[idx]);
        }

        void Update()
        {
            if (!target) return;
            screen.text = target.CurrentDisplay;
            led.color = !target.Powered ? new Color(0.15f, 0.05f, 0.05f) : target.IsSolved ? new Color(0.2f, 1f, 0.3f) : new Color(0.8f, 0.1f, 0.05f);

            for (int i = 0; i < 12; i++)
                if (flashUntil[i] > 0 && Time.unscaledTime > flashUntil[i])
                {
                    flashUntil[i] = 0;
                    keyImages[i].CrossFadeColor(Color.white, 0.06f, true, true);
                }

            if (target.IsSolved)
            {
                if (closeAt < 0) closeAt = Time.unscaledTime + 0.9f;
                if (Time.unscaledTime > closeAt) { PuzzleModal.Close(); target = null; }
                return;
            }

            if (PuzzleInput.CancelPressed()) { PuzzleModal.Close(); return; }
            int d = PuzzleInput.DigitPressed();
            if (d >= 0) Press(d == 0 ? 10 : d - 1);
            if (PuzzleInput.EnterPressed()) Press(11);
            if (PuzzleInput.BackspacePressed()) Press(9);
        }
    }
}
