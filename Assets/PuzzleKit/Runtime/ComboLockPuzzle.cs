// PuzzleKit — ComboLockPuzzle.cs: Puzzle: a number-wheel lock (e.g. 3917). Used by the Puzzle Test Room.

using System.Text;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>A number-wheel combination lock. Each wheel is a ComboWheel; set 'code' to e.g. "3917".</summary>
    public class ComboLockPuzzle : PuzzleBase
    {
        public ComboWheel[] wheels;   // left to right as the player sees them
        public string code = "1234";
        [Tooltip("Using a wheel opens a big on-screen number lock (click or use the keyboard).")]
        public bool useScreenUI = true;

        void Awake()
        {
            foreach (var w in wheels) if (w) w.lockPuzzle = this;
        }

        public void Check()
        {
            if (IsSolved) return;
            var sb = new StringBuilder();
            foreach (var w in wheels) sb.Append(w.Value);
            if (sb.ToString() == code) Solve();
        }
    }
}
