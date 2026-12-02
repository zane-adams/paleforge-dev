// PuzzleKit — ItemSlot.cs: A place an item goes (pedestal, fuse socket, shelf ring). E opens the inventory with
//   only fitting items. Used by the Puzzle Test Room.

using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>
    /// A spot an item can be placed on (shelf ring, pedestal, fuse socket, mixing basin).
    /// In the game: press E and the inventory opens with only the items that can go here usable.
    /// </summary>
    public class ItemSlot : Interactable
    {
        [Tooltip("The item id that counts as correct here.")]
        public string correctItemId = "item";
        [Tooltip("Only accept the correct item (fuse sockets). Off = any PuzzleKit item can go here.")]
        public bool onlyAcceptCorrect = false;
        [Tooltip("Where the item snaps to. Empty = this transform.")]
        public Transform snapPoint;
        public string nothingFitsMessage = "You don't have anything that goes here.";
        public AudioClip placeSound;
        public UnityEvent onChanged;

        public PuzzleItem Placed { get; private set; }
        public bool IsCorrect => Placed && string.Equals(Placed.itemId, correctItemId, System.StringComparison.OrdinalIgnoreCase);
        public bool Locked { get; set; }
        bool busy;

        protected override bool WantsGrabBox => false;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Use;
            if (!snapPoint) snapPoint = transform;
        }

        bool Accepts(string id) => !onlyAcceptCorrect || string.Equals(id, correctItemId, System.StringComparison.OrdinalIgnoreCase);

        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && !Locked && !Placed && !busy;

        public override string GetPrompt(PlayerInteractor p)
        {
            if (PuzzleBridge.GameMode) return prompt;
            if (!p || !p.HeldItem) return prompt;
            if (!Accepts(p.HeldItem.itemId)) return p.HeldItem.displayName + " doesn't fit";
            return "Place " + p.HeldItem.displayName;
        }

        public override void Interact(PlayerInteractor player)
        {
            if (!PuzzleBridge.HasAnyKitItem(Accepts))
            {
                PuzzleAudio.Play(null, "click", snapPoint.position, 0.6f);
                PuzzleMessages.Show(string.IsNullOrEmpty(prompt) ? nothingFitsMessage : prompt + ". " + nothingFitsMessage);
                return;
            }
            busy = true;
            PuzzleBridge.UseItem(Accepts, r =>
            {
                busy = false;
                if (r == null) return;
                if (!r.worldItem) { PuzzleMessages.Show("That doesn't go here."); return; }
                r.Consume();
                Place(r.worldItem);
            });
        }

        /// <summary>Puts an item on this slot (used by Interact; also handy from your own scripts).</summary>
        public void Place(PuzzleItem item)
        {
            Placed = item;
            item.CurrentSlot = this;
            item.PlaceAt(snapPoint);
            // stop the slot's own trigger hiding the item from the interact ray
            if (cachedCollider) cachedCollider.enabled = false;
            PuzzleAudio.Play(placeSound, "place", snapPoint.position);
            onInteract?.Invoke();
            onChanged?.Invoke();
        }

        /// <summary>Puts an item back without events (when picking it up failed, e.g. a full inventory).</summary>
        public void PlaceBack(PuzzleItem item)
        {
            Placed = item;
            item.CurrentSlot = this;
            item.PlaceAt(snapPoint);
            if (cachedCollider) cachedCollider.enabled = false;
        }

        public void Release(PuzzleItem item)
        {
            if (Locked || Placed != item) return;
            Placed = null;
            item.CurrentSlot = null;
            if (cachedCollider) cachedCollider.enabled = true;
            onChanged?.Invoke();
        }
    }
}
