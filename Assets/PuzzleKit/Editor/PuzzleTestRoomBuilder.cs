// PuzzleKit — PuzzleTestRoomBuilder.cs: Editor menu: PuzzleKit > Build Puzzle Test Room / Add Puzzle Test Room
//   To Open Scene.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static PuzzleKit.EditorTools.PuzzleKitDemoBuilder;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Menu: PuzzleKit > Build Puzzle Test Room.
    /// A bigger room styled after the PuzzleTest scene (herringbone walls, tiled wainscot, desk + shelf)
    /// with seven chained puzzles, ending at an exit door:
    ///   1. Read the log on the desk           -> fuses are in the desk drawer and on the bookshelf
    ///   2. Fuse box (2 fuses)                 -> power: lights flicker on, keypad wakes up
    ///   3. Levers in scratched order          -> keypad code appears on the wall
    ///   4. Keypad                             -> wall cabinet unlocks (Golden Idol)
    ///   5. Relic shelf RED / GOLD / RUST      -> safe key drops on the desk
    ///   6. Key on the safe                    -> safe opens, note inside
    ///   7. Stone tiles match the painting     -> lock combination appears
    ///   8. Number lock by the door            -> exit door opens. Walk out.
    /// </summary>
    public static class PuzzleTestRoomBuilder
    {
        const float X = 4.5f, Z = 3.5f, H = 3f, T = 0.2f, SPLIT = 1.1f;
        static readonly Color Brass = new Color(0.75f, 0.6f, 0.3f), Dark = new Color(0.12f, 0.12f, 0.12f),
            Bone = new Color(0.82f, 0.78f, 0.66f), Scratch = new Color(0.78f, 0.72f, 0.6f), Blood = new Color(0.62f, 0.05f, 0.03f);

        [MenuItem("PuzzleKit/Build Puzzle Test Room")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Init();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildContent();
            Directory.CreateDirectory($"{root}/Scenes");
            string path = $"{root}/Scenes/PuzzleKit_TestRoom.unity";
            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.SaveAssets();
            Debug.Log($"PuzzleKit: Puzzle Test Room saved to {path}. Press Play and start with the log on the desk.");
        }

        [MenuItem("PuzzleKit/Add Puzzle Test Room To Open Scene")]
        static void AddToOpenScene()
        {
            Init();
            PuzzleKitGame.BuildIntoOpenScene("PuzzleKit_TestRoom", new Vector3(0, 0, -300f), BuildContent);
            Debug.Log("PuzzleKit: test room added 300 m south of the origin (your lighting, player and post-processing were left alone). Use PuzzleKit > Move Player To Puzzle Wing to jump there.");
        }

        static void BuildContent()
        {

            Atmosphere();
            Room();
            Corridor();
            var power = PowerAndLamps();

            var desk = Desk(out var drawer);
            var log = Note(new Vector3(-0.32f, 0.79f, 2.95f), Quaternion.Euler(0, 12, 0), "Maintenance log",
                "Power's out again. I pulled the fuses so nobody touches the cabinet.\n\n" +
                "One is in my desk drawer. The other is up on the bookshelf.\n\n" +
                "The fuse box is on the west wall. Don't lose them this time.");

            var fuseBox = FuseBox(new Vector3(-X + 0.07f, 1.15f, -1.0f));
            var bookshelf = Bookshelf(new Vector3(-X + 0.16f, 0f, -2.75f));
            var keypad = Keypad(new Vector3(-X + 0.005f, 1.35f, 0.55f), Vector3.right);
            var cabinet = Cabinet(new Vector3(-X + 0.215f, 0f, 2.1f));
            var levers = Levers(new Vector3(X - 0.01f, 1.25f, -1.2f));
            Painting(new Vector3(X - 0.02f, 1.75f, 1.5f), new[] { 1, 3, 0, 2 });
            var tiles = Tiles(new Vector3(-2.2f, 1.45f, -Z + 0.01f), new[] { 1, 3, 0, 2 }, new[] { 0, 1, 1, 3 });
            var shelf = Shelf(new Vector3(0, 1.45f, Z - 0.15f));
            var safe = Safe(new Vector3(3.7f, 0.03f, 2.9f));
            var exit = ExitDoor(new Vector3(2.5f, 0f, -Z - T / 2));
            var combo = ComboLock(new Vector3(1.62f, 1.3f, -Z + 0.005f), "3917");
            Props();

            // Items
            var fuseA = Item("item_fuse", "fuse", "Fuse", Vector3.zero, Quaternion.Euler(0, 0, 90));
            fuseA.transform.SetParent(drawer.transform, false);
            fuseA.transform.localPosition = DrawerInside(drawer) + new Vector3(-0.08f, 0.016f, 0f);
            Item("item_fuse", "fuse", "Fuse", bookshelf.TransformPoint(new Vector3(0.22f, 1.381f, -0.03f)), bookshelf.rotation * Quaternion.Euler(0, 0, 90));
            Item("item_gem", "gem", "Red Gem", new Vector3(3.9f, 0.505f, -2.9f), Quaternion.Euler(0, 20, 0));
            Item("item_canister", "canister", "Rusty Canister", new Vector3(-3.85f, 0.005f, 3.1f), Quaternion.identity);
            var idol = Item("item_idol", "idol", "Golden Idol", cabinet.inside.position, cabinet.inside.rotation);
            var key = Item("key", "safe_key", "Safe Key", new Vector3(0.45f, 0.80f, 2.9f), Quaternion.Euler(90, 30, 0));
            key.gameObject.SetActive(false);

            // Chain everything with saved events
            UnityEventTools.AddPersistentListener(Ev(ref fuseBox.onSolved), power.PowerOn);
            UnityEventTools.AddBoolPersistentListener(Ev(ref power.onPowered), keypad.SetPowered, true);
            UnityEventTools.AddBoolPersistentListener(Ev(ref levers.puzzle.onSolved), levers.reveal.SetActive, true);
            UnityEventTools.AddPersistentListener(Ev(ref keypad.onSolved), cabinet.hinge.Open);
            UnityEventTools.AddBoolPersistentListener(Ev(ref shelf.onSolved), key.gameObject.SetActive, true);
            UnityEventTools.AddPersistentListener(Ev(ref safe.lockPuzzle.onSolved), safe.hinge.Open);
            UnityEventTools.AddBoolPersistentListener(Ev(ref tiles.puzzle.onSolved), tiles.reveal.SetActive, true);
            UnityEventTools.AddPersistentListener(Ev(ref combo.onSolved), exit.Open);

            var start = new GameObject(PuzzleKitGame.WingStartName).transform;
            start.position = new Vector3(0, 0, -2.4f);
            if (PuzzleKitGame.IntoOpenScene) power.changeAmbient = false;   // don't darken the host scene
            else Player(new Vector3(0, 0, -2.4f));
        }

        // ================================================================ helpers

        internal static void NoCol(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
        }

        internal static Bounds BoundsIn(Transform space, Renderer r)
        {
            var wb = r.bounds;
            var b = new Bounds(space.InverseTransformPoint(wb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? wb.min.x : wb.max.x, (i & 2) == 0 ? wb.min.y : wb.max.y, (i & 4) == 0 ? wb.min.z : wb.max.z);
                b.Encapsulate(space.InverseTransformPoint(c));
            }
            return b;
        }

        /// <summary>
        /// Makes a hinge pivot on the side of 'door' opposite its knob/handle (OBJ import can mirror X,
        /// so this measures instead of assuming), re-parents the door + knob + extras, adds a HingeOpener
        /// that swings outward (towards local -Z).
        /// </summary>
        internal static HingeOpener MakeHinge(GameObject model, string door, string knob, string[] extras, float angle)
        {
            var d = Find(model.transform, door);
            var k = knob != null ? Find(model.transform, knob) : null;
            var db = BoundsIn(model.transform, d.GetComponent<Renderer>());
            bool hingeAtMax = !k || BoundsIn(model.transform, k.GetComponent<Renderer>()).center.x < db.center.x;
            var pivot = new GameObject(door + "_Pivot").transform;
            pivot.SetParent(model.transform, false);
            pivot.localPosition = new Vector3(hingeAtMax ? db.max.x : db.min.x, db.center.y, db.center.z);
            d.SetParent(pivot, true);
            if (k) k.SetParent(pivot, true);
            if (extras != null) foreach (var e in extras) { var t = Find(model.transform, e); if (t) t.SetParent(pivot, true); }
            d.gameObject.AddComponent<BoxCollider>();
            var h = pivot.gameObject.AddComponent<HingeOpener>();
            h.openRotation = new Vector3(0, hingeAtMax ? -angle : angle, 0);
            h.openOnInteract = false;
            return h;
        }

        internal static void Piece(Transform parent, Vector3 center, Vector3 size, string tex)
        {
            bool flat = size.y < Mathf.Min(size.x, size.z);
            var tiling = flat ? new Vector2(Tile(size.x), Tile(size.z)) : new Vector2(Tile(Mathf.Max(size.x, size.z)), Tile(size.y));
            Cube(tex, parent, center, size, Mat(tex, tiling));
        }

        /// <summary>A stretch of wall: tiled wainscot below SPLIT, herringbone above, wood trim between.</summary>
        static void WallSpan(Transform room, bool alongX, float fixedC, float a0, float a1, float y0, float y1)
        {
            float len = a1 - a0, mid = (a0 + a1) / 2;
            Vector3 C(float y) => alongX ? new Vector3(mid, y, fixedC) : new Vector3(fixedC, y, mid);
            Vector3 S(float h, float depth) => alongX ? new Vector3(len, h, depth) : new Vector3(depth, h, len);
            if (y0 < SPLIT) { float yb = Mathf.Min(y1, SPLIT); Piece(room, C((y0 + yb) / 2), S(yb - y0, T), "floor_tile_dirty"); }
            if (y1 > SPLIT) { float ya = Mathf.Max(y0, SPLIT); Piece(room, C((ya + y1) / 2), S(y1 - ya, T), "wood_herringbone"); }
            if (y0 < SPLIT && y1 > SPLIT) NoColCube("Trim", room, C(SPLIT), S(0.05f, T + 0.04f), Mat("wood_dark", Vector2.one));
            if (y0 <= 0.01f) NoColCube("Skirting", room, C(0.06f), S(0.12f, T + 0.03f), Mat("wood_dark", Vector2.one));
        }

        internal static GameObject NoColCube(string name, Transform p, Vector3 pos, Vector3 size, Material m)
        {
            var g = Cube(name, p, pos, size, m); NoCol(g); return g;
        }

        internal static void Arrow(Transform parent, Vector3 localPos, int dir, float scale, Material m)
        {
            var a = new GameObject("Arrow").transform;
            a.SetParent(parent, false);
            a.localPosition = localPos;
            a.localRotation = Quaternion.Euler(0, 0, dir * 90f);
            a.localScale = Vector3.one * scale;
            NoColCube("Shaft", a, new Vector3(0, -0.012f, 0), new Vector3(0.016f, 0.06f, 0.006f), m);
            var head = NoColCube("Head", a, new Vector3(0, 0.024f, 0), new Vector3(0.034f, 0.034f, 0.006f), m);
            head.transform.localRotation = Quaternion.Euler(0, 0, 45);
        }

        internal static InspectNote Note(Vector3 pos, Quaternion rot, string title, string body)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Note_" + title.Replace(' ', '_');
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = new Vector3(0.15f, 0.004f, 0.2f);
            go.GetComponent<Renderer>().sharedMaterial = Mat("paper_old", Vector2.one);
            var n = go.AddComponent<InspectNote>();
            n.title = title; n.body = body;
            return n;
        }

        internal static PuzzleItem Item(string model, string id, string display, Vector3 pos, Quaternion rot)
        {
            var go = Model(model);
            go.name = "Item_" + display.Replace(' ', '_');
            switch (model)
            {
                case "item_gem": foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Col("gem", new Color(0.65f, 0.06f, 0.05f)); break;
                case "item_canister": Paint(go, "Canister", Mat("metal_rust", Vector2.one)); Paint(go, "CanisterCap", Col("brass", Brass)); break;
                case "item_fuse": Paint(go, "FuseBody", Col("glass", new Color(0.7f, 0.75f, 0.65f))); Paint(go, "FuseCaps", Col("brass", Brass)); break;
                default: foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Col("brass", Brass); break;
            }
            FitBox(go, 0.06f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var item = go.AddComponent<PuzzleItem>();
            item.itemId = id; item.displayName = display;
            item.startKinematic = true;   // stays exactly where placed until picked up
            go.transform.SetPositionAndRotation(pos, rot);
            return item;
        }

        // ================================================================ room

        static void Atmosphere()
        {
            PuzzleKitLighting.Atmosphere(new Color(0.035f, 0.03f, 0.028f), 0.085f);
            var lampBox = NoColCube("EmergencyLamp", new GameObject("Emergency").transform, new Vector3(-X + 0.05f, 2.45f, -1.0f),
                new Vector3(0.06f, 0.1f, 0.18f), Col("led", Blood, true));
            var em = PuzzleKitLighting.Point("EmergencyLight", new Vector3(-4.1f, 2.4f, -1.0f), new Color(0.95f, 0.14f, 0.07f), 1.3f, 6.5f, true);
            PuzzleKitLighting.Flicker(em, 0.3f, 0.35f, lampBox.GetComponent<Renderer>());
        }

        static void Room()
        {
            var room = new GameObject("Room").transform;
            Piece(room, new Vector3(0, -T / 2, 0), new Vector3(2 * X, T, 2 * Z), "floor_tile_dirty");
            Piece(room, new Vector3(0, H + T / 2, 0), new Vector3(2 * X, T, 2 * Z), "ceiling_tiles");
            WallSpan(room, true, Z + T / 2, -X - T, X + T, 0, H);                 // north
            WallSpan(room, false, X + T / 2, -Z, Z, 0, H);                        // east
            WallSpan(room, false, -X - T / 2, -Z, Z, 0, H);                       // west
            WallSpan(room, true, -Z - T / 2, -X - T, 1.96f, 0, H);                // south, left of door
            WallSpan(room, true, -Z - T / 2, 3.04f, X + T, 0, H);                 // south, right of door
            WallSpan(room, true, -Z - T / 2, 1.96f, 3.04f, 2.18f, H);             // above door
        }

        static void Corridor()
        {
            var c = new GameObject("ExitCorridor").transform;
            float z0 = -Z - T, z1 = -Z - 3.2f, x0 = 1.96f, x1 = 3.04f, mid = (z0 + z1) / 2, len = z0 - z1;
            Piece(c, new Vector3(2.5f, -T / 2, mid), new Vector3(x1 - x0 + 0.4f, T, len), "concrete_wall");
            Piece(c, new Vector3(2.5f, 2.3f, mid), new Vector3(x1 - x0 + 0.4f, T, len), "concrete_wall");
            Piece(c, new Vector3(x0 - T / 2, 1.1f, mid), new Vector3(T, 2.2f, len), "brick_dark");
            Piece(c, new Vector3(x1 + T / 2, 1.1f, mid), new Vector3(T, 2.2f, len), "brick_dark");
            Piece(c, new Vector3(2.5f, 1.1f, z1 - T / 2), new Vector3(x1 - x0, 2.2f, T), "brick_dark");
            var exitL = PuzzleKitLighting.Point("ExitLight", new Vector3(2.5f, 1.9f, z1 + 0.6f), new Color(0.55f, 1f, 0.6f), 1.4f, 4f, true);
            PuzzleKitLighting.Flicker(exitL, 0.15f, 0.2f);
            var sign = new GameObject("ExitSign").transform;
            sign.SetPositionAndRotation(new Vector3(2.5f, 1.8f, z1 + 0.01f), Quaternion.LookRotation(Vector3.back));
            Text(sign, Vector3.zero, "EXIT", 2.4f, new Color(0.4f, 1f, 0.5f));
            Note(new Vector3(2.5f, 0.9f, z1 + 0.05f), Quaternion.Euler(-90, 0, 0), "You escaped",
                "Puzzle Test Room complete.\n\nFuses, levers, keypad, relic shelf, safe, stone tiles, number lock.\n\nNice work.");
        }

        static PowerGroup PowerAndLamps()
        {
            var warm = new Color(1f, 0.8f, 0.55f);
            var lamp = Model("lamp");
            lamp.transform.position = new Vector3(0, 3.0f, 0.2f);
            foreach (Transform c in lamp.transform) c.localPosition += Vector3.down * 0.5f;   // pivot at the ceiling so it swings
            Paint(lamp, "LampCord", Col("dark", Dark));
            Paint(lamp, "LampShade", Mat("metal_rust", Vector2.one));
            Paint(lamp, "LampBulb", Col("bulb", warm, true));
            lamp.AddComponent<LampSway>();
            var bulb = Find(lamp.transform, "LampBulb");

            var main = PuzzleKitLighting.Point("CeilingLight", new Vector3(0, 2.38f, 0.2f), warm, 2.4f, 11f, true, lamp.transform);
            PuzzleKitLighting.Flicker(main, 0.06f, 0.06f, bulb ? bulb.GetComponent<Renderer>() : null, true);
            var desk = PuzzleKitLighting.Spot("DeskSpot", new Vector3(0, 2.75f, 2.2f), new Vector3(0, 1.0f, 3.25f), new Color(1f, 0.86f, 0.62f), 3.2f, 4.5f, 78f, true);
            var paint = PuzzleKitLighting.Spot("PictureLight", new Vector3(X - 0.6f, 2.8f, 1.5f), new Vector3(X - 0.02f, 1.75f, 1.5f), new Color(1f, 0.9f, 0.7f), 2.6f, 3f, 46f, true);
            var levers = PuzzleKitLighting.Spot("LeverSpot", new Vector3(X - 1.4f, 2.85f, -1.2f), new Vector3(X, 1.3f, -1.2f), warm, 2.2f, 3.6f, 62f, true);
            var south = PuzzleKitLighting.Spot("SouthWallSpot", new Vector3(0, 2.85f, -2.0f), new Vector3(0, 1.2f, -Z), warm, 1.8f, 5.5f, 115f, true);
            var safeFill = PuzzleKitLighting.Point("SafeFill", new Vector3(3.0f, 1.3f, 2.2f), new Color(0.85f, 0.85f, 0.95f), 0.7f, 2.5f, false);
            var west = PuzzleKitLighting.Point("WestFill", new Vector3(-3.6f, 2.2f, 0.6f), new Color(0.75f, 0.85f, 1f), 0.8f, 3.5f, false);

            var power = new GameObject("Power").AddComponent<PowerGroup>();
            power.lights = new[] { main, desk, paint, levers, south, safeFill, west };
            power.glowRenderers = bulb ? new[] { bulb.GetComponent<Renderer>() } : new Renderer[0];
            power.enableOnPower = new GameObject[0];
            return power;
        }

        // ================================================================ furniture

        static GameObject Desk(out GameObject drawer)
        {
            var desk = Model("desk");
            desk.transform.position = new Vector3(0, 0, Z - 0.42f);
            Paint(desk, "DeskBody", Mat("wood_dark", Vector2.one));
            Paint(desk, "DeskDrawer", Mat("wood_dark", Vector2.one));
            Paint(desk, "DrawerKnob", Col("brass", Brass));
            var body = Find(desk.transform, "DeskBody").gameObject;
            var top = body.AddComponent<BoxCollider>(); top.center = new Vector3(0, 0.76f, 0); top.size = new Vector3(1.3f, 0.05f, 0.65f);
            var low = body.AddComponent<BoxCollider>(); low.center = new Vector3(0, 0.3f, 0); low.size = new Vector3(1.3f, 0.6f, 0.6f);

            drawer = Find(desk.transform, "DeskDrawer").gameObject;
            var knob = Find(desk.transform, "DrawerKnob");
            if (knob) knob.SetParent(drawer.transform, true);
            // Collider on the drawer front only, so the fuse inside can be clicked once it's open.
            var dbnd = BoundsIn(drawer.transform, drawer.GetComponent<Renderer>());
            var front = drawer.AddComponent<BoxCollider>();
            front.center = new Vector3(dbnd.center.x, dbnd.center.y, dbnd.min.z + 0.015f);
            front.size = new Vector3(dbnd.size.x, dbnd.size.y, 0.03f);
            var slide = drawer.AddComponent<HingeOpener>();
            slide.mode = HingeOpener.Mode.Slide;
            slide.openOffset = new Vector3(0, 0, -0.42f);
            slide.duration = 0.45f;
            slide.openOnInteract = true;

            var chair = Model("chair");
            chair.transform.SetPositionAndRotation(new Vector3(0.2f, 0, Z - 1.2f), Quaternion.Euler(0, 165, 0));
            Paint(chair, "Chair", Mat("wood_dark", Vector2.one));
            FitBox(chair);
            return desk;
        }

        static Vector3 DrawerInside(GameObject drawer)
        {
            var b = BoundsIn(drawer.transform, drawer.GetComponent<Renderer>());
            return new Vector3(b.center.x, b.min.y + 0.015f, b.center.z - 0.10f);
        }

        static Transform Bookshelf(Vector3 pos)
        {
            var go = Model("bookshelf");
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.left));
            Paint(go, "Bookshelf", Mat("wood_dark", Vector2.one));
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(0, 0.9f, 0.1f); bc.size = new Vector3(0.93f, 1.8f, 0.12f);
            return go.transform;
        }

        static void Props()
        {
            var p = new GameObject("Props").transform;
            foreach (var (pos, yaw, s) in new[] { (new Vector3(3.9f, 0, -2.9f), 0f, 1f), (new Vector3(3.95f, 0, -2.25f), 22f, 0.8f) })
            {
                var c = Model("crate", p);
                c.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
                c.transform.localScale = Vector3.one * s;
                Paint(c, "Crate", Mat("wood_planks", Vector2.one));
                FitBox(c);
            }
            // A second, decoy painting-free wall clue: scratches near the tiles
            var hint = new GameObject("TileHint").transform;
            hint.SetPositionAndRotation(new Vector3(-2.2f, 1.05f, -Z + 0.01f), Quaternion.LookRotation(Vector3.back));
            Text(hint, Vector3.zero, "TURN THE STONES AS THE PICTURE SHOWS", 0.9f, Scratch);
        }

        // ================================================================ puzzles

        static ItemSlotPuzzle FuseBox(Vector3 pos)
        {
            var go = Model("fusebox");
            Paint(go, "FuseHousing", Mat("metal_painted_green", Vector2.one));
            Paint(go, "FuseDoor", Mat("metal_painted_green", Vector2.one));
            Paint(go, "FuseSockets", Col("dark", Dark));
            Paint(go, "FuseDoorKnob", Col("dark", Dark));
            Paint(go, "FuseLamp", Col("led", Blood, true));
            var door = MakeHinge(go, "FuseDoor", "FuseDoorKnob", null, 115);
            door.openOnInteract = true;
            door.duration = 0.6f;

            var puzzle = go.AddComponent<ItemSlotPuzzle>();
            puzzle.puzzleName = "Fuse Box";
            puzzle.solvedMessage = "Power restored.";
            puzzle.failWhenFullAndWrong = false;
            var lamp = Find(go.transform, "FuseLamp");
            puzzle.statusLight = lamp ? lamp.GetComponent<Renderer>() : null;
            var slots = new List<ItemSlot>();
            foreach (var x in new[] { -0.07f, 0.07f })
            {
                var s = new GameObject("FuseSocket").transform;
                s.SetParent(go.transform, false);
                s.localPosition = new Vector3(x, 0.3f, 0.0f);
                var trig = s.gameObject.AddComponent<BoxCollider>();
                trig.isTrigger = true; trig.size = new Vector3(0.07f, 0.16f, 0.06f);
                var snap = new GameObject("Snap").transform;
                snap.SetParent(s, false); snap.localPosition = new Vector3(0, -0.05f, 0);
                var slot = s.gameObject.AddComponent<ItemSlot>();
                slot.correctItemId = "fuse"; slot.onlyAcceptCorrect = true; slot.snapPoint = snap;
                slot.prompt = "Empty fuse socket";
                slots.Add(slot);
            }
            puzzle.slots = slots.ToArray();
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.left));
            var label = new GameObject("Label").transform;
            label.SetParent(go.transform, false);
            label.localPosition = new Vector3(0, 0.56f, -0.01f);
            Text(label, Vector3.zero, "MAINS", 0.7f, Bone);
            return puzzle;
        }

        static KeypadPuzzle Keypad(Vector3 pos, Vector3 intoRoom)
        {
            var mount = Mount("Puzzle_Keypad", pos, intoRoom);
            var go = Model("keypad", mount);
            Paint(go, "KeypadHousing", Col("dark", Dark));
            Paint(go, "KeypadFace", Mat("keypad_face", Vector2.one));
            Paint(go, "KeypadScreen", Col("screen", new Color(0.05f, 0.18f, 0.08f)));
            var lightT = Find(go.transform, "KeypadLight");
            if (lightT) lightT.GetComponent<Renderer>().sharedMaterial = Col("led", Blood, true);

            var pad = go.AddComponent<KeypadPuzzle>();
            pad.puzzleName = "Keypad";
            pad.code = "0451";
            pad.startPowered = false;
            pad.solvedMessage = "Something unlocked across the room.";
            pad.failMessage = "Wrong code.";
            pad.statusLight = lightT ? lightT.GetComponent<Renderer>() : null;
            pad.display = Text(go.transform, new Vector3(0, 0.075f, -0.0045f), "", 0.3f, new Color(0.4f, 1f, 0.5f));
            pad.display.rectTransform.sizeDelta = new Vector2(0.1f, 0.03f);

            string[,] keys = { { "1", "2", "3" }, { "4", "5", "6" }, { "7", "8", "9" }, { "C", "0", "E" } };
            float[] colU = { 34 / 128f, 64 / 128f, 94 / 128f };
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 3; c++)
                {
                    float v = 1f - (25 + r * 28) / 128f;
                    var b = new GameObject("Key_" + keys[r, c]);
                    b.transform.SetParent(go.transform, false);
                    b.transform.localPosition = new Vector3(-0.06f + colU[c] * 0.12f, -0.10f + v * 0.15f, -0.006f);
                    b.AddComponent<BoxCollider>().size = new Vector3(0.024f, 0.022f, 0.006f);
                    var kb = b.AddComponent<KeypadButton>();
                    kb.key = keys[r, c][0]; kb.keypad = pad;
                    var label = Text(b.transform, new Vector3(0, 0, -0.0035f), keys[r, c], 0.14f, new Color(0.1f, 0.1f, 0.1f));
                    label.rectTransform.sizeDelta = new Vector2(0.024f, 0.022f);
                }
            return pad;
        }

        struct CabinetRig { public HingeOpener hinge; public Transform inside; }

        static CabinetRig Cabinet(Vector3 pos)
        {
            var go = Model("wall_cabinet");
            Paint(go, "CabinetShell", Mat("wood_dark", Vector2.one));
            Paint(go, "CabinetDoor", Mat("wood_dark", Vector2.one));
            Paint(go, "CabinetKnob", Col("brass", Brass));
            var hinge = MakeHinge(go, "CabinetDoor", "CabinetKnob", null, 105);
            hinge.lockedMessage = "It won't budge. A wire runs from the lock to the keypad.";
            var shell = Find(go.transform, "CabinetShell").gameObject;
            var bc = shell.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.47f, 0.2f); bc.size = new Vector3(0.66f, 0.94f, 0.04f);
            var inside = new GameObject("Inside").transform;
            inside.SetParent(go.transform, false);
            inside.localPosition = new Vector3(0, 0.432f, 0.0f);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.left));
            return new CabinetRig { hinge = hinge, inside = inside };
        }

        struct RevealRig<TP> { public TP puzzle; public GameObject reveal; }

        static RevealRig<LeverSequencePuzzle> Levers(Vector3 pos)
        {
            var mount = Mount("Puzzle_Levers", pos, Vector3.left);
            var puzzle = mount.gameObject.AddComponent<LeverSequencePuzzle>();
            puzzle.puzzleName = "Lever Sequence";
            puzzle.correctOrder = new[] { 2, 0, 1 };
            puzzle.solvedMessage = "Something clicked. Numbers bleed through the wallpaper.";
            puzzle.failMessage = "The levers snap back up.";
            string[] scratch = { "II", "III", "I" };
            var list = new List<PuzzleLever>();
            for (int i = 0; i < 3; i++)
            {
                var go = Model("lever", mount);
                go.name = "Lever_" + i;
                go.transform.localPosition = new Vector3((i - 1) * 0.45f, 0, 0);
                Paint(go, "LeverBase", Mat("metal_rust", Vector2.one));
                Paint(go, "LeverHandle", Col("dark", Dark));
                FitBox(go, 0.1f);
                var lever = go.AddComponent<PuzzleLever>();
                lever.handle = Find(go.transform, "LeverHandle");
                list.Add(lever);
                Text(go.transform, new Vector3(0, 0.25f, -0.01f), scratch[i], 1.2f, Scratch);
            }
            puzzle.levers = list.ToArray();
            var code = Text(mount, new Vector3(0, 0.8f, -0.01f), "0451", 3f, Blood);
            code.gameObject.SetActive(false);
            return new RevealRig<LeverSequencePuzzle> { puzzle = puzzle, reveal = code.gameObject };
        }

        static void Painting(Vector3 pos, int[] arrows)
        {
            var mount = Mount("Painting", pos, Vector3.left);
            var go = Model("painting", mount);
            Paint(go, "Frame", Col("frame", new Color(0.42f, 0.32f, 0.14f)));
            Paint(go, "Canvas", Mat("painting_canvas", Vector2.one));
            var m = Col("bone", Bone);
            Vector3[] spots = { new Vector3(-0.17f, 0.13f, -0.012f), new Vector3(0.17f, 0.13f, -0.012f), new Vector3(-0.17f, -0.13f, -0.012f), new Vector3(0.17f, -0.13f, -0.012f) };
            for (int i = 0; i < 4; i++) Arrow(go.transform, spots[i], arrows[i], 1.6f, m);
            go.AddComponent<BoxCollider>().size = new Vector3(0.9f, 0.7f, 0.04f);
            var it = go.AddComponent<Interactable>();
            it.icon = IconType.Inspect; it.prompt = "Four pale arrows painted over a hillside";
        }

        static RevealRig<RotationPuzzle> Tiles(Vector3 pos, int[] target, int[] start)
        {
            var mount = Mount("Puzzle_StoneTiles", pos, Vector3.forward);
            var puzzle = mount.gameObject.AddComponent<RotationPuzzle>();
            puzzle.puzzleName = "Stone Tiles";
            puzzle.targetStates = target;
            puzzle.solvedMessage = "The stones grind into place. Numbers appear above them.";
            var m = Col("bone", Bone);
            Vector3[] spots = { new Vector3(-0.125f, 0.125f, 0), new Vector3(0.125f, 0.125f, 0), new Vector3(-0.125f, -0.125f, 0), new Vector3(0.125f, -0.125f, 0) };
            var tiles = new List<RotateTile>();
            for (int i = 0; i < 4; i++)
            {
                var t = Model("rotate_tile", mount);
                t.name = "Tile_" + i;
                t.transform.localPosition = spots[i];
                Paint(t, "TilePlate", Mat("concrete_wall", Vector2.one));
                Arrow(t.transform, new Vector3(0, 0, -0.008f), 0, 1.6f, m);
                t.AddComponent<BoxCollider>().size = new Vector3(0.2f, 0.2f, 0.03f);
                var rt = t.AddComponent<RotateTile>();
                rt.startState = start[i];
                tiles.Add(rt);
            }
            puzzle.tiles = tiles.ToArray();
            var code = Text(mount, new Vector3(0, 0.42f, -0.01f), "3 9 1 7", 2.2f, Blood);
            code.gameObject.SetActive(false);
            return new RevealRig<RotationPuzzle> { puzzle = puzzle, reveal = code.gameObject };
        }

        static ItemSlotPuzzle Shelf(Vector3 pos)
        {
            var mount = Mount("Puzzle_RelicShelf", pos, Vector3.back);
            var m = Mat("wood_dark", Vector2.one);
            Cube("Board", mount, Vector3.zero, new Vector3(1.4f, 0.05f, 0.3f), m);
            NoColCube("BracketL", mount, new Vector3(-0.55f, -0.1f, 0.05f), new Vector3(0.04f, 0.2f, 0.2f), m);
            NoColCube("BracketR", mount, new Vector3(0.55f, -0.1f, 0.05f), new Vector3(0.04f, 0.2f, 0.2f), m);
            var puzzle = mount.gameObject.AddComponent<ItemSlotPuzzle>();
            puzzle.puzzleName = "Relic Shelf";
            puzzle.solvedMessage = "Something metal drops onto the desk.";
            puzzle.failMessage = "Nothing happens. Wrong order?";
            string[] order = { "gem", "idol", "canister" };
            var slots = new List<ItemSlot>();
            for (int i = 0; i < 3; i++)
            {
                var ped = Model("pedestal", mount);
                ped.name = "Slot_" + order[i];
                ped.transform.localPosition = new Vector3((i - 1) * 0.45f, 0.025f, 0);
                Paint(ped, "Pedestal", Mat("wood_dark", Vector2.one));
                Paint(ped, "SlotMark", Col("brass", Brass));
                var trig = ped.AddComponent<BoxCollider>();
                trig.isTrigger = true; trig.center = new Vector3(0, 0.09f, 0); trig.size = new Vector3(0.16f, 0.18f, 0.16f);
                var snap = new GameObject("Snap").transform;
                snap.SetParent(ped.transform, false); snap.localPosition = new Vector3(0, 0.052f, 0);
                var slot = ped.AddComponent<ItemSlot>();
                slot.correctItemId = order[i]; slot.snapPoint = snap; slot.prompt = "Empty pedestal";
                slots.Add(slot);
            }
            puzzle.slots = slots.ToArray();
            Text(mount, new Vector3(0, 0.55f, 0.14f), "RED   ·   GOLD   ·   RUST", 1.4f, Scratch);
            return puzzle;
        }

        struct SafeRig { public HingeOpener hinge; public KeyLock lockPuzzle; }

        static SafeRig Safe(Vector3 pos)
        {
            var go = Model("safe_v2");
            Paint(go, "SafeBody", Mat("metal_safe", Vector2.one));
            Paint(go, "SafeDoor", Mat("metal_safe", Vector2.one));
            Paint(go, "SafeDial", Col("brass", Brass));
            Paint(go, "SafeHandle", Col("dark", Dark));
            var dial = Find(go.transform, "SafeDial");
            var hinge = MakeHinge(go, "SafeDoor", "SafeDial", new[] { "SafeHandle" }, 110);
            hinge.lockedMessage = "";   // the dial handles feedback

            var body = Find(go.transform, "SafeBody").gameObject;
            var bc = body.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 0.33f, 0.47f); bc.size = new Vector3(0.6f, 0.66f, 0.1f);

            var lc = dial.gameObject.AddComponent<BoxCollider>();
            lc.size = Vector3.Max(lc.size * 1.6f, new Vector3(0.13f, 0.28f, 0.06f));
            lc.center = new Vector3(lc.center.x, lc.center.y - 0.08f, lc.center.z);
            var kl = dial.gameObject.AddComponent<KeyLock>();
            kl.puzzleName = "Safe";
            kl.requiredItemId = "safe_key";
            kl.lockedPrompt = "Locked. There's a keyhole under the dial.";
            kl.solvedMessage = "The safe swings open.";

            var note = Note(Vector3.zero, Quaternion.identity, "Scrawled note",
                "The painting in the east wall points the way.\n\nTurn the stones by the door the same way and the lock's numbers will show.");
            note.transform.SetParent(go.transform, false);
            note.transform.localPosition = new Vector3(0, 0.055f, 0.27f);
            note.transform.localRotation = Quaternion.Euler(0, 8, 0);

            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.forward));
            return new SafeRig { hinge = hinge, lockPuzzle = kl };
        }

        static HingeOpener ExitDoor(Vector3 pos)
        {
            var go = Model("exit_door");
            Paint(go, "DoorFrame", Mat("wood_dark", Vector2.one));
            Paint(go, "DoorPanel", Mat("wood_door", Vector2.one));
            Paint(go, "DoorHandle", Col("brass", Brass));
            var hinge = MakeHinge(go, "DoorPanel", "DoorHandle", null, 100);
            hinge.duration = 1.6f;
            hinge.lockedMessage = "Locked tight. There's a number lock beside it.";
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.back));
            return hinge;
        }

        static ComboLockPuzzle ComboLock(Vector3 pos, string code)
        {
            var go = Model("combo_lock");
            Paint(go, "LockHousing", Col("dark", Dark));
            var wheels = new List<(float x, ComboWheel w)>();
            for (int i = 0; i < 4; i++)
            {
                var wt = Find(go.transform, "Wheel_" + i);
                if (!wt) continue;
                wt.GetComponent<Renderer>().sharedMaterial = Col("brass", Brass);
                var c = BoundsIn(go.transform, wt.GetComponent<Renderer>()).center;
                var pivot = new GameObject("WheelPivot_" + i).transform;
                pivot.SetParent(go.transform, false);
                pivot.localPosition = c;
                wt.SetParent(pivot, true);
                const float apothem = 0.035f * 0.951f + 0.0015f;
                for (int k = 0; k < 10; k++)
                {
                    var rot = Quaternion.Euler(-k * 36f, 0, 0);
                    var label = Text(pivot, rot * (Vector3.back * apothem), k.ToString(), 0.2f, new Color(0.08f, 0.06f, 0.04f));
                    label.transform.localRotation = rot;
                    label.rectTransform.sizeDelta = new Vector2(0.045f, 0.022f);
                }
                pivot.gameObject.AddComponent<BoxCollider>().size = new Vector3(0.048f, 0.075f, 0.075f);
                wheels.Add((c.x, pivot.gameObject.AddComponent<ComboWheel>()));
            }
            var lockP = go.AddComponent<ComboLockPuzzle>();
            lockP.puzzleName = "Number Lock";
            lockP.code = code;
            lockP.solvedMessage = "Click. The exit door unlocks!";
            lockP.wheels = wheels.OrderBy(w => w.x).Select(w => w.w).ToArray();   // left to right as seen from the front
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.back));
            return lockP;
        }

        static void Player(Vector3 pos)
        {
            PuzzleKitGame.Player(pos, 0f, (p, yaw) => KitPlayer(p));
            if (Object.FindAnyObjectByType<global::PlayerInteract>())
                PuzzleKitGame.PlaceGameFlashlight(new Vector3(0.3f, 0.79f, 2.75f), Quaternion.Euler(0, 70, 90));   // on the desk
        }

        static void KitPlayer(Vector3 pos)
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
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            camGO.AddComponent<AudioListener>();
            camGO.AddComponent<PlayerInteractor>();
            camGO.AddComponent<PlayerFlashlight>();
            player.AddComponent<PuzzleKitDemoPlayer>().cameraPivot = camGO.transform;
            PuzzleKitLighting.AddPostProcessing(cam);
        }
    }
}
