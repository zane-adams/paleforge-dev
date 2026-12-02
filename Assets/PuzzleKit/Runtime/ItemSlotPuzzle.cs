// PuzzleKit — ItemSlotPuzzle.cs: Puzzle: every slot holds its correct item (relic shelf order, fuse box). Used
//   by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Solved when every slot holds its correct item (e.g. three relics on the shelf in the right order).
    /// When all slots are full but wrong, it fails and optionally pops the items back off.
    /// </summary>
    public class ItemSlotPuzzle : PuzzleBase
    {
        public ItemSlot[] slots;
        [Tooltip("Lock the items in place once solved.")]
        public bool lockWhenSolved = true;
        [Tooltip("Give feedback when all slots are filled incorrectly.")]
        public bool failWhenFullAndWrong = true;

        void OnEnable() { foreach (var s in slots) if (s) s.onChanged.AddListener(Check); }
        void OnDisable() { foreach (var s in slots) if (s) s.onChanged.RemoveListener(Check); }

        void Check()
        {
            if (IsSolved) return;
            bool full = true, correct = true;
            foreach (var s in slots)
            {
                if (!s.Placed) full = false;
                if (!s.IsCorrect) correct = false;
            }
            if (correct) Solve();
            else if (full && failWhenFullAndWrong) Fail();
        }

        protected override void OnSolved()
        {
            if (!lockWhenSolved) return;
            foreach (var s in slots)
            {
                s.Locked = true;
                if (s.Placed) s.Placed.enabled = false;   // can't pick it back up
            }
        }
    }
}
