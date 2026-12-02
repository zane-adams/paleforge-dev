// PuzzleKit — PuzzleKitPrefabExporter.cs (Editor only)
// Menu: PuzzleKit > Export Test Room Puzzles As Prefabs.
// Saves every puzzle in the open PuzzleKit_TestRoom scene as its own prefab in Assets/PuzzleKit/Prefabs,
// so teammates can drag a puzzle into any scene. The scene itself isn't changed.
// Links BETWEEN puzzles (e.g. "levers solved -> show the keypad code") point at scene objects, so they are
// cleared in the prefabs: after placing a prefab, hook its On Solved event to whatever it should open.

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PuzzleKit.EditorTools
{
    public static class PuzzleKitPrefabExporter
    {
        // scene object name -> prefab file name (anything else with a PuzzleKit component keeps its own name)
        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "fusebox", "FuseBox_Puzzle" },
            { "Puzzle_Keypad", "Keypad_Puzzle" },
            { "Puzzle_Levers", "LeverSequence_Puzzle" },
            { "Puzzle_RelicShelf", "RelicShelf_Puzzle" },
            { "Puzzle_StoneTiles", "StoneTiles_Puzzle" },
            { "Painting", "StoneTiles_PaintingClue" },
            { "safe_v2", "Safe_KeyLock_Puzzle" },
            { "combo_lock", "NumberLock_Puzzle" },
            { "wall_cabinet", "LockedCabinet" },
            { "exit_door", "LockedExitDoor" },
            { "desk", "Desk_WithDrawer" },
            { "Item_Fuse", "Item_Fuse" },
            { "Item_Red_Gem", "Item_RedGem" },
            { "Item_Rusty_Canister", "Item_RustyCanister" },
            { "Item_Golden_Idol", "Item_GoldenIdol" },
            { "Item_Safe_Key", "Item_SafeKey" },
            { "Note_Maintenance_log", "Note_Readable" },
        };

        [MenuItem("PuzzleKit/Export Test Room Puzzles As Prefabs")]
        static void Export()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.name.Contains("TestRoom"))
            {
                if (!EditorUtility.DisplayDialog("PuzzleKit", "Open the PuzzleKit_TestRoom scene first (PuzzleKit > Build Puzzle Test Room, or open it from Assets/PuzzleKit/Scenes).\n\nExport from the open scene anyway?", "Export anyway", "Cancel"))
                    return;
            }
            PuzzleKitDemoBuilder.Init();
            string dir = $"{PuzzleKitDemoBuilder.root}/Prefabs";
            Directory.CreateDirectory(dir);

            var done = new HashSet<string>();
            int count = 0;
            foreach (var go in scene.GetRootGameObjects())
            {
                bool isPuzzle = go.GetComponentInChildren<Interactable>(true) || go.GetComponentInChildren<PuzzleBase>(true);
                if (!isPuzzle) continue;
                string name = Names.TryGetValue(go.name, out var n) ? n : go.name.Replace(' ', '_');
                if (!done.Add(name)) continue;   // two fuses -> one prefab

                // save a copy standing at the origin so it drops in cleanly
                var copy = Object.Instantiate(go);
                copy.name = name;
                copy.transform.position = Vector3.zero;
                copy.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(copy, $"{dir}/{name}.prefab", out bool ok);
                Object.DestroyImmediate(copy);
                if (ok) count++;
                else Debug.LogWarning($"PuzzleKit: couldn't save {name}.prefab");
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorUtility.RevealInFinder($"{dir}/");
            Debug.Log($"PuzzleKit: saved {count} puzzle prefabs to {dir}. Drag one into a scene, then hook up its On Solved event (see TEAM_GUIDE.md).");
        }
    }
}
