// PuzzleKit — PuzzleKitDemoBuilder.cs: Editor menu: PuzzleKit > Build Demo Scene / Retexture Selected; also
//   shared helpers for the builders.

using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Menu: PuzzleKit > Build Demo Scene.
    /// Builds a playable escape room using every PuzzleKit puzzle, icon, texture and model:
    ///   Levers (in order)  -> reveal the keypad code
    ///   Keypad             -> opens the wall cabinet (idol inside)
    ///   Shelf (3 relics)   -> the safe key appears on the desk
    ///   Key on safe dial   -> safe opens, note inside
    /// Also: PuzzleKit > Retexture Selected > ... to put the new textures on your own scenes.
    /// </summary>
    public static class PuzzleKitDemoBuilder
    {
        internal static string root;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        // ------------------------------------------------------------------ menu

        [MenuItem("PuzzleKit/Build Demo Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Init();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();
            BuildRoom();
            var desk = BuildDesk(new Vector3(0, 0, 0.8f));
            var levers = BuildLevers();
            var cabinet = BuildCabinet();
            var keypad = BuildKeypad();
            var shelf = BuildShelf();
            var safe = BuildSafe();
            BuildPlayer(new Vector3(0, 0, -2.5f));

            // Items lying around
            var gem = MakeItem("item_gem", "gem", "Red Gem", desk.position + new Vector3(-0.35f, 0.78f, 0f));
            var canister = MakeItem("item_canister", "canister", "Rusty Canister", new Vector3(3.3f, 0.02f, 3.3f));
            var idol = MakeItem("item_idol", "idol", "Golden Idol", Vector3.zero);
            idol.transform.SetParent(cabinet.inside, false);
            idol.transform.localPosition = Vector3.zero;
            var key = MakeItem("key", "safe_key", "Safe Key", desk.position + new Vector3(0.3f, 0.79f, -0.05f));
            key.transform.rotation = Quaternion.Euler(90, 30, 0);  // lie flat
            key.gameObject.SetActive(false);

            // Chain the puzzles together with persistent (saved) events
            UnityEventTools.AddBoolPersistentListener(Ev(ref levers.puzzle.onSolved), levers.codeText.SetActive, true);
            UnityEventTools.AddPersistentListener(Ev(ref keypad.onSolved), cabinet.hinge.Open);
            UnityEventTools.AddBoolPersistentListener(Ev(ref shelf.onSolved), key.gameObject.SetActive, true);
            UnityEventTools.AddPersistentListener(Ev(ref safe.lockPuzzle.onSolved), safe.hinge.Open);

            Directory.CreateDirectory($"{root}/Scenes");
            string path = $"{root}/Scenes/PuzzleKit_Demo.unity";
            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.SaveAssets();
            Debug.Log($"PuzzleKit: demo scene saved to {path}. Press Play. Hint chain: levers > keypad > shelf > safe.");
        }

        [MenuItem("PuzzleKit/Retexture Selected/Wood Herringbone")] static void R1() => Retexture("wood_herringbone");
        [MenuItem("PuzzleKit/Retexture Selected/Floor Tile Dirty")] static void R2() => Retexture("floor_tile_dirty");
        [MenuItem("PuzzleKit/Retexture Selected/Concrete Wall")] static void R3() => Retexture("concrete_wall");
        [MenuItem("PuzzleKit/Retexture Selected/Wallpaper Faded")] static void R4() => Retexture("wallpaper_faded");
        [MenuItem("PuzzleKit/Retexture Selected/Wood Dark")] static void R5() => Retexture("wood_dark");
        [MenuItem("PuzzleKit/Retexture Selected/Metal Safe")] static void R6() => Retexture("metal_safe");
        [MenuItem("PuzzleKit/Retexture Selected/Metal Rust")] static void R7() => Retexture("metal_rust");

        /// <summary>Puts a PuzzleKit texture on every renderer in the selection, tiled about once per metre.</summary>
        static void Retexture(string tex)
        {
            Init();
            int n = 0;
            foreach (var go in Selection.gameObjects)
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    Vector3 s = r.bounds.size;
                    float a = Mathf.Max(s.x, s.z), b = s.y < 0.05f ? Mathf.Min(s.x, s.z) : s.y;
                    Undo.RecordObject(r, "Retexture");
                    var arr = r.sharedMaterials;
                    for (int i = 0; i < arr.Length; i++) arr[i] = Mat(tex, new Vector2(Tile(a), Tile(b)));
                    r.sharedMaterials = arr;
                    n++;
                }
            Debug.Log($"PuzzleKit: retextured {n} renderer(s) with {tex}.");
        }

        internal static float Tile(float metres) => Mathf.Max(1, Mathf.Round(metres));

        // ----------------------------------------------------------------- setup

        internal static void Init()
        {
            var guids = AssetDatabase.FindAssets("PuzzleKitDemoBuilder t:Script");
            root = Path.GetDirectoryName(Path.GetDirectoryName(AssetDatabase.GUIDToAssetPath(guids[0]))).Replace('\\', '/');
            mats.Clear();
            Directory.CreateDirectory($"{root}/Generated/Materials");
        }

        internal static Shader LitShader()
        {
            if (GraphicsSettings.currentRenderPipeline != null)
                return Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
            return Shader.Find("Standard");
        }

        internal static Material Mat(string tex, Vector2 tiling)
        {
            string key = $"{tex}_{tiling.x}x{tiling.y}";
            if (mats.TryGetValue(key, out var m)) return m;
            string path = $"{root}/Generated/Materials/{key}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(LitShader());
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{root}/Textures/{tex}.png");
                m.mainTexture = t;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
                m.mainTextureScale = tiling;
                if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", tiling);
                Matte(m);
                AssetDatabase.CreateAsset(m, path);
            }
            return mats[key] = m;
        }

        internal static Material Col(string name, Color c, bool emissive = false)
        {
            string key = "col_" + name;
            if (mats.TryGetValue(key, out var m)) return m;
            string path = $"{root}/Generated/Materials/{key}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(LitShader()) { color = c };
                Matte(m);
                if (emissive) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c); }
                AssetDatabase.CreateAsset(m, path);
            }
            return mats[key] = m;
        }

        internal static void Matte(Material m)
        {
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
        }

        internal static UnityEvent Ev(ref UnityEvent e) => e ??= new UnityEvent();

        // --------------------------------------------------------------- helpers

        internal static GameObject Cube(string name, Transform parent, Vector3 localPos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>Creates an empty mounted on a wall. Its local -Z faces into the room (the models' front).</summary>
        internal static Transform Mount(string name, Vector3 pos, Vector3 intoRoom)
        {
            var t = new GameObject(name).transform;
            t.position = pos;
            t.rotation = Quaternion.LookRotation(-intoRoom);
            return t;
        }

        internal static GameObject Model(string file, Transform parent = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{root}/Models/{file}.obj");
            if (!asset) { Debug.LogError($"PuzzleKit: missing model {file}.obj"); return new GameObject(file); }
            var go = Object.Instantiate(asset);
            go.name = file;
            if (parent) go.transform.SetParent(parent, false);
            return go;
        }

        /// <summary>Finds a child by name, preferring the one that actually has the mesh.</summary>
        internal static Transform Find(Transform t, string name)
        {
            Transform any = null;
            foreach (var c in t.GetComponentsInChildren<Transform>(true))
            {
                if (c.name != name) continue;
                if (c.GetComponent<Renderer>()) return c;
                if (!any) any = c;
            }
            return any;
        }

        internal static void Paint(GameObject go, string child, Material m)
        {
            var t = Find(go.transform, child);
            if (t && t.TryGetComponent<Renderer>(out var r)) r.sharedMaterial = m;
        }

        internal static Bounds LocalBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = new Bounds(go.transform.InverseTransformPoint(rs.Length > 0 ? rs[0].bounds.center : go.transform.position), Vector3.zero);
            foreach (var r in rs)
            {
                var wb = r.bounds;
                b.Encapsulate(go.transform.InverseTransformPoint(wb.min));
                b.Encapsulate(go.transform.InverseTransformPoint(wb.max));
            }
            return b;
        }

        internal static BoxCollider FitBox(GameObject go, float minSize = 0f)
        {
            var b = LocalBounds(go);
            var c = go.AddComponent<BoxCollider>();
            c.center = b.center;
            c.size = Vector3.Max(b.size, Vector3.one * minSize);
            return c;
        }

        internal static TextMeshPro Text(Transform parent, Vector3 localPos, string text, float size, Color color)
        {
            var go = new GameObject("Text_" + text.Replace(' ', '_'));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            t.text = text; t.fontSize = size; t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(2f, 0.5f);
            return t;
        }

        // --------------------------------------------------------------- the room

        static void BuildLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.14f, 0.12f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.03f, 0.025f, 0.02f);
            RenderSettings.fogDensity = 0.11f;

            AddLight(new Vector3(0, 2.6f, 0.5f), new Color(1f, 0.82f, 0.6f), 1.6f, 9f);
            AddLight(new Vector3(2.6f, 1.2f, -2.6f), new Color(0.9f, 0.85f, 0.75f), 0.8f, 3f);  // safe corner
            AddLight(new Vector3(-3f, 1.6f, 1.5f), new Color(0.7f, 0.8f, 1f), 0.6f, 3f);       // keypad wall
        }

        internal static void AddLight(Vector3 pos, Color c, float intensity, float range)
        {
            var go = new GameObject("Light");
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
        }

        static void BuildRoom()
        {
            var room = new GameObject("Room").transform;
            const float S = 8f, H = 3f, T = 0.2f;
            Cube("Floor", room, new Vector3(0, -T / 2, 0), new Vector3(S, T, S), Mat("floor_tile_dirty", new Vector2(8, 8)));
            Cube("Ceiling", room, new Vector3(0, H + T / 2, 0), new Vector3(S, T, S), Mat("concrete_wall", new Vector2(4, 4)));
            // Lower half wood panelling, upper half wallpaper — same split on every wall
            var wood = Mat("wood_herringbone", new Vector2(8, 1));
            var paper = Mat("wallpaper_faded", new Vector2(8, 2));
            foreach (var (pos, size) in new[] {
                (new Vector3(0, 0, S / 2 + T / 2), new Vector3(S, 1, T)),  (new Vector3(0, 0, -S / 2 - T / 2), new Vector3(S, 1, T)),
                (new Vector3(S / 2 + T / 2, 0, 0), new Vector3(T, 1, S)),  (new Vector3(-S / 2 - T / 2, 0, 0), new Vector3(T, 1, S)) })
            {
                Cube("Wall_Low", room, pos + Vector3.up * 0.6f, Vector3.Scale(size, new Vector3(1, 1.2f, 1)), wood);
                Cube("Wall_High", room, pos + Vector3.up * 2.1f, Vector3.Scale(size, new Vector3(1, 1.8f, 1)), paper);
            }
        }

        static Transform BuildDesk(Vector3 pos)
        {
            var desk = new GameObject("Desk").transform;
            desk.position = pos;
            var m = Mat("wood_dark", new Vector2(1, 1));
            Cube("Top", desk, new Vector3(0, 0.74f, 0), new Vector3(1.3f, 0.05f, 0.65f), m);
            foreach (var x in new[] { -0.6f, 0.6f })
                foreach (var z in new[] { -0.27f, 0.27f })
                    Cube("Leg", desk, new Vector3(x, 0.36f, z), new Vector3(0.06f, 0.72f, 0.06f), m);
            // A note on the desk pointing at the first puzzle
            var note = Cube("Note", desk, new Vector3(0f, 0.768f, 0.15f), new Vector3(0.15f, 0.005f, 0.2f), Col("paper", new Color(0.8f, 0.76f, 0.62f)));
            var it = note.AddComponent<Interactable>();
            it.icon = IconType.Inspect;
            it.prompt = "\"The levers remember the order...\"";
            return desk;
        }

        // ---------------------------------------------------------------- puzzles

        struct LeverRig { public LeverSequencePuzzle puzzle; public GameObject codeText; }

        static LeverRig BuildLevers()
        {
            var mount = Mount("Puzzle_Levers", new Vector3(3.99f, 1.25f, 0.5f), Vector3.left);
            var puzzle = mount.gameObject.AddComponent<LeverSequencePuzzle>();
            puzzle.puzzleName = "Lever Sequence";
            puzzle.correctOrder = new[] { 2, 0, 1 };
            string[] scratch = { "II", "III", "I" };   // order hint above each lever
            var list = new List<PuzzleLever>();
            for (int i = 0; i < 3; i++)
            {
                var go = Model("lever", mount);
                go.name = "Lever_" + i;
                go.transform.localPosition = new Vector3((i - 1) * 0.45f, 0, 0);
                Paint(go, "LeverBase", Mat("metal_rust", Vector2.one));
                Paint(go, "LeverHandle", Col("dark", new Color(0.12f, 0.12f, 0.12f)));
                FitBox(go, 0.1f);
                var lever = go.AddComponent<PuzzleLever>();
                lever.handle = Find(go.transform, "LeverHandle");
                list.Add(lever);
                Text(go.transform, new Vector3(0, 0.25f, -0.01f), scratch[i], 1.2f, new Color(0.8f, 0.75f, 0.65f));
            }
            puzzle.levers = list.ToArray();

            var code = Text(mount, new Vector3(0, 0.75f, -0.01f), "0451", 3f, new Color(0.7f, 0.05f, 0.03f));
            code.gameObject.SetActive(false);
            return new LeverRig { puzzle = puzzle, codeText = code.gameObject };
        }

        struct CabinetRig { public HingeOpener hinge; public Transform inside; }

        static CabinetRig BuildCabinet()
        {
            var mount = Mount("Cabinet", new Vector3(-3.78f, 0f, 2.3f), Vector3.right);
            var m = Mat("wood_dark", Vector2.one);
            const float W = 0.6f, H = 0.9f, D = 0.42f, t = 0.03f;
            Cube("Back", mount, new Vector3(0, H / 2, D / 2), new Vector3(W, H, t), m);
            Cube("Left", mount, new Vector3(-W / 2, H / 2, 0), new Vector3(t, H, D), m);
            Cube("Right", mount, new Vector3(W / 2, H / 2, 0), new Vector3(t, H, D), m);
            Cube("Top", mount, new Vector3(0, H, 0), new Vector3(W, t, D), m);
            Cube("Bottom", mount, new Vector3(0, t / 2, 0), new Vector3(W, t, D), m);
            Cube("Shelf", mount, new Vector3(0, H * 0.45f, 0), new Vector3(W, t, D), m);

            var pivot = new GameObject("DoorPivot").transform;
            pivot.SetParent(mount, false);
            pivot.localPosition = new Vector3(W / 2, H / 2, -D / 2 - t / 2);
            Cube("Door", pivot, new Vector3(-W / 2, 0, 0), new Vector3(W, H, t), m);
            Cube("Knob", pivot, new Vector3(-W + 0.06f, 0.05f, -0.03f), new Vector3(0.03f, 0.06f, 0.03f), Col("brass", new Color(0.75f, 0.6f, 0.3f)));
            var hinge = pivot.gameObject.AddComponent<HingeOpener>();
            hinge.openRotation = new Vector3(0, -105, 0);
            hinge.openOnInteract = false;

            var inside = new GameObject("Inside").transform;
            inside.SetParent(mount, false);
            inside.localPosition = new Vector3(0, H * 0.45f + t / 2 + 0.002f, 0.02f);
            return new CabinetRig { hinge = hinge, inside = inside };
        }

        static KeypadPuzzle BuildKeypad()
        {
            var mount = Mount("Puzzle_Keypad", new Vector3(-3.99f, 1.35f, 1.4f), Vector3.right);
            var go = Model("keypad", mount);
            Paint(go, "KeypadHousing", Col("dark", new Color(0.12f, 0.12f, 0.12f)));
            Paint(go, "KeypadFace", Mat("keypad_face", Vector2.one));
            Paint(go, "KeypadScreen", Col("screen", new Color(0.05f, 0.18f, 0.08f)));
            var lightT = Find(go.transform, "KeypadLight");
            if (lightT) lightT.GetComponent<Renderer>().sharedMaterial = Col("led", new Color(0.6f, 0.05f, 0.03f), true);

            var pad = go.AddComponent<KeypadPuzzle>();
            pad.puzzleName = "Keypad";
            pad.code = "0451";
            pad.statusLight = lightT ? lightT.GetComponent<Renderer>() : null;
            pad.display = Text(go.transform, new Vector3(0, 0.075f, -0.0045f), "----", 0.3f, new Color(0.4f, 1f, 0.5f));
            pad.display.rectTransform.sizeDelta = new Vector2(0.1f, 0.03f);

            // Button hit-boxes laid over the painted keys of keypad_face.png
            string[,] keys = { { "1", "2", "3" }, { "4", "5", "6" }, { "7", "8", "9" }, { "C", "0", "E" } };
            float[] colU = { 34 / 128f, 64 / 128f, 94 / 128f };
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 3; c++)
                {
                    float v = 1f - (25 + r * 28) / 128f;
                    var b = new GameObject("Key_" + keys[r, c]);
                    b.transform.SetParent(go.transform, false);
                    b.transform.localPosition = new Vector3(-0.06f + colU[c] * 0.12f, -0.10f + v * 0.15f, -0.006f);
                    var box = b.AddComponent<BoxCollider>();
                    box.size = new Vector3(0.024f, 0.022f, 0.006f);
                    var kb = b.AddComponent<KeypadButton>();
                    kb.key = keys[r, c][0];
                    kb.keypad = pad;
                    var label = Text(b.transform, new Vector3(0, 0, -0.0035f), keys[r, c], 0.14f, new Color(0.1f, 0.1f, 0.1f));
                    label.rectTransform.sizeDelta = new Vector2(0.024f, 0.022f);
                }
            return pad;
        }

        static ItemSlotPuzzle BuildShelf()
        {
            var mount = Mount("Puzzle_Shelf", new Vector3(0, 1.0f, 3.85f), Vector3.back);
            var m = Mat("wood_dark", Vector2.one);
            Cube("Board", mount, new Vector3(0, 0, 0), new Vector3(1.4f, 0.05f, 0.3f), m);
            Cube("BracketL", mount, new Vector3(-0.55f, -0.1f, 0.05f), new Vector3(0.04f, 0.2f, 0.2f), m);
            Cube("BracketR", mount, new Vector3(0.55f, -0.1f, 0.05f), new Vector3(0.04f, 0.2f, 0.2f), m);

            var puzzle = mount.gameObject.AddComponent<ItemSlotPuzzle>();
            puzzle.puzzleName = "Relic Shelf";
            string[] order = { "gem", "idol", "canister" };
            var slots = new List<ItemSlot>();
            for (int i = 0; i < 3; i++)
            {
                var ped = Model("pedestal", mount);
                ped.name = "Slot_" + order[i];
                ped.transform.localPosition = new Vector3((i - 1) * 0.45f, 0.025f, 0);
                Paint(ped, "Pedestal", Mat("wood_dark", Vector2.one));
                Paint(ped, "SlotMark", Col("brass", new Color(0.75f, 0.6f, 0.3f)));
                var trig = ped.AddComponent<BoxCollider>();
                trig.isTrigger = true;
                trig.center = new Vector3(0, 0.09f, 0);
                trig.size = new Vector3(0.16f, 0.18f, 0.16f);
                var snap = new GameObject("Snap").transform;
                snap.SetParent(ped.transform, false);
                snap.localPosition = new Vector3(0, 0.052f, 0);
                var slot = ped.AddComponent<ItemSlot>();
                slot.correctItemId = order[i];
                slot.snapPoint = snap;
                slot.prompt = "Empty pedestal";
                slots.Add(slot);
            }
            puzzle.slots = slots.ToArray();
            // Hint painted on the wall above
            Text(mount, new Vector3(0, 0.55f, 0.14f), "RED   ·   GOLD   ·   RUST", 1.4f, new Color(0.75f, 0.7f, 0.6f));
            return puzzle;
        }

        struct SafeRig { public HingeOpener hinge; public KeyLock lockPuzzle; }

        static SafeRig BuildSafe()
        {
            var go = Model("safe");
            Paint(go, "SafeBody", Mat("metal_safe", Vector2.one));
            Paint(go, "SafeDoor", Mat("metal_safe", Vector2.one));
            Paint(go, "SafeDial", Col("brass", new Color(0.75f, 0.6f, 0.3f)));
            Paint(go, "SafeHandle", Col("dark", new Color(0.12f, 0.12f, 0.12f)));

            // Hinge: an empty on the door's hinge edge; door, dial and handle swing with it.
            var door = Find(go.transform, "SafeDoor");
            var dial = Find(go.transform, "SafeDial");
            var handle = Find(go.transform, "SafeHandle");
            var db = door.GetComponent<Renderer>().bounds;  // model sits at origin here, so world == local
            var pivot = new GameObject("DoorPivot").transform;
            pivot.SetParent(go.transform, false);
            // Hinge goes on the side opposite the dial (OBJ import can mirror X, so check rather than assume).
            bool hingeAtMax = !dial || dial.GetComponent<Renderer>().bounds.center.x < db.center.x;
            pivot.localPosition = new Vector3(hingeAtMax ? db.max.x : db.min.x, db.center.y, db.center.z);
            door.SetParent(pivot, true);
            if (dial) dial.SetParent(pivot, true);
            if (handle) handle.SetParent(pivot, true);
            door.gameObject.AddComponent<BoxCollider>();
            var hinge = pivot.gameObject.AddComponent<HingeOpener>();
            hinge.openRotation = new Vector3(0, hingeAtMax ? -110 : 110, 0);  // swing outward
            hinge.openOnInteract = false;

            // Body: collider only on the back so the inside stays reachable
            var body = Find(go.transform, "SafeBody").gameObject;
            var bc = body.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 0.3f, 0.44f); bc.size = new Vector3(0.56f, 0.6f, 0.12f);

            // Lock on the dial (covers dial + handle)
            var lockGO = dial ? dial.gameObject : door.gameObject;
            var lc = lockGO.AddComponent<BoxCollider>();
            lc.size = Vector3.Max(lc.size * 1.6f, new Vector3(0.12f, 0.24f, 0.05f));
            lc.center = new Vector3(lc.center.x, lc.center.y - 0.06f, lc.center.z);
            var kl = lockGO.AddComponent<KeyLock>();
            kl.puzzleName = "Safe";
            kl.requiredItemId = "safe_key";
            kl.lockedPrompt = "Locked — needs a key";

            // Reward inside
            var note = Cube("EndNote", go.transform, new Vector3(0, 0.03f, 0.25f), new Vector3(0.18f, 0.01f, 0.13f), Col("paper", new Color(0.8f, 0.76f, 0.62f)));
            var it = note.AddComponent<Interactable>();
            it.icon = IconType.Inspect;
            it.prompt = "\"You got out.\"  — Demo complete";

            go.transform.position = new Vector3(2.6f, 0.04f, -3.45f);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back); // front faces into the room
            return new SafeRig { hinge = hinge, lockPuzzle = kl };
        }

        static PuzzleItem MakeItem(string model, string id, string display, Vector3 pos)
        {
            var go = Model(model);
            go.name = "Item_" + display.Replace(' ', '_');
            var c = Col(model == "item_gem" ? "gem" : model == "item_canister" ? "rust_item" : "brass",
                model == "item_gem" ? new Color(0.65f, 0.06f, 0.05f) : model == "item_canister" ? new Color(0.45f, 0.22f, 0.1f) : new Color(0.75f, 0.6f, 0.3f));
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = c;
            if (model == "item_canister") Paint(go, "Canister", Mat("metal_rust", Vector2.one));
            FitBox(go, 0.06f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var item = go.AddComponent<PuzzleItem>();
            item.itemId = id;
            item.displayName = display;
            go.transform.position = pos;
            return item;
        }

        static void BuildPlayer(Vector3 pos)
        {
            PuzzleKitGame.Player(pos, 0f, (p, yaw) => BuildKitPlayer(p));
        }

        static void BuildKitPlayer(Vector3 pos)
        {
            var player = new GameObject("Player");
            player.transform.position = pos + Vector3.up * 0.9f;
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.7f; cc.radius = 0.25f; cc.center = Vector3.zero;

            var camGO = new GameObject("Main Camera");
            camGO.tag = "MainCamera";
            camGO.transform.SetParent(player.transform, false);
            camGO.transform.localPosition = new Vector3(0, 0.7f, 0);
            var cam = camGO.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f; cam.fieldOfView = 70f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            camGO.AddComponent<AudioListener>();
            camGO.AddComponent<PlayerInteractor>();
            camGO.AddComponent<PlayerFlashlight>();

            player.AddComponent<PuzzleKitDemoPlayer>().cameraPivot = camGO.transform;
            PuzzleKitLighting.AddPostProcessing(cam);
        }
    }
}
