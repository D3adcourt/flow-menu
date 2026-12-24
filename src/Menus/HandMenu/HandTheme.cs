using System.Collections.Generic;
using GTagMenu.Core;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// A look for the hand menu. "flow" is Flow's own frosted-glass look, drawn by HandMenu itself.
    /// Every other theme is a theme file in the Themes/Files folder (see Themes/README.md), drawn by
    /// ThemeRenderer. Deck OS and the PC menu don't use themes.
    /// Themes travel over the network by Id, so everyone sees your hand menu in your theme.
    /// </summary>
    public class HandTheme
    {
        public string Id, Name;

        /// <summary>The theme file for this theme, or null for Flow's own look.</summary>
        public Themes.ThemeFile File => FlowLook ? null : Themes.ThemeLibrary.Get(Id);

        /// <summary>One of Flow's own looks (drawn by HandMenu, not from a theme file).</summary>
        public bool FlowLook => Id == "flow" || Id == "flowside";

        /// <summary>Flow look with a column of categories beside the menu (side and gap are in Settings).</summary>
        public bool Sidebar;

        /// <summary>The themes made from theme files, in order (everything after Flow's own looks).</summary>
        public static List<HandTheme> FileThemes
        {
            get { if (All.Count == 0) Build(); return All.FindAll(t => !t.FlowLook); }
        }

        // ---- Flow's own look (only used when there's no theme file) ----
        public bool Glass;                       // frosted glass
        public Color BodyTop, BodyBottom;
        public Color? Outline;                   // ring around the whole menu
        public float OutlineW = 0.003f;
        public float BodyRadius = 0.014f;
        public Color Button, ButtonOn, Danger;
        public Color? ButtonOutline;
        public float ButtonOutlineW = 0.0012f;
        public float Corner = 0.0045f;          // button rounding
        public float Depth = 0.007f;            // how far buttons stick out
        public Color Text = Color.white, SubText = new Color(0.75f, 0.78f, 0.86f), Title = new Color(0.75f, 0.78f, 0.86f);
        public bool Caps, Italic;
        public Color? SidePills;                 // tall page buttons left and right of the menu

        /// <summary>The menu body (plus its outline ring and side page pills).</summary>
        public void DrawBody(Panel p, float w, float h, System.Action prev = null, System.Action next = null)
        {
            p.Caps = Caps;
            p.Italic = Italic;
            if (Outline.HasValue)
                p.Slab(0f, 0f, 0.0006f, w + OutlineW * 2f, h + OutlineW * 2f, p.Thickness * 0.9f, BodyRadius + OutlineW, Outline.Value, Outline.Value, Panel.QBody - 1);
            p.Slab(0f, 0f, 0f, w, h, p.Thickness, BodyRadius, BodyTop, BodyBottom, Panel.QBody);
            if (!SidePills.HasValue) return;
            float pw = 0.022f, ph = h * 0.62f, gap = 0.006f + (Outline.HasValue ? OutlineW : 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (w / 2f + gap + pw / 2f);
                var press = side < 0 ? prev : next;
                Btn(p, x, 0f, pw, ph, null, press, SidePills.Value, radius: Mathf.Min(Corner * 1.5f, pw / 2f), outline: Outline ?? ButtonOutline);
                p.Icon(side < 0 ? IconKind.ChevronLeft : IconKind.ChevronRight, x, 0f, p.Front - Depth - 0.0005f, pw * 0.55f, Text);
            }
        }

        /// <summary>A button in this theme's style (outline, depth, text colour).</summary>
        public Hit Btn(Panel p, float x, float y, float w, float h, string text, System.Action press, Color? color = null,
            float textScale = 0.42f, float? radius = null, Color? outline = null, float depthScale = 1f, Color? textColor = null)
        {
            float r = radius ?? Corner;
            var line = outline ?? ButtonOutline;
            if (line.HasValue)
                // Behind the button (bar queue), so it only shows as a rim around it.
                p.Slab(x, y, p.Front - 0.0004f, w + ButtonOutlineW * 2f, h + ButtonOutlineW * 2f, 0.0008f, r + ButtonOutlineW, line.Value, line.Value, Panel.QBar);
            return p.Button(x, y, w, h, text, press, color ?? Button, depth: Depth * depthScale, textScale: textScale, radius: r, textColor: textColor ?? Text);
        }

        /// <summary>Where the front of a button is, for icons and text on top of it.</summary>
        public float ButtonFront(Panel p) => p.Front - Depth - 0.0002f;

        /// <summary>Every theme: Flow first, then the theme files in the order Themes/Files/order.txt lists them.</summary>
        public static readonly List<HandTheme> All = new List<HandTheme>();
        public static HandTheme Current => Find(MenuSettings.HandTheme);

        public static HandTheme Find(string id)
        {
            if (All.Count == 0) Build();
            foreach (var t in All) if (t.Id == id) return t;
            return All[0];
        }

        private static void Build()
        {
            All.Add(new HandTheme
            {
                Id = "flow", Name = "Flow", Glass = true,
                BodyTop = Theme.GlassTop, BodyBottom = Theme.GlassBottom,
                Button = Theme.Button, ButtonOn = Theme.ButtonOn, Danger = Theme.Button,
                Text = Theme.Text, SubText = Theme.SubText, Title = Theme.SubText,
            });
            All.Add(new HandTheme
            {
                Id = "flowside", Name = "Flow Sidebar", Glass = true, Sidebar = true,
                BodyTop = Theme.GlassTop, BodyBottom = Theme.GlassBottom,
                Button = Theme.Button, ButtonOn = Theme.ButtonOn, Danger = Theme.Button,
                Text = Theme.Text, SubText = Theme.SubText, Title = Theme.SubText,
            });
            foreach (var id in Themes.ThemeLibrary.Order())
            {
                var file = Themes.ThemeLibrary.Get(id);
                if (file != null) All.Add(new HandTheme { Id = id, Name = file.name });
            }
        }
    }
}
