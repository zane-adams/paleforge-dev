// PuzzleKit — LeverSequencePuzzle.cs: Puzzle: pull levers in the right order; a wrong pull resets them. Used by
//   the Puzzle Test Room.

using System.Collections.Generic;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Pull levers in the right order. A wrong pull resets every lever.
    /// Hint idea: number the levers with scratches, or show the order in a painting.
    /// </summary>
    public class LeverSequencePuzzle : PuzzleBase
    {
        public PuzzleLever[] levers;
        [Tooltip("Indexes into 'levers' in the order they must be pulled, e.g. 2,0,3,1.")]
        public int[] correctOrder = { 0, 1, 2 };

        readonly List<int> pulled = new List<int>();

        void Awake()
        {
            for (int i = 0; i < levers.Length; i++) { levers[i].puzzle = this; levers[i].index = i; }
        }

        public void LeverPulled(int index)
        {
            if (IsSolved) return;
            pulled.Add(index);
            int step = pulled.Count - 1;
            if (correctOrder[step] != index)
            {
                pulled.Clear();
                Fail();
                foreach (var l in levers) l.ResetLever(0.4f);
                return;
            }
            if (pulled.Count == correctOrder.Length) Solve();
        }
    }
}
