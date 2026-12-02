// PuzzleKit — PlayerInteractor.cs: PuzzleKit's own test player interaction. Only used when the game's Player
//   prefab isn't in the scene.

using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Put this on the player camera. Raycasts from the screen centre, shows the icon + prompt
    /// for the Interactable in view, and calls Interact when E / left click is pressed.
    /// Also holds the one item the player is carrying for slot / key puzzles.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PlayerInteractor : MonoBehaviour
    {
        public float rayLength = 3f;
        public LayerMask interactMask = ~0;
        [Tooltip("Optional. Leave empty and a prompt is created for you (no more 'prompt is empty' warning).")]
        public TMP_Text promptText;

        [Header("Carrying")]
        [Tooltip("Where a picked-up item is held in view. Leave empty to auto-create.")]
        public Transform holdPoint;
        public PuzzleItem HeldItem { get; private set; }

        // Key ring: keys and cards stay here for good (Staff Key ring, Lab Keycard...).
        readonly Dictionary<string, string> keyring = new Dictionary<string, string>();
        public bool HasKey(string id) => !string.IsNullOrEmpty(id) && keyring.ContainsKey(id);
        public string KeyName(string id) => keyring.TryGetValue(id, out var n) ? n : id;
        public void AddKey(string id, string name) => keyring[id] = name;
        public void RemoveKey(string id) => keyring.Remove(id);
        public IEnumerable<string> KeyNames => keyring.Values;

        Camera cam;
        InteractionIconUI iconUI;
        Interactable focused;

        void Awake()
        {
            cam = GetComponent<Camera>();
            iconUI = InteractionIconUI.Create(promptText);
            if (!holdPoint)
            {
                holdPoint = new GameObject("HoldPoint").transform;
                holdPoint.SetParent(transform, false);
                holdPoint.localPosition = new Vector3(0.28f, -0.22f, 0.5f);
            }
        }

        void Update()
        {
            // Reading a note: E closes it, nothing else happens meanwhile.
            if (InspectNote.IsOpen)
            {
                iconUI.Hide();
                if (PuzzleInput.InteractPressed() || PuzzleInput.CancelPressed()) InspectNote.CloseOpen();
                return;
            }
            // An on-screen panel (keypad, number lock, power panel) handles its own input.
            if (PuzzleModal.IsOpen || PuzzleModal.JustClosed) { iconUI.Hide(); return; }

            focused = FindTarget();
            if (focused) iconUI.Show(focused, cam, this);
            else iconUI.Hide();

            if (PuzzleInput.InteractPressed() && focused) focused.Interact(this);
            if (PuzzleInput.DropPressed() && HeldItem) DropHeld();
        }

        Interactable FindTarget()
        {
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            if (!Physics.Raycast(ray, out var hit, rayLength, interactMask, QueryTriggerInteraction.Collide))
            {
                // missed: use whatever the interact arrow is pointing at
                var f = ArrowFocus.Focused as Interactable;
                return f && f.isActiveAndEnabled && f.CanInteract(this) ? f : null;
            }
            var it = hit.collider.GetComponentInParent<Interactable>();
            if (!it || !it.isActiveAndEnabled) return null;
            if (hit.distance > it.maxDistance || !it.CanInteract(this)) return null;
            return it;
        }

        public void Hold(PuzzleItem item)
        {
            if (HeldItem) DropHeld();
            HeldItem = item;
            item.AttachTo(holdPoint);
        }

        /// <summary>Hands the held item over (to a slot or lock). Returns it, or null.</summary>
        public PuzzleItem TakeHeld()
        {
            var item = HeldItem; HeldItem = null; return item;
        }

        public void DropHeld()
        {
            var item = TakeHeld();
            if (item) item.DropInFront(transform);
        }
    }
}
