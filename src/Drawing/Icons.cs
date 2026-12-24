using System.Collections.Generic;
using GTagMenu.Core;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// Clean line icons drawn once into textures (24x24 grid like most icon sets, 2-unit strokes),
    /// shared by all three menus: IMGUI draws the texture, the 3D menus put it on a little quad.
    /// </summary>
    public static class Icons
    {
        private const int Px = 96;
        private const float Unit = Px / 24f;
        private static readonly Dictionary<IconKind, Texture2D> cache = new Dictionary<IconKind, Texture2D>();

        private struct Seg { public Vector2 A, B; }
        private struct Dot { public Vector2 C; public float R; }

        public static Texture2D Get(IconKind kind)
        {
            if (cache.TryGetValue(kind, out var t) && t != null) return t;
            var segs = new List<Seg>();
            var dots = new List<Dot>();
            Build(kind, segs, dots);
            t = Render(segs, dots);
            cache[kind] = t;
            return t;
        }

        // ---------------- shapes (24x24 grid, y down) ----------------

        private static void Line(List<Seg> s, params float[] p)
        {
            for (int i = 0; i + 3 < p.Length; i += 2)
                s.Add(new Seg { A = new Vector2(p[i], p[i + 1]), B = new Vector2(p[i + 2], p[i + 3]) });
        }

        private static void Arc(List<Seg> s, float cx, float cy, float rx, float ry, float a0, float a1, int steps = 24)
        {
            Vector2 prev = default;
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)steps) * Mathf.Deg2Rad;
                var p = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
                if (i > 0) s.Add(new Seg { A = prev, B = p });
                prev = p;
            }
        }

        private static void Ring(List<Seg> s, float cx, float cy, float r) => Arc(s, cx, cy, r, r, 0, 360, 32);

        private static void Box(List<Seg> s, float x0, float y0, float x1, float y1, float r)
        {
            Line(s, x0 + r, y0, x1 - r, y0);
            Line(s, x1, y0 + r, x1, y1 - r);
            Line(s, x1 - r, y1, x0 + r, y1);
            Line(s, x0, y1 - r, x0, y0 + r);
            Arc(s, x1 - r, y0 + r, r, r, -90, 0, 6);
            Arc(s, x1 - r, y1 - r, r, r, 0, 90, 6);
            Arc(s, x0 + r, y1 - r, r, r, 90, 180, 6);
            Arc(s, x0 + r, y0 + r, r, r, 180, 270, 6);
        }

        private static void Build(IconKind k, List<Seg> s, List<Dot> d)
        {
            switch (k)
            {
                case IconKind.Home:
                    // Simple house: one peaked outline, no door.
                    Line(s, 3.5f, 11, 12, 3.8f, 20.5f, 11);
                    Line(s, 6, 9, 6, 20, 18, 20, 18, 9);
                    break;
                case IconKind.Search:
                    Ring(s, 10.5f, 10.5f, 6.5f);
                    Line(s, 15.3f, 15.3f, 20.5f, 20.5f);
                    break;
                case IconKind.Favourites:
                {
                    var pts = new List<float>();
                    for (int i = 0; i <= 10; i++)
                    {
                        float a = (-90f + i * 36f) * Mathf.Deg2Rad;
                        float r = i % 2 == 0 ? 9.5f : 4.1f;
                        pts.Add(12 + Mathf.Cos(a) * r);
                        pts.Add(12.8f + Mathf.Sin(a) * r);
                    }
                    Line(s, pts.ToArray());
                    break;
                }
                case IconKind.Mods:
                    Box(s, 3.5f, 3.5f, 10.5f, 10.5f, 1.5f);
                    Box(s, 13.5f, 3.5f, 20.5f, 10.5f, 1.5f);
                    Box(s, 3.5f, 13.5f, 10.5f, 20.5f, 1.5f);
                    Box(s, 13.5f, 13.5f, 20.5f, 20.5f, 1.5f);
                    break;
                case IconKind.Players:
                    Ring(s, 12, 8, 4);
                    Arc(s, 12, 21, 7.5f, 7, 180, 360);
                    break;
                case IconKind.Settings:
                    Line(s, 3, 6, 21, 6);
                    Line(s, 3, 12, 21, 12);
                    Line(s, 3, 18, 21, 18);
                    d.Add(new Dot { C = new Vector2(8, 6), R = 2.6f });
                    d.Add(new Dot { C = new Vector2(16, 12), R = 2.6f });
                    d.Add(new Dot { C = new Vector2(10, 18), R = 2.6f });
                    break;
                case IconKind.Sound:
                    Line(s, 9, 18, 9, 5, 21, 3, 21, 16);
                    Ring(s, 6, 18, 3);
                    Ring(s, 18, 16, 3);
                    break;
                case IconKind.ChevronLeft: Line(s, 15, 18, 9, 12, 15, 6); break;
                case IconKind.ChevronRight: Line(s, 9, 18, 15, 12, 9, 6); break;
                case IconKind.Close: Line(s, 6, 6, 18, 18); Line(s, 18, 6, 6, 18); break;
                case IconKind.Copy:
                    Box(s, 8.5f, 8.5f, 20.5f, 20.5f, 2);
                    Line(s, 4, 15.5f, 4, 5.5f, 5.5f, 4, 15.5f, 4);
                    break;
                case IconKind.Eye:
                    Arc(s, 12, 12, 10, 6.5f, 0, 360, 40);
                    Ring(s, 12, 12, 3);
                    break;
                case IconKind.Stop: Box(s, 6, 6, 18, 18, 2); break;
                case IconKind.Play: Line(s, 7, 4, 19, 12, 7, 20, 7, 4); break;
                case IconKind.Refresh:
                    Arc(s, 12, 12, 8, 8, -60, 230);
                    Line(s, 16, 3.5f, 16.3f, 5.1f + 0.6f, 14.4f, 7.2f);
                    break;
                case IconKind.Back: Line(s, 20, 12, 4, 12); Line(s, 10, 6, 4, 12, 10, 18); break;
                case IconKind.Logout:
                    Line(s, 9, 21, 5, 21, 5, 3, 9, 3);
                    Line(s, 16, 17, 21, 12, 16, 7);
                    Line(s, 21, 12, 9, 12);
                    break;
                case IconKind.Folder:
                    Line(s, 3, 19, 3, 5, 9, 5, 11, 7.5f, 21, 7.5f, 21, 19, 3, 19);
                    break;
            }
        }

        private static Texture2D Render(List<Seg> segs, List<Dot> dots)
        {
            var t = new Texture2D(Px, Px, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color[Px * Px];
            float half = 1.0f * Unit; // stroke 2 units wide
            for (int y = 0; y < Px; y++)
                for (int x = 0; x < Px; x++)
                {
                    // texture rows go up, the grid goes down
                    var p = new Vector2((x + 0.5f) / Unit, (Px - y - 0.5f) / Unit);
                    float best = 999f;
                    foreach (var s in segs)
                    {
                        var ab = s.B - s.A;
                        float t01 = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(p - s.A, ab) / ab.sqrMagnitude) : 0f;
                        best = Mathf.Min(best, Vector2.Distance(p, s.A + ab * t01));
                    }
                    float a = Mathf.Clamp01(half - best * Unit + 0.5f);
                    foreach (var dt in dots)
                        a = Mathf.Max(a, Mathf.Clamp01(0.5f - (Vector2.Distance(p, dt.C) - dt.R) * Unit));
                    px[y * Px + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }
    }
}
