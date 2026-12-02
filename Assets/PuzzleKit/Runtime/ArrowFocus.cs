// PuzzleKit — ArrowFocus.cs: Decides which interact arrow shows: only the thing you're facing, so the arrow
//   always marks what E will use. Used by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Decides which interact arrow is shown. Everything near the player that could be used "offers" itself each
    /// frame with a score (how close to the centre of the view it is); by default only the best one shows its
    /// arrow, so a wall of drawers or a row of levers never turns into a forest of arrows and the arrow always
    /// points at what E will use. Set OnlyOne = false to show every nearby arrow instead.
    /// </summary>
    public static class ArrowFocus
    {
        public static bool OnlyOne = true;
        /// <summary>How directly you must face something for it to get the arrow (and for E to use it). 0.8 ≈ 37°.</summary>
        public static float MinFacing = 0.8f;
        static int frame = -1;
        static Object best, bestPrev;
        static Component bestUser, bestPrevUser;
        static float bestScore;

        /// <summary>The thing showing the arrow right now (a PuzzleKit piece or one of the game's Interactables). E uses this.</summary>
        public static Component Focused { get { Roll(); return bestPrevUser; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay() { frame = -1; best = bestPrev = null; bestUser = bestPrevUser = null; bestScore = 0f; cam = null; }

        static Transform cam;
        /// <summary>
        /// The player's view. Found the same way the game's InteractArrow does it: the Player's PlayerLook camera
        /// (the game's camera isn't tagged MainCamera), then Main Camera, then any camera.
        /// </summary>
        public static Transform Cam
        {
            get
            {
                if (cam) return cam;
                var p = GameObject.FindGameObjectWithTag("Player");
                var look = p ? p.GetComponentInChildren<global::PlayerLook>() : null;
                Camera c = look && look.cam ? look.cam : Camera.main;
                if (!c) c = Object.FindAnyObjectByType<Camera>();
                if (c) cam = c.transform;
                return cam;
            }
        }

        static void Roll()
        {
            if (Time.frameCount == frame) return;
            bestPrev = best; bestPrevUser = bestUser; best = null; bestUser = null; bestScore = float.MinValue; frame = Time.frameCount;
        }

        /// <summary>
        /// Should 'key' (the arrow's host) show its arrow? Call once per frame per candidate.
        /// 'target' is the point to look at; 'own' tells whether a collider belongs to this candidate (for line of sight).
        /// </summary>
        public static bool Offer(Object key, Vector3 target, float maxDistance, System.Func<Collider, bool> own, Component user = null)
        {
            Roll();
            var c = Cam;
            if (!c || PuzzleModal.AnyOpen) return false;
            Vector3 to = target - c.position;
            float dist = to.magnitude;
            if (dist > maxDistance || dist < 0.01f) return false;
            float facing = Vector3.Dot(c.forward, to / dist);
            if (facing < MinFacing) return false;                                 // in front of you
            if (Physics.Linecast(c.position, target, out var hit, ~0, QueryTriggerInteraction.Ignore) && !own(hit.collider))
                return false;                                                     // a wall or closed door is in the way
            float score = facing * 2f - dist * 0.15f;
            if (score > bestScore) { bestScore = score; best = key; bestUser = user; }
            return !OnlyOne || bestPrev == key;   // (one frame behind, so every candidate gets to compete)
        }
    }
}
