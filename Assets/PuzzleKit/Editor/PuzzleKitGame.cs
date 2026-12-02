// PuzzleKit — PuzzleKitGame.cs: Editor helpers: use the game's Player prefab and post-processing, build into an
//   open scene, Move Player To Puzzle Wing.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Asylum Zero hookups for the builders:
    ///  - new PuzzleKit scenes use the game's Player prefab (Assets/Prefabs/Player.prefab) and the game's
    ///    post-processing profile (Assets/Settings/SampleSceneProfile.asset), so they play like the real game;
    ///  - "Add ... To Open Scene" builds a puzzle area inside YOUR scene (your copy of SampleScene), off to the side,
    ///    without touching your lighting, player or post-processing.
    /// </summary>
    public static class PuzzleKitGame
    {
        public const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
        public const string FlashlightPrefabPath = "Assets/Prefabs/Flash Light.prefab";
        public const string PostProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        public const string WingStartName = "PuzzleKit_WingStart";

        /// <summary>True while a builder is adding into an existing scene (skip player, ambient, post-processing).</summary>
        public static bool IntoOpenScene { get; private set; }

        /// <summary>Spawns the game's player standing at 'feet'. Returns its camera, or null if the prefab isn't there.</summary>
        public static Camera SpawnGamePlayer(Vector3 feet, float yaw)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (!prefab) return null;
            var p = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            p.transform.SetPositionAndRotation(feet + Vector3.up * 1.02f, Quaternion.Euler(0, yaw, 0));   // controller is 2 m tall, pivot in the middle
            var cam = p.GetComponentInChildren<Camera>(true);
            return cam;
        }

        /// <summary>Puts the game's flashlight pickup somewhere (so it goes through the game's own examine screen).</summary>
        public static GameObject PlaceGameFlashlight(Vector3 pos, Quaternion rot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FlashlightPrefabPath);
            if (!prefab) return null;
            var f = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            f.transform.SetPositionAndRotation(pos, rot);
            return f;
        }

        /// <summary>The player for a new PuzzleKit scene: the game's player if available, otherwise PuzzleKit's test player.</summary>
        public static void Player(Vector3 feet, float yaw, Action<Vector3, float> kitFallback)
        {
            var cam = SpawnGamePlayer(feet, yaw);
            if (cam) { PuzzleKitLighting.AddPostProcessing(cam); return; }
            kitFallback(feet, yaw);
        }

        /// <summary>
        /// Runs a builder inside the open scene: everything it creates is grouped under one object and moved by
        /// 'offset' so it sits away from your level. 'build' gets told it's in "into scene" mode.
        /// </summary>
        public static GameObject BuildIntoOpenScene(string rootName, Vector3 offset, Action build)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var before = new HashSet<GameObject>(scene.GetRootGameObjects());
            IntoOpenScene = true;
            try { build(); }
            finally { IntoOpenScene = false; }
            var old = GameObject.Find(rootName);
            var root = new GameObject(rootName);
            foreach (var go in scene.GetRootGameObjects())
                if (!before.Contains(go) && go != root) go.transform.SetParent(root.transform, true);
            root.transform.position = offset;
            if (old && old != root)
                Debug.LogWarning($"PuzzleKit: there was already a '{rootName}' in the scene. The new one is beside it; delete whichever you don't want.");
            Undo.RegisterCreatedObjectUndo(root, "Add " + rootName);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            return root;
        }

        [MenuItem("PuzzleKit/Move Player To Puzzle Wing")]
        static void MovePlayerToWing()
        {
            var start = GameObject.Find(WingStartName);
            var player = GameObject.FindGameObjectWithTag("Player");
            if (!start || !player)
            {
                EditorUtility.DisplayDialog("PuzzleKit", !start ? "No puzzle wing in this scene yet. Use PuzzleKit > Add Asylum Zero Puzzle Wing To Open Scene first."
                    : "No object tagged Player in this scene.", "OK");
                return;
            }
            Undo.RecordObject(player.transform, "Move Player To Puzzle Wing");
            player.transform.SetPositionAndRotation(start.transform.position + Vector3.up * 1.02f, start.transform.rotation);
            EditorSceneManager.MarkSceneDirty(player.scene);
            Debug.Log("PuzzleKit: player moved to the puzzle wing. Remember to move them back (Ctrl+Z) before you share the scene.");
        }
    }
}
