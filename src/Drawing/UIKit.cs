using System;
using System.Collections.Generic;
using GTagMenu.Core;
using TMPro;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>All the menu colours in one place. "Glass" colours are see-through.</summary>
    public static class Theme
    {
        // Glass panel body (top / bottom of the gradient)
        public static readonly Color GlassTop = new Color(0.17f, 0.19f, 0.26f, 0.80f);
        public static readonly Color GlassBottom = new Color(0.07f, 0.08f, 0.12f, 0.88f);
        public static readonly Color Rim = new Color(1f, 1f, 1f, 0.22f);
        public static readonly Color Well = new Color(0f, 0f, 0f, 0.28f);

        public static readonly Color Button = new Color(0.25f, 0.28f, 0.37f, 0.92f);
        /// <summary>A button that's switched on / playing: a bit lighter and a bit more see-through.</summary>
        public static readonly Color ButtonOn = new Color(0.47f, 0.52f, 0.66f, 0.74f);
        public static readonly Color Star = new Color(0.96f, 0.88f, 0.64f, 1f);
        /// <summary>Selected things (current tab, current page): a lighter, frosted glass. No bright blue.</summary>
        public static readonly Color Accent = new Color(0.46f, 0.50f, 0.61f, 0.92f);
        public static readonly Color On = new Color(0.22f, 0.78f, 0.48f, 1f);
        public static readonly Color Danger = new Color(0.90f, 0.30f, 0.34f, 1f);
        public static readonly Color Icon = new Color(0.94f, 0.96f, 1.00f, 1f);
        public static readonly Color Text = Color.white;
        public static readonly Color SubText = new Color(0.72f, 0.76f, 0.85f, 1f);
        public static readonly Color Off = new Color(0.40f, 0.43f, 0.52f, 1f);

        // Kept for the PC menu
        public static readonly Color Body = new Color(0.09f, 0.10f, 0.13f);
        public static readonly Color Bar = new Color(0.14f, 0.15f, 0.20f);
        public static readonly Color Hover = new Color(0.30f, 0.34f, 0.44f);

        public static Color ButtonFor(MenuButton b, Color off) => b != null && b.Active ? ButtonOn : off;

        public static Color WithAlpha(Color c, float a) { c.a = a; return c; }
        public static Color Lighter(Color c, float k) => new Color(Mathf.Min(1, c.r * k + 0.03f), Mathf.Min(1, c.g * k + 0.03f), Mathf.Min(1, c.b * k + 0.03f), c.a);
        public static Color Darker(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);
    }

    /// <summary>Something you can press: a rounded slab plus what it does.</summary>
    public class Hit
    {
        public Transform Box;
        public Vector2 Size;
        public float Radius;
        public Color Color;
        /// <summary>Optional: the exact outline to light up when you point at it (centred on Box).
        /// Without it the light is a rounded box of Size and Radius.</summary>
        public Mesh HoverMesh;
        /// <summary>Don't light this button up when pointed at (recreated menus, like their originals).</summary>
        public bool NoHover;
        public Action Action;
        /// <summary>Keeps firing while held (used for the scroll arrows).</summary>
        public bool Repeat;
        /// <summary>Optional tag, e.g. "topbar", so scrolling knows where you're pointing.</summary>
        public string Tag;
        /// <summary>The menu button this hit belongs to (for grip = settings, trigger = favourite).</summary>
        public MenuButton Button;

        /// <summary>Is this world point over the button (ignoring how deep it is)?</summary>
        public bool Covers(Vector3 world, float pad, float depthRange = -1f)
        {
            if (Box == null) return false;
            var p = Box.InverseTransformPoint(world);
            if (depthRange > 0f && Mathf.Abs(p.z) > depthRange) return false;
            return Mathf.Abs(p.x) <= Size.x / 2f + pad && Mathf.Abs(p.y) <= Size.y / 2f + pad;
        }
    }

    /// <summary>
    /// A 3D panel built from rounded slabs and text. Its front faces local -Z (towards you).
    /// Positions are in metres from the panel centre.
    /// </summary>
    public class Panel
    {
        // Draw order for see-through parts: body, wells, buttons, details, then text (TMP = 3000).
        public const int QRim = 3988, QBody = 3990, QBar = 3991, QHover = 3992, QButton = 3993, QDetail = 3995, QText = 4010;

        public readonly Transform Root;
        public readonly Transform Content;
        public readonly List<Hit> Hits = new List<Hit>();
        public float Thickness;
        /// <summary>Multiplies the alpha of everything drawn (text excluded).</summary>
        public float Alpha = 1f;
        /// <summary>How bright the back of each slab is (0.6 gives Flow's own look some depth). Theme files
        /// set 1, so their colours show exactly as measured from whichever side you look.</summary>
        public float BackShade = 0.6f;

        public float Front => -Thickness / 2f;
        /// <summary>Theme text style for every label on this panel.</summary>
        public bool Caps, Italic;

        public Panel(string name, float thickness)
        {
            Root = new GameObject(name).transform;
            UnityEngine.Object.DontDestroyOnLoad(Root.gameObject);
            Content = new GameObject("Content").transform;
            Content.SetParent(Root, false);
            Thickness = thickness;
        }

        public void SetVisible(bool visible)
        {
            if (Root.gameObject.activeSelf != visible) Root.gameObject.SetActive(visible);
        }

        public void Clear()
        {
            Hits.Clear();
            // Hide first: Destroy only happens at the end of the frame, and until then the old and
            // new pieces would both draw on top of each other (the flicker when a menu redraws).
            for (int i = Content.childCount - 1; i >= 0; i--)
            {
                var go = Content.GetChild(i).gameObject;
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
            }
        }

        // ---------- building blocks ----------

        /// <summary>A rounded slab centred at (x, y, z). Colour fades from `top` to `bottom`.</summary>
        public GameObject Slab(float x, float y, float z, float w, float h, float d, float r, Color top, Color bottom, int queue, Transform parent = null)
        {
            var go = new GameObject("Slab");
            go.transform.SetParent(parent ?? Content, false);
            go.transform.localPosition = new Vector3(x, y, z);
            go.AddComponent<MeshFilter>().sharedMesh = UIKit.RoundedSlab(w, h, d, r, top, bottom, BackShade);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.Mat(new Color(1f, 1f, 1f, Alpha), queue);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>The see-through glass body with a soft bright rim.</summary>
        public void GlassBody(float w, float h, float r)
        {
            Slab(0f, 0f, 0f, w, h, Thickness, r, Theme.GlassTop, Theme.GlassBottom, QBody);
        }

        /// <summary>A darker sunken area on the front face (for bars, sidebars).</summary>
        public void Well(float x, float y, float w, float h, float r)
        {
            Slab(x, y, Front - 0.0006f, w, h, 0.001f, r, Theme.Well, Theme.WithAlpha(Theme.Well, Theme.Well.a * 1.3f), QBar);
        }

        /// <summary>Text sitting on a surface at depth z. It auto-sizes to fit the w×h box.</summary>
        public TextMeshPro Label(string text, float x, float y, float z, float w, float h, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, bool wrap = false, bool bold = false)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(Content, false);
            go.transform.localPosition = new Vector3(x, y, z - 0.0008f);
            var t = go.AddComponent<TextMeshPro>();
            var font = UIKit.Font;
            if (font != null) t.font = font;
            t.text = text;
            t.color = color;
            t.alignment = align;
            t.fontStyle = (bold ? FontStyles.Bold : FontStyles.Normal) | (Caps ? FontStyles.UpperCase : 0) | (Italic ? FontStyles.Italic : 0);
            t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.enableAutoSizing = true;
            t.fontSizeMin = 0.01f;
            t.fontSizeMax = h * 12f;
            t.margin = Vector4.zero;
            t.rectTransform.sizeDelta = new Vector2(w, h);
            // One shared text material for every label (asking TMP for fontMaterial makes a new material each time).
            var tm = UIKit.TextMaterial;
            if (tm != null) t.fontSharedMaterial = tm;
            else
            {
                t.fontMaterial.renderQueue = QText;
                if (t.fontMaterial.HasProperty("_PerspectiveFilter")) t.fontMaterial.SetFloat("_PerspectiveFilter", 0f);
            }
            return t;
        }

        /// <summary>A raised, rounded button with an optional label.</summary>
        public Hit Button(float x, float y, float w, float h, string text, Action onPress, Color? color = null,
            float depth = 0.007f, TextAlignmentOptions align = TextAlignmentOptions.Center, float textScale = 0.5f, float? radius = null, Color? textColor = null)
        {
            var c = color ?? Theme.Button;
            float r = radius ?? Mathf.Min(Mathf.Min(w, h) * 0.16f, 0.012f);
            var box = Slab(x, y, Front - depth / 2f, w, h, depth, r, Theme.Lighter(c, 1.18f), Theme.Darker(c, 0.82f), QButton);
            if (!string.IsNullOrEmpty(text))
            {
                float pad = Mathf.Min(w, h) * 0.22f;
                Label(text, x, y, Front - depth, w - pad * 2f, h * textScale, textColor ?? Theme.Text, align, bold: true);
            }
            var hit = new Hit { Box = box.transform, Size = new Vector2(w, h), Radius = r, Color = c, Action = onPress };
            Hits.Add(hit);
            return hit;
        }

        /// <summary>A quick light flash over a button so you can tell it was pressed.</summary>
        public void Flash(Hit h)
        {
            if (h == null || h.Box == null) return;
            var c = new Color(1f, 1f, 1f, 0.22f);
            var go = new GameObject("Flash");
            go.transform.SetParent(Root, false);
            // Sit right on the pressed button's face, whatever its depth (themes use thinner buttons).
            var local = Root.InverseTransformPoint(h.Box.position);
            var mfBox = h.Box.GetComponent<MeshFilter>();
            float half = mfBox != null && mfBox.sharedMesh != null ? mfBox.sharedMesh.bounds.extents.z : 0.0035f;
            go.transform.localPosition = new Vector3(local.x, local.y, local.z - half - 0.0008f);
            go.AddComponent<MeshFilter>().sharedMesh = UIKit.RoundedSlab(h.Size.x, h.Size.y, 0.001f, h.Radius, c, c);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.Mat(Color.white, QText - 2);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            UnityEngine.Object.Destroy(go, 0.16f);
        }

        /// <summary>Small star in the corner of favourited buttons.</summary>
        public void FavMark(float x, float y, float z, float s)
        {
            Icon(IconKind.Favourites, x, y, z, s * 1.5f, Theme.Star, layer: 2);
        }

        /// <summary>Flat rounded shape drawn on top of a button (z = button's front face).
        /// `layer` stacks shapes: higher layers draw on top.</summary>
        public GameObject Shape(float x, float y, float z, float w, float h, float r, Color color, float angle = 0f, int layer = 0)
        {
            var go = Slab(x, y, z - 0.0005f - layer * 0.0004f, w, h, 0.001f, r, color, color, QDetail + layer);
            if (angle != 0f) go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            return go;
        }

        public GameObject Circle(float x, float y, float z, float size, Color color, int layer = 0) =>
            Shape(x, y, z, size, size, size / 2f, color, 0f, layer);

        /// <summary>An on/off switch: a pill track with a round knob.</summary>
        public void Switch(float x, float y, float z, float w, bool on)
        {
            float h = w * 0.55f;
            Shape(x, y, z, w, h, h / 2f, on ? Theme.On : Theme.Off);
            float k = h * 0.78f;
            Circle(x + (on ? 1f : -1f) * (w / 2f - h / 2f), y, z, k, Color.white, 1);
        }

        /// <summary>Shows a texture (e.g. a live player picture) as a flat w x h rectangle.</summary>
        public GameObject Picture(Texture tex, float x, float y, float z, float w, float h, int layer = 1)
        {
            if (tex == null) return null;
            var go = new GameObject("Picture");
            go.transform.SetParent(Content, false);
            go.transform.localPosition = new Vector3(x, y, z - 0.0008f - layer * 0.0003f);
            go.transform.localScale = new Vector3(w, h, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = UIKit.Quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.TexMat(tex, QDetail + 1 + layer);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Draws a line icon centred on (x, y), s metres across. (`bg` is ignored, kept for old calls.)</summary>
        public GameObject Icon(IconKind kind, float x, float y, float z, float s, Color? color = null, Color? bg = null, int layer = 1)
        {
            if (kind == IconKind.None) return null;
            var go = new GameObject("Icon");
            go.transform.SetParent(Content, false);
            go.transform.localPosition = new Vector3(x, y, z - 0.0009f - layer * 0.0003f);
            go.transform.localScale = new Vector3(s, s, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = UIKit.Quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.IconMat(kind, color ?? Theme.Icon, QDetail + 2 + layer);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }

    public static class UIKit
    {
        private static Shader shader;
        private static readonly Dictionary<(Color, int), Material> mats = new Dictionary<(Color, int), Material>();
        private static readonly Dictionary<SlabKey, Mesh> meshes = new Dictionary<SlabKey, Mesh>();
        private static TMP_FontAsset font;
        private static Material textMat;
        private static Mesh quad;
        private static readonly Dictionary<(IconKind, Color, int), Material> iconMats = new Dictionary<(IconKind, Color, int), Material>();

        /// <summary>Mesh cache key that does not allocate a string every time a slab is made.</summary>
        private struct SlabKey : IEquatable<SlabKey>
        {
            private readonly int w, h, d, r;
            private readonly Color32 top, bottom;
            public SlabKey(float w, float h, float d, float r, Color top, Color bottom)
            {
                this.w = Mathf.RoundToInt(w * 10000f); this.h = Mathf.RoundToInt(h * 10000f);
                this.d = Mathf.RoundToInt(d * 10000f); this.r = Mathf.RoundToInt(r * 10000f);
                this.top = top; this.bottom = bottom;
            }
            public bool Equals(SlabKey o) => w == o.w && h == o.h && d == o.d && r == o.r && top.Equals(o.top) && bottom.Equals(o.bottom);
            public override bool Equals(object obj) => obj is SlabKey o && Equals(o);
            public override int GetHashCode()
            {
                unchecked
                {
                    int hc = w; hc = hc * 31 + h; hc = hc * 31 + d; hc = hc * 31 + r;
                    hc = hc * 31 + top.r; hc = hc * 31 + top.g; hc = hc * 31 + top.b; hc = hc * 31 + top.a;
                    hc = hc * 31 + bottom.r; hc = hc * 31 + bottom.g; hc = hc * 31 + bottom.b; hc = hc * 31 + bottom.a;
                    return hc;
                }
            }
        }

        /// <summary>One shared material for all panel text.</summary>
        public static Material TextMaterial
        {
            get
            {
                if (textMat != null) return textMat;
                var f = Font;
                if (f == null || f.material == null) return null;
                textMat = new Material(f.material) { renderQueue = Panel.QText };
                // TMP fades text out when it is seen at an angle (its "perspective filter"); on small world-space
                // menus that made labels vanish when you tilt your hand or look from the side. Turn it off.
                if (textMat.HasProperty("_PerspectiveFilter")) textMat.SetFloat("_PerspectiveFilter", 0f);
                return textMat;
            }
        }

        /// <summary>A 1x1 quad facing -Z (towards you).</summary>
        public static Mesh Quad
        {
            get
            {
                if (quad != null) return quad;
                quad = new Mesh { name = "GTagMenu Quad" };
                quad.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) });
                quad.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                quad.SetColors(new List<Color> { Color.white, Color.white, Color.white, Color.white });
                quad.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
                quad.RecalculateBounds();
                return quad;
            }
        }

        public static Material IconMat(IconKind kind, Color c, int queue)
        {
            if (iconMats.TryGetValue((kind, c, queue), out var m) && m != null) return m;
            m = new Material(Mat(Color.white, queue)) { mainTexture = Icons.Get(kind), color = c, renderQueue = queue };
            iconMats[(kind, c, queue)] = m;
            return m;
        }

        private static readonly Dictionary<(Texture, int), Material> texMats = new Dictionary<(Texture, int), Material>();

        /// <summary>Material that shows a texture as-is (live player views).</summary>
        public static Material TexMat(Texture tex, int queue)
        {
            if (texMats.TryGetValue((tex, queue), out var m) && m != null) return m;
            var sh = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Texture");
            m = new Material(sh) { mainTexture = tex, renderQueue = queue };
            texMats[(tex, queue)] = m;
            return m;
        }

        /// <summary>Flat unlit material that uses vertex colours and supports see-through.</summary>
        public static Material Mat(Color c, int queue)
        {
            if (mats.TryGetValue((c, queue), out var m) && m != null) return m;
            if (shader == null)
                shader = Shader.Find("GUI/Text Shader") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            m = new Material(shader) { color = c, renderQueue = queue };
            mats[(c, queue)] = m;
            return m;
        }

        public static TMP_FontAsset Font
        {
            get
            {
                if (font != null) return font;
                // Prefer a clean sans font; fall back to the game's name-tag font.
                font = TMP_Settings.defaultFontAsset;
                if (font == null)
                {
                    var rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                    if (rig != null && rig.playerText1 != null) font = rig.playerText1.font;
                }
                return font;
            }
        }

        /// <summary>
        /// A rounded rectangle with depth: front face (towards -Z), back face and side walls.
        /// Meshes are cached, so lots of same-sized buttons share one.
        /// </summary>
        public static Mesh RoundedSlab(float w, float h, float d, float r, Color top, Color bottom, float backShade = 0.6f)
        {
            r = Mathf.Clamp(r, 0f, Mathf.Min(w, h) / 2f);
            var key = new SlabKey(w, h, d, r, top, bottom);
            if (meshes.TryGetValue(key, out var cached) && cached != null) return cached;

            const int seg = 8;
            var ring = new List<Vector2>();
            var corners = new[]
            {
                new Vector2(w / 2f - r, h / 2f - r), new Vector2(-w / 2f + r, h / 2f - r),
                new Vector2(-w / 2f + r, -h / 2f + r), new Vector2(w / 2f - r, -h / 2f + r),
            };
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = (c * 90f + i * 90f / seg) * Mathf.Deg2Rad;
                    ring.Add(corners[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }

            int n = ring.Count;
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            // The game renders in linear colour space and this shader doesn't convert vertex
            // colours, so convert here or everything comes out washed-out.
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color ColAt(float y, float shade)
            {
                var c = Color.Lerp(bottom, top, Mathf.InverseLerp(-h / 2f, h / 2f, y));
                c = new Color(c.r * shade, c.g * shade, c.b * shade, c.a);
                if (linear) { var l = c.linear; l.a = c.a; c = l; }
                return c;
            }

            // Front (z = -d/2) and back (z = +d/2) faces as fans.
            for (int face = 0; face < 2; face++)
            {
                float z = face == 0 ? -d / 2f : d / 2f;
                float shade = face == 0 ? 1f : backShade;
                int start = verts.Count;
                verts.Add(new Vector3(0f, 0f, z));
                cols.Add(ColAt(0f, shade));
                foreach (var p in ring) { verts.Add(new Vector3(p.x, p.y, z)); cols.Add(ColAt(p.y, shade)); }
                for (int i = 0; i < n; i++)
                {
                    int a = start + 1 + i, b = start + 1 + (i + 1) % n;
                    if (face == 0) { tris.Add(start); tris.Add(b); tris.Add(a); }
                    else { tris.Add(start); tris.Add(a); tris.Add(b); }
                }
            }

            // Side walls, a little darker so the thickness reads.
            if (d > 0.0015f)
            {
                int start = verts.Count;
                foreach (var p in ring)
                {
                    verts.Add(new Vector3(p.x, p.y, -d / 2f)); cols.Add(ColAt(p.y, 0.75f));
                    verts.Add(new Vector3(p.x, p.y, d / 2f)); cols.Add(ColAt(p.y, 0.6f));
                }
                for (int i = 0; i < n; i++)
                {
                    int a = start + i * 2, b = start + ((i + 1) % n) * 2;
                    tris.Add(a); tris.Add(b); tris.Add(a + 1);
                    tris.Add(b); tris.Add(b + 1); tris.Add(a + 1);
                }
            }

            var mesh = new Mesh { name = "RoundedSlab" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            meshes[key] = mesh;
            return mesh;
        }

        /// <summary>Which button (if any) a ray points at, and where it hits the panel's button surface.</summary>
        public static Hit RayHit(Panel panel, Ray ray, float surfaceZ, out Vector3 point, out bool onPanel, Vector2 panelSize)
        {
            point = ray.origin + ray.direction * 3f;
            onPanel = false;
            var plane = new Plane(-panel.Root.forward, panel.Root.TransformPoint(0f, 0f, surfaceZ));
            if (!plane.Raycast(ray, out float dist) || dist > 5f) return null;
            var p = ray.GetPoint(dist);
            var local = panel.Root.InverseTransformPoint(p);
            if (Mathf.Abs(local.x) > panelSize.x / 2f || Mathf.Abs(local.y) > panelSize.y / 2f) return null;
            point = p;
            onPanel = true;
            for (int i = panel.Hits.Count - 1; i >= 0; i--)
                if (panel.Hits[i].Covers(p, 0.001f)) return panel.Hits[i];
            return null;
        }

        /// <summary>A small white ball mesh for pointer dots (a real sphere, so it looks round from every side).</summary>
        public static GameObject Dot(string name, float diameter, int queue)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.localScale = Vector3.one * diameter;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = Mat(Color.white, queue);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        public static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }
    }

    /// <summary>A soft light layer over whatever button you're pointing at.</summary>
    public class HoverRing
    {
        /// <summary>Above every button (and theme part), under icons (QDetail + 3) and text.</summary>
        public const int QHoverLight = Panel.QDetail + 1;

        private readonly Transform t;
        private readonly MeshFilter mf;
        private Hit last;

        public HoverRing(Panel panel)
        {
            var go = new GameObject("Hover");
            go.transform.SetParent(panel.Root, false);
            mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.Mat(Color.white, QHoverLight);   // above buttons, under icons and text
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t = go.transform;
            go.SetActive(false);
        }

        public void Show(Panel panel, Hit hit)
        {
            if (hit == null || hit.Box == null || hit.NoHover) { t.gameObject.SetActive(false); last = null; return; }
            t.gameObject.SetActive(true);
            if (hit != last)
            {
                // (RoundedSlab shares its shapes through a cache, so never destroy one here: that used to
                // wipe out the next row's highlight, so only every other row lit up.)
                last = hit;
                if (hit.HoverMesh != null) mf.sharedMesh = hit.HoverMesh;
                else
                {
                    // Flow's own look: the whole raised button turns blue, its edges too (only tinting the
                    // front face left the dark edges showing around it, like a shifted outline).
                    var c = Color.Lerp(hit.Color, new Color(0.30f, 0.38f, 0.70f), 0.75f);
                    var bf = hit.Box.GetComponent<MeshFilter>();
                    float depth = bf != null && bf.sharedMesh != null ? bf.sharedMesh.bounds.size.z : 0.007f;
                    mf.sharedMesh = UIKit.RoundedSlab(hit.Size.x + 0.0006f, hit.Size.y + 0.0006f, depth + 0.0004f, hit.Radius + 0.0003f,
                        Theme.Lighter(c, 1.18f), Theme.Darker(c, 0.82f));
                }
            }
            var mfBox = hit.Box.GetComponent<MeshFilter>();
            float half = mfBox != null && mfBox.sharedMesh != null ? mfBox.sharedMesh.bounds.extents.z : 0.003f;
            var local = panel.Root.InverseTransformPoint(hit.Box.position);
            // Theme hover shapes are flat and sit on the face; Flow's is a whole block around the button.
            t.localPosition = hit.HoverMesh != null ? new Vector3(local.x, local.y, local.z - half - 0.0006f) : local;
            t.localScale = hit.Box.localScale;
            t.localRotation = Quaternion.identity;
        }
    }
}
