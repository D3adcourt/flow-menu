using System;
using TMPro;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>On-screen keyboard that pops up under the hand menu (or in front of you for Deck OS).</summary>
    public class HandKeyboard
    {
        public const string Delete = "DEL", Clear = "CLEAR", Done = "DONE", Space = "SPACE";

        private static readonly string[] Rows = { "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };

        private const float Key = 0.018f, Gap = 0.0024f, Pad = 0.008f;
        private const float DisplayH = 0.02f;
        public const float Height = Pad * 2f + DisplayH + Gap * 2f + 4 * (Key + Gap) - Gap;

        private static readonly Color FlowKeyCap = new Color(0.27f, 0.29f, 0.37f, 0.96f);
        private Color KeyCap => KeyColor ?? FlowKeyCap;
        // Dark letters on light keys, light letters on dark keys.
        private Color KeyText => KeyCap.grayscale > 0.6f ? new Color(0.08f, 0.08f, 0.1f) : Color.white;

        private readonly Panel panel;
        private float centerY;

        /// <summary>Where the keyboard sits (its centre, up/down on the menu).</summary>
        public float CenterY { get => centerY; set => centerY = value; }

        /// <summary>Theme colours for the keys and the board. Null = Flow's own colours.</summary>
        public Color? KeyColor, BackColor;

        /// <summary>Recreated menus use the original's keyboard layout (measured). Null = Flow's own keyboard.</summary>
        public Themes.ThemeFile Layout;

        /// <summary>How tall the keyboard being used is.</summary>
        public float CurrentHeight => Layout != null ? Themes.ThemeRenderer.KeyboardHeight(Layout) : Height;
        private readonly Action<string> onKey;

        public bool Open;

        /// <summary>Turns the original keyboard's key names into Flow's.</summary>
        private void OnLayoutKey(string name)
        {
            switch (name)
            {
                case "backspace": onKey(Delete); break;
                case "space": onKey(Space); break;
                case "enter": case "esc": onKey(Done); break;
                case "tab": case "caps lock": case "shift": break;   // search doesn't care about capitals
                default: onKey(name.ToUpperInvariant()); break;
            }
        }

        public HandKeyboard(Panel panel, float y, Action<string> onKey)
        {
            this.panel = panel;
            centerY = y;
            this.onKey = onKey;
        }

        public void Draw(string query)
        {
            if (!Open) return;
            if (Layout != null)
            {
                Themes.ThemeRenderer.DrawKeyboard(panel, Layout, centerY, KeyColor, BackColor, query, OnLayoutKey);
                return;
            }

            float step = Key + Gap;
            float width = 10 * step - Gap + Pad * 2f;
            float displayH = 0.02f;
            float height = Pad * 2f + displayH + Gap * 2f + 4 * step - Gap;
            float top = centerY + height / 2f;

            // Glass body
            panel.Slab(0f, centerY, 0f, width, height, panel.Thickness * 0.8f, 0.011f, BackColor ?? new Color(0.16f, 0.17f, 0.23f, 0.96f), BackColor ?? new Color(0.08f, 0.09f, 0.12f, 0.97f), Panel.QBody);

            // What you've typed so far
            float dispY = top - Pad - displayH / 2f;
            panel.Slab(0f, dispY, panel.Front - 0.0006f, width - Pad * 2f, displayH, 0.001f, 0.004f, new Color(1, 1, 1, 0.07f), new Color(1, 1, 1, 0.05f), Panel.QBar);
            bool empty = string.IsNullOrEmpty(query);
            panel.Label(empty ? "Search..." : query + "_", 0f, dispY, panel.Front - 0.001f,
                width - Pad * 4f, displayH * 0.55f, empty ? Theme.SubText : Theme.Text, TextAlignmentOptions.Left);

            float rowY = dispY - displayH / 2f - Gap * 2f - Key / 2f;
            for (int r = 0; r < Rows.Length; r++)
            {
                string keys = Rows[r];
                int count = keys.Length + (r == 2 ? 1 : 0);
                float x = -(count * step - Gap) / 2f + Key / 2f;
                foreach (char ch in keys)
                {
                    string k = ch.ToString();
                    panel.Button(x, rowY, Key, Key, k, () => onKey(k), KeyCap, depth: 0.004f, textScale: 0.5f, radius: 0.0032f, textColor: KeyText);
                    x += step;
                }
                if (r == 2) panel.Button(x, rowY, Key, Key, "Del", () => onKey(Delete), KeyCap, depth: 0.004f, textScale: 0.4f, radius: 0.0032f, textColor: KeyText);
                rowY -= step;
            }

            float inner = width - Pad * 2f;
            float spaceW = inner * 0.5f - Gap;
            float smallW = inner * 0.25f - Gap;
            float left = -inner / 2f;
            panel.Button(left + spaceW / 2f, rowY, spaceW, Key, "Space", () => onKey(Space), KeyCap, depth: 0.004f, textScale: 0.42f, radius: 0.0032f, textColor: KeyText);
            panel.Button(left + spaceW + Gap + smallW / 2f, rowY, smallW, Key, "Clear", () => onKey(Clear), KeyCap, depth: 0.004f, textScale: 0.42f, radius: 0.0032f, textColor: KeyText);
            panel.Button(inner / 2f - smallW / 2f, rowY, smallW, Key, "Done", () => onKey(Done), new Color(0.82f, 0.85f, 0.92f, 0.95f), depth: 0.004f, textScale: 0.42f, radius: 0.0032f, textColor: new Color(0.1f, 0.11f, 0.15f));
        }
    }
}
