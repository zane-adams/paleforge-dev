using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Tools > PS1 menu: switch the open scene's materials to the PS1/Lit shader (and back),
// and make their textures point filtered.
public static class PS1Tools
{
    const string PS1ShaderName = "PS1/Lit";
    const string UrpLitName = "Universal Render Pipeline/Lit";
    const string DefaultMaterialPath = "Assets/PS1/PS1 Default.mat";

    // ---------------------------------------------------------------- convert

    [MenuItem("Tools/PS1/Convert Scene Materials To PS1")]
    static void ConvertScene()
    {
        if (!Ready()) return;
        Shader ps1 = Shader.Find(PS1ShaderName);
        if (!ps1)
        {
            EditorUtility.DisplayDialog("PS1", "Couldn't find the PS1/Lit shader. Make sure PS1Lit.shader is in your project and shows no errors.", "OK");
            return;
        }

        int converted = 0, replacedDefaults = 0, skipped = 0;
        Material ps1Default = null;

        foreach (Renderer r in SceneRenderers())
        {
            Material[] mats = r.sharedMaterials;
            bool changedSlots = false;

            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (!m || m.shader == ps1 || !Convertible(m)) continue;

                string path = AssetDatabase.GetAssetPath(m);
                if (!path.StartsWith("Assets/"))
                {
                    // Unity's built-in default material can't be edited: give the object an editable PS1 one
                    if (!ps1Default) ps1Default = GetOrCreateDefault(ps1);
                    mats[i] = ps1Default;
                    changedSlots = true;
                    replacedDefaults++;
                    continue;
                }

                if (m.renderQueue >= 2500) { skipped++; continue; } // transparent: leave alone

                Switch(m, ps1);
                converted++;
            }

            if (changedSlots)
            {
                Undo.RecordObject(r, "Assign PS1 material");
                r.sharedMaterials = mats;
                EditorSceneManager.MarkSceneDirty(r.gameObject.scene);
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"PS1: converted {converted} materials, gave {replacedDefaults} default-material slots the PS1 Default material, skipped {skipped} transparent materials.");
    }

    [MenuItem("Tools/PS1/Revert Scene Materials To URP Lit")]
    static void RevertScene()
    {
        if (!Ready()) return;
        Shader lit = Shader.Find(UrpLitName);
        if (!lit) return;

        int reverted = 0;
        foreach (Material m in SceneMaterials())
        {
            if (m.shader.name != PS1ShaderName) continue;
            if (!AssetDatabase.GetAssetPath(m).StartsWith("Assets/")) continue;
            Switch(m, lit);
            reverted++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"PS1: reverted {reverted} materials to URP Lit.");
    }

    // ---------------------------------------------------------------- textures

    [MenuItem("Tools/PS1/Point Filter Scene Textures")]
    static void PointFilter() => ProcessTextures(0);

    [MenuItem("Tools/PS1/Point Filter + Shrink Scene Textures (256px)")]
    static void PointFilterSmall() => ProcessTextures(256);

    static void ProcessTextures(int maxSize)
    {
        if (!Ready()) return;

        HashSet<string> paths = new HashSet<string>();
        foreach (Material m in SceneMaterials())
            foreach (string prop in m.GetTexturePropertyNames())
            {
                Texture t = m.GetTexture(prop);
                string path = t ? AssetDatabase.GetAssetPath(t) : null;
                if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/")) paths.Add(path);
            }

        int changed = 0;
        foreach (string path in paths)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            bool dirty = false;
            if (ti.filterMode != FilterMode.Point) { ti.filterMode = FilterMode.Point; dirty = true; }
            if (maxSize > 0 && ti.maxTextureSize > maxSize) { ti.maxTextureSize = maxSize; dirty = true; }
            if (dirty) { ti.SaveAndReimport(); changed++; }
        }
        Debug.Log($"PS1: updated {changed} textures (of {paths.Count} used in the scene).");
    }

    // ---------------------------------------------------------------- helpers

    static bool Ready()
    {
        if (!EditorApplication.isPlaying) return true;
        EditorUtility.DisplayDialog("PS1", "Stop Play mode first.", "OK");
        return false;
    }

    static bool Convertible(Material m)
    {
        string s = m.shader.name;
        if (s.Contains("Particles") || s.Contains("Terrain") || s.Contains("2D") || s.Contains("Sprite")) return false;
        return s.StartsWith("Universal Render Pipeline/") || s == "Standard";
    }

    // Change shader, carrying over the texture, tiling, colour and alpha clipping.
    static void Switch(Material m, Shader shader)
    {
        string texProp = m.HasProperty("_BaseMap") ? "_BaseMap" : m.HasProperty("_MainTex") ? "_MainTex" : null;
        Texture tex = texProp != null ? m.GetTexture(texProp) : null;
        Vector2 scale = texProp != null ? m.GetTextureScale(texProp) : Vector2.one;
        Vector2 offset = texProp != null ? m.GetTextureOffset(texProp) : Vector2.zero;
        Color color = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
        bool clip = m.IsKeywordEnabled("_ALPHATEST_ON") || (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f);
        float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;

        Undo.RecordObject(m, "Switch shader");
        m.shader = shader;

        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", scale);
        m.SetTextureOffset("_BaseMap", offset);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Cutoff", cutoff);
        m.SetFloat("_AlphaClip", clip ? 1f : 0f);
        if (clip) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
        EditorUtility.SetDirty(m);
    }

    static Material GetOrCreateDefault(Shader ps1)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(DefaultMaterialPath);
        if (existing) return existing;

        if (!AssetDatabase.IsValidFolder("Assets/PS1")) AssetDatabase.CreateFolder("Assets", "PS1");
        Material m = new Material(ps1) { name = "PS1 Default" };
        m.SetColor("_BaseColor", new Color(0.75f, 0.75f, 0.75f));
        AssetDatabase.CreateAsset(m, DefaultMaterialPath);
        return m;
    }

    static IEnumerable<Renderer> SceneRenderers()
    {
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            foreach (GameObject rootObj in scene.GetRootGameObjects())
                foreach (Renderer r in rootObj.GetComponentsInChildren<Renderer>(true))
                    if (!(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer))
                        yield return r;
        }
    }

    static IEnumerable<Material> SceneMaterials()
    {
        HashSet<Material> seen = new HashSet<Material>();
        foreach (Renderer r in SceneRenderers())
            foreach (Material m in r.sharedMaterials)
                if (m && seen.Add(m)) yield return m;
    }
}
