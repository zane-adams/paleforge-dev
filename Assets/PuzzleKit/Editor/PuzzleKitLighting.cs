// PuzzleKit — PuzzleKitLighting.cs: Editor: lighting helpers and PuzzleKit > Improve Lighting In Open Scene.

using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static PuzzleKit.EditorTools.PuzzleKitDemoBuilder;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Lighting helpers + menu: PuzzleKit > Improve Lighting In Open Scene.
    /// Post-processing is added through reflection so this compiles with or without URP installed.
    /// </summary>
    public static class PuzzleKitLighting
    {
        const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        [MenuItem("PuzzleKit/Improve Lighting In Open Scene")]
        static void ImproveOpenScene()
        {
            Init();
            Atmosphere(new Color(0.08f, 0.07f, 0.065f), 0.07f);
            var cam = Camera.main ? Camera.main : UnityEngine.Object.FindAnyObjectByType<Camera>();
            bool hasVolume = FindType("UnityEngine.Rendering.Volume") is Type vt && UnityEngine.Object.FindAnyObjectByType(vt) != null;
            if (cam && !hasVolume) AddPostProcessing(cam);
            // the game has its own flashlight (Flash Light pickup); only give PuzzleKit's to non-game cameras
            if (cam && !cam.GetComponentInParent<global::PlayerInteract>() && !cam.GetComponent<PlayerFlashlight>())
                Undo.AddComponent<PlayerFlashlight>(cam.gameObject);
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type != LightType.Directional && l.shadows == LightShadows.None) { Undo.RecordObject(l, "Shadows"); l.shadows = LightShadows.Soft; }
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Debug.Log("PuzzleKit: added trilight ambient, fog, post-processing (if URP) and a flashlight (F) to the camera. Point/spot lights now cast soft shadows.");
        }

        // ------------------------------------------------------------------ ambient + fog

        internal static void Atmosphere(Color sky, float fogDensity)
        {
            if (PuzzleKitGame.IntoOpenScene) return;   // leave the host scene's lighting alone
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = sky * 0.6f;
            RenderSettings.ambientGroundColor = sky * 0.25f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.018f, 0.015f, 0.012f);
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.reflectionIntensity = 0.2f;
        }

        // ------------------------------------------------------------------ lights

        internal static Light Point(string name, Vector3 pos, Color c, float intensity, float range, bool shadows, Transform parent = null)
        {
            var l = new GameObject(name).AddComponent<Light>();
            if (parent) l.transform.SetParent(parent, true);
            l.transform.position = pos;
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.85f;
            return l;
        }

        internal static Light Spot(string name, Vector3 pos, Vector3 target, Color c, float intensity, float range, float angle, bool shadows, Transform parent = null)
        {
            var l = new GameObject(name).AddComponent<Light>();
            if (parent) l.transform.SetParent(parent, true);
            l.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos));
            l.type = LightType.Spot; l.color = c; l.intensity = intensity; l.range = range;
            l.spotAngle = angle; l.innerSpotAngle = angle * 0.45f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.9f;
            return l;
        }

        internal static LightFlicker Flicker(Light l, float amount, float dropouts, Renderer bulb = null, bool buzz = false)
        {
            var f = l.gameObject.AddComponent<LightFlicker>();
            f.amount = amount; f.dropoutsPerSecond = dropouts; f.bulb = bulb; f.bulbColor = l.color; f.buzzSound = buzz;
            return f;
        }

        // ------------------------------------------------------------------ post-processing (URP, via reflection)

        static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }

        static void Set(object o, string name, object v)
        {
            if (o == null) return;
            var t = o.GetType();
            var p = t.GetProperty(name, BF);
            if (p != null && p.CanWrite) { p.SetValue(o, v); return; }
            var f = t.GetField(name, BF);
            if (f != null) f.SetValue(o, v);
        }

        static void Param(object comp, string field, object value)
        {
            var f = comp.GetType().GetField(field, BF);
            var p = f?.GetValue(comp);
            if (p == null) return;
            var vp = p.GetType().GetProperty("value", BF);
            if (vp == null) return;
            var vt = vp.PropertyType;
            try
            {
                object v = vt.IsEnum ? Enum.Parse(vt, value.ToString()) : value is Color ? value : Convert.ChangeType(value, vt);
                vp.SetValue(p, v);
                Set(p, "overrideState", true);
            }
            catch (Exception e) { Debug.LogWarning($"PuzzleKit: couldn't set {field}: {e.Message}"); }
        }

        static void Effect(ScriptableObject profile, Type profileT, string typeName, params (string, object)[] values)
        {
            var t = FindType("UnityEngine.Rendering.Universal." + typeName);
            if (t == null) return;
            var has = profileT.GetMethod("Has", new[] { typeof(Type) });
            if (has != null && (bool)has.Invoke(profile, new object[] { t })) return;
            var add = profileT.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
            var comp = add?.Invoke(profile, new object[] { t, true }) as ScriptableObject;
            if (!comp) return;
            comp.name = typeName;
            comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(comp, profile);
            foreach (var (k, v) in values) Param(comp, k, v);
        }

        /// <summary>Adds a global volume (bloom, vignette, grain, grading) and turns on post-processing for the camera. URP only.</summary>
        internal static void AddPostProcessing(Camera cam)
        {
            if (PuzzleKitGame.IntoOpenScene || !cam) return;
            var volumeT = FindType("UnityEngine.Rendering.Volume");
            var profileT = FindType("UnityEngine.Rendering.VolumeProfile");
            var camDataT = FindType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
            if (volumeT == null || profileT == null || camDataT == null || GraphicsSettings.currentRenderPipeline == null)
            {
                Debug.Log("PuzzleKit: URP not found, skipping post-processing (lighting still applied).");
                return;
            }
            // the game's own look first (Asylum Zero's SampleScene profile), PuzzleKit's as a fallback
            var profile = AssetDatabase.LoadAssetAtPath(PuzzleKitGame.PostProfilePath, profileT) as ScriptableObject;
            string path = $"{root}/Generated/PuzzleKit_PostFX.asset";
            if (!profile) profile = AssetDatabase.LoadAssetAtPath(path, profileT) as ScriptableObject;
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance(profileT);
                AssetDatabase.CreateAsset(profile, path);
                Effect(profile, profileT, "Tonemapping", ("mode", "Neutral"));
                Effect(profile, profileT, "Bloom", ("intensity", 0.7f), ("threshold", 0.9f), ("scatter", 0.65f));
                Effect(profile, profileT, "Vignette", ("intensity", 0.42f), ("smoothness", 0.45f));
                Effect(profile, profileT, "FilmGrain", ("intensity", 0.35f), ("response", 0.8f));
                Effect(profile, profileT, "ColorAdjustments", ("postExposure", 0.35f), ("contrast", 16f), ("saturation", -20f),
                    ("colorFilter", new Color(1f, 0.95f, 0.86f)));
                Effect(profile, profileT, "ChromaticAberration", ("intensity", 0.12f));
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssets();
            }
            var go = new GameObject("PostProcessing");
            var vol = go.AddComponent(volumeT);
            Set(vol, "isGlobal", true);
            Set(vol, "sharedProfile", profile);
            var cd = cam.GetComponent(camDataT);
            if (!cd) cd = cam.gameObject.AddComponent(camDataT);
            Set(cd, "renderPostProcessing", true);
        }
    }
}
