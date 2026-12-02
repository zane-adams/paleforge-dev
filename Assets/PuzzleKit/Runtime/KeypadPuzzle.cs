// PuzzleKit — KeypadPuzzle.cs: Puzzle: enter a code on a keypad. Can need power first. Used by the Puzzle Test
//   Room.

using UnityEngine;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Code keypad for doors and safes. Each button is a KeypadButton child.
    /// Untick 'startPowered' and call SetPowered(true) from a PowerGroup to make it need power first.
    /// </summary>
    public class KeypadPuzzle : PuzzleBase
    {
        public string code = "0451";
        public TMP_Text display;
        [Tooltip("Show * instead of digits.")]
        public bool maskInput = false;
        public bool startPowered = true;
        [Tooltip("Using the keypad opens a big on-screen keypad (click or type).")]
        public bool useScreenUI = true;
        public AudioClip beepSound;

        public bool Powered { get; private set; }
        /// <summary>What the keypad's screen shows right now (used by the on-screen keypad too).</summary>
        public string CurrentDisplay { get; private set; } = "";
        string entered = "";

        void Awake() => Powered = startPowered;

        protected override void Start()
        {
            base.Start();
            Refresh();
        }

        public void SetPowered(bool on)
        {
            Powered = on;
            Refresh();
        }

        public void Press(char key)
        {
            if (IsSolved || !Powered) return;
            PuzzleAudio.Play(beepSound, "beep", transform.position);
            switch (key)
            {
                case 'C': entered = ""; break;                 // clear
                case 'E': Submit(); return;                   // enter
                default:
                    if (entered.Length < code.Length) entered += key;
                    if (entered.Length == code.Length) { Refresh(); Submit(); return; }
                    break;
            }
            Refresh();
        }

        void Submit()
        {
            if (entered == code) { Show("OPEN"); Solve(); }
            else { entered = ""; Show("ERR"); Fail(); Invoke(nameof(Refresh), 0.8f); }
        }

        void Refresh()
        {
            if (IsSolved) return;
            if (!Powered) { Show(""); return; }
            string shown = maskInput ? new string('*', entered.Length) : entered;
            Show(shown.PadRight(code.Length, '-'));
        }

        void Show(string s)
        {
            CurrentDisplay = s;
            if (display) display.text = s;
        }
    }
}
