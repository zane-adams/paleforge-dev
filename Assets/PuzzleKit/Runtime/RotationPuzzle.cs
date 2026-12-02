// PuzzleKit — RotationPuzzle.cs: Puzzle: turn every tile to its target direction (matches the painting clue).
//   Used by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Turn every tile to its target direction (0 = up, 1 = right, 2 = down, 3 = left).
    /// Show the answer somewhere else in the level, like arrows on a painting.
    /// </summary>
    public class RotationPuzzle : PuzzleBase
    {
        public RotateTile[] tiles;
        public int[] targetStates = { 0, 0, 0, 0 };

        void Awake()
        {
            foreach (var t in tiles) if (t) t.puzzle = this;
        }

        public void Check()
        {
            if (IsSolved) return;
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i].State != targetStates[i]) return;
            Solve();
        }
    }
}
