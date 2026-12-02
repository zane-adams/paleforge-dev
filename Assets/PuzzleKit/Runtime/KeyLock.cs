// PuzzleKit — KeyLock.cs: Puzzle: locked until the right item is used on it (key, card, solvent). Wire On
//   Solved to a door. Used by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Locked until the player uses the right item on it (a key, a card, the solvent, the crank).
    /// In the game: press E and the inventory opens with only the right item usable, like the game's doors.
    /// 'requiredItemId' can be a PuzzleKit id or a game item's name (e.g. "Breaker Box Key").
    /// </summary>
    public class KeyLock : PuzzleBase
    {
        public string requiredItemId = "safe_key";
        public string lockedPrompt = "Locked";
        [Tooltip("Use up the item when it works. Off = keep it (key rings, keycards).")]
        public bool consumeItem = true;

        LockInteractable target;
        bool busy;
        public bool Busy => busy;

        protected override string DefaultFailSound => "locked";

        void Awake()
        {
            target = GetComponent<LockInteractable>();
            if (!target) target = gameObject.AddComponent<LockInteractable>();
            target.owner = this;
            if (string.IsNullOrEmpty(failMessage)) failMessage = lockedPrompt;
        }

        public void TryUnlock(PlayerInteractor player)
        {
            if (IsSolved || busy || !CheckReady()) return;
            if (!PuzzleBridge.HasItem(requiredItemId)) { Fail(); return; }
            busy = true;
            PuzzleBridge.UseItem(requiredItemId, r =>
            {
                busy = false;
                if (r == null) return;   // backed out of the inventory
                if (consumeItem)
                {
                    r.Consume();
                    if (r.worldItem && !PuzzleBridge.GameMode) Destroy(r.worldItem.gameObject);
                }
                PuzzleAudio.Play(null, "unlock", transform.position);
                Solve();
            });
        }
    }
}
