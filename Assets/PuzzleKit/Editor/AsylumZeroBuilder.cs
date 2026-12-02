// PuzzleKit — AsylumZeroBuilder.cs: Editor menu: PuzzleKit > Build Asylum Zero Puzzle Wing (every PDF puzzle in
//   order).

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using static PuzzleKit.EditorTools.PuzzleKitDemoBuilder;
using static PuzzleKit.EditorTools.PuzzleTestRoomBuilder;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Menu: PuzzleKit > Build Asylum Zero Puzzle Wing.
    /// Every puzzle from the Asylum Zero demo route, in order, along one long hall (enemies and the boss
    /// are left out; their spots are marked with notes). See the README for the walkthrough.
    /// </summary>
    public static class AsylumZeroBuilder
    {
        const float T = 0.2f, HALL = 1.5f, DEPTH = 5f, RW = 6f, SPLIT = 1.1f;
        static readonly Color Warm = new Color(1f, 0.78f, 0.52f), Cool = new Color(0.78f, 0.9f, 1f), Red = new Color(0.95f, 0.12f, 0.06f),
            Brass = new Color(0.75f, 0.6f, 0.3f), Dark = new Color(0.12f, 0.12f, 0.12f), Scratch = new Color(0.82f, 0.76f, 0.62f),
            Orange = new Color(0.75f, 0.38f, 0.1f), Steel = new Color(0.55f, 0.57f, 0.6f);
        static readonly List<Light> mainLights = new List<Light>();
        static readonly List<Renderer> mainGlows = new List<Renderer>();

        // ====================================================================== build

        [MenuItem("PuzzleKit/Build Asylum Zero Puzzle Wing")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Init();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildContent();
            Directory.CreateDirectory($"{root}/Scenes");
            string p = $"{root}/Scenes/AsylumZero_PuzzleWing.unity";
            EditorSceneManager.SaveScene(scene, p);
            AssetDatabase.SaveAssets();
            Debug.Log($"PuzzleKit: Asylum Zero puzzle wing saved to {p}. You start in your cell: use the intercom.");
        }

        /// <summary>
        /// Adds the whole wing to the scene you have open (your copy of SampleScene), 400 m east of the origin,
        /// using the scene's existing player, lighting and post-processing. Nothing else in the scene is changed.
        /// </summary>
        [MenuItem("PuzzleKit/Add Asylum Zero Puzzle Wing To Open Scene")]
        static void AddToOpenScene()
        {
            Init();
            PuzzleKitGame.BuildIntoOpenScene("PuzzleKit_AsylumWing", new Vector3(400f, 0, 0), BuildContent);
            Debug.Log("PuzzleKit: Asylum Zero puzzle wing added 400 m east of the origin. Use PuzzleKit > Move Player To Puzzle Wing to start there.");
        }

        static void BuildContent()
        {
            mainLights.Clear(); mainGlows.Clear();
            Directory.CreateDirectory($"{root}/Generated/Meshes");
            PuzzleKitLighting.Atmosphere(new Color(0.05f, 0.045f, 0.04f), 0.075f);

            Hall();

            // ---- start area (steps 1-6)
            var cell = Room(0, true, "YOUR CELL", "concrete_wall", "padded_wall", "floor_tile_dirty");
            var guard = Room(0, false, "GUARD STATION", "floor_tile_dirty", "wallpaper_faded", "floor_tile_dirty");
            var lockers = Room(1, true, "LOCKERS (SAVE)", "floor_tile_dirty", "concrete_wall", "floor_tile_dirty");
            var nurse = Room(1, false, "NURSE'S OFFICE", "floor_tile_dirty", "wallpaper_faded", "wood_planks");
            var laundry = Room(2, true, "LAUNDRY", "floor_tile_dirty", "concrete_wall", "floor_tile_dirty");
            var shock = Room(2, false, "SHOCK THERAPY", "floor_tile_dirty", "padded_wall", "floor_tile_dirty");
            var treatment = Room(3, true, "TREATMENT ROOM", "lab_tile", "concrete_wall", "floor_tile_dirty");
            var pipes = Room(3, false, "PIPE CORRIDOR", "brick_dark", "brick_dark", "concrete_wall");
            // ---- past the growth (steps 8-10)
            var morgue = Room(4, true, "MORGUE", "steel_brushed", "lab_tile", "lab_tile");
            var storage = Room(4, false, "SPECIMEN STORAGE", "lab_tile", "steel_brushed", "lab_tile");
            // ---- the lab (steps 11-15)
            var gen = Room(5, true, "GENERATOR", "lab_tile", "metal_painted_green", "lab_tile");
            var path = Room(5, false, "PATHOLOGY", "lab_tile", "lab_tile", "lab_tile");
            var office = Room(6, true, "HEAD RESEARCHER", "wood_dark", "wallpaper_faded", "wood_planks");
            var obs = Room(6, false, "OBSERVATION", "lab_tile", "steel_brushed", "lab_tile");
            // ---- north wing (steps 16-20)
            var seclusion = Room(7, true, "SECLUSION ROOM", "padded_wall", "padded_wall", "padded_wall");
            var dayroom = Room(7, false, "DAYROOM", "floor_tile_dirty", "wallpaper_faded", "wood_planks", h: 6f, buildEast: true);
            var electrical = Room(8, true, "ELECTRICAL ROOM", "concrete_wall", "metal_painted_green", "concrete_wall", buildEast: true);
            var station = Room(8, false, "NURSES' STATION", "floor_tile_dirty", "wallpaper_faded", "floor_tile_dirty", buildWest: false, buildEast: true);

            foreach (var r in new[] { cell, guard, lockers, nurse, laundry, shock, treatment, pipes, morgue, electrical, station, seclusion, dayroom })
                RoomLight(r, Warm, r == dayroom ? 2.4f : 1.5f, Random.Range(0.04f, 0.22f), true);
            foreach (var r in new[] { storage, gen, path, office, obs })
                RoomLight(r, r == storage ? new Color(0.6f, 0.8f, 1f) : Cool, 1.6f, 0.05f, false);

            // ---- puzzles, in demo order
            var cellDoor = Step1_Cell(cell);
            Step2_Guard(guard);
            Step3_StaffDoors(lockers, laundry);
            Step4_Locker(lockers);
            Step5_Ingredients(laundry, nurse);
            var solvent = Step7_Mixing(treatment);
            Step8_Growth(new Vector3(24f, 0, 0));
            Step9_Morgue(morgue, shock);
            Step10_Steam(pipes);
            var labIn = Step11_LabDoors(out var labExit);
            var panelDoors = Step12_PowerPanel(gen, storage, path, obs);
            Step13_Pathology(path);
            Step14_Jars(office, storage);
            var alarm = Step15_Containment(obs, labExit);
            var keyboard = Step16_CallButtons(seclusion, dayroom, station, out var callPuzzle);
            Step17_Seclusion(seclusion);
            Step18_Balcony(dayroom);
            var breaker = Step19_Breaker(station);
            var gates = Step20to22_Electrical(electrical, breaker, cellDoor);

            var start = new GameObject(PuzzleKitGame.WingStartName).transform;
            start.SetPositionAndRotation(new Vector3(3f, 0f, 4.6f), Quaternion.Euler(0, 180f, 0));
            if (!PuzzleKitGame.IntoOpenScene) Player(new Vector3(3f, 0f, 4.6f), 180f);
        }

        // ====================================================================== geometry

        class R
        {
            public Transform t;
            public float x0, x1, near, far, h;
            public bool north;
            public float Xc => (x0 + x1) / 2f;
            public float S => north ? 1f : -1f;
            public float D => Mathf.Abs(far - near);
            /// <summary>u = metres from the west wall, v = metres from the hall wall into the room.</summary>
            public Vector3 P(float u, float y, float v) => new Vector3(x0 + u, y, near + S * v);
            public Vector3 Into => north ? Vector3.forward : Vector3.back;
            /// <summary>Rotation for something on the far wall facing back into the room (front = local -Z).</summary>
            public Quaternion FarFacing => Quaternion.LookRotation(Into);
        }

        static void Span(Transform parent, bool alongX, float fixedC, float a0, float a1, float y0, float y1, string low, string high)
        {
            if (a1 - a0 < 0.01f || y1 - y0 < 0.01f) return;
            float len = a1 - a0, mid = (a0 + a1) / 2;
            Vector3 C(float y) => alongX ? new Vector3(mid, y, fixedC) : new Vector3(fixedC, y, mid);
            Vector3 Sz(float hgt, float d) => alongX ? new Vector3(len, hgt, d) : new Vector3(d, hgt, len);
            if (y0 < SPLIT) { float yb = Mathf.Min(y1, SPLIT); Piece(parent, C((y0 + yb) / 2), Sz(yb - y0, T), low); }
            if (y1 > SPLIT) { float ya = Mathf.Max(y0, SPLIT); Piece(parent, C((ya + y1) / 2), Sz(y1 - ya, T), high); }
            if (y0 < SPLIT && y1 > SPLIT && low != high) NoColCube("Trim", parent, C(SPLIT), Sz(0.05f, T + 0.04f), Mat("wood_dark", Vector2.one));
        }

        static R Room(int k, bool north, string name, string low, string high, string floor, float h = 3f, bool buildWest = true, bool buildEast = false, float doorU = 3f)
        {
            var r = new R { x0 = k * RW, x1 = k * RW + RW, north = north, h = h };
            float s = north ? 1 : -1, zh = s * HALL, zf = s * (HALL + DEPTH);
            r.near = zh + s * T; r.far = zf;
            r.t = new GameObject("Room_" + name).transform;
            float midZ = (zh + zf) / 2, dx = r.x0 + doorU;
            Piece(r.t, new Vector3(r.Xc, -T / 2, midZ), new Vector3(RW, T, DEPTH), floor);
            Piece(r.t, new Vector3(r.Xc, h + T / 2, midZ), new Vector3(RW, T, DEPTH), "ceiling_tiles");
            Span(r.t, true, zf + s * T / 2, r.x0 - T / 2, r.x1 + T / 2, 0, h, low, high);
            float za = Mathf.Min(r.near, zf), zb = Mathf.Max(r.near, zf);
            if (buildWest) Span(r.t, false, r.x0, za, zb, 0, h, low, high);
            if (buildEast) Span(r.t, false, r.x1, za, zb, 0, h, low, high);
            float zw = zh + s * T / 2;
            Span(r.t, true, zw, r.x0, dx - 0.6f, 0, h, "floor_tile_dirty", "concrete_wall");
            Span(r.t, true, zw, dx + 0.6f, r.x1, 0, h, "floor_tile_dirty", "concrete_wall");
            Span(r.t, true, zw, dx - 0.6f, dx + 0.6f, 2.2f, h, "concrete_wall", "concrete_wall");
            var sign = new GameObject("Sign").transform;
            sign.SetParent(r.t, false);
            sign.SetPositionAndRotation(new Vector3(dx, 2.55f, zh - s * 0.01f), north ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
            Text(sign, Vector3.zero, name, 1.5f, new Color(0.8f, 0.76f, 0.66f));
            return r;
        }

        static void Hall()
        {
            var hall = new GameObject("Hall").transform;
            for (float x = -2f; x < 64f; x += RW)
            {
                float w = Mathf.Min(RW, 64f - x), xc = x + w / 2;
                bool lab = xc > 30 && xc < 42;
                Piece(hall, new Vector3(xc, -T / 2, 0), new Vector3(w, T, 2 * HALL), lab ? "lab_tile" : "floor_tile_dirty");
                Piece(hall, new Vector3(xc, 3f + T / 2, 0), new Vector3(w, T, 2 * HALL), "ceiling_tiles");
                var bulb = NoColCube("HallBulb", hall, new Vector3(xc, 2.95f, 0), new Vector3(0.12f, 0.06f, 0.12f), Col("bulb", Warm, true));
                bool dead = Mathf.Abs(xc - 13f) < 0.1f || Mathf.Abs(xc - 49f) < 0.1f;
                if (dead) continue;
                var l = PuzzleKitLighting.Point("HallLight", new Vector3(xc, 2.8f, 0), lab ? Cool : Warm, 1.1f, 6.5f, false, hall);
                PuzzleKitLighting.Flicker(l, Random.Range(0.05f, 0.3f), Random.Range(0.05f, 0.5f), bulb.GetComponent<Renderer>(), Random.value < 0.3f);
                if (!lab) { mainLights.Add(l); mainGlows.Add(bulb.GetComponent<Renderer>()); }
            }
            // side walls where there are no rooms
            foreach (var (a, b) in new[] { (-2f, 0f), (54f, 64f) })
                foreach (var s in new[] { 1f, -1f })
                    Span(hall, true, s * (HALL + T / 2), a - (a < 0 ? T : 0), b + (b > 60 ? T : 0), 0, 3, "floor_tile_dirty", "concrete_wall");
            Span(hall, false, -2f - T / 2, -HALL, HALL, 0, 3, "floor_tile_dirty", "concrete_wall");
            Span(hall, false, 64f + T / 2, -HALL, HALL, 0, 3, "brick_dark", "brick_dark");
            // emergency lights (always on)
            foreach (var x in new[] { 9f, 27f, 45f })
            {
                var box = NoColCube("EmergencyLamp", hall, new Vector3(x, 2.6f, HALL - 0.05f), new Vector3(0.18f, 0.1f, 0.06f), Col("led", Red, true));
                var e = PuzzleKitLighting.Point("Emergency", new Vector3(x, 2.5f, HALL - 0.3f), Red, 0.9f, 5f, false, hall);
                PuzzleKitLighting.Flicker(e, 0.25f, 0.3f, box.GetComponent<Renderer>());
            }
        }

        static void RoomLight(R r, Color c, float intensity, float flicker, bool main)
        {
            var bulb = NoColCube("Bulb", r.t, r.P(3f, r.h - 0.05f, r.D / 2), new Vector3(0.14f, 0.08f, 0.14f), Col(main ? "bulb" : "bulb_cool", c, true));
            var l = PuzzleKitLighting.Point("RoomLight", r.P(3f, r.h - 0.25f, r.D / 2), c, intensity, r.h > 4 ? 10f : 7.5f, true, r.t);
            PuzzleKitLighting.Flicker(l, flicker, flicker * 1.5f, bulb.GetComponent<Renderer>(), flicker > 0.15f);
            if (main) { mainLights.Add(l); mainGlows.Add(bulb.GetComponent<Renderer>()); }
        }

        /// <summary>A door panel on a hinge. 'along' = direction the panel extends from the hinge; openAngle swings it.</summary>
        static HingeOpener Door(string name, Vector3 hinge, Vector3 along, float openAngle, Material m, string lockedMsg, float width = 1.1f)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetPositionAndRotation(hinge, Quaternion.LookRotation(Vector3.Cross(along, Vector3.up), Vector3.up));
            var panel = Cube("Panel", pivot, new Vector3(width / 2, 1.08f, 0), new Vector3(width, 2.16f, 0.06f), m);
            NoColCube("Handle", pivot, new Vector3(width - 0.1f, 1.0f, 0.05f), new Vector3(0.1f, 0.03f, 0.04f), Col("brass", Brass));
            NoColCube("Handle2", pivot, new Vector3(width - 0.1f, 1.0f, -0.05f), new Vector3(0.1f, 0.03f, 0.04f), Col("brass", Brass));
            var h = pivot.gameObject.AddComponent<HingeOpener>();
            h.openRotation = new Vector3(0, openAngle, 0);
            h.lockedMessage = lockedMsg;
            h.duration = 1.0f;
            return h;
        }

        /// <summary>Door in a room's hall wall. Swings into the room.</summary>
        static HingeOpener RoomDoor(R r, Material m, string lockedMsg, float doorU = 3f)
        {
            float zw = r.north ? HALL + T / 2 : -HALL - T / 2;
            return Door("Door_" + r.t.name, new Vector3(r.x0 + doorU - 0.55f, 0, zw), Vector3.right, r.north ? -95f : 95f, m, lockedMsg);
        }

        /// <summary>Adds a key lock to a door: using the right key (held or on the key ring) opens it.</summary>
        static KeyLock Lock(HingeOpener door, string keyId, string prompt, string solved, bool consume = false)
        {
            var panel = door.transform.Find("Panel").gameObject;
            var kl = panel.AddComponent<KeyLock>();
            kl.requiredItemId = keyId; kl.lockedPrompt = prompt; kl.solvedMessage = solved; kl.consumeItem = consume;
            UnityEventTools.AddPersistentListener(Ev(ref kl.onSolved), door.Open);
            return kl;
        }

        static InspectNote WallNote(Vector3 pos, Vector3 facing, string title, string body)
        {
            var n = Note(pos, Quaternion.LookRotation(-facing) * Quaternion.Euler(90, 0, 0), title, body);
            return n;
        }

        static GameObject Prop(string name, Transform parent, Vector3 pos, Vector3 size, string tex, bool collider = true)
        {
            var m = tex.StartsWith("#") ? Col(tex.Substring(1), ParseCol(tex.Substring(1))) : Mat(tex, Vector2.one);
            var g = Cube(name, parent, pos, size, m);
            if (!collider) NoCol(g);
            return g;
        }

        static Color ParseCol(string key)
        {
            switch (key)
            {
                case "dark": return Dark;
                case "orange": return Orange;
                case "steel": return Steel;
                case "body": return new Color(0.16f, 0.15f, 0.14f);
                case "bed": return new Color(0.55f, 0.52f, 0.46f);
                case "red": return new Color(0.5f, 0.06f, 0.04f);
                case "green": return new Color(0.2f, 0.32f, 0.22f);
                default: return Color.gray;
            }
        }

        static PuzzleItem It(string model, string id, string name, Vector3 pos, Quaternion rot, Color tint, bool keyring = false)
        {
            var it = Item(model, id, name, pos, rot);
            var g = it.gameObject;
            switch (model)
            {
                case "item_jar":
                    Paint(g, "JarGlass", Col("jar_glass", new Color(0.62f, 0.7f, 0.66f)));
                    Paint(g, "JarFluid", Col("fluid_" + ColorUtility.ToHtmlStringRGB(tint), tint));
                    Paint(g, "JarLid", Col("dark", Dark));
                    break;
                case "item_crank": foreach (var r in g.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Mat("metal_rust", Vector2.one); break;
                case "item_keycard": Paint(g, "Card", Col("card_" + ColorUtility.ToHtmlStringRGB(tint), tint)); Paint(g, "CardStripe", Col("dark", Dark)); break;
                case "item_flashlight": Paint(g, "FlashBody", Col("dark", Dark)); Paint(g, "FlashLens", Col("bulb", Warm, true)); break;
                case "item_canister": Paint(g, "Canister", Col("can_" + ColorUtility.ToHtmlStringRGB(tint), tint)); break;
                case "key": foreach (var r in g.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Col("key_" + ColorUtility.ToHtmlStringRGB(tint), tint); break;
            }
            it.goesToKeyring = keyring;
            return it;
        }

        static void Listen(UnityEvent e, UnityAction a) => UnityEventTools.AddPersistentListener(e, a);
        static void ListenBool(UnityEvent e, UnityAction<bool> a, bool v) => UnityEventTools.AddBoolPersistentListener(e, a, v);

        // ====================================================================== steps

        static HingeOpener Step1_Cell(R r)
        {
            Prop("Bed", r.t, r.P(1.0f, 0.25f, 3.6f), new Vector3(0.9f, 0.5f, 1.9f), "#bed");
            Prop("Pillow", r.t, r.P(1.0f, 0.55f, 4.3f), new Vector3(0.6f, 0.1f, 0.35f), "paper_old", false);
            Prop("Toilet", r.t, r.P(5.3f, 0.25f, 4.2f), new Vector3(0.4f, 0.5f, 0.5f), "steel_brushed");
            var door = RoomDoor(r, Mat("steel_brushed", Vector2.one), "Locked from outside. There's an intercom on the wall.");
            // intercom by the door
            var ic = Prop("Intercom", r.t, r.P(4.1f, 1.45f, 0.06f), new Vector3(0.18f, 0.26f, 0.08f), "metal_painted_green");
            ic.transform.rotation = Quaternion.LookRotation(-r.Into);
            NoColCube("Speaker", ic.transform, new Vector3(0, 0.15f, -0.55f), new Vector3(0.7f, 0.4f, 0.2f), Col("dark", Dark));
            var btn = NoColCube("Button", ic.transform, new Vector3(0, -0.25f, -0.6f), new Vector3(0.35f, 0.2f, 0.3f), Col("led", Red, true));
            var it = ic.AddComponent<Interactable>();
            it.prompt = "Answer the intercom";
            it.interactMessage = "VOICE: \"...You're awake. Good. Listen to me. I'm opening your door. Get to the gates.\"";
            Listen(Ev(ref it.onInteract), door.Open);
            Note(r.P(1.0f, 0.505f, 3.2f), Quaternion.Euler(0, 15, 0), "ID card",
                "ASYLUM ZERO — STAFF IDENTIFICATION\n\nStaff no. 3179\n\nThe photo is you. Why would a patient have a staff ID?");
            return door;
        }

        static void Step2_Guard(R r)
        {
            Prop("Desk", r.t, r.P(3f, 0.38f, 3.2f), new Vector3(1.6f, 0.76f, 0.7f), "wood_dark");
            Prop("Monitor", r.t, r.P(2.6f, 0.95f, 3.4f), new Vector3(0.45f, 0.35f, 0.3f), "#dark");
            Note(r.P(3.3f, 0.765f, 3.0f), Quaternion.Euler(0, -10, 0), "Guard's logbook",
                "Night 14: Power to Gate A is still out.\n\nTo bring the breaker box back you need THREE things:\n  1. the Breaker Box Key (night nurse keeps it on her key board)\n  2. a working fuse\n  3. the switch order\n\nMaintenance scratched the order somewhere in seclusion. Typical.");
            It("key", "staff_key", "Staff Key ring", r.P(2.4f, 0.79f, 3.05f), Quaternion.Euler(90, 40, 0), Orange, true)
                .pickupMessage = "Staff Key ring. Opens the orange staff doors.";
            Note(r.P(4.4f, 0.005f, 1.6f), Quaternion.Euler(0, 30, 0), "Torn page",
                "(Shower room zombie goes here in the full game. He carries the Staff Key ring.)");
        }

        static void Step3_StaffDoors(params R[] rooms)
        {
            foreach (var r in rooms)
                Lock(RoomDoor(r, Col("orange", Orange), ""), "staff_key", "Orange staff door. Needs the Staff Key ring.", "The staff key ring fits.");
        }

        static void Step4_Locker(R r)
        {
            var row = new GameObject("Lockers").transform;
            row.SetParent(r.t, false);
            for (int i = 0; i < 5; i++)
            {
                var lk = Model("locker", row);
                lk.transform.SetPositionAndRotation(r.P(1.0f + i * 0.5f, 0, r.D - 0.24f), r.FarFacing);
                foreach (var rr in lk.GetComponentsInChildren<Renderer>()) rr.sharedMaterial = Mat("steel_brushed", Vector2.one);
                Paint(lk, "LockerHandle", Col("dark", Dark));
                var hinge = MakeHinge(lk, "LockerDoor", "LockerHandle", null, 105);
                var body = Find(lk.transform, "LockerBody").gameObject;
                var bc = body.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.9f, 0.2f); bc.size = new Vector3(0.46f, 1.8f, 0.05f);
                var name = new GameObject("Name").transform;
                name.SetParent(hinge.transform, false);
                name.position = lk.transform.TransformPoint(new Vector3(0, 1.72f, -0.245f));
                name.rotation = lk.transform.rotation;
                Text(name, Vector3.zero, i == 2 ? "3179" : new[] { "1102", "2240", "", "3355", "4021" }[i], 0.6f, Dark);

                if (i != 2)
                {
                    if (i % 2 == 0) hinge.openOnInteract = true; else hinge.lockedMessage = "Rusted shut.";
                    continue;
                }
                hinge.lockedMessage = "Your locker. A four-number lock. Your staff number?";
                var lockGO = ComboLock(lk.transform.TransformPoint(new Vector3(0, 1.2f, -0.245f)), lk.transform.rotation, "3179", 4, "LOCKER 3179", out var combo);
                lockGO.transform.SetParent(hinge.transform, true);
                combo.solvedMessage = "Click. Your locker opens.";
                Listen(Ev(ref combo.onSolved), hinge.Open);
                var flPos = lk.transform.TransformPoint(new Vector3(0, 1.48f, 0));
                var flRot = lk.transform.rotation * Quaternion.Euler(0, 90, 0);
                var gameFl = PuzzleKitGame.PlaceGameFlashlight(flPos + Vector3.up * 0.03f, flRot * Quaternion.Euler(0, 0, 90));
                if (!gameFl)
                {
                    var fl = It("item_flashlight", "flashlight", "Flashlight", flPos, flRot, Color.white);
                    fl.grantsFlashlight = true;
                    fl.pickupMessage = "Flashlight. Press F to switch it on and off.";
                }
                var journal = Note(lk.transform.TransformPoint(new Vector3(0, 0.03f, 0)), lk.transform.rotation, "Research journal",
                    "My handwriting. I don't remember writing any of this.\n\n\"Specimen 1 responds to heat. Monet wants it kept in the cistern.\"\n\n\"If I'm reading this, they put me in a cell. Get to Gate B.\"");
            }
            Note(r.P(4.8f, 0.005f, 1.2f), Quaternion.Euler(0, 20, 0), "Save room", "(Save point in the full game. The Enforcer won't follow you in here.)");
        }

        static void Step5_Ingredients(R laundry, R nurse)
        {
            for (int i = 0; i < 3; i++)
            {
                var m = Prop("Washer", laundry.t, laundry.P(1.0f + i * 0.9f, 0.45f, laundry.D - 0.45f), new Vector3(0.8f, 0.9f, 0.75f), "steel_brushed");
                NoColCube("Porthole", m.transform, new Vector3(0, 0.05f, -0.51f), new Vector3(0.6f, 0.6f, 0.02f), Col("dark", Dark));
            }
            Prop("LaundryPile", laundry.t, laundry.P(4.6f, 0.25f, 2.5f), new Vector3(1.4f, 0.5f, 1.2f), "paper_old");
            It("item_canister", "cleaner", "Industrial Cleaner", laundry.P(1.9f, 0.905f, laundry.D - 0.45f), Quaternion.identity, new Color(0.2f, 0.35f, 0.6f));

            Prop("Desk", nurse.t, nurse.P(3f, 0.38f, 3.4f), new Vector3(1.4f, 0.76f, 0.7f), "wood_dark");
            var body = Prop("DeadGuard", nurse.t, nurse.P(3.2f, 0.95f, 3.3f), new Vector3(0.5f, 0.45f, 0.35f), "#body");
            body.transform.rotation = Quaternion.Euler(30, 10, 0);
            It("item_jar", "compound_y", "Compound Y", nurse.P(2.5f, 0.765f, 3.25f), Quaternion.identity, new Color(0.3f, 0.7f, 0.25f));
            Note(nurse.P(3.8f, 0.765f, 3.2f), Quaternion.Euler(0, -20, 0), "Pharmacy slip",
                "Compound Y: industrial use only.\nMixed with the laundry's industrial cleaner it makes a solvent that eats organic growth.\nTreatment room has a mixing station.\n\n(The dead guard's pistol is here in the full game. The Enforcer smashes through the exam room wall as you leave.)");
        }

        static PuzzleItem Step7_Mixing(R r)
        {
            var table = Prop("MixingTable", r.t, r.P(3f, 0.45f, r.D - 0.6f), new Vector3(2.2f, 0.9f, 0.9f), "steel_brushed");
            var station = table.AddComponent<MixingStation>();
            station.puzzleName = "Mixing Station";
            station.solvedMessage = "The mixture hisses and foams. You have the Solvent.";
            station.failMessage = "It needs both ingredients first.";
            var slots = new List<ItemSlot>();
            foreach (var (u, id, label) in new[] { (2.2f, "cleaner", "CLEANER"), (3.0f, "compound_y", "COMPOUND Y") })
            {
                var basin = NoColCube("Basin_" + id, r.t, r.P(u, 0.92f, r.D - 0.6f), new Vector3(0.5f, 0.04f, 0.5f), Col("dark", Dark));
                var s = new GameObject("Slot_" + id);
                s.transform.SetParent(r.t, false);
                s.transform.position = r.P(u, 0.94f, r.D - 0.6f);
                var trig = s.AddComponent<BoxCollider>(); trig.isTrigger = true; trig.center = new Vector3(0, 0.1f, 0); trig.size = new Vector3(0.45f, 0.22f, 0.45f);
                var slot = s.AddComponent<ItemSlot>();
                slot.correctItemId = id; slot.onlyAcceptCorrect = true; slot.prompt = "Empty basin: " + label.ToLowerInvariant();
                slots.Add(slot);
                var lbl = new GameObject("Label").transform;
                lbl.SetParent(r.t, false);
                lbl.SetPositionAndRotation(r.P(u, 1.03f, r.D - 0.12f), r.FarFacing);
                Text(lbl, Vector3.zero, label, 0.6f, Scratch);
            }
            station.ingredients = slots.ToArray();
            var mix = Prop("MixButton", r.t, r.P(3.8f, 0.95f, r.D - 0.6f), new Vector3(0.2f, 0.1f, 0.2f), "#red");
            var mi = mix.AddComponent<Interactable>();
            mi.icon = IconType.Use; mi.prompt = "Mix";
            Listen(Ev(ref mi.onInteract), station.TryMix);
            var solvent = It("item_canister", "solvent", "Solvent", r.P(3.8f, 0.905f, r.D - 0.35f), Quaternion.identity, new Color(0.75f, 0.72f, 0.3f));
            solvent.gameObject.SetActive(false);
            WallNote(r.P(1.0f, 1.5f, r.D - 0.01f), -r.Into, "Mixing procedure",
                "1. Industrial cleaner in the left basin.\n2. Compound Y in the right basin.\n3. Press MIX.\n\nDo not breathe the fumes.");
            return solvent;
        }

        static void Step8_Growth(Vector3 at)
        {
            var g = new GameObject("YellowGrowth");
            g.transform.position = at;
            var bc = g.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.5f, 0); bc.size = new Vector3(0.9f, 3f, 3f);
            var rnd = new System.Random(8);
            for (int i = 0; i < 26; i++)
            {
                float y = (float)rnd.NextDouble() * 2.9f, z = (float)rnd.NextDouble() * 2.8f - 1.4f, s = 0.35f + (float)rnd.NextDouble() * 0.7f;
                var blob = NoColCube("Blob", g.transform, new Vector3((float)rnd.NextDouble() * 0.5f - 0.25f, y, z), new Vector3(s * 0.7f, s, s), Mat("growth_yellow", Vector2.one));
                blob.transform.localRotation = Quaternion.Euler(rnd.Next(360), rnd.Next(360), rnd.Next(360));
            }
            var glow = PuzzleKitLighting.Point("GrowthGlow", at + new Vector3(-0.7f, 1.0f, 0), new Color(1f, 0.85f, 0.3f), 0.7f, 3f, false, g.transform);
            PuzzleKitLighting.Flicker(glow, 0.35f, 0f).speed = 1.5f;
            var kl = g.AddComponent<KeyLock>();
            kl.puzzleName = "Yellow growth";
            kl.requiredItemId = "Solvent"; kl.consumeItem = true;   // also accepts the Solvent made with the game's ItemCombos
            kl.lockedPrompt = "Thick yellow growth blocks the hall. Something strong could eat through it.";
            kl.solvedMessage = "The solvent eats through the growth. The hall is open.";
            var d = g.AddComponent<Dissolver>();
            Listen(Ev(ref kl.onSolved), d.Dissolve);
        }

        static void Step9_Morgue(R morgue, R shock)
        {
            // clue 1: shock therapy log
            Prop("ShockChair", shock.t, shock.P(3f, 0.5f, 3.2f), new Vector3(0.7f, 1.0f, 0.7f), "#dark");
            Prop("Machine", shock.t, shock.P(4.3f, 0.6f, shock.D - 0.4f), new Vector3(0.8f, 1.2f, 0.5f), "metal_painted_green");
            Note(shock.P(4.0f, 1.205f, shock.D - 0.45f), Quaternion.Euler(0, 5, 0), "Treatment log",
                "Patient 27: responsive. Continue.\nPatient 31: did not survive session. Body sent to the morgue.\nPatient 44: sedated.");
            // the drawer bank
            var bank = new GameObject("MorgueDrawers").transform;
            bank.SetParent(morgue.t, false);
            bank.SetPositionAndRotation(morgue.P(3f, 0, morgue.D - 0.45f), morgue.FarFacing);
            var block = Cube("Cabinet", bank, new Vector3(0, 1.05f, 0), new Vector3(2.7f, 2.1f, 0.9f), Mat("steel_brushed", Vector2.one));
            string rows = "ABC";
            var grabRng = new System.Random(31);
            int grabIndex = 7;  // B-4
            for (int ri = 0; ri < 3; ri++)
                for (int c = 0; c < 4; c++)
                {
                    string label = rows[ri] + "-" + (c + 1);
                    var d = new GameObject("Drawer_" + label).transform;
                    d.SetParent(bank, false);
                    d.localPosition = new Vector3(-0.96f + c * 0.64f, 1.72f - ri * 0.56f, -0.46f);
                    Cube("Front", d, Vector3.zero, new Vector3(0.58f, 0.5f, 0.04f), Mat("steel_brushed", Vector2.one));
                    NoColCube("Pull", d, new Vector3(0, -0.12f, -0.035f), new Vector3(0.22f, 0.04f, 0.03f), Col("dark", Dark));
                    NoColCube("Tray", d, new Vector3(0, -0.2f, 0.4f), new Vector3(0.5f, 0.03f, 0.78f), Col("steel", Steel));
                    var lbl = new GameObject("Label").transform; lbl.SetParent(d, false); lbl.localPosition = new Vector3(0, 0.12f, -0.025f);
                    Text(lbl, Vector3.zero, label, 0.9f, Dark);
                    var h = d.gameObject.AddComponent<HingeOpener>();
                    h.mode = HingeOpener.Mode.Slide; h.openOffset = new Vector3(0, 0, -0.72f); h.duration = 0.6f;
                    h.openOnInteract = true; h.canClose = false;
                    int idx = ri * 4 + c;
                    if (label == "C-2")
                    {
                        var crank = It("item_crank", "crank", "Valve Handle", Vector3.zero, Quaternion.identity, Color.white);   // same name the game's SteamValve uses
                        crank.description = "A valve crank. It was locked in the drawer with Patient 31.";
                        crank.transform.SetParent(d, false);
                        crank.transform.localPosition = new Vector3(0, -0.17f, 0.3f);
                        crank.transform.localRotation = Quaternion.Euler(0, 20, 0);
                        crank.pickupMessage = "The valve crank. It was locked in with Patient 31.";
                    }
                    else if (idx == grabIndex || idx % 3 == 1)
                    {
                        var bodyBag = NoColCube("BodyBag", d, new Vector3(0, -0.1f, 0.38f), new Vector3(0.4f, 0.17f, 0.74f), Col("body", ParseCol("body")));
                        if (idx == grabIndex)
                        {
                            var gs = d.gameObject.AddComponent<GrabScare>();
                            gs.body = bodyBag.transform;
                            Listen(Ev(ref h.onInteract), gs.Trigger);
                        }
                    }
                }
            WallNote(morgue.P(0.25f, 1.5f, 2.2f), Vector3.right, "Morgue intake board",
                "INTAKE\n\nP.08 ........ A-1\nP.12 ........ A-3\nP.19 ........ B-2\nP.27 ........ B-1\nP.31 ........ C-2\nP.44 ........ B-4\nP.52 ........ C-4");
        }

        static void Step10_Steam(R r)
        {
            float dx = r.x0 + 3f, zw = -HALL - T / 2;
            var steam = new GameObject("Steam");
            steam.transform.position = new Vector3(dx, 0, zw - 0.3f);
            var bc = steam.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.1f, 0); bc.size = new Vector3(1.2f, 2.2f, 0.5f);
            var hazard = steam.AddComponent<SteamHazard>();
            hazard.blocker = bc;
            hazard.steam = SteamParticles(steam.transform);
            var src = steam.AddComponent<AudioSource>();
            src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{root}/Resources/PuzzleKitSounds/hiss.wav");
            src.loop = true; src.playOnAwake = true; src.spatialBlend = 1f; src.volume = 0.6f; src.maxDistance = 12f;
            hazard.hiss = src;

            // the valve on the hall wall beside the doorway
            var valve = Model("valve_wheel");
            Paint(valve, "ValveWheel", Col("red", ParseCol("red")));
            Paint(valve, "ValveStem", Col("dark", Dark));
            valve.transform.SetPositionAndRotation(new Vector3(dx - 1.1f, 1.3f, -HALL + 0.09f), Quaternion.LookRotation(Vector3.back));
            valve.AddComponent<BoxCollider>().size = new Vector3(0.24f, 0.24f, 0.12f);
            var spin = Find(valve.transform, "ValveWheel").gameObject.AddComponent<ValveSpin>();
            Listen(Ev(ref spin.onDone), hazard.Shutoff);
            var kl = valve.AddComponent<KeyLock>();
            kl.puzzleName = "Steam valve";
            kl.requiredItemId = "crank"; kl.consumeItem = true;
            kl.lockedPrompt = "Shutoff valve. The handle is missing.";
            kl.solvedMessage = "You fit the crank and heave the valve round. The steam dies down.";
            Listen(Ev(ref kl.onSolved), spin.Spin);
            WallNote(new Vector3(dx - 1.1f, 0.9f, -HALL + 0.012f), Vector3.forward, "Orderly's note",
                "Somebody keeps opening this valve. I took the crank off.\nIt's locked in with Patient 31.");

            Prop("Pipe1", r.t, r.P(0.3f, 2.4f, 2.4f), new Vector3(0.18f, 0.18f, 4.6f), "metal_rust", false);
            Prop("Pipe2", r.t, r.P(5.7f, 2.1f, 2.4f), new Vector3(0.14f, 0.14f, 4.6f), "metal_rust", false);
            Prop("Crate", r.t, r.P(3f, 0.25f, 3.6f), new Vector3(0.5f, 0.5f, 0.5f), "wood_planks");
            It("item_keycard", "lab_keycard", "Lab Keycard", r.P(3f, 0.505f, 3.6f), Quaternion.Euler(90, 15, 0), new Color(0.85f, 0.85f, 0.8f), true)
                .pickupMessage = "Lab Keycard. Clipped to a dead researcher's coat.";
            Note(r.P(2.2f, 0.005f, 2.6f), Quaternion.Euler(0, -15, 0), "Boss: the Drowned Mass",
                "(In the full game the floor collapses here into the cistern and you fight the Drowned Mass.\nThe dead researcher tangled in it carries the Lab Keycard.)");
        }

        static ParticleSystem SteamParticles(Transform parent)
        {
            var go = new GameObject("SteamParticles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, 0.2f, 0);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 2.2f; main.startSpeed = 0.8f; main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
            main.startColor = new Color(1f, 1f, 1f, 0.28f); main.maxParticles = 200; main.gravityModifier = -0.04f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var em = ps.emission; em.rateOverTime = 45f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(1.1f, 0.4f, 0.4f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.6f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = ParticleMaterial();
            return ps;
        }

        static Material ParticleMaterial()
        {
            string path = $"{root}/Generated/Materials/steam_particles.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
            m = new Material(sh);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{root}/Textures/puff.png");
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            if (m.HasProperty("_Mode")) m.SetFloat("_Mode", 2f);
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_ALPHABLEND_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = 3000;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static HingeOpener CrossDoor(float x, string name, string lockedMsg)
        {
            var w = new GameObject(name + "_Wall").transform;
            var steel = "steel_brushed";
            Piece(w, new Vector3(x, 1.5f, -1.05f), new Vector3(T, 3f, 0.9f), steel);
            Piece(w, new Vector3(x, 1.5f, 1.05f), new Vector3(T, 3f, 0.9f), steel);
            Piece(w, new Vector3(x, 2.6f, 0), new Vector3(T, 0.8f, 1.2f), "hazard_stripes");
            var sign = new GameObject("Sign").transform;
            sign.SetPositionAndRotation(new Vector3(x - T / 2 - 0.01f, 2.6f, 0), Quaternion.LookRotation(Vector3.right));
            Text(sign, Vector3.zero, name, 1.4f, new Color(0.1f, 0.08f, 0.02f));
            return Door(name, new Vector3(x, 0, -0.55f), Vector3.forward, 95f, Mat("steel_brushed", Vector2.one), lockedMsg);
        }

        static HingeOpener Step11_LabDoors(out HingeOpener labExit)
        {
            var labIn = CrossDoor(30f, "LAB", "Steel lab door. The card reader blinks red.");
            Lock(labIn, "lab_keycard", "Steel lab door. Needs the Lab Keycard.", "The card reader turns green. The airlock hisses open.");
            var reader = Prop("CardReader", null, new Vector3(30f - T / 2 - 0.05f, 1.3f, 0.85f), new Vector3(0.06f, 0.16f, 0.1f), "#dark");
            NoColCube("Led", reader.transform, new Vector3(-0.6f, 0.3f, 0), new Vector3(0.3f, 0.15f, 0.4f), Col("led", Red, true));
            labExit = CrossDoor(42f, "EMERGENCY EXIT", "Emergency exit. It only unlocks during a containment lockdown.");
            WallNote(new Vector3(31f, 1.5f, HALL - 0.012f), Vector3.back, "Lab notice",
                "This wing runs on its own generator.\nMost doors are dead until power is routed at the GENERATOR panel.\n\n(Save room / break room is here in the full game.)");
            return labIn;
        }

        static HingeOpener[] Step12_PowerPanel(R gen, R storage, R path, R obs)
        {
            var storageDoor = RoomDoor(storage, Mat("steel_brushed", Vector2.one), "Freezer seal. It only opens while the specimen freezer is OFF.");
            var pathDoor = RoomDoor(path, Mat("steel_brushed", Vector2.one), "No power to this door (EAST circuit).");
            var obsDoor = RoomDoor(obs, Mat("steel_brushed", Vector2.one), "No power to this door (WEST circuit).");

            Prop("Generator", gen.t, gen.P(1.4f, 0.7f, gen.D - 0.8f), new Vector3(1.8f, 1.4f, 1.2f), "metal_painted_green");
            var panel = Prop("PowerPanel", gen.t, gen.P(4.0f, 1.35f, gen.D - 0.08f), new Vector3(0.9f, 0.9f, 0.12f), "steel_brushed");
            for (int i = 0; i < 4; i++)
                NoColCube("Switch" + i, panel.transform, new Vector3(-0.33f + i * 0.22f, -0.15f, -0.6f), new Vector3(0.1f, 0.3f, 0.4f), Col("dark", Dark));
            var lbl = new GameObject("Label").transform; lbl.SetParent(gen.t, false);
            lbl.SetPositionAndRotation(gen.P(4.0f, 1.95f, gen.D - 0.02f), gen.FarFacing);
            Text(lbl, Vector3.zero, "LAB POWER  ·  MAX 3 CIRCUITS", 0.9f, Scratch);

            var pp = panel.AddComponent<PowerPanelPuzzle>();
            pp.panelName = "LAB GENERATOR";
            pp.capacity = 3;
            PowerPanelPuzzle.Circuit C(string n, bool on, bool locked = false, string reason = "") =>
                new PowerPanelPuzzle.Circuit { name = n, on = on, locked = locked, lockedReason = reason, onOn = new UnityEvent(), onOff = new UnityEvent() };
            pp.circuits = new[]
            {
                C("Containment", true, true, "INTERLOCKED. Containment can only be dropped at its own controller."),
                C("Specimen freezer", true),
                C("West doors (Observation)", false),
                C("East doors (Pathology)", false),
            };
            Listen(pp.circuits[1].onOff, storageDoor.Open); Listen(pp.circuits[1].onOn, storageDoor.Close);
            Listen(pp.circuits[2].onOn, obsDoor.Open); Listen(pp.circuits[2].onOff, obsDoor.Close);
            Listen(pp.circuits[3].onOn, pathDoor.Open); Listen(pp.circuits[3].onOff, pathDoor.Close);
            WallNote(gen.P(5.7f, 1.5f, 2.5f), Vector3.left, "Generator notes",
                "The generator can only run THREE of its four circuits.\n\nContainment is interlocked ON.\nThe freezer starts ON, so you can only power one set of doors...\n\n...unless you turn the freezer off. That frees power for both door circuits and unseals specimen storage.\nThe frozen subjects won't stay frozen.");
            return new[] { storageDoor, pathDoor, obsDoor };
        }

        static void Step13_Pathology(R r)
        {
            Prop("Gurney", r.t, r.P(3f, 0.45f, 2.6f), new Vector3(0.8f, 0.9f, 1.9f), "steel_brushed");
            It("item_keycard", "supervisor_card", "Supervisor Card", r.P(3.1f, 0.905f, 2.3f), Quaternion.Euler(90, -25, 0), new Color(0.75f, 0.2f, 0.15f), true)
                .pickupMessage = "Supervisor Card. Opens the head researcher's office.";
            Note(r.P(2.4f, 0.905f, 3.0f), Quaternion.Euler(0, 10, 0), "Hazmat researcher",
                "(A researcher in a hazmat suit walks here in the full game. The suit stops the knife; use the pistol. He drops the Supervisor Card.)");
        }

        static void Step14_Jars(R office, R storage)
        {
            Lock(RoomDoor(office, Mat("wood_door", Vector2.one), ""), "supervisor_card", "Head researcher's office. Needs the Supervisor Card.", "The supervisor card unlocks the office.");
            Prop("Desk", office.t, office.P(1.6f, 0.38f, 2.2f), new Vector3(1.4f, 0.76f, 0.7f), "wood_dark");
            Note(office.P(1.6f, 0.765f, 2.2f), Quaternion.Euler(0, 10, 0), "Head researcher's journal — E. Vance",
                "Specimen 2 grows from Specimen 1's tissue. I took three samples myself, each jar marked with my initials and the date.\n\n\"I keep them in the order I took them from it.\"\n\nThe safe will only open when they're back on my shelf.");

            // shelf with three slots + safe below it
            var mount = new GameObject("JarShelf").transform;
            mount.SetParent(office.t, false);
            mount.SetPositionAndRotation(office.P(4.0f, 1.4f, office.D - 0.16f), office.FarFacing);
            Cube("Board", mount, Vector3.zero, new Vector3(1.2f, 0.04f, 0.3f), Mat("wood_dark", Vector2.one));
            var puzzle = mount.gameObject.AddComponent<ItemSlotPuzzle>();
            puzzle.puzzleName = "Specimen shelf";
            puzzle.solvedMessage = "Oldest to newest. Something clunks inside the safe.";
            puzzle.failMessage = "Nothing. They're not in the right order.";
            var slots = new List<ItemSlot>();
            for (int i = 0; i < 3; i++)
            {
                var s = new GameObject("Slot_" + (i + 1));
                s.transform.SetParent(mount, false);
                s.transform.localPosition = new Vector3(-0.4f + i * 0.4f, 0.02f, 0);
                NoColCube("Ring", s.transform, new Vector3(0, 0.002f, 0), new Vector3(0.11f, 0.004f, 0.11f), Col("brass", Brass));
                var trig = s.AddComponent<BoxCollider>(); trig.isTrigger = true; trig.center = new Vector3(0, 0.09f, 0); trig.size = new Vector3(0.18f, 0.18f, 0.2f);
                var slot = s.AddComponent<ItemSlot>();
                slot.correctItemId = "jar_" + (i + 1);
                slot.prompt = "Empty jar ring";
                slots.Add(slot);
            }
            puzzle.slots = slots.ToArray();

            var safe = Model("safe_v2");
            Paint(safe, "SafeBody", Mat("metal_safe", Vector2.one)); Paint(safe, "SafeDoor", Mat("metal_safe", Vector2.one));
            Paint(safe, "SafeDial", Col("brass", Brass)); Paint(safe, "SafeHandle", Col("dark", Dark));
            var safeHinge = MakeHinge(safe, "SafeDoor", "SafeDial", new[] { "SafeHandle" }, 110);
            safeHinge.lockedMessage = "Locked. The journal says the shelf opens it.";
            var bc = Find(safe.transform, "SafeBody").gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.33f, 0.47f); bc.size = new Vector3(0.6f, 0.66f, 0.1f);
            safe.transform.SetPositionAndRotation(office.P(4.0f, 0.02f, office.D - 0.55f), office.FarFacing);
            Listen(Ev(ref puzzle.onSolved), safeHinge.Open);
            var key = It("key", "override_key", "Containment Override Key", safe.transform.TransformPoint(new Vector3(0, 0.07f, 0.27f)),
                safe.transform.rotation * Quaternion.Euler(90, 0, 0), new Color(0.75f, 0.2f, 0.12f), true);
            key.pickupMessage = "Containment Override Key. Observation has the containment controller.";

            // specimen storage: racks of jars, three of them his
            var rng = new System.Random(14);
            var jars = new List<(string id, string label, Color tint)>
            {
                ("jar_1", "E.V. 03/11/87", new Color(0.55f, 0.45f, 0.15f)),
                ("jar_2", "E.V. 19/02/88", new Color(0.6f, 0.5f, 0.12f)),
                ("jar_3", "E.V. 07/08/88", new Color(0.65f, 0.55f, 0.1f)),
            };
            string[] initials = { "M.K.", "R.T.", "E.W.", "L.V.", "D.S.", "A.M.", "E.V.?", "J.C.", "F.V.", "M.K.", "R.T.", "H.L." };
            for (int i = 0; i < initials.Length; i++)
                jars.Add(("jar_x", $"{initials[i]} {rng.Next(1, 28):00}/{rng.Next(1, 12):00}/{rng.Next(84, 90)}",
                    Color.Lerp(new Color(0.4f, 0.35f, 0.25f), new Color(0.55f, 0.15f, 0.12f), (float)rng.NextDouble())));
            jars = jars.OrderBy(_ => rng.Next()).ToList();
            for (int s = 0; s < 3; s++)
                Prop("Rack", storage.t, storage.P(3f, 0.5f + s * 0.55f, storage.D - 0.25f), new Vector3(5.2f, 0.04f, 0.4f), "steel_brushed");
            for (int i = 0; i < jars.Count; i++)
            {
                int shelf = i / 5, col = i % 5;
                var pos = storage.P(1.0f + col * 1.0f + (shelf % 2) * 0.2f, 0.52f + shelf * 0.55f, storage.D - 0.25f);
                var (id, label, tint) = jars[i];
                var jar = It("item_jar", id, "Specimen jar (" + label + ")", pos, storage.FarFacing, tint);
                var tag = new GameObject("Tag").transform; tag.SetParent(jar.transform, false); tag.localPosition = new Vector3(0, 0.07f, -0.045f);
                var t = Text(tag, Vector3.zero, label.Replace(" ", "\n"), 0.12f, Dark);
                t.rectTransform.sizeDelta = new Vector2(0.08f, 0.05f);
            }
            WallNote(storage.P(0.25f, 1.5f, 1.4f), Vector3.right, "Freezer log",
                "Subjects S-14 and S-15 kept below -20C.\nDo NOT cut freezer power while anyone is inside.\n\n(Two thawed subjects wake up in here in the full game.)");
        }

        static GameObject Step15_Containment(R obs, HingeOpener labExit)
        {
            Prop("ObservationGlass", obs.t, obs.P(3f, 1.6f, obs.D - 0.03f), new Vector3(4.2f, 1.6f, 0.04f), "#dark", false);
            var lbl = new GameObject("Label").transform; lbl.SetParent(obs.t, false);
            lbl.SetPositionAndRotation(obs.P(3f, 2.55f, obs.D - 0.05f), obs.FarFacing);
            Text(lbl, Vector3.zero, "CONTAINMENT CELL — SPECIMEN 2", 1.0f, new Color(0.8f, 0.7f, 0.3f));
            var body = Prop("Controller", obs.t, obs.P(1.0f, 0.6f, 2.6f), new Vector3(0.7f, 1.2f, 0.5f), "steel_brushed");
            body.transform.rotation = Quaternion.LookRotation(Vector3.left);
            // cover on a hinge with the override key lock
            var cover = Door("ControllerCover", body.transform.TransformPoint(new Vector3(-0.5f, -0.1f, -0.75f)), body.transform.right, 0f,
                Mat("hazard_stripes", Vector2.one), "", 0.66f);
            cover.transform.localScale = new Vector3(1f, 0.32f, 1f);
            cover.openRotation = new Vector3(0, 110, 0);
            var kl = Lock(cover, "override_key", "Containment controller. Needs the Containment Override Key.", "The override key turns. The cover swings open.");
            var fuse = It("item_fuse", "lab_fuse", "Lab Main Fuse", body.transform.TransformPoint(new Vector3(0, 0.08f, -0.6f)), body.transform.rotation, Color.white);
            Paint(fuse.gameObject, "FuseBody", Col("glass", new Color(0.7f, 0.75f, 0.65f)));
            Paint(fuse.gameObject, "FuseCaps", Col("brass", Brass));
            fuse.pickupMessage = "You yank the main fuse. ALARMS. Containment is failing — the emergency exit just unlocked. RUN.";

            var alarm = new GameObject("LabAlarm");
            foreach (var x in new[] { 33f, 39f })
            {
                var l = PuzzleKitLighting.Point("AlarmLight", new Vector3(x, 2.6f, 0), Red, 2.2f, 8f, false, alarm.transform);
                PuzzleKitLighting.Flicker(l, 0.6f, 1.5f).speed = 4f;
            }
            var src = alarm.AddComponent<AudioSource>();
            src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{root}/Resources/PuzzleKitSounds/alarm.wav");
            src.loop = true; src.playOnAwake = true; src.volume = 0.35f;
            alarm.SetActive(false);
            Listen(Ev(ref fuse.onInteract), labExit.Open);
            ListenBool(Ev(ref fuse.onInteract), alarm.SetActive, true);
            Note(obs.P(4.5f, 0.005f, 1.6f), Quaternion.Euler(0, -20, 0), "The Bloom",
                "(In the full game the Bloom smashes through the glass when the fuse is pulled, and chases you around the lab ring to the emergency exit.)");
            return alarm;
        }

        static HingeOpener Step16_CallButtons(R seclusion, R dayroom, R station, out CallButtonPuzzle puzzle)
        {
            // key board at the nurses' station
            var cab = Prop("KeyBoard", station.t, station.P(0.18f, 1.4f, 2.4f), new Vector3(0.12f, 0.8f, 0.7f), "steel_brushed", false);
            var door = Door("KeyBoardDoor", station.P(0.27f, 1.0f, 2.05f), station.north ? Vector3.forward : Vector3.back, 0f, Mat("metal_painted_green", Vector2.one),
                "The night nurse's key board. It's wired to the call lamps: all four must be lit at the same time.", 0.7f);
            door.transform.localScale = new Vector3(1f, 0.37f, 1f);
            door.openRotation = new Vector3(0, station.north ? 100 : -100, 0);
            var lbl = new GameObject("Label").transform; lbl.SetParent(station.t, false);
            lbl.SetPositionAndRotation(station.P(0.25f, 1.95f, 2.4f), Quaternion.LookRotation(Vector3.left));
            Text(lbl, Vector3.zero, "KEY BOARD", 0.8f, Scratch);
            var key = It("key", "breaker_key", "Breaker Box Key", station.P(0.17f, 1.4f, 2.4f), Quaternion.Euler(0, 90, 0), new Color(0.6f, 0.6f, 0.62f), true);
            key.pickupMessage = "Breaker Box Key. (In the full game, taking it sets the Enforcer hunting you for real.)";

            var host = new GameObject("CallButtons");
            puzzle = host.AddComponent<CallButtonPuzzle>();
            puzzle.puzzleName = "Nurse call buttons";
            puzzle.litSeconds = 30f;
            puzzle.solvedMessage = "All four call lamps are lit. The key board at the nurses' station clicks open.";
            var spots = new (Vector3 pos, Vector3 facing, string where)[]
            {
                (seclusion.P(0.12f, 1.3f, 2.4f), Vector3.right, "Seclusion"),
                (dayroom.P(5.88f, 1.3f, 1.4f), Vector3.left, "Dayroom"),
                (dayroom.P(4.6f, 4.3f, dayroom.D - 0.02f), -dayroom.Into, "Balcony"),
                (new Vector3(52.5f, 1.3f, -HALL + 0.02f), Vector3.forward, "Hall"),
            };
            var buttons = new List<CallButton>();
            foreach (var (pos, facing, where) in spots)
            {
                var plate = Cube("CallButton_" + where, null, pos, new Vector3(0.18f, 0.26f, 0.05f), Mat("steel_brushed", Vector2.one));
                plate.transform.rotation = Quaternion.LookRotation(-facing);
                var lamp = NoColCube("Lamp", plate.transform, new Vector3(0, 0.3f, -0.7f), new Vector3(0.6f, 0.25f, 0.6f), Col("lamp_amber", new Color(0.3f, 0.2f, 0.05f), true));
                NoColCube("Button", plate.transform, new Vector3(0, -0.15f, -0.7f), new Vector3(0.45f, 0.3f, 0.6f), Col("red", ParseCol("red")));
                var cb = plate.AddComponent<CallButton>();
                cb.lamp = lamp.GetComponent<Renderer>();
                cb.lampLight = PuzzleKitLighting.Point("LampLight", pos + facing * 0.25f + Vector3.up * 0.1f, new Color(1f, 0.7f, 0.25f), 0.8f, 2f, false, plate.transform);
                buttons.Add(cb);
            }
            puzzle.buttons = buttons.ToArray();
            Listen(Ev(ref puzzle.onSolved), door.Open);
            Note(station.P(2.6f, 0.765f, 3.2f), Quaternion.Euler(0, 10, 0), "Night nurse's memo",
                "The key board only opens when ALL FOUR call lamps are lit at once:\nSeclusion · Dayroom · Dayroom balcony · end of the hall.\n\nEach lamp only stays lit for 30 seconds. Plan your route.");
            Prop("NurseDesk", station.t, station.P(2.6f, 0.38f, 3.2f), new Vector3(1.8f, 0.76f, 0.7f), "wood_dark");
            return door;
        }

        static void Step17_Seclusion(R r)
        {
            var far = new GameObject("Scratches").transform;
            far.SetParent(r.t, false);
            far.SetPositionAndRotation(r.P(3f, 1.5f, r.D - 0.02f), r.FarFacing);
            Text(far, Vector3.zero, "3   1   4   2", 3.2f, new Color(0.35f, 0.08f, 0.05f));
            Text(far, new Vector3(0, -0.45f, 0), "THE SWITCHES. THE SWITCHES. THE SWITCHES.", 0.9f, new Color(0.35f, 0.08f, 0.05f));
        }

        static void Step18_Balcony(R r)
        {
            // stairs up the west wall
            for (int i = 0; i < 15; i++)
            {
                float hgt = (i + 1) * 0.2f;
                Prop("Step" + i, r.t, r.P(0.7f, hgt / 2, 0.35f + i * 0.3f), new Vector3(1.2f, hgt, 0.3f), "wood_planks");
            }
            // balcony along the far wall
            float bx0 = 1.3f, bdepth = 1.6f;
            Prop("Balcony", r.t, r.P((bx0 + 5.9f) / 2, 2.925f, r.D - bdepth / 2), new Vector3(5.9f - bx0, 0.15f, bdepth), "wood_planks");
            var rail = Prop("Rail", r.t, r.P((bx0 + 5.9f) / 2, 4.0f, r.D - bdepth), new Vector3(5.9f - bx0, 0.06f, 0.06f), "wood_dark");
            var railBlock = rail.GetComponent<BoxCollider>(); railBlock.size = new Vector3(1f, 18f, 1f); railBlock.center = new Vector3(0, -8.5f, 0);
            for (float u = bx0 + 0.1f; u < 5.9f; u += 0.5f)
                Prop("Post", r.t, r.P(u, 3.5f, r.D - bdepth), new Vector3(0.05f, 1.0f, 0.05f), "wood_dark", false);
            var bl = PuzzleKitLighting.Point("BalconyLight", r.P(3.5f, 5.2f, r.D - 0.8f), Warm, 1.2f, 5f, true, r.t);
            mainLights.Add(bl);

            // the code that only reads right from up here
            var eye = r.P(3.4f, 3.0f + 1.6f, r.D - bdepth + 0.25f);   // standing at the rail
            var focus = r.P(3.2f, 0f, 1.4f);
            FloorCode(r.t, "582", eye, focus);
            WallNote(r.P(5.88f, 1.5f, 3.0f), Vector3.left, "Orderly's complaint",
                "The patients keep scratching the same marks into the dayroom floor. Mopped it three times.\nFrom the balcony it almost looks like numbers.");

            // lockbox on the balcony
            var box = Prop("Lockbox", r.t, r.P(4.6f, 3.0f + 0.14f, r.D - 0.35f), new Vector3(0.45f, 0.28f, 0.32f), "steel_brushed");
            box.transform.rotation = r.FarFacing;
            var key = It("key", "electrical_key", "Electrical Room Key", box.transform.TransformPoint(new Vector3(0, 0.52f, 0)),
                box.transform.rotation * Quaternion.Euler(90, 20, 0), new Color(0.55f, 0.6f, 0.4f), true);
            key.pickupMessage = "Electrical Room Key.";
            var lidPivot = new GameObject("LidPivot").transform;
            lidPivot.SetPositionAndRotation(box.transform.TransformPoint(new Vector3(0, 0.5f, 0.5f)), box.transform.rotation);
            var lid = Cube("Lid", lidPivot, new Vector3(0, 0.035f, -0.16f), new Vector3(0.46f, 0.07f, 0.33f), Mat("steel_brushed", Vector2.one));
            var lidHinge = lidPivot.gameObject.AddComponent<HingeOpener>();
            lidHinge.openRotation = new Vector3(110, 0, 0);
            lidHinge.lockedMessage = "A lockbox with a three-number lock.";
            var lockGO = ComboLock(box.transform.TransformPoint(new Vector3(0, -0.05f, -0.52f)), box.transform.rotation, "582", 3, "BALCONY LOCKBOX", out var combo);
            combo.solvedMessage = "The lockbox clicks open.";
            Listen(Ev(ref combo.onSolved), lidHinge.Open);
        }

        /// <summary>
        /// Builds scuff marks on the floor that read as 'code' only from 'eye' (an anamorphic projection):
        /// upright digits on a virtual plane in front of the viewer, projected down onto the floor.
        /// </summary>
        static void FloorCode(Transform parent, string code, Vector3 eye, Vector3 focus)
        {
            var dir = (focus - eye).normalized;
            var right = Vector3.Cross(Vector3.up, dir).normalized;
            var up = Vector3.Cross(dir, right);
            var center = eye + dir * 3f;
            const float w = 0.24f, hgt = 0.46f, th = 0.06f, gap = 0.14f;
            var segs = new Dictionary<char, string> { { '0', "abcdef" }, { '1', "bc" }, { '2', "abged" }, { '3', "abgcd" }, { '4', "fgbc" },
                { '5', "afgcd" }, { '6', "afgedc" }, { '7', "abc" }, { '8', "abcdefg" }, { '9', "abcdfg" } };
            Rect Seg(char s) => s switch
            {
                'a' => new Rect(0, hgt - th, w, th), 'b' => new Rect(w - th, hgt / 2, th, hgt / 2), 'c' => new Rect(w - th, 0, th, hgt / 2),
                'd' => new Rect(0, 0, w, th), 'e' => new Rect(0, 0, th, hgt / 2), 'f' => new Rect(0, hgt / 2, th, hgt / 2),
                _ => new Rect(0, hgt / 2 - th / 2, w, th)
            };
            var verts = new List<Vector3>(); var tris = new List<int>();
            Vector3 Proj(Vector3 p)
            {
                float t = eye.y / (eye.y - p.y);
                var hit = eye + (p - eye) * t;
                hit.y = 0.006f;
                return parent.InverseTransformPoint(hit);
            }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                var n = Vector3.Cross(b - a, c - a);
                if (n.y >= 0) tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }
            float total = code.Length * w + (code.Length - 1) * gap;
            var rnd = new System.Random(582);
            for (int ci = 0; ci < code.Length; ci++)
            {
                float ox = -total / 2 + ci * (w + gap);
                foreach (char s in segs[code[ci]])
                {
                    var r = Seg(s);
                    float j() => ((float)rnd.NextDouble() - 0.5f) * 0.012f;   // hand-scratched wobble
                    Vector3 V(float x, float y) => center + right * (ox + x + j()) + up * (y - hgt / 2 + j());
                    Quad(Proj(V(r.xMin, r.yMin)), Proj(V(r.xMax, r.yMin)), Proj(V(r.xMax, r.yMax)), Proj(V(r.xMin, r.yMax)));
                }
            }
            // decoy scuffs that don't line up from anywhere
            var c0 = parent.InverseTransformPoint(new Vector3(focus.x, 0.006f, focus.z));
            for (int i = 0; i < 40; i++)
            {
                var p = c0 + new Vector3((float)rnd.NextDouble() * 4f - 2f, 0, (float)rnd.NextDouble() * 3f - 1.5f);
                float a = (float)rnd.NextDouble() * Mathf.PI, len = 0.1f + (float)rnd.NextDouble() * 0.35f, wd = 0.02f + (float)rnd.NextDouble() * 0.03f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * len; var nrm = new Vector3(-d.z, 0, d.x).normalized * wd;
                Quad(p - d - nrm, p + d - nrm, p + d + nrm, p - d + nrm);
            }
            var mesh = new Mesh { name = "FloorCode" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = $"{root}/Generated/Meshes/floor_code_{code}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("FloorScuffs");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Col("scuff", new Color(0.07f, 0.05f, 0.04f));
        }

        struct BreakerRig { public LeverSequencePuzzle switches; public GameObject powerText; }

        static BreakerRig Step19_Breaker(R r)
        {
            var box = Prop("BreakerBox", r.t, r.P(4.3f, 1.4f, r.D - 0.1f), new Vector3(0.9f, 0.8f, 0.16f), "metal_painted_green");
            box.transform.rotation = r.FarFacing;
            var bt = box.transform;
            var door = Door("BreakerDoor", bt.TransformPoint(new Vector3(-0.5f, -0.5f, -1.5f)), bt.right, 0f, Mat("metal_painted_green", Vector2.one), "", 0.9f);
            door.transform.localScale = new Vector3(1f, 0.37f, 1f);
            door.openRotation = new Vector3(0, 110, 0);
            var keyLock = Lock(door, "breaker_key", "Breaker box. Needs the Breaker Box Key.", "The breaker box opens. It needs a fuse and the switch order.");
            keyLock.puzzleName = "Breaker lock";
            var face = bt.TransformPoint(new Vector3(0, 0, -0.5f));   // front face of the box
            var fwd = -bt.forward;                                    // out of the box, towards the player

            // fuse socket
            var sock = new GameObject("FuseSocket");
            sock.transform.SetPositionAndRotation(face + bt.right * -0.3f + fwd * 0.04f, bt.rotation);
            NoColCube("SocketBase", sock.transform, new Vector3(0, 0, 0.02f), new Vector3(0.08f, 0.22f, 0.03f), Col("dark", Dark));
            var trig = sock.AddComponent<BoxCollider>(); trig.isTrigger = true; trig.size = new Vector3(0.12f, 0.24f, 0.08f);
            var snap = new GameObject("Snap").transform; snap.SetParent(sock.transform, false); snap.localPosition = new Vector3(0, -0.05f, -0.01f);
            var slot = sock.AddComponent<ItemSlot>();
            slot.correctItemId = "lab_fuse"; slot.onlyAcceptCorrect = true; slot.prompt = "Empty fuse socket";
            var fusePuzzle = sock.AddComponent<ItemSlotPuzzle>();
            fusePuzzle.puzzleName = "Breaker fuse";
            fusePuzzle.slots = new[] { slot };
            fusePuzzle.requires = new PuzzleBase[] { keyLock };
            fusePuzzle.solvedMessage = "The fuse seats with a thunk. The switches hum.";
            fusePuzzle.failWhenFullAndWrong = false;

            // four switches
            var switchesHost = new GameObject("BreakerSwitches").transform;
            switchesHost.SetPositionAndRotation(face + bt.right * 0.1f + fwd * 0.005f, bt.rotation);
            var seq = switchesHost.gameObject.AddComponent<LeverSequencePuzzle>();
            seq.puzzleName = "Breaker switches";
            seq.correctOrder = new[] { 2, 0, 3, 1 };   // 3 1 4 2
            seq.requires = new PuzzleBase[] { fusePuzzle };
            seq.notReadyMessage = "The switches are dead. The box needs a fuse.";
            seq.failMessage = "The breakers trip and snap back. Wrong order.";
            seq.solvedMessage = "Breakers set. The gate panel by Gate A flickers: INSUFFICIENT POWER.";
            var levers = new List<PuzzleLever>();
            for (int i = 0; i < 4; i++)
            {
                var lv = Model("lever");
                lv.transform.SetParent(switchesHost, false);
                lv.transform.localPosition = new Vector3(-0.16f + i * 0.14f, 0.04f, 0);
                lv.transform.localScale = Vector3.one * 0.55f;
                Paint(lv, "LeverBase", Col("dark", Dark)); Paint(lv, "LeverHandle", Col("red", ParseCol("red")));
                FitBox(lv, 0.08f);
                var pl = lv.AddComponent<PuzzleLever>();
                pl.handle = Find(lv.transform, "LeverHandle");
                pl.prompt = "Switch " + (i + 1);
                levers.Add(pl);
                var num = new GameObject("Num").transform; num.SetParent(lv.transform, false); num.localPosition = new Vector3(0, -0.2f, -0.03f);
                Text(num, Vector3.zero, (i + 1).ToString(), 1.2f, Scratch);
            }
            seq.levers = levers.ToArray();
            var lbl = new GameObject("Label").transform; lbl.SetParent(r.t, false);
            lbl.SetPositionAndRotation(r.P(4.3f, 1.95f, r.D - 0.02f), r.FarFacing);
            Text(lbl, Vector3.zero, "BREAKER BOX  ·  GATE A", 0.8f, Scratch);

            // gate panel text revealed later
            var panelText = new GameObject("InsufficientPower").transform;
            panelText.SetPositionAndRotation(new Vector3(54.6f, 1.75f, HALL - 0.07f), Quaternion.identity);
            Text(panelText, Vector3.zero, "INSUFFICIENT POWER", 0.7f, Red);
            panelText.gameObject.SetActive(false);
            ListenBool(Ev(ref seq.onSolved), panelText.gameObject.SetActive, true);
            return new BreakerRig { switches = seq, powerText = panelText.gameObject };
        }

        static TimedGate Step20to22_Electrical(R r, BreakerRig breaker, HingeOpener cellDoor)
        {
            Lock(RoomDoor(r, Mat("metal_painted_green", Vector2.one), ""), "electrical_key", "Electrical room. Needs the Electrical Room Key.", "The electrical room key turns.");
            Prop("Transformer", r.t, r.P(1.3f, 0.8f, r.D - 0.7f), new Vector3(1.6f, 1.6f, 1.0f), "metal_painted_green");
            var mount = new GameObject("RerouteLever").transform;
            mount.SetParent(r.t, false);
            mount.SetPositionAndRotation(r.P(4.2f, 1.3f, r.D - 0.01f), r.FarFacing);
            var lv = Model("lever", mount);
            lv.transform.localScale = Vector3.one * 1.8f;
            Paint(lv, "LeverBase", Mat("hazard_stripes", Vector2.one)); Paint(lv, "LeverHandle", Col("red", ParseCol("red")));
            FitBox(lv, 0.1f);
            var pl = lv.AddComponent<PuzzleLever>();
            pl.handle = Find(lv.transform, "LeverHandle");
            pl.prompt = "Pull the reroute lever";
            var seq = mount.gameObject.AddComponent<LeverSequencePuzzle>();
            seq.puzzleName = "Reroute";
            seq.levers = new[] { pl };
            seq.correctOrder = new[] { 0 };
            seq.requires = new PuzzleBase[] { breaker.switches };
            seq.notReadyMessage = "Nothing happens. The breaker box isn't set yet.";
            seq.solvedMessage = "The lights die. Every cell door in the wing slams open. GATE A is open. RUN.";
            var lbl = new GameObject("Label").transform; lbl.SetParent(r.t, false);
            lbl.SetPositionAndRotation(r.P(4.2f, 2.0f, r.D - 0.02f), r.FarFacing);
            Text(lbl, Vector3.zero, "REROUTE TO GATES", 0.9f, Scratch);

            // main power (everything except the lab and emergency lights) dies on reroute
            var power = new GameObject("MainPower").AddComponent<PowerGroup>();
            power.startPowered = true;
            power.lights = mainLights.ToArray();
            power.glowRenderers = mainGlows.ToArray();
            power.changeAmbient = !PuzzleKitGame.IntoOpenScene;   // never touch a host scene's ambient
            power.poweredAmbient = new Color(0.05f, 0.045f, 0.04f);
            power.unpoweredAmbient = new Color(0.015f, 0.012f, 0.012f);
            power.enableOnPower = new GameObject[0];
            Listen(Ev(ref seq.onSolved), power.PowerOff);
            Listen(Ev(ref seq.onSolved), cellDoor.Open);

            // Gate A (timed) and Gate B (end)
            var gateA = Gate(55f, "GATE A", false);
            var panel = Prop("GatePanel", null, new Vector3(54.6f, 1.3f, HALL - 0.05f), new Vector3(0.4f, 0.55f, 0.08f), "steel_brushed");
            var tg = panel.AddComponent<TimedGate>();
            tg.bars = gateA; tg.openSeconds = 90f; tg.gateName = "GATE A";
            var gl = new GameObject("Label").transform; gl.SetPositionAndRotation(new Vector3(54.6f, 1.65f, HALL - 0.095f), Quaternion.identity);
            Text(gl, Vector3.zero, "GATE A", 0.8f, Scratch);
            Listen(Ev(ref seq.onSolved), tg.Open);

            var gateB = Gate(60f, "GATE B", true);
            var end = new GameObject("EndTrigger");
            end.transform.position = new Vector3(61.5f, 1.2f, 0);
            var ebc = end.AddComponent<BoxCollider>(); ebc.isTrigger = true; ebc.size = new Vector3(1f, 2.4f, 3f);
            var et = end.AddComponent<EndTrigger>();
            et.gateBehind = tg; et.slamBars = gateB;
            et.title = "ASYLUM ZERO"; et.subtitle = "Gate B slams shut behind you.  End of demo.";
            var red = PuzzleKitLighting.Point("GateLight", new Vector3(57.5f, 2.6f, 0), Red, 1.6f, 7f, true);
            PuzzleKitLighting.Flicker(red, 0.4f, 0.6f);
            return tg;
        }

        static Transform Gate(float x, string name, bool raised)
        {
            Piece(null, new Vector3(x, 1.5f, -HALL + 0.08f), new Vector3(0.2f, 3f, 0.16f), "hazard_stripes");
            Piece(null, new Vector3(x, 1.5f, HALL - 0.08f), new Vector3(0.2f, 3f, 0.16f), "hazard_stripes");
            var bars = new GameObject(name + "_Bars").transform;
            bars.position = new Vector3(x, raised ? 2.3f : 0f, 0);
            var bc = bars.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.1f, 0); bc.size = new Vector3(0.1f, 2.2f, 2.84f);
            for (float z = -1.3f; z <= 1.31f; z += 0.2f)
                NoColCube("Bar", bars, new Vector3(0, 1.1f, z), new Vector3(0.05f, 2.2f, 0.05f), Mat("metal_rust", Vector2.one));
            NoColCube("Crossbar", bars, new Vector3(0, 0.3f, 0), new Vector3(0.06f, 0.08f, 2.8f), Mat("metal_rust", Vector2.one));
            NoColCube("Crossbar", bars, new Vector3(0, 1.9f, 0), new Vector3(0.06f, 0.08f, 2.8f), Mat("metal_rust", Vector2.one));
            return bars;
        }

        /// <summary>Number lock with N wheels, from combo_lock.obj. Returns the lock root.</summary>
        static GameObject ComboLock(Vector3 pos, Quaternion rot, string code, int wheelCount, string name, out ComboLockPuzzle lockP)
        {
            var go = Model("combo_lock");
            Paint(go, "LockHousing", Col("dark", Dark));
            var wheels = new List<(float x, ComboWheel w)>();
            for (int i = 0; i < 4; i++)
            {
                var wt = Find(go.transform, "Wheel_" + i);
                if (!wt) continue;
                var c = BoundsIn(go.transform, wt.GetComponent<Renderer>()).center;
                wheels.Add((c.x, null));
            }
            // keep the middle-most wheels when fewer are needed
            var keepX = wheels.Select(w => w.x).OrderBy(x => x).Skip((4 - wheelCount) / 2).Take(wheelCount).ToList();
            wheels.Clear();
            for (int i = 0; i < 4; i++)
            {
                var wt = Find(go.transform, "Wheel_" + i);
                if (!wt) continue;
                var c = BoundsIn(go.transform, wt.GetComponent<Renderer>()).center;
                if (!keepX.Contains(c.x)) { Object.DestroyImmediate(wt.gameObject); continue; }
                wt.GetComponent<Renderer>().sharedMaterial = Col("brass", Brass);
                var pivot = new GameObject("WheelPivot_" + i).transform;
                pivot.SetParent(go.transform, false);
                pivot.localPosition = c;
                wt.SetParent(pivot, true);
                const float apothem = 0.035f * 0.951f + 0.0015f;
                for (int k = 0; k < 10; k++)
                {
                    var q = Quaternion.Euler(-k * 36f, 0, 0);
                    var label = Text(pivot, q * (Vector3.back * apothem), k.ToString(), 0.2f, new Color(0.08f, 0.06f, 0.04f));
                    label.transform.localRotation = q;
                    label.rectTransform.sizeDelta = new Vector2(0.045f, 0.022f);
                }
                pivot.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.05f, 0.075f, 0.075f);
                wheels.Add((c.x, pivot.gameObject.AddComponent<ComboWheel>()));
            }
            lockP = go.AddComponent<ComboLockPuzzle>();
            lockP.puzzleName = name;
            lockP.code = code;
            lockP.wheels = wheels.OrderBy(w => w.x).Select(w => w.w).ToArray();
            go.transform.SetPositionAndRotation(pos, rot);
            return go;
        }

        static void Player(Vector3 pos, float yaw)
        {
            PuzzleKitGame.Player(pos, yaw, KitPlayer);
        }

        static void KitPlayer(Vector3 pos, float yaw)
        {
            var player = new GameObject("Player");
            player.transform.SetPositionAndRotation(pos + Vector3.up * 0.9f, Quaternion.Euler(0, yaw, 0));
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.7f; cc.radius = 0.25f; cc.center = Vector3.zero; cc.stepOffset = 0.35f;
            var camGO = new GameObject("Main Camera");
            camGO.tag = "MainCamera";
            camGO.transform.SetParent(player.transform, false);
            camGO.transform.localPosition = new Vector3(0, 0.7f, 0);
            var cam = camGO.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f; cam.fieldOfView = 70f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            camGO.AddComponent<AudioListener>();
            camGO.AddComponent<PlayerInteractor>();
            var fl = camGO.AddComponent<PlayerFlashlight>();
            fl.hasFlashlight = false;   // found in your locker (step 4)
            player.AddComponent<PuzzleKitDemoPlayer>().cameraPivot = camGO.transform;
            PuzzleKitLighting.AddPostProcessing(cam);
        }
    }
}
