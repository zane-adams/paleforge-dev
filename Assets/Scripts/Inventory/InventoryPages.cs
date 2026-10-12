using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The Map tab of the inventory. Draws the rooms (MapRoom) of the area you're in as a 2D plan,
// once you've picked up that area's map: blue = been there, see-through = not yet,
// red marks = locked doors you've seen, and an arrow for you.
// Drag with the mouse (or the left stick) to move it, scroll (or L2 / R2) to zoom. R / F (d-pad up / down) changes floor.
public class MapPage
{
    static readonly Color Explored = new Color(0.2f, 0.42f, 0.85f, 0.55f);
    static readonly Color ExploredEdge = new Color(0.6f, 0.8f, 1f, 0.9f);
    static readonly Color Here = new Color(0.35f, 0.62f, 1f, 0.8f);
    static readonly Color Unexplored = new Color(0.6f, 0.62f, 0.66f, 0.1f);
    static readonly Color UnexploredEdge = new Color(0.72f, 0.72f, 0.74f, 0.35f);
    static readonly Color LockedDoor = new Color(0.95f, 0.22f, 0.18f, 1f);
    static readonly Color OpenDoor = new Color(0.75f, 0.9f, 1f, 0.9f);
    const float MinZoom = 1f, MaxZoom = 5f;

    private readonly RectTransform root, frame, content;
    private readonly Text areaTitle, floorText, roomText, emptyText;
    private readonly RawImage arrow;
    private readonly Font font;
    private readonly List<GameObject> drawn = new List<GameObject>();
    private readonly List<KeyValuePair<MapRoom, Image>> fills = new List<KeyValuePair<MapRoom, Image>>();
    private readonly List<RectTransform> edges = new List<RectTransform>();   // kept 2px thick at any zoom
    private readonly List<RectTransform> labels = new List<RectTransform>();  // kept the same size at any zoom
    private string area;
    private int floor;
    private Vector2 worldCentre;
    private float scale = 1f;
    private float turn;          // degrees the whole map is turned (from the rooms' Map Turn)
    private float zoom = 1f;
    private Vector2 pan;
    private bool dragging;
    private Vector2 lastMouse;

    public MapPage(Transform parent, Font f, Color accent, Color line, Color dim)
    {
        font = f;
        root = UIUtil.Rect("Map Page", parent);
        UIUtil.Stretch(root);

        frame = UIUtil.Box("Map", root, line, new Color(0f, 0.01f, 0.03f, 0.45f), 1f);
        UIUtil.Place(frame, 120f, 146f, 1180f, 744f);
        frame.gameObject.AddComponent<RectMask2D>();
        content = UIUtil.Rect("Plan", frame);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(0.5f, 0.5f);
        content.sizeDelta = Vector2.zero;

        arrow = UIUtil.Raw("You", frame);
        arrow.texture = ArrowTexture();
        arrow.color = new Color(1f, 0.85f, 0.3f);
        arrow.rectTransform.anchorMin = arrow.rectTransform.anchorMax = arrow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        arrow.rectTransform.sizeDelta = new Vector2(30f, 30f);

        emptyText = UIUtil.Text("Empty", frame, f, 26, dim, TextAnchor.MiddleCenter);
        UIUtil.Stretch(emptyText.rectTransform, 40f);

        // side panel: area, floor, where you are, key
        RectTransform side = UIUtil.Box("Legend", root, line, new Color(0.02f, 0.02f, 0.02f, 0.55f), 1f);
        UIUtil.Place(side, 1340f, 146f, 460f, 744f);
        areaTitle = UIUtil.Text("Area", side, f, 34, accent, TextAnchor.UpperLeft);
        UIUtil.Bold(areaTitle);
        UIUtil.Place(areaTitle.rectTransform, 30f, 24f, 400f, 90f);
        floorText = UIUtil.Text("Floor", side, f, 24, dim, TextAnchor.UpperLeft);
        UIUtil.Place(floorText.rectTransform, 30f, 120f, 400f, 34f);
        roomText = UIUtil.Text("Room", side, f, 24, new Color(0.9f, 0.89f, 0.85f), TextAnchor.UpperLeft);
        UIUtil.Place(roomText.rectTransform, 30f, 170f, 400f, 70f);

        float y = 520f;
        Key(side, "Explored", Explored, ExploredEdge, ref y, false);
        Key(side, "Not explored", Unexplored, UnexploredEdge, ref y, false);
        Key(side, "Locked door", LockedDoor, LockedDoor, ref y, true);
        Key(side, "You", new Color(1f, 0.85f, 0.3f), new Color(1f, 0.85f, 0.3f), ref y, true);
    }

    void Key(RectTransform side, string label, Color fill, Color edge, ref float y, bool small)
    {
        RectTransform sw = UIUtil.Box("Key " + label, side, edge, fill, 1f);
        UIUtil.Place(sw, 30f, y + (small ? 8f : 0f), small ? 24f : 40f, small ? 10f : 26f);
        Text t = UIUtil.Text("Key Label " + label, side, font, 20, new Color(0.8f, 0.79f, 0.75f), TextAnchor.MiddleLeft);
        UIUtil.Place(t.rectTransform, 86f, y - 2f, 340f, 30f);
        t.text = label;
        y += 46f;
    }

    public void Show(bool on) => root.gameObject.SetActive(on);

    // Opens on the area and floor the player is on. Keeps your zoom and position from last time
    // (only reset when it shows a different area or floor).
    public void Open()
    {
        string lastArea = area;
        int lastFloor = floor;
        MapRoom here = MapSystem.CurrentRoom ? MapSystem.CurrentRoom : MapSystem.LastRoom;
        if (here) { area = here.area; floor = here.floor; }
        else if (area == null)
        {
            foreach (MapRoom r in MapSystem.Rooms)
                if (r && MapSystem.HasMap(r.area)) { area = r.area; floor = r.floor; break; }
            if (area == null && MapSystem.Rooms.Count > 0 && MapSystem.Rooms[0]) { area = MapSystem.Rooms[0].area; floor = MapSystem.Rooms[0].floor; }
        }
        if (area != lastArea || floor != lastFloor) { zoom = 1f; pan = Vector2.zero; }
        dragging = false;
        Rebuild();
    }

    List<int> Floors()
    {
        var list = new List<int>();
        if (!MapSystem.HasMap(area)) return list;
        foreach (MapRoom r in MapSystem.Rooms)
            if (r && r.area == area && !list.Contains(r.floor)) list.Add(r.floor);
        list.Sort();
        return list;
    }

    public void HandleInput(Keyboard kb, Gamepad pad, Mouse mouse)
    {
        float dt = Time.unscaledDeltaTime;

        // ---- floors ----
        int step = 0;
        if (kb != null && (kb.rKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame)) step = 1;
        if (kb != null && (kb.fKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame)) step = -1;
        if (pad != null && pad.dpad.up.wasPressedThisFrame) step = 1;
        if (pad != null && pad.dpad.down.wasPressedThisFrame) step = -1;
        if (step != 0)
        {
            List<int> floors = Floors();
            int i = floors.IndexOf(floor);
            int j = Mathf.Clamp(i + step, 0, floors.Count - 1);
            if (floors.Count > 0 && j != i) { floor = floors[j]; zoom = 1f; pan = Vector2.zero; Rebuild(); }
        }
        if (drawn.Count == 0) return;

        // ---- zoom: scroll wheel (towards the cursor), L2 / R2, Q / E ----
        float zoomBy = 1f;
        Vector2 focus = Vector2.zero;   // zoom around this point (frame space)
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f && MouseInFrame(mouse, out Vector2 m))
            {
                zoomBy = scroll > 0f ? 1.15f : 1f / 1.15f;
                focus = m;
            }
        }
        float hold = 0f;
        if (kb != null) hold += (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);
        if (pad != null) hold += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
        if (Mathf.Abs(hold) > 0.1f) zoomBy *= Mathf.Pow(2.5f, hold * dt);
        if (zoomBy != 1f)
        {
            float z = Mathf.Clamp(zoom * zoomBy, MinZoom, MaxZoom);
            pan = focus - (focus - pan) * (z / zoom);   // the point under the cursor stays put
            zoom = z;
        }

        // ---- move: drag with the mouse, or stick / WASD / arrows ----
        if (mouse != null)
        {
            bool inFrame = MouseInFrame(mouse, out Vector2 m);
            if (mouse.leftButton.wasPressedThisFrame && inFrame) { dragging = true; lastMouse = m; }
            if (!mouse.leftButton.isPressed) dragging = false;
            if (dragging) { pan += m - lastMouse; lastMouse = m; }
        }
        Vector2 move = Vector2.zero;
        if (kb != null)
        {
            move.x += (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            move.y += (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
        }
        if (pad != null)
        {
            Vector2 s = pad.leftStick.ReadValue() + pad.rightStick.ReadValue();
            if (s.magnitude > 0.2f) move += s;
        }
        pan -= Vector2.ClampMagnitude(move, 1f) * 700f * dt;   // the view moves the way you push

        // don't let the plan leave the frame
        Vector2 limit = frame.rect.size * 0.5f * zoom;
        pan = new Vector2(Mathf.Clamp(pan.x, -limit.x, limit.x), Mathf.Clamp(pan.y, -limit.y, limit.y));
        ApplyView();
    }

    // Mouse position inside the map frame (0,0 = middle).
    bool MouseInFrame(Mouse mouse, out Vector2 local)
    {
        Canvas c = frame.GetComponentInParent<Canvas>();
        Camera cam = c && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, mouse.position.ReadValue(), cam, out local);
        local -= frame.rect.center;
        return Mathf.Abs(local.x) <= frame.rect.width * 0.5f && Mathf.Abs(local.y) <= frame.rect.height * 0.5f;
    }

    void ApplyView()
    {
        content.anchoredPosition = pan;
        content.localScale = Vector3.one * zoom;
        float inv = 1f / zoom;
        foreach (RectTransform e in edges)
            if (e) e.sizeDelta = e.anchorMin.y == e.anchorMax.y ? new Vector2(0f, 2f * inv) : new Vector2(2f * inv, 0f);
        foreach (RectTransform l in labels)
            if (l) l.localScale = Vector3.one * inv;
    }

    public string Hints(bool pad)
    {
        if (drawn.Count == 0) return "";
        string floors = Floors().Count > 1 ? (pad ? "          {DpadUp}{DpadDown}  Floor" : "          R / F  Floor") : "";
        return (pad ? "{LStick}  Move          {L2}{R2}  Zoom" : "DRAG  Move          SCROLL  Zoom") + floors;
    }

    static string FloorName(int f) => f < 0 ? "Basement" + (f < -1 ? " " + (-f) : "") : (f + 1) + "F";

    void Rebuild()
    {
        foreach (GameObject g in drawn) if (g) Object.Destroy(g);
        drawn.Clear();
        fills.Clear();
        edges.Clear();
        labels.Clear();

        // nothing at all until you've picked up this area's map
        bool hasMap = MapSystem.HasMap(area);
        var shown = new List<MapRoom>();
        if (hasMap)
            foreach (MapRoom r in MapSystem.Rooms)
                if (r && r.isActiveAndEnabled && r.area == area && r.floor == floor) shown.Add(r);

        areaTitle.text = hasMap && !string.IsNullOrEmpty(area) ? area.ToUpperInvariant() : "NO MAP";
        floorText.text = shown.Count > 0 ? FloorName(floor) + (Floors().Count > 1 ? "   (" + Floors().Count + " floors)" : "") : "";
        emptyText.text = shown.Count == 0 ? "You don't have a map of this area." : "";
        arrow.enabled = false;
        ApplyView();
        if (shown.Count == 0) return;
        turn = shown[0].mapTurn;

        // fit everything into the frame
        var rects = new List<Vector4>();
        var angles = new List<float>();
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
        foreach (MapRoom r in shown)
        {
            rects.Clear(); angles.Clear();
            r.Rects(rects, angles);
            for (int i = 0; i < rects.Count; i++)
            {
                float rad = Mathf.Max(rects[i].z, rects[i].w) * 0.75f;
                Vector2 c = Turn(new Vector2(rects[i].x, rects[i].y));
                min = Vector2.Min(min, c - new Vector2(rad, rad));
                max = Vector2.Max(max, c + new Vector2(rad, rad));
            }
        }
        Vector2 size = frame.rect.size - new Vector2(80f, 80f);
        Vector2 span = Vector2.Max(max - min, Vector2.one);
        scale = Mathf.Min(size.x / span.x, size.y / span.y);
        worldCentre = (min + max) * 0.5f;

        // rooms, then doors, then names on top
        foreach (MapRoom r in shown)
        {
            rects.Clear(); angles.Clear();
            r.Rects(rects, angles);
            bool ex = r.Explored;
            for (int i = 0; i < rects.Count; i++)
            {
                Image fill = UIUtil.Image("Room " + r.roomName, content, ex ? Explored : Unexplored);
                RectTransform rt = fill.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = ToMap(new Vector2(rects[i].x, rects[i].y));
                rt.sizeDelta = new Vector2(rects[i].z, rects[i].w) * scale;
                rt.localRotation = Quaternion.Euler(0f, 0f, angles[i] + turn);
                Edges(rt, ex ? ExploredEdge : UnexploredEdge);
                drawn.Add(fill.gameObject);
                if (ex) fills.Add(new KeyValuePair<MapRoom, Image>(r, fill));
            }
        }

        foreach (MapDoor d in MapSystem.Doors)
        {
            if (!d || !d.isActiveAndEnabled || !d.Discovered) continue;
            MapRoom r = MapSystem.RoomAt(d.Centre, 1f);
            if (!r || r.area != area || r.floor != floor) continue;
            Vector3 c = d.Centre, along = d.Along;
            Vector2 at = new Vector2(c.x, c.z);
            float doorAngle = Mathf.Atan2(along.z, along.x) * Mathf.Rad2Deg;
            SnapToEdge(r, ref at, ref doorAngle);   // sit on the room's nearest wall
            Image mark = UIUtil.Image("Door", content, d.locked ? LockedDoor : OpenDoor);
            RectTransform rt = mark.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = ToMap(at);
            rt.sizeDelta = new Vector2(Mathf.Max(10f, d.width * scale), d.locked ? 8f : 5f);
            rt.localRotation = Quaternion.Euler(0f, 0f, doorAngle + turn);
            drawn.Add(mark.gameObject);
        }

        foreach (MapRoom r in shown)
        {
            if (!r.showName) continue;
            rects.Clear(); angles.Clear();
            r.Rects(rects, angles);
            if (rects.Count == 0) continue;
            float w = rects[0].z * scale, h = rects[0].w * scale;
            // long thin halls and rooms: the name runs along them
            bool sideways = h > w * 1.4f;
            float angle = angles[0] + turn + (sideways ? 90f : 0f);
            angle = Mathf.Repeat(angle + 90f, 180f) - 90f;   // never upside down
            Text t = UIUtil.Text("Name " + r.roomName, content, font, 15, r.Explored ? new Color(0.95f, 0.95f, 0.92f) : new Color(0.75f, 0.75f, 0.73f, 0.7f), TextAnchor.MiddleCenter);
            t.text = r.roomName.ToUpperInvariant();
            RectTransform rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = ToMap(new Vector2(rects[0].x, rects[0].y));
            rt.sizeDelta = new Vector2(Mathf.Max(90f, (sideways ? h : w) - 8f), 60f);
            rt.localRotation = Quaternion.Euler(0f, 0f, angle);
            drawn.Add(t.gameObject);
            labels.Add(rt);
        }
        ApplyView();
    }

    // Moves a door (world x, z) onto the nearest edge of its room and lines it up with that edge.
    static void SnapToEdge(MapRoom room, ref Vector2 p, ref float angle)
    {
        var rects = new List<Vector4>();
        var angles = new List<float>();
        room.Rects(rects, angles);
        float best = float.MaxValue;
        Vector2 bestP = p;
        float bestA = angle;
        for (int i = 0; i < rects.Count; i++)
        {
            Vector2 c = new Vector2(rects[i].x, rects[i].y);
            float hw = rects[i].z * 0.5f, hh = rects[i].w * 0.5f;
            float rad = angles[i] * Mathf.Deg2Rad;
            Vector2 ax = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));   // the box's width direction
            Vector2 ay = new Vector2(-ax.y, ax.x);                       // its depth direction
            Vector2 d = p - c;
            float lx = Mathf.Clamp(Vector2.Dot(d, ax), -hw, hw);
            float ly = Mathf.Clamp(Vector2.Dot(d, ay), -hh, hh);
            // the four edges: snap to each, keep the closest
            Vector2[] pts = { c + ax * lx + ay * hh, c + ax * lx - ay * hh, c + ax * hw + ay * ly, c - ax * hw + ay * ly };
            float[] edgeAngles = { angles[i], angles[i], angles[i] + 90f, angles[i] + 90f };
            for (int k = 0; k < 4; k++)
            {
                float dist = (pts[k] - p).sqrMagnitude;
                if (dist < best) { best = dist; bestP = pts[k]; bestA = edgeAngles[k]; }
            }
        }
        p = bestP;
        angle = bestA;
    }

    // world (x, z) -> turned map space, then onto the screen
    Vector2 Turn(Vector2 v)
    {
        float r = turn * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    Vector2 ToMap(Vector2 world) => (Turn(world) - worldCentre) * scale;

    void Edges(RectTransform box, Color c)
    {
        for (int i = 0; i < 4; i++)
        {
            Image e = UIUtil.Image("Edge", box, c);
            RectTransform r = e.rectTransform;
            bool horizontal = i < 2;
            r.anchorMin = horizontal ? new Vector2(0f, i) : new Vector2(i - 2, 0f);
            r.anchorMax = horizontal ? new Vector2(1f, i) : new Vector2(i - 2, 1f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = horizontal ? new Vector2(0f, 2f) : new Vector2(2f, 0f);
            r.anchoredPosition = Vector2.zero;
            edges.Add(r);
        }
    }

    // Every frame while the map is up: the player arrow and the glow on the room you're in.
    public void Refresh()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
        foreach (var kv in fills)
            if (kv.Value) kv.Value.color = kv.Key == MapSystem.CurrentRoom ? Color.Lerp(Explored, Here, pulse) : Explored;

        Transform p = MapSystem.Player;
        MapRoom here = MapSystem.CurrentRoom ? MapSystem.CurrentRoom : MapSystem.LastRoom;
        bool onThisMap = p && here && here.area == area && here.floor == floor && drawn.Count > 0;
        arrow.enabled = onThisMap;
        if (onThisMap)
        {
            arrow.rectTransform.anchoredPosition = pan + ToMap(new Vector2(p.position.x, p.position.z)) * zoom;
            arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn - p.eulerAngles.y);
            arrow.color = new Color(1f, 0.85f, 0.3f, 0.6f + 0.4f * pulse);
        }
        roomText.text = here && MapSystem.HasMap(here.area) ? "Location:\n" + here.roomName : "";
    }

    static Texture2D arrowTex;

    static Texture2D ArrowTexture()
    {
        if (arrowTex) return arrowTex;
        const int n = 32;
        arrowTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // a pointed arrow head facing up, with a notch at the back
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                bool inside = v < 0.9f && v > -0.8f && Mathf.Abs(u) < (0.9f - v) * 0.5f && !(v < -0.3f && Mathf.Abs(u) < (-0.3f - v) * 0.9f);
                px[y * n + x] = inside ? Color.white : Color.clear;
            }
        arrowTex.SetPixels(px);
        arrowTex.Apply(false, true);
        return arrowTex;
    }
}

// The Files tab: everything you've read, newest at the bottom. Pick one to read it again.
public class FilesPage
{
    private readonly RectTransform root, listBox;
    private readonly Text previewTitle, previewText, emptyText;
    private readonly List<RectTransform> rows = new List<RectTransform>();
    private readonly List<Text> rowText = new List<Text>();
    private readonly Font font;
    private readonly Color accent, dim;
    private const int Visible = 12;
    private int selected, scroll;

    public FilesPage(Transform parent, Font f, Color accent, Color line, Color dim)
    {
        font = f;
        this.accent = accent;
        this.dim = dim;
        root = UIUtil.Rect("Files Page", parent);
        UIUtil.Stretch(root);

        listBox = UIUtil.Box("List", root, line, new Color(0.02f, 0.02f, 0.02f, 0.55f), 1f);
        UIUtil.Place(listBox, 120f, 146f, 620f, 744f);
        for (int i = 0; i < Visible; i++)
        {
            RectTransform row = UIUtil.Box("Row " + i, listBox, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f), 1f);
            UIUtil.Place(row, 16f, 16f + i * 59f, 588f, 52f);
            Text t = UIUtil.Text("Title", row, f, 24, dim, TextAnchor.MiddleLeft);
            UIUtil.Stretch(t.rectTransform, 16f);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            rows.Add(row);
            rowText.Add(t);
        }
        emptyText = UIUtil.Text("Empty", listBox, f, 24, dim, TextAnchor.MiddleCenter);
        UIUtil.Stretch(emptyText.rectTransform, 30f);

        RectTransform preview = UIUtil.Box("Preview", root, line, new Color(0.02f, 0.02f, 0.02f, 0.55f), 1f);
        UIUtil.Place(preview, 780f, 146f, 1020f, 744f);
        previewTitle = UIUtil.Text("Title", preview, f, 34, accent, TextAnchor.UpperLeft);
        UIUtil.Bold(previewTitle);
        UIUtil.Place(previewTitle.rectTransform, 40f, 30f, 940f, 50f);
        previewText = UIUtil.Text("Text", preview, f, 24, new Color(0.86f, 0.85f, 0.81f), TextAnchor.UpperLeft);
        previewText.supportRichText = true;
        UIUtil.Place(previewText.rectTransform, 40f, 100f, 940f, 600f);
    }

    public void Show(bool on) => root.gameObject.SetActive(on);

    public string Hints(bool pad, int count)
    {
        if (count == 0) return "";
        return pad ? "{LStick}  Select          {Cross}  Read" : "W / S  Select          E / CLICK  Read";
    }

    // Returns the note to read, if the player chose one.
    public NoteData HandleInput(List<NoteData> notes, int move, bool read, Mouse mouse)
    {
        if (notes.Count == 0) return null;
        selected = Mathf.Clamp(selected + move, 0, notes.Count - 1);
        if (mouse != null)
            for (int i = 0; i < rows.Count; i++)
            {
                int n = scroll + i;
                if (n >= notes.Count || !UIUtil.MouseOver(rows[i])) continue;
                if (mouse.delta.ReadValue().sqrMagnitude > 0.01f) selected = n;
                if (mouse.leftButton.wasPressedThisFrame) { selected = n; read = true; }
            }
        return read ? notes[selected] : null;
    }

    public void Refresh(List<NoteData> notes)
    {
        selected = Mathf.Clamp(selected, 0, Mathf.Max(0, notes.Count - 1));
        if (selected < scroll) scroll = selected;
        if (selected >= scroll + Visible) scroll = selected - Visible + 1;
        for (int i = 0; i < rows.Count; i++)
        {
            int n = scroll + i;
            bool has = n < notes.Count;
            rows[i].gameObject.SetActive(has);
            if (!has) continue;
            bool sel = n == selected;
            rowText[i].text = notes[n].title;
            rowText[i].color = sel ? accent : dim;
            rows[i].GetComponent<Image>().color = sel ? new Color(0.25f, 0.2f, 0.08f, 0.45f) : new Color(0f, 0f, 0f, 0f);
            UIUtil.SetBorderColor(rows[i], sel ? new Color(accent.r, accent.g, accent.b, 0.7f) : new Color(0f, 0f, 0f, 0f));
        }
        emptyText.text = notes.Count == 0 ? "No files yet." : "";
        NoteData cur = notes.Count > 0 ? notes[selected] : null;
        previewTitle.text = cur != null ? cur.title.ToUpperInvariant() : "";
        previewText.text = cur != null ? NoteData.Highlight(cur.Pages()[0]) : "";
    }
}
