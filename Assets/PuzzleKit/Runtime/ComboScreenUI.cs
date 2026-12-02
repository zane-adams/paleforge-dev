// PuzzleKit — ComboScreenUI.cs: The big on-screen number lock (click +/-, arrow keys, or type). Used by the
//   Puzzle Test Room.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Big on-screen number lock. Opens when the player uses a ComboWheel (ComboLockPuzzle.useScreenUI).
    /// Click + / -, or use the keyboard: Left/Right (A/D) pick a wheel, Up/Down (W/S) turn it,
    /// type a number to set it and move on. Esc / right-click closes. The 3D wheels turn along with it.
    /// </summary>
    public class ComboScreenUI : MonoBehaviour
    {
        static ComboScreenUI instance;
        ComboLockPuzzle target;
        Transform body;
        TextMeshProUGUI title;
        readonly List<TextMeshProUGUI> digits = new List<TextMeshProUGUI>();
        readonly List<Image> frames = new List<Image>();
        readonly List<GameObject> columnObjects = new List<GameObject>();
        int selected;
        float closeAt = -1f;

        public static void Open(ComboLockPuzzle lockPuzzle)
        {
            if (!instance) Build();
            instance.target = lockPuzzle;
            instance.selected = 0;
            instance.closeAt = -1f;
            instance.title.text = string.IsNullOrEmpty(lockPuzzle.puzzleName) ? "NUMBER LOCK" : lockPuzzle.puzzleName.ToUpperInvariant();
            instance.BuildColumns(lockPuzzle.wheels.Length);
            PuzzleModal.Open(instance.gameObject);
        }

        static void Build()
        {
            var root = PuzzleModal.Canvas("PuzzleKit Number Lock Screen", 620);
            instance = root.AddComponent<ComboScreenUI>();
            PuzzleModal.Fullscreen(root.transform, new Color(0, 0, 0, 0.7f));
            instance.body = PuzzleModal.Box(root.transform, "Body", Vector2.zero, new Vector2(460, 380), PuzzleModal.Bezel).transform;
            PuzzleModal.Box(instance.body, "Inner", Vector2.zero, new Vector2(440, 360), PuzzleModal.Panel);
            instance.title = PuzzleModal.Label(instance.body, "NUMBER LOCK", new Vector2(0, 155), new Vector2(420, 30), 20, new Color(0.7f, 0.7f, 0.65f));
            PuzzleModal.Label(instance.body, "Left/Right pick  ·  Up/Down turn  ·  type a number  ·  Esc closes", new Vector2(0, -165), new Vector2(440, 20), 12,
                new Color(0.55f, 0.55f, 0.5f));
            PuzzleModal.Button(instance.body, "X", new Vector2(210, 170), new Vector2(30, 30), new Color(0.3f, 0.3f, 0.3f), Color.white, 18, PuzzleModal.Close);
            root.SetActive(false);
        }

        void BuildColumns(int count)
        {
            if (digits.Count == count) return;
            foreach (var g in columnObjects) Destroy(g);
            columnObjects.Clear(); digits.Clear(); frames.Clear();
            float spacing = 92f, start = -(count - 1) * spacing / 2f;
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                float x = start + i * spacing;
                var col = new GameObject("Column_" + i, typeof(RectTransform));
                col.transform.SetParent(body, false);
                columnObjects.Add(col);
                var frame = PuzzleModal.Box(col.transform, "Frame", new Vector2(x, 0), new Vector2(80, 112), new Color(1f, 0.85f, 0.4f));
                frames.Add(frame);
                PuzzleModal.Box(col.transform, "Wheel", new Vector2(x, 0), new Vector2(72, 104), PuzzleModal.Brass);
                PuzzleModal.Box(col.transform, "ShadeTop", new Vector2(x, 40), new Vector2(72, 24), new Color(0.5f, 0.4f, 0.18f));
                PuzzleModal.Box(col.transform, "ShadeBot", new Vector2(x, -40), new Vector2(72, 24), new Color(0.5f, 0.4f, 0.18f));
                digits.Add(PuzzleModal.Label(col.transform, "0", new Vector2(x, 0), new Vector2(72, 60), 54, new Color(0.1f, 0.07f, 0.03f)));
                PuzzleModal.Button(col.transform, "+", new Vector2(x, 92), new Vector2(64, 44), PuzzleModal.Key, PuzzleModal.KeyText, 30, () => { selected = idx; Step(1); });
                PuzzleModal.Button(col.transform, "-", new Vector2(x, -92), new Vector2(64, 44), PuzzleModal.Key, PuzzleModal.KeyText, 30, () => { selected = idx; Step(-1); });
            }
        }

        void Step(int d)
        {
            if (!target || target.IsSolved) return;
            target.wheels[selected].Step(d);
        }

        void Update()
        {
            if (!target) return;
            for (int i = 0; i < digits.Count && i < target.wheels.Length; i++)
            {
                digits[i].text = target.wheels[i].Value.ToString();
                frames[i].enabled = i == selected && !target.IsSolved;
            }

            if (target.IsSolved)
            {
                if (closeAt < 0) closeAt = Time.unscaledTime + 1f;
                if (Time.unscaledTime > closeAt) { PuzzleModal.Close(); target = null; }
                return;
            }

            if (PuzzleInput.CancelPressed()) { PuzzleModal.Close(); return; }
            var nav = PuzzleInput.NavPressed();
            if (nav.x != 0) selected = (selected + nav.x + digits.Count) % digits.Count;
            if (nav.y != 0) Step(nav.y);
            int dg = PuzzleInput.DigitPressed();
            if (dg >= 0)
            {
                target.wheels[selected].SetValue(dg);
                selected = Mathf.Min(selected + 1, digits.Count - 1);
            }
        }
    }
}
