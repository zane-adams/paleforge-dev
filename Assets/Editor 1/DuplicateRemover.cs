#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Finds duplicate objects that have the EXACT same name and position.
// Tools > Duplicate Cleaner > Select Duplicates   (review first, nothing is deleted)
// Tools > Duplicate Cleaner > Delete Duplicates   (supports Ctrl+Z)
// The first copy found is kept (the active scene is checked first); later copies are the ones removed.
public static class DuplicateCleaner
{
    const float Precision = 100f;          // positions matched to 0.01m (use 10f for a looser 0.1m match)
    const bool MatchRotation = true;       // set false to match on name + position only
    const bool MatchScale = true;          // set false to match on name + position only
    const bool CrossSceneOnly = false;     // false = also catch duplicates inside the same scene

    static int R(float v) => Mathf.RoundToInt(v * Precision);

    static string Key(GameObject go)
    {
        Transform t = go.transform;
        Vector3 p = t.position;
        string key = $"{go.name}|{R(p.x)},{R(p.y)},{R(p.z)}";   // exact name, no suffix stripping

        if (MatchRotation)
        {
            Vector3 r = t.rotation.eulerAngles;
            key += $"|{Mathf.RoundToInt(r.x) % 360},{Mathf.RoundToInt(r.y) % 360},{Mathf.RoundToInt(r.z) % 360}";
        }
        if (MatchScale)
        {
            Vector3 s = t.lossyScale;
            key += $"|{R(s.x)},{R(s.y)},{R(s.z)}";
        }
        return key;
    }

    // Never touch enemies or the player, or anything inside them.
    static bool IsProtected(GameObject go)
    {
        foreach (Transform t in go.GetComponentsInParent<Transform>(true))
        {
            if (t.GetComponent<NavMeshAgent>()) return true;
            if (t.CompareTag("Player")) return true;
        }
        return false;
    }

    // Only real objects: something with a mesh, a collider or a Door script.
    // Empty folders and managers are ignored.
    static bool Counts(GameObject go)
    {
        if (IsProtected(go)) return false;
        return go.GetComponent<MeshFilter>() || go.GetComponent<Collider>() || go.GetComponent<Door>();
    }

    static List<GameObject> FindDuplicates()
    {
        var seen = new Dictionary<string, Scene>();
        var dupes = new List<GameObject>();

        // active scene first, so its copies are the ones kept
        var scenes = new List<Scene> { SceneManager.GetActiveScene() };
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i) != scenes[0]) scenes.Add(SceneManager.GetSceneAt(i));

        foreach (Scene sc in scenes)
        {
            if (!sc.isLoaded) continue;
            foreach (GameObject root in sc.GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    GameObject go = t.gameObject;
                    if (!Counts(go)) continue;
                    string key = Key(go);
                    if (seen.TryGetValue(key, out Scene first))
                    {
                        if (!CrossSceneOnly || first != sc) dupes.Add(go);
                    }
                    else seen[key] = sc;
                }
        }
        return dupes;
    }

    [MenuItem("Tools/Duplicate Cleaner/Select Duplicates")]
    static void SelectDupes()
    {
        var d = FindDuplicates();
        Selection.objects = d.ToArray();
        Debug.Log($"Duplicate Cleaner: {d.Count} duplicates selected (nothing deleted).");
    }

    [MenuItem("Tools/Duplicate Cleaner/Delete Duplicates")]
    static void DeleteDupes()
    {
        var d = FindDuplicates();
        if (d.Count == 0) { Debug.Log("Duplicate Cleaner: no duplicates found."); return; }
        if (!EditorUtility.DisplayDialog("Delete duplicates",
            $"Delete {d.Count} duplicate objects? (Ctrl+Z can undo.)", "Delete", "Cancel")) return;

        int count = 0;
        foreach (GameObject go in d)
        {
            if (!go) continue;   // already gone with its parent
            Undo.DestroyObjectImmediate(go);
            count++;
        }
        Debug.Log($"Duplicate Cleaner: deleted {count} duplicates. Save your scenes.");
    }
}
#endif