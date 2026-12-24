using System;
using System.Collections.Generic;
using GTagMenu.Core;
using TMPro;
using UnityEngine;

namespace GTagMenu.UI.Themes
{
    /// <summary>One row the theme should show in a button slot.</summary>
    public struct ThemeRow
    {
        public string Text;
        public bool On;
        public Action Press;
        public MenuButton Button;
        /// <summary>Number settings show the theme's - / + buttons instead of a plain button.</summary>
        public Action Minus, Plus;
    }

    /// <summary>Everything the hand menu wants shown and what each button does.</summary>
    public class ThemeView
    {
        public string Title = "", Version = "";
        public bool Home;
        public List<ThemeRow> Rows = new List<ThemeRow>();
        /// <summary>For themes with a side column of categories (like Juul): what each one shows.
        /// On = the category that's open.</summary>
        public List<ThemeRow> Categories = new List<ThemeRow>();
        public int CategoryPages = 1;
        public Action CategoryPrev, CategoryNext;
        public Action Disconnect, Prev, Next, Back, Search, GoHome, Players;
        /// <summary>Which of Flow's own pages are open (so the matching icon can look selected).</summary>
        public bool OnSearch, OnPlayers;
    }

    /// <summary>
    /// Draws the hand menu from a theme file: each part becomes a flat shape, text or icon on the panel,
    /// and the theme's button slots are wired to Flow's actions.
    /// Like the original menus, buttons don't light up when you point at them; pressing one makes it
    /// grow a little and spring back.
    /// </summary>
    public static class ThemeRenderer
    {
        /// <summary>Parts draw in order using one render queue each, starting here (below text/hover).</summary>
        private const int FirstQueue = 3850;
        private const float PartDepth = 0.0008f;

        /// <summary>Each part sits a hair in front of the one before it. (The render queue does the real
        /// ordering; this just keeps them from touching.)</summary>
        private static float Z(float front, int queue) => front - 0.00002f * (queue - FirstQueue);

        /// <summary>True if the theme has a button for this job (for example "search").</summary>
        public static bool Has(ThemeFile t, string role)
        {
            foreach (var p in t.parts) if (p.role == role) return true;
            return false;
        }

        /// <summary>How many button slots the theme has (= buttons per page).</summary>
        /// <summary>How many side-column category buttons the theme has (0 = none).</summary>
        public static int CategorySlots(ThemeFile t)
        {
            int n = 0;
            foreach (var p in t.parts) if (p.role == "category") n = Mathf.Max(n, p.index + 1);
            return n;
        }

        public static int Slots(ThemeFile t)
        {
            int n = 0;
            foreach (var p in t.parts) if (p.role == "slot") n = Mathf.Max(n, p.index + 1);
            return Mathf.Max(1, n);
        }

        public static void Draw(Panel panel, ThemeFile theme, ThemeView view, bool pressable = true)
        {
            panel.Caps = false;
            panel.Italic = false;
            panel.BackShade = 1f;   // show measured colours exactly
            float z = panel.Front;
            int queue = FirstQueue;
            var hitAreas = new Dictionary<string, List<Rect>>();
            float widest = MenuWidth(theme);
            var labelled = new HashSet<string>();   // buttons that have their own text or picture
            foreach (var p in theme.parts) if (p.kind == "text" || p.kind == "icon") labelled.Add(Key(p));

            // How wide each button is, so its words can use the whole button.
            var buttonWidth = new Dictionary<string, float>();
            foreach (var p in theme.parts)
                if (p.kind == "box" || p.kind == "shape" || p.kind == "frame")
                    buttonWidth[Key(p)] = Mathf.Max(buttonWidth.TryGetValue(Key(p), out var bw) ? bw : 0f, p.w);

            drawn.Clear();
            var lists = new Dictionary<string, List<TextMeshPro>>();   // words of each list, made one size below
            foreach (var p in theme.parts)
            {
                if (!Shows(p, view)) continue;
                int before = panel.Content.childCount;
                var col = Colour(p.color);
                bool on = ((p.role == "slot" || p.role == "number") && p.index < view.Rows.Count && view.Rows[p.index].On)
                       || (p.role == "category" && p.index < view.Categories.Count && view.Categories[p.index].On);

                switch (p.kind)
                {
                    case "box":
                        // An "on" mod hides its button background, like the original menus do.
                        if (!(on && (p.role == "slot" || p.role == "category")))
                            panel.Slab(p.x, p.y, Z(z, queue), p.w, p.h, PartDepth, p.radius, col, string.IsNullOrEmpty(p.color2) ? col : Colour(p.color2), Mathf.Min(queue, 3994));
                        Grow(hitAreas, Key(p), new Rect(p.x - p.w / 2f, p.y - p.h / 2f, p.w, p.h));
                        break;
                    case "shape":
                        Shape(panel, p, Z(z, queue), col, string.IsNullOrEmpty(p.color2) ? col : Colour(p.color2), Mathf.Min(queue, 3994));
                        Grow(hitAreas, Key(p), new Rect(p.x - p.w / 2f, p.y - p.h / 2f, p.w, p.h));
                        break;
                    case "frame":
                        Grow(hitAreas, Key(p), new Rect(p.x - p.w / 2f, p.y - p.h / 2f, p.w, p.h));
                        Frame(panel, p, Z(z, queue), col, Mathf.Min(queue, 3994));
                        break;
                    case "icon":
                        Grow(hitAreas, Key(p), new Rect(p.x - p.w / 2f, p.y - p.h / 2f, p.w, p.h));
                        if (p.icon == "plus" || p.icon == "minus")
                        {
                            panel.Label(p.icon == "plus" ? "+" : "-", p.x, p.y, Z(z, queue) - 0.0004f, p.w, p.h * 0.8f, col, bold: true);
                            break;
                        }
                        var icon = IconFor(p.icon);
                        if (icon != IconKind.None) panel.Icon(icon, p.x, p.y, Z(z, queue) - 0.0004f, Mathf.Min(p.w, p.h) * 0.8f, col);
                        break;
                    case "text":
                        string text = TextFor(p, view);
                        if (string.IsNullOrEmpty(text)) break;
                        // Some menus give text a huge box; keep it inside the menu so long titles shrink to fit.
                        // The original's own text box: long words shrink inside it, like the original.
                        float room = p.w;
                        if (p.role != "title" && p.role != "version" && p.role != "decor" && buttonWidth.TryGetValue(Key(p), out var bw2) && room < bw2 * 0.5f) room = bw2 * 0.92f;
                        var label = panel.Label(text, p.x, p.y, Z(z, queue) - 0.0004f, Mathf.Clamp(room, 0.01f, widest), LetterBox(p.h), col, Align(p.align), bold: p.bold);
                        SameSize(label, p);
                        if (p.role == "slot" || p.role == "category" || p.role == "number")
                        {
                            string list = p.role == "category" ? "category" : "rows";
                            if (!lists.TryGetValue(list, out var ll)) lists[list] = ll = new List<TextMeshPro>();
                            ll.Add(label);
                        }
                        if (p.italic) label.fontStyle |= FontStyles.Italic;
                        if (p.caps) label.fontStyle |= FontStyles.UpperCase;
                        break;
                }
                if (!string.IsNullOrEmpty(p.cycle) && p.cycleTime > 0f && p.kind != "text" && p.kind != "icon")
                    for (int c = before; c < panel.Content.childCount; c++)
                        panel.Content.GetChild(c).gameObject.AddComponent<ColourCycle>().Set(p);
                Remember(panel, Key(p), before);
                queue++;
            }

            // Every word in a list the same size (the size the longest needs), so rows don't jump about.
            foreach (var ll in lists.Values)
            {
                float size = float.MaxValue;
                foreach (var l in ll) { l.ForceMeshUpdate(); size = Mathf.Min(size, l.fontSize); }
                foreach (var l in ll) { l.enableAutoSizing = false; l.fontSize = size; }
            }

            // Arrow and +/- buttons that came without their own picture get a plain one.
            var textCol = TextColour(theme);
            foreach (var kv in hitAreas)
            {
                if (labelled.Contains(kv.Key)) continue;
                var (role, _) = Split(kv.Key);
                var r = kv.Value[0];
                var plain = role == "return" ? IconKind.Back : role == "disconnect" ? IconKind.Logout
                    : role == "search" ? IconKind.Search : role == "home" ? IconKind.Home : IconKind.None;
                // A big unlabelled Disconnect is a picture in the original (like Burger's hand); leave it be.
                if (role == "disconnect" && Mathf.Max(r.width, r.height) > 0.03f) plain = IconKind.None;
                int start = panel.Content.childCount;
                if (plain != IconKind.None)
                {
                    panel.Icon(plain, r.center.x, r.center.y, Z(z, queue) - 0.0004f, Mathf.Min(r.width, r.height) * 0.6f, textCol);
                    Remember(panel, kv.Key, start);
                    continue;
                }
                string mark = role == "prev" ? "<" : role == "next" ? ">" : role == "minus" ? "-" : role == "plus" ? "+" : null;
                // Tall side paddles get a chevron in the middle so it's clear they turn the page.
                if ((role == "prev" || role == "next") && r.height > r.width * 2.5f)
                {
                    panel.Icon(role == "prev" ? IconKind.ChevronLeft : IconKind.ChevronRight, r.center.x, r.center.y, Z(z, queue) - 0.0004f, r.width * 0.55f, textCol);
                    Remember(panel, kv.Key, start);
                    continue;
                }
                if (mark == null) continue;
                panel.Label(mark, r.center.x, r.center.y, Z(z, queue) - 0.0004f, r.width, r.height * 0.7f, textCol, bold: true);
                Remember(panel, kv.Key, start);
            }

            if (!pressable) { panel.Hits.Clear(); return; }

            // Wire up the button areas.
            foreach (var kv in hitAreas)
            {
                var (role, index) = Split(kv.Key);
                var action = ActionFor(role, index, view, out var button);
                if (action == null) continue;
                string key = kv.Key;
                Rect whole = kv.Value[0];
                foreach (var r in kv.Value) whole = Rect.MinMaxRect(Mathf.Min(whole.xMin, r.xMin), Mathf.Min(whole.yMin, r.yMin), Mathf.Max(whole.xMax, r.xMax), Mathf.Max(whole.yMax, r.yMax));
                Action pressed = () => { Pop(key, whole.center, Time.unscaledTime); action(); };
                foreach (var r in kv.Value) AddHit(panel, r, pressed, button, role == "minus" || role == "plus");
            }

            // A button pressed a moment ago (the menu redraws after a press) keeps popping.
            if (popKey != null && Time.unscaledTime - popTime < PressPop.Length) Pop(popKey, popCentre, popTime, onlyNew: true);

        }

        /// <summary>Text parts store how tall the letters are. A label's box is a bit taller than its
        /// letters (room for the line), so this makes the letters come out the measured size.</summary>
        private static float LetterBox(float letters) => Mathf.Max(letters * 1.2f, 0.003f);

        /// <summary>Like the originals, every word of a part is the same size (the measured one): it only
        /// shrinks if it really doesn't fit (like the originals' own text does).</summary>
        private static void SameSize(TextMeshPro label, ThemePart p)
        {
            float size = p.h * 14.4f;   // TMP font size whose capital letters are about `h` tall
            if (p.cap > 0f && label.font != null)
            {
                // Exact: our font's capitals at size 10, scaled to the original's capital height.
                label.enableAutoSizing = false;
                label.fontSize = 10f;
                label.ForceMeshUpdate();
                if (label.textInfo.characterCount > 0)
                {
                    float cap10 = label.font.faceInfo.capLine * label.textInfo.characterInfo[0].scale;
                    if (cap10 > 0f) size = 10f * p.cap / cap10;
                }
                label.enableAutoSizing = true;
            }
            label.fontSizeMax = size;
            label.fontSizeMin = size * 0.45f;
        }

        /// <summary>How wide text may be: a little wider than the list buttons. (Some menus measure their
        /// text boxes far wider than the menu, which would let long titles run off the edge.)</summary>
        private static float MenuWidth(ThemeFile theme)
        {
            float w = 0f;
            foreach (var p in theme.parts)
                if (p.role == "slot" && p.kind != "text" && p.kind != "icon") w = Mathf.Max(w, p.w);
            return w > 0f ? Mathf.Max(w * 1.15f, 0.1f) : 0.2f;
        }

        /// <summary>The colour of the theme's button text.</summary>
        private static Color TextColour(ThemeFile theme)
        {
            foreach (var p in theme.parts) if (p.kind == "text" && p.role == "disconnect") return Colour(p.color);
            foreach (var p in theme.parts) if (p.kind == "text" && p.role == "slot") return Colour(p.color);
            foreach (var p in theme.parts) if (p.kind == "text") return Colour(p.color);
            return Color.white;
        }

        // ---------- which parts show ----------

        private static bool Shows(ThemePart p, ThemeView view)
        {
            switch (p.role)
            {
                case "slot":
                    return p.index < view.Rows.Count && view.Rows[p.index].Minus == null;
                case "number":
                case "minus":
                case "plus":
                case "numbermark":
                    return p.index < view.Rows.Count && view.Rows[p.index].Minus != null;
                case "slotmark":
                    return p.index < view.Rows.Count && view.Rows[p.index].Minus == null;
                case "category":
                case "categorymark":
                    return p.index < view.Categories.Count;
                case "catprev":
                case "catnext":
                    // Always there, like the original (they just do nothing while every category fits).
                    return true;
                default:
                    return true;
            }
        }

        private static string TextFor(ThemePart p, ThemeView view)
        {
            switch (p.role)
            {
                case "title": return view.Title;
                case "version": return view.Version;
                case "disconnect": return "Disconnect";
                case "slot":
                case "number":
                    return p.index < view.Rows.Count ? view.Rows[p.index].Text : "";
                case "category":
                    return p.index < view.Categories.Count ? view.Categories[p.index].Text : "";
                case "return":
                    return string.IsNullOrEmpty(p.text) ? "" : (view.Home ? "Home" : "Return");
                default:
                    return p.text;   // arrows like "<", ">>>", "-", "+"
            }
        }

        private static Action ActionFor(string role, int index, ThemeView view, out MenuButton button)
        {
            button = null;
            switch (role)
            {
                case "disconnect": return view.Disconnect;
                case "prev": return view.Prev;
                case "next": return view.Next;
                case "return": return view.Home ? view.GoHome : view.Back;
                case "search": return view.Search;
                case "home": return view.GoHome;
                case "slot":
                case "number":
                    if (index >= view.Rows.Count) return null;
                    button = view.Rows[index].Button;
                    return view.Rows[index].Minus != null ? null : view.Rows[index].Press;
                case "category": return index < view.Categories.Count ? view.Categories[index].Press : null;
                case "catprev": return view.CategoryPrev;
                case "catnext": return view.CategoryNext;
                case "minus": return index < view.Rows.Count ? view.Rows[index].Minus : null;
                case "plus": return index < view.Rows.Count ? view.Rows[index].Plus : null;
            }
            return null;
        }

        // ---------- Flow's extra buttons (Players, and Search / Home if the theme has none) ----------

        // ---------- building blocks ----------

        private static void AddHit(Panel panel, Rect r, Action action, MenuButton button, bool repeat)
        {
            // An invisible box marks where the button is, for the finger and pointer.
            var go = new GameObject("HitBox");
            go.transform.SetParent(panel.Content, false);
            go.transform.localPosition = new Vector3(r.center.x, r.center.y, panel.Front - 0.0012f);
            // NoHover: the original menus don't light buttons up. Repeat: holding - or + keeps counting.
            panel.Hits.Add(new Hit { Box = go.transform, Size = r.size, Radius = Mathf.Min(r.width, r.height) * 0.15f, Action = action, Button = button, NoHover = true, Repeat = repeat });
        }

        // ---------- the keyboard (the original's layout, measured into Themes/Files/keyboard.json) ----------

        /// <summary>How tall the measured keyboard is.</summary>
        public static float KeyboardHeight(ThemeFile kb)
        {
            float lo = 0f, hi = 0f;
            foreach (var p in kb.parts) { lo = Mathf.Min(lo, p.y - p.h / 2f); hi = Mathf.Max(hi, p.y + p.h / 2f); }
            return hi - lo;
        }

        /// <summary>
        /// Draws the keyboard centred at (0, centerY): the board in the theme's main colour, the keys in its
        /// second colour (like the original), what you've typed on top. Each key sends its name to onKey:
        /// "backspace", "space", "enter", "esc", or the letter / number / symbol itself.
        /// </summary>
        public static void DrawKeyboard(Panel panel, ThemeFile kb, float centerY, Color? keyColour, Color? boardColour, string typed, Action<string> onKey)
        {
            float z = panel.Front;
            int queue = FirstQueue;
            var areas = new Dictionary<int, Rect>();
            var labels = new Dictionary<int, string>();
            foreach (var p in kb.parts)
            {
                float y = p.y + centerY;
                int before = panel.Content.childCount;
                string key = "key#" + p.index;
                if (p.kind == "box" || p.kind == "shape" || p.kind == "frame")
                {
                    var col = p.role == "key" ? keyColour ?? Colour(p.color) : boardColour ?? Colour(p.color);
                    panel.Slab(p.x, y, Z(z, queue), p.w, p.h, PartDepth, p.radius, col, col, Mathf.Min(queue, 3994));
                    if (p.role == "key")
                    {
                        var r = new Rect(p.x - p.w / 2f, y - p.h / 2f, p.w, p.h);
                        areas[p.index] = areas.TryGetValue(p.index, out var old) ? Rect.MinMaxRect(Mathf.Min(old.xMin, r.xMin), Mathf.Min(old.yMin, r.yMin), Mathf.Max(old.xMax, r.xMax), Mathf.Max(old.yMax, r.yMax)) : r;
                    }
                }
                else if (p.kind == "text")
                {
                    string text = p.role == "typed" ? (string.IsNullOrEmpty(typed) ? "Type to search" : typed + "_") : (p.text ?? "").Trim();
                    if (p.role == "key") labels[p.index] = text;
                    if (text.Length > 0)
                    {
                        // Key words may use the whole key (their own measured box can be tiny).
                        float room = p.w;
                        foreach (var q in kb.parts) if (q.role == p.role && q.index == p.index && q.kind == "box") room = Mathf.Max(room, q.w * 0.9f);
                        SameSize(panel.Label(text, p.x, y, Z(z, queue) - 0.0004f, room, LetterBox(p.h), Colour(p.color), Align(p.align), bold: p.bold), p);
                    }
                }
                if (p.role == "key") Remember(panel, key, before);
                queue++;
            }
            foreach (var kv in areas)
            {
                string name = labels.TryGetValue(kv.Key, out var l) ? l.ToLowerInvariant() : "";
                if (name == "") continue;
                string key = "key#" + kv.Key;
                var centre = kv.Value.center;
                AddHit(panel, kv.Value, () => { Pop(key, centre, Time.unscaledTime); onKey(name); }, null, name == "backspace");
            }
            if (popKey != null && popKey.StartsWith("key#") && Time.unscaledTime - popTime < PressPop.Length) Pop(popKey, popCentre, popTime, onlyNew: true);
        }

        // ---------- the press "pop" ----------

        /// <summary>Everything drawn for each button this time (its shapes, words and symbols).</summary>
        private static readonly Dictionary<string, List<GameObject>> drawn = new Dictionary<string, List<GameObject>>();
        private static string popKey;
        private static Vector2 popCentre;
        private static float popTime;

        private static void Remember(Panel panel, string key, int firstChild)
        {
            if (panel.Content.childCount <= firstChild) return;
            if (!drawn.TryGetValue(key, out var list)) drawn[key] = list = new List<GameObject>();
            for (int i = firstChild; i < panel.Content.childCount; i++) list.Add(panel.Content.GetChild(i).gameObject);
        }

        /// <summary>Makes a button grow a little and spring back, like the original menus do.</summary>
        private static void Pop(string key, Vector2 centre, float startTime, bool onlyNew = false)
        {
            popKey = key; popCentre = centre; popTime = startTime;
            if (!drawn.TryGetValue(key, out var list)) return;
            foreach (var go in list)
            {
                if (go == null) continue;
                var pop = go.GetComponent<PressPop>() ?? go.AddComponent<PressPop>();
                if (onlyNew && pop.Started) continue;
                pop.Begin(centre, startTime);
            }
        }

        /// <summary>Scales one piece of a button around the button's centre: up to 108%, then back.</summary>
        /// <summary>Plays a part's colour animation (measured from the original): every frame it
        /// recolours its own copy of the shape, top to bottom, with the colours for this moment.</summary>
        private class ColourCycle : MonoBehaviour
        {
            private Color[] tops, bottoms;
            private float period;
            private Mesh mesh;
            private Vector3[] verts;
            private Color[] cols;
            private float low, high;
            private bool linear;

            public void Set(ThemePart p)
            {
                tops = List(p.cycle);
                bottoms = string.IsNullOrEmpty(p.cycle2) ? tops : List(p.cycle2);
                if (bottoms.Length != tops.Length) bottoms = tops;
                period = p.cycleTime;
                var mf = GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || tops.Length == 0) { enabled = false; return; }
                mesh = mf.mesh;   // our own copy: the shared one is used by other buttons too
                verts = mesh.vertices;
                cols = new Color[verts.Length];
                low = mesh.bounds.min.y; high = mesh.bounds.max.y;
                linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Update();
            }

            private static Color[] List(string s)
            {
                var bits = s.Split(',');
                var l = new Color[bits.Length];
                for (int i = 0; i < bits.Length; i++) l[i] = Colour(bits[i].Trim());
                return l;
            }

            private static Color At(Color[] keys, float t)
            {
                float f = t * keys.Length;
                int a = Mathf.FloorToInt(f) % keys.Length, b = (a + 1) % keys.Length;
                return Color.Lerp(keys[a], keys[b], f - Mathf.Floor(f));
            }

            private void Update()
            {
                if (mesh == null) return;
                float t = Mathf.Repeat(Time.time / period, 1f);
                Color top = At(tops, t), bottom = At(bottoms, t);
                for (int i = 0; i < verts.Length; i++)
                {
                    var c = Color.Lerp(bottom, top, Mathf.InverseLerp(low, high, verts[i].y));
                    if (linear) { var l = c.linear; l.a = c.a; c = l; }
                    cols[i] = c;
                }
                mesh.colors = cols;
            }

            private void OnDestroy() { if (mesh != null) Destroy(mesh); }
        }

        private class PressPop : MonoBehaviour
        {
            public const float Grow = 0.06f, Shrink = 0.1f, Length = Grow + Shrink;
            public bool Started;
            private Vector3 basePos, baseScale;
            private Vector2 centre;
            private float start;

            public void Begin(Vector2 c, float t)
            {
                if (!Started) { basePos = transform.localPosition; baseScale = transform.localScale; }
                Started = true; centre = c; start = t;
            }

            private void Update()
            {
                if (!Started) return;
                float t = Time.unscaledTime - start;
                float k = t < Grow ? Mathf.SmoothStep(1f, 1.08f, t / Grow) : Mathf.SmoothStep(1.08f, 1f, (t - Grow) / Shrink);
                if (t >= Length) k = 1f;
                var off = new Vector2(basePos.x - centre.x, basePos.y - centre.y) * k;
                transform.localPosition = new Vector3(centre.x + off.x, centre.y + off.y, basePos.z);
                transform.localScale = baseScale * k;
                if (t >= Length) { Started = false; Destroy(this); }
            }
        }

        /// <summary>
        /// A flat shape of any outline. The outline is stored row by row, bottom to top: each row lists
        /// the stretches it covers as "start-end" (in steps of width / rows), split by ",", rows split by ";".
        /// Each stretch becomes one thin rectangle.
        /// </summary>
        private static void Shape(Panel panel, ThemePart p, float z, Color top, Color bottom, int queue)
        {
            var mesh = ShapeMesh(p, z, top, bottom);
            var go = new GameObject("Shape");
            go.transform.SetParent(panel.Content, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.Mat(new Color(1f, 1f, 1f, panel.Alpha), queue);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<FreeMeshWhenGone>().Mesh = mesh;
        }

        /// <summary>The flat mesh for a "shape" part, at its place on the menu.</summary>
        /// <summary>The game works in linear colour and this shader doesn't convert vertex colours, so
        /// convert them here (same as UIKit.RoundedSlab does), or colours come out washed out.</summary>
        private static Color ToScreen(Color c)
        {
            if (QualitySettings.activeColorSpace != ColorSpace.Linear) return c;
            var l = c.linear; l.a = c.a; return l;
        }

        private static Mesh ShapeMesh(ThemePart p, float z, Color top, Color bottom)
        {
            var rows = p.shape.Split(';');
            int n = rows.Length;
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            for (int y = 0; y < n; y++)
            {
                if (rows[y].Length == 0) continue;
                float y0 = p.y - p.h / 2f + p.h * y / n, y1 = y0 + p.h / n;
                Color c0 = ToScreen(Color.Lerp(bottom, top, y / (float)n)), c1 = ToScreen(Color.Lerp(bottom, top, (y + 1f) / n));
                foreach (var run in rows[y].Split(','))
                {
                    var se = run.Split('-');
                    float x0 = p.x - p.w / 2f + p.w * int.Parse(se[0]) / n, x1 = p.x - p.w / 2f + p.w * int.Parse(se[1]) / n;
                    int v = verts.Count;
                    verts.Add(new Vector3(x0, y0, z)); verts.Add(new Vector3(x1, y0, z));
                    verts.Add(new Vector3(x1, y1, z)); verts.Add(new Vector3(x0, y1, z));
                    cols.Add(c0); cols.Add(c0); cols.Add(c1); cols.Add(c1);
                    // Both sides, so it shows whichever way it's turned.
                    tris.AddRange(new[] { v, v + 2, v + 1, v, v + 3, v + 2, v, v + 1, v + 2, v, v + 2, v + 3 });
                }
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            return mesh;
        }

        /// <summary>Throws away a shape's mesh when the shape is removed, so redraws don't pile them up.</summary>
        private class FreeMeshWhenGone : MonoBehaviour
        {
            public Mesh Mesh;
            private void OnDestroy() { if (Mesh != null) Destroy(Mesh); }
        }

        /// <summary>A hollow rounded rectangle: drawn as four strips.</summary>
        private static void Frame(Panel panel, ThemePart p, float z, Color col, int queue)
        {
            float t = Mathf.Max(0.0005f, p.thickness);
            panel.Slab(p.x, p.y + p.h / 2f - t / 2f, z, p.w, t, PartDepth, t / 2f, col, col, queue);
            panel.Slab(p.x, p.y - p.h / 2f + t / 2f, z, p.w, t, PartDepth, t / 2f, col, col, queue);
            panel.Slab(p.x - p.w / 2f + t / 2f, p.y, z, t, p.h, PartDepth, t / 2f, col, col, queue);
            panel.Slab(p.x + p.w / 2f - t / 2f, p.y, z, t, p.h, PartDepth, t / 2f, col, col, queue);
        }

        private static string Key(ThemePart p) => p.role + "#" + p.index;
        private static (string, int) Split(string key)
        {
            int i = key.IndexOf('#');
            return (key.Substring(0, i), int.Parse(key.Substring(i + 1)));
        }

        /// <summary>
        /// Adds a part's area to its button. Parts that overlap join into one area; a part somewhere
        /// else (some themes have the page arrows twice) becomes a second area for the same button.
        /// </summary>
        private static void Grow(Dictionary<string, List<Rect>> d, string key, Rect r)
        {
            if (!d.TryGetValue(key, out var list)) d[key] = list = new List<Rect>();
            for (int i = 0; i < list.Count; i++)
            {
                var old = list[i];
                if (old.xMax + 0.001f < r.xMin || r.xMax + 0.001f < old.xMin || old.yMax + 0.001f < r.yMin || r.yMax + 0.001f < old.yMin) continue;
                list[i] = Rect.MinMaxRect(Mathf.Min(old.xMin, r.xMin), Mathf.Min(old.yMin, r.yMin), Mathf.Max(old.xMax, r.xMax), Mathf.Max(old.yMax, r.yMax));
                return;
            }
            list.Add(r);
        }

        public static Color Colour(string hex)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString("#" + hex, out var c)) return c;
            return Color.white;
        }

        private static TextAlignmentOptions Align(string a) =>
            a == "left" ? TextAlignmentOptions.Left : a == "right" ? TextAlignmentOptions.Right : TextAlignmentOptions.Center;

        private static IconKind IconFor(string name)
        {
            switch (name)
            {
                case "home": return IconKind.Home;
                case "search": return IconKind.Search;
                case "back": return IconKind.Back;
                case "left": return IconKind.ChevronLeft;
                case "right": return IconKind.ChevronRight;
                case "logout": return IconKind.Logout;
                case "close": return IconKind.Close;
                default: return IconKind.None;
            }
        }
    }
}
