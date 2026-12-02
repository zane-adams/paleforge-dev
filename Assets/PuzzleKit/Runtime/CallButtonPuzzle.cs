// PuzzleKit — CallButtonPuzzle.cs: Puzzle (Asylum wing): all nurse call lamps lit at the same time.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>All call lamps lit at the same time = solved (unlocks the night nurse's key board).</summary>
    public class CallButtonPuzzle : PuzzleBase
    {
        public CallButton[] buttons;
        public float litSeconds = 60f;

        void Awake() { foreach (var b in buttons) if (b) b.puzzle = this; }

        public void ButtonPressed()
        {
            int lit = 0;
            foreach (var b in buttons) if (b.IsLit) lit++;
            if (lit == buttons.Length) Solve();
            else PuzzleMessages.Show($"Call lamp lit ({lit}/{buttons.Length}). It won't stay on for long.");
        }
    }
}
