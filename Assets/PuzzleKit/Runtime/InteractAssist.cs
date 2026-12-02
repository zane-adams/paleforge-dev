// PuzzleKit — InteractAssist.cs: If the game's centre-screen ray just misses, E uses whatever the arrow points
//   at instead. Starts by itself. Used by the Puzzle Test Room.

using System.Reflection;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Makes things easier to use: if the game's interact ray (the exact centre of the screen) misses, E uses whatever
    /// the interact arrow is pointing at instead, and its prompt is shown. So "the arrow is on it" always means
    /// "E will use it". Created automatically when the game's player is in the scene; nothing to set up.
    /// It never overrides the game: when the game's own ray hits something, the game handles it as usual.
    /// </summary>
    public class InteractAssist : MonoBehaviour
    {
        static InteractAssist instance;
        global::PlayerInteract interact;
        global::PlayerUI ui;
        global::InputManager input;
        Camera cam;
        float distance = 3f;
        LayerMask mask = 1 << 6;
        readonly RaycastHit[] hits = new RaycastHit[16];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance) return;
            var go = new GameObject("PuzzleKit Interact Assist");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<InteractAssist>();
        }

        bool FindPlayer()
        {
            if (interact) return true;
            var p = GameObject.FindGameObjectWithTag("Player");
            if (!p) return false;
            interact = p.GetComponentInChildren<global::PlayerInteract>(true);
            if (!interact) return false;
            ui = p.GetComponentInChildren<global::PlayerUI>(true);
            input = p.GetComponentInChildren<global::InputManager>(true);
            var look = p.GetComponentInChildren<global::PlayerLook>(true);
            cam = look && look.cam ? look.cam : Camera.main;
            mask = interact.Mask;
            var f = typeof(global::PlayerInteract).GetField("distance", BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) distance = (float)f.GetValue(interact);
            return true;
        }

        /// <summary>The same test the game's PlayerInteract does: does the centre ray hit an Interactable?</summary>
        bool GameRayHitsSomething()
        {
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            int n = Physics.RaycastNonAlloc(ray, hits, distance, mask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var it = hits[i].collider.GetComponentInParent<global::Interactable>();
                if (it && it.isActiveAndEnabled) return true;
            }
            return false;
        }

        void LateUpdate()
        {
            if (!FindPlayer() || !cam) return;
            if (!interact.isActiveAndEnabled || PuzzleModal.AnyOpen || global::GameMenu.Open) return;   // frozen, menu or panel up
            if (input && !input.onFoot.enabled) return;
            if (GameRayHitsSomething()) return;                                                    // the game handles it

            var focused = ArrowFocus.Focused;
            if (!focused) return;
            if (focused is Interactable kit)
            {
                if (!kit.isActiveAndEnabled || string.IsNullOrEmpty(kit.promptMessage)) return;
                if (ui) ui.UpdateText(kit.promptMessage);
                if (input && input.onFoot.Interact.triggered) kit.UseFromAssist();
            }
            else if (focused is global::Interactable game)
            {
                if (!game.isActiveAndEnabled) return;
                if (ui) ui.UpdateText(game.promptMessage);
                if (input && input.onFoot.Interact.triggered) game.BaseInteract();
            }
        }
    }
}
