// PuzzleKit — PowerPanelScreenUI.cs: The on-screen view of the power panel.

using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>On-screen view of a PowerPanelPuzzle.</summary>
    public class PowerPanelScreenUI : MonoBehaviour
    {
        static PowerPanelScreenUI instance;
        PowerPanelPuzzle target;
        Transform body, list;
        TextMeshProUGUI title, load, status;
        Image[] meter;
        TextMeshProUGUI[] rowState;
        Image[] rowLamp;

        public static void Open(PowerPanelPuzzle panel)
        {
            if (!instance) Build();
            instance.target = panel;
            instance.status.text = "";
            instance.Rows();
            PuzzleModal.Open(instance.gameObject);
        }

        static void Build()
        {
            var root = PuzzleModal.Canvas("PuzzleKit Power Panel", 620);
            instance = root.AddComponent<PowerPanelScreenUI>();
            PuzzleModal.Fullscreen(root.transform, new Color(0, 0, 0, 0.7f));
            instance.body = PuzzleModal.Box(root.transform, "Body", Vector2.zero, new Vector2(560, 470), PuzzleModal.Bezel).transform;
            PuzzleModal.Box(instance.body, "Inner", Vector2.zero, new Vector2(540, 450), new Color(0.12f, 0.15f, 0.12f));
            instance.title = PuzzleModal.Label(instance.body, "GENERATOR", new Vector2(0, 200), new Vector2(500, 30), 22, new Color(0.75f, 0.75f, 0.65f));
            instance.load = PuzzleModal.Label(instance.body, "LOAD", new Vector2(-150, 160), new Vector2(200, 30), 18, PuzzleModal.ScreenText);
            instance.status = PuzzleModal.Label(instance.body, "", new Vector2(0, -175), new Vector2(520, 40), 16, new Color(1f, 0.45f, 0.3f));
            instance.status.textWrappingMode = TextWrappingModes.Normal;
            PuzzleModal.Label(instance.body, "click a circuit or press its number  ·  Esc closes", new Vector2(0, -210), new Vector2(520, 20), 12, new Color(0.55f, 0.55f, 0.5f));
            PuzzleModal.Button(instance.body, "X", new Vector2(260, 215), new Vector2(30, 30), new Color(0.3f, 0.3f, 0.3f), Color.white, 18, PuzzleModal.Close);
            root.SetActive(false);
        }

        void Rows()
        {
            if (list) Destroy(list.gameObject);
            list = new GameObject("Rows", typeof(RectTransform)).transform;
            list.SetParent(body, false);
            title.text = target.panelName;
            int n = target.circuits.Length;
            meter = new Image[target.capacity + 1];
            for (int i = 0; i < meter.Length; i++)
                meter[i] = PuzzleModal.Box(list, "Meter", new Vector2(10 + i * 34, 160), new Vector2(28, 18), Color.gray);
            rowState = new TextMeshProUGUI[n];
            rowLamp = new Image[n];
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                float y = 105 - i * 62;
                PuzzleModal.Button(list, "", new Vector2(0, y), new Vector2(480, 52), new Color(0.2f, 0.22f, 0.2f), Color.white, 10, () => Click(idx));
                PuzzleModal.Label(list, (i + 1) + "   " + target.circuits[i].name.ToUpperInvariant(), new Vector2(-60, y), new Vector2(340, 40), 20, new Color(0.85f, 0.85f, 0.78f))
                    .alignment = TextAlignmentOptions.Left;
                rowLamp[i] = PuzzleModal.Box(list, "Lamp", new Vector2(150, y), new Vector2(22, 22), Color.gray);
                rowState[i] = PuzzleModal.Label(list, "", new Vector2(200, y), new Vector2(80, 40), 18, Color.white);
            }
        }

        void Click(int i)
        {
            if (!target) return;
            status.text = target.Toggle(i) ?? "";
        }

        void Update()
        {
            if (!target) return;
            int lo = target.Load;
            load.text = $"LOAD  {lo} / {target.capacity}";
            for (int i = 0; i < meter.Length; i++)
                meter[i].color = i < lo ? (lo >= target.capacity ? new Color(1f, 0.55f, 0.1f) : PuzzleModal.ScreenText) : new Color(0.2f, 0.22f, 0.2f);
            if (meter.Length > target.capacity) meter[target.capacity].color = new Color(0.35f, 0.1f, 0.08f);  // the slot you can't use
            for (int i = 0; i < rowState.Length; i++)
            {
                var c = target.circuits[i];
                rowLamp[i].color = c.on ? new Color(0.3f, 1f, 0.35f) : new Color(0.3f, 0.08f, 0.05f);
                rowState[i].text = c.locked ? (c.on ? "ON*" : "OFF*") : c.on ? "ON" : "OFF";
            }
            if (PuzzleInput.CancelPressed()) { PuzzleModal.Close(); return; }
            int d = PuzzleInput.DigitPressed();
            if (d >= 1 && d <= rowState.Length) Click(d - 1);
        }
    }
}
