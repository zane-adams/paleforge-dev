// PuzzleKit — PuzzleItem.cs: A pick-up item (fuse, gem, key, jar). Goes into the game's inventory under its
//   display name. Used by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// An object the player can pick up and later place in an ItemSlot or use on a KeyLock.
    /// In Asylum Zero it goes into the game's Inventory (Tab) under its display name, with this object's look.
    /// Name it like the game's items ("Breaker Box Key", "Solvent") and the game's own locks accept it too.
    /// </summary>
    public class PuzzleItem : Interactable
    {
        [Tooltip("What slots and locks check, e.g. 'gem', 'jar_1', 'Breaker Box Key'. Matching ignores case and also accepts the display name.")]
        public string itemId = "item";
        [Tooltip("Shown in the inventory and prompts. The game's inventory keys items by this name.")]
        public string displayName = "Item";
        [TextArea(2, 4)] public string description = "";
        [Tooltip("Keep physics off until picked up (for items in drawers or on moving parts).")]
        public bool startKinematic = false;
        [Tooltip("PuzzleKit test player only: goes on the key ring instead of the hands. (In the game everything goes in the inventory.)")]
        public bool goesToKeyring = false;
        [Tooltip("This is the flashlight. In the game it's added as the real Flashlight item.")]
        public bool grantsFlashlight = false;
        [Tooltip("Shown on pickup instead of 'Picked up: X'.")]
        public string pickupMessage = "";
        public AudioClip pickupSound;

        Rigidbody body;
        Collider[] colliders;
        public ItemSlot CurrentSlot { get; set; }

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Pickup;
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>();
            if (startKinematic && body) { body.isKinematic = true; body.useGravity = false; }
            PuzzleBridge.Register(this);
        }

        protected override bool ArrowByDefault => true;

        public override string GetPrompt(PlayerInteractor p) => "Take " + displayName;

        public override void Interact(PlayerInteractor player)
        {
            var slot = CurrentSlot;
            if (slot) slot.Release(this);
            if (!PuzzleBridge.Give(this))
            {
                if (slot) slot.PlaceBack(this);
                return;
            }
            PuzzleAudio.Play(pickupSound, "pickup", transform.position);
            string msg = !string.IsNullOrEmpty(pickupMessage) ? pickupMessage
                       : PuzzleBridge.GameMode ? displayName + " added to the inventory." : "Picked up: " + displayName;
            PuzzleMessages.Show(msg, 3f);
            if (grantsFlashlight && !PuzzleBridge.GameMode)
            {
                var host = player ? player.gameObject : null;
                if (host)
                {
                    var fl = host.GetComponent<PlayerFlashlight>();
                    if (!fl) fl = host.AddComponent<PlayerFlashlight>();
                    fl.Give();
                }
            }
            onInteract?.Invoke();
        }

        public void AttachTo(Transform parent)
        {
            SetPhysics(false);
            transform.SetParent(parent, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        public void PlaceAt(Transform point)
        {
            gameObject.SetActive(true);
            SetPhysics(false, keepColliders: true);
            transform.SetParent(point, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        public void DropInFront(Transform viewer)
        {
            gameObject.SetActive(true);
            transform.SetParent(null, true);
            transform.position = viewer.position + viewer.forward * 0.6f;
            SetPhysics(true);
        }

        void SetPhysics(bool on, bool keepColliders = false)
        {
            if (body) { body.isKinematic = !on; body.useGravity = on; }
            if (colliders == null) colliders = GetComponentsInChildren<Collider>(true);
            foreach (var c in colliders) c.enabled = on || keepColliders;
        }
    }
}
