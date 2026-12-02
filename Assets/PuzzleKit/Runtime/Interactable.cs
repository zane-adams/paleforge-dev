// PuzzleKit — Interactable.cs: Base class for every usable PuzzleKit object. It IS one of the game's
//   Interactables, so the game's PlayerInteract (E) uses it. Also handles the prompt, the floating
//   InteractArrow, the bigger grab box for small things, and only sitting on the Interactable layer while
//   usable. Used by the Puzzle Test Room.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    public enum IconType { Interact, Inspect, Key, Locked, Use, Pickup }

    /// <summary>
    /// Base class for anything the player can look at and use.
    /// It IS one of the game's Interactables (it inherits Asylum Zero's Interactable), so the game's
    /// PlayerInteract finds it, shows its prompt and calls it on E like any other usable object.
    /// On Awake its colliders are moved to the "Interactable" layer the player's interact ray checks.
    /// Hook your own scripts into onInteract. Needs a Collider on this object or a child.
    /// </summary>
    public class Interactable : global::Interactable
    {
        [Header("Prompt")]
        public IconType icon = IconType.Interact;
        public string prompt = "Interact";
        [Tooltip("Where PuzzleKit's own icon / the game's arrow is drawn. Empty = the collider centre.")]
        public Transform iconAnchor;
        public float maxDistance = 2.5f;
        [Tooltip("Optional line shown on screen when used (e.g. the intercom voice).")]
        public string interactMessage = "";
        public enum ArrowMode { Auto, Always, Never }
        [Tooltip("The game's floating white arrow (InteractArrow) over this when you're near and looking at it. " +
                 "Auto/Always = on, Never = off. Only the thing you're looking at shows its arrow (see ArrowFocus).")]
        public ArrowMode arrowMode = ArrowMode.Auto;
        public float arrowDistance = 2.6f;
        [Tooltip("Small things get an invisible hit box at least this big (metres), so they're easy to aim at.")]
        public float minGrabSize = 0.22f;
        protected virtual bool ArrowByDefault => true;
        bool ShowArrow => arrowMode == ArrowMode.Always || (arrowMode == ArrowMode.Auto && ArrowByDefault);
        /// <summary>Which object carries the arrow. Parts of one device (keypad keys, lock wheels) share their device's arrow.</summary>
        protected virtual Transform ArrowHost => transform;

        [Header("Events")]
        public UnityEvent onInteract;

        protected Collider cachedCollider;
        global::InteractArrow arrow;
        // last frame each arrow host was wanted (parts of one device share a host)
        static readonly Dictionary<Transform, int> hostShown = new Dictionary<Transform, int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetArrows() => hostShown.Clear();

        protected virtual void Awake()
        {
            cachedCollider = GetComponentInChildren<Collider>();
            AddGrabBox();
            MoveCollidersToInteractLayer();
        }

        /// <summary>Small objects (keys, fuses, notes, keypad keys) get a bigger invisible trigger so the interact ray finds them.</summary>
        protected virtual bool WantsGrabBox => true;

        void AddGrabBox()
        {
            if (!WantsGrabBox || minGrabSize <= 0f) return;
            var mine = new List<Collider>();
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (c.GetComponentInParent<Interactable>() == this) mine.Add(c);
            if (mine.Count == 0) return;
            // bounds in this object's own axes (so the box never shears on scaled + rotated objects like notes)
            var lb = new Bounds(transform.InverseTransformPoint(mine[0].bounds.center), Vector3.zero);
            foreach (var c in mine)
            {
                var wb = c.bounds;
                for (int i = 0; i < 8; i++)
                    lb.Encapsulate(transform.InverseTransformPoint(new Vector3(
                        (i & 1) == 0 ? wb.min.x : wb.max.x, (i & 2) == 0 ? wb.min.y : wb.max.y, (i & 4) == 0 ? wb.min.z : wb.max.z)));
            }
            var ls = transform.lossyScale;
            ls = new Vector3(Mathf.Max(1e-4f, Mathf.Abs(ls.x)), Mathf.Max(1e-4f, Mathf.Abs(ls.y)), Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
            var world = Vector3.Scale(lb.size, ls);
            if (world.x >= minGrabSize && world.y >= minGrabSize && world.z >= minGrabSize) return;
            var go = new GameObject("GrabBox");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = lb.center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(Mathf.Max(lb.size.x, minGrabSize / ls.x), Mathf.Max(lb.size.y, minGrabSize / ls.y), Mathf.Max(lb.size.z, minGrabSize / ls.z));
        }

        /// <summary>Finds or adds the game's arrow on the host, with an anchor at a sensible height.</summary>
        global::InteractArrow EnsureArrow()
        {
            var host = ArrowHost;
            if (!host) return null;
            var a = host.GetComponent<global::InteractArrow>();
            if (a) return a;
            a = host.gameObject.AddComponent<global::InteractArrow>();
            a.anchor = iconAnchor ? iconAnchor : MakeAnchor(host);
            return a;
        }

        /// <summary>Just above the top of the thing, but never above head height (tall doors, shelves).</summary>
        static Transform MakeAnchor(Transform host)
        {
            var b = new Bounds(host.position, Vector3.zero);
            bool any = false;
            foreach (var r in host.GetComponentsInChildren<Renderer>())
            {
                if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;   // skip the arrow itself, steam, etc.
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any) foreach (var c in host.GetComponentsInChildren<Collider>()) { if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds); }
            float y = Mathf.Clamp(b.max.y + 0.12f, b.center.y, Mathf.Max(b.center.y, 1.75f));
            var t = new GameObject("ArrowAnchor").transform;
            t.SetParent(host, false);
            t.position = new Vector3(b.center.x, y, b.center.z);
            return t;
        }

        bool OwnsCollider(Collider c)
        {
            var it = c.GetComponentInParent<Interactable>();
            if (it == this) return true;
            var host = ArrowHost;
            return it && host && it.ArrowHost == host;   // another key of the same keypad counts
        }

        // colliders that belong to this piece, and the layer each had before
        readonly List<(GameObject go, int layer)> ownColliders = new List<(GameObject, int)>();
        bool onInteractLayer;

        void MoveCollidersToInteractLayer()
        {
            ownColliders.Clear();
            foreach (var c in GetComponentsInChildren<Collider>(true))
                if (c.GetComponentInParent<Interactable>() == this && !ownColliders.Exists(o => o.go == c.gameObject))
                    ownColliders.Add((c.gameObject, c.gameObject.layer));
            SetInteractLayer(true);
        }

        /// <summary>
        /// Only usable things sit on the "Interactable" layer the game's interact ray checks, so something you can't use
        /// right now (an opened safe door, a solved lock) never gets in the way of something you can.
        /// Physics is unaffected (every layer collides with every other).
        /// </summary>
        void SetInteractLayer(bool on)
        {
            onInteractLayer = on;
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer < 0) return;
            foreach (var (go, original) in ownColliders)
                if (go) go.layer = on ? layer : (original == layer ? 0 : original);
        }

        // ---- PuzzleKit API (player may be null in the game; use PuzzleBridge for items) ----
        public virtual bool CanInteract(PlayerInteractor player) => enabled;
        public virtual IconType GetIcon(PlayerInteractor player) => icon;
        public virtual string GetPrompt(PlayerInteractor player) => prompt;

        public virtual void Interact(PlayerInteractor player)
        {
            if (!string.IsNullOrEmpty(interactMessage)) PuzzleMessages.Show(interactMessage, 4f);
            onInteract?.Invoke();
        }

        // ---- the game's Interactable API ----
        protected override void Interact()
        {
            var p = PuzzleBridge.KitPlayer;
            if (CanInteract(p)) Interact(p);
        }

        /// <summary>Used by InteractAssist when E is pressed on the thing the arrow points at.</summary>
        public void UseFromAssist() => Interact();

        protected virtual void LateUpdate()
        {
            var p = PuzzleBridge.KitPlayer;
            bool can = isActiveAndEnabled && CanInteract(p);
            promptMessage = can ? GetPrompt(p) : string.Empty;   // what the game's PlayerUI shows
            if (can != onInteractLayer) SetInteractLayer(can);
            if (!ShowArrow) return;
            if (!arrow && can) arrow = EnsureArrow();
            if (!arrow) return;
            var host = ArrowHost;
            if (can && ArrowFocus.Offer(host, IconPosition, arrowDistance, OwnsCollider, this)) hostShown[host] = Time.frameCount;
            arrow.visible = hostShown.TryGetValue(host, out int f) && Time.frameCount - f <= 1;
        }

        public Vector3 IconPosition
        {
            get
            {
                if (iconAnchor) return iconAnchor.position;
                if (cachedCollider) return cachedCollider.bounds.center;
                return transform.position;
            }
        }
    }
}
