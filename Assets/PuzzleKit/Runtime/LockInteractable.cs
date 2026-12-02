// PuzzleKit — LockInteractable.cs: Added automatically by KeyLock; shows its prompt and passes E to the lock.
//   Used by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>Added automatically by KeyLock — handles the prompt and passes E on to the lock.</summary>
    public class LockInteractable : Interactable
    {
        [HideInInspector] public KeyLock owner;

        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && owner && !owner.IsSolved && !owner.Busy;

        bool HasIt => owner && PuzzleBridge.HasItem(owner.requiredItemId);

        public override IconType GetIcon(PlayerInteractor p) => HasIt ? IconType.Key : IconType.Locked;

        public override string GetPrompt(PlayerInteractor p) =>
            HasIt ? "Use " + PuzzleBridge.NameOf(owner.requiredItemId) : owner.lockedPrompt;

        public override void Interact(PlayerInteractor player)
        {
            owner.TryUnlock(player);
            base.Interact(player);
        }
    }
}
