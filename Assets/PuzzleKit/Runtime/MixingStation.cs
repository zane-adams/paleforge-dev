// PuzzleKit — MixingStation.cs: Puzzle (Asylum wing): two ingredients + Mix = Solvent (the game's own
//   ItemCombos does this in the inventory).

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>Mixing station (step 7): both ingredient slots filled + Mix pressed = the result item appears.</summary>
    public class MixingStation : PuzzleBase
    {
        public ItemSlot[] ingredients;
        [Tooltip("Inactive item that appears when mixing works (e.g. the Solvent).")]
        public GameObject result;

        public void TryMix()
        {
            if (IsSolved) return;
            foreach (var s in ingredients)
                if (!s.IsCorrect) { Fail(); return; }
            foreach (var s in ingredients)
            {
                var item = s.Placed;
                s.Release(item);
                Destroy(item.gameObject);
                s.enabled = false;
            }
            PuzzleAudio.Play(null, "pour", transform.position);
            if (result) result.SetActive(true);
            Solve();
        }
    }
}
