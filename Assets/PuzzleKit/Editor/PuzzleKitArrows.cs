// PuzzleKit — PuzzleKitArrows.cs: Editor menu: PuzzleKit > Interact Arrows (add arrows to the game's own
//   objects).

using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Menu: PuzzleKit > Interact Arrows.
    /// Adds InteractArrowOnLook to the game's usable objects that don't show an arrow yet. Only the scene changes
    /// (a component on objects); no scripts or prefabs are edited. Ctrl+Z undoes it.
    /// </summary>
    public static class PuzzleKitArrows
    {
        // the game's scripts that already show their own InteractArrow
        static readonly string[] HasOwnArrow =
            { "ItemPickup", "Intercom", "DoorInteract", "Door", "KeycardReader", "ElevatorButton", "YellowGrowth", "FuseBox", "SteamValve" };

        static bool AlreadyHasArrow(GameObject go)
        {
            if (go.GetComponentInParent<Interactable>(true)) return true;   // PuzzleKit pieces do their own
            foreach (var mb in go.GetComponentsInParent<MonoBehaviour>(true))
                if (mb && HasOwnArrow.Contains(mb.GetType().Name)) return true;
            return false;
        }

        [MenuItem("PuzzleKit/Interact Arrows/Add To Every Interactable In Open Scene")]
        static void AddToAll()
        {
            int added = 0, skipped = 0;
            foreach (var it in Object.FindObjectsByType<global::Interactable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var go = it.gameObject;
                if (AlreadyHasArrow(go)) { skipped++; continue; }
                if (go.GetComponent<InteractArrowOnLook>()) continue;
                Undo.AddComponent<InteractArrowOnLook>(go);
                added++;
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"PuzzleKit: added interact arrows to {added} object(s). {skipped} already show their own arrow (doors, pickups, intercom, PuzzleKit pieces...).");
        }

        [MenuItem("PuzzleKit/Interact Arrows/Add To Selected")]
        static void AddToSelected()
        {
            int added = 0;
            foreach (var go in Selection.gameObjects)
            {
                if (AlreadyHasArrow(go))
                {
                    Debug.Log($"PuzzleKit: '{go.name}' already shows its own arrow, skipped.", go);
                    continue;
                }
                if (go.GetComponent<InteractArrowOnLook>()) continue;
                Undo.AddComponent<InteractArrowOnLook>(go);
                added++;
            }
            if (added > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"PuzzleKit: added interact arrows to {added} selected object(s).");
        }

        [MenuItem("PuzzleKit/Interact Arrows/Add To Selected", true)]
        static bool CanAddToSelected() => Selection.gameObjects.Length > 0;

        [MenuItem("PuzzleKit/Interact Arrows/Remove Added Arrows From Open Scene")]
        static void RemoveAll()
        {
            int n = 0;
            foreach (var a in Object.FindObjectsByType<InteractArrowOnLook>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Undo.DestroyObjectImmediate(a);
                n++;
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"PuzzleKit: removed {n} added arrow(s).");
        }

        [MenuItem("PuzzleKit/Interact Arrows/Show Only The One You're Looking At", false, 100)]
        static void ToggleOnlyOne()
        {
            bool v = !EditorPrefs.GetBool("PuzzleKit.ArrowsAll", false);
            EditorPrefs.SetBool("PuzzleKit.ArrowsAll", v);
            Debug.Log(v ? "PuzzleKit: every nearby arrow will show (takes effect next Play)." : "PuzzleKit: only the arrow you're looking at will show.");
        }

        [MenuItem("PuzzleKit/Interact Arrows/Show Only The One You're Looking At", true)]
        static bool ToggleOnlyOneCheck()
        {
            Menu.SetChecked("PuzzleKit/Interact Arrows/Show Only The One You're Looking At", !EditorPrefs.GetBool("PuzzleKit.ArrowsAll", false));
            return true;
        }

        [InitializeOnLoadMethod]
        static void Hook()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredPlayMode) ArrowFocus.OnlyOne = !EditorPrefs.GetBool("PuzzleKit.ArrowsAll", false);
            };
        }
    }
}
