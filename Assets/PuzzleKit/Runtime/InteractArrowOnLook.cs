// PuzzleKit — InteractArrowOnLook.cs: Drop on any of the game's own usable objects to give them the floating
//   arrow (no script changes). Optional.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Drop this on any of the game's usable objects (the plain Keypad, your own Interactables, a switch) to give it
    /// the game's floating white arrow when you're near and looking at it. It doesn't change the object's script.
    /// (Doors, item pickups, the intercom, fuse box, steam valve, growth, keycard readers and elevator buttons already
    /// show their own arrow, and PuzzleKit pieces do it themselves, so they don't need this.)
    /// Menu: PuzzleKit > Interact Arrows > Add To Every Interactable In Open Scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class InteractArrowOnLook : MonoBehaviour
    {
        [Tooltip("How close you need to be.")]
        public float distance = 2.6f;
        [Tooltip("Optional: exactly where the arrow floats. Empty = just above the object.")]
        public Transform anchor;

        global::Interactable target;
        global::InteractArrow arrow;
        Collider[] colliders;

        void Awake()
        {
            target = GetComponentInParent<global::Interactable>();
            if (!target) target = GetComponentInChildren<global::Interactable>();
            arrow = GetComponent<global::InteractArrow>();
            if (!arrow) arrow = gameObject.AddComponent<global::InteractArrow>();
            if (anchor) arrow.anchor = anchor;
            colliders = GetComponentsInChildren<Collider>();
        }

        bool Owns(Collider c) => c.transform.IsChildOf(transform) || (target && c.transform.IsChildOf(target.transform));

        Vector3 Point()
        {
            if (anchor) return anchor.position;
            bool any = false;
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var c in colliders)
            {
                if (!c || !c.enabled) continue;
                if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
            }
            return any ? b.center : transform.position;
        }

        void LateUpdate()
        {
            bool usable = !target || target.isActiveAndEnabled;
            arrow.visible = usable && ArrowFocus.Offer(this, Point(), distance, Owns, target);
        }
    }
}
