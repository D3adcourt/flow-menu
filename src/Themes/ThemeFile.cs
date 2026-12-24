using System;
using System.Collections.Generic;

namespace GTagMenu.UI.Themes
{
    /// <summary>
    /// One hand menu theme, as stored in Themes/Data/&lt;id&gt;.json.
    ///
    /// A theme is just a list of flat pieces ("parts") laid out on the menu: the background, outlines,
    /// decorations, and the slots where Flow puts its buttons. Every position and size is in metres,
    /// measured from the centre of the menu (x to the right, y up). Parts are listed back to front.
    /// </summary>
    [Serializable]
    public class ThemeFile
    {
        public string id;
        public string name;
        /// <summary>The theme's two colours, used for the search keyboard: the keys, and the board behind them.</summary>
        public string keyColor = "", keyBackColor = "";
        public List<ThemePart> parts = new List<ThemePart>();
    }

    [Serializable]
    public class ThemePart
    {
        /// <summary>
        /// What the part is for:
        ///   "decor"      - just for looks (background, outline, lights...)
        ///   "title"      - the menu's name / page title (text)
        ///   "version"    - the small version text
        ///   "disconnect", "prev", "next", "return", "search", "home" - buttons Flow wires up
        ///   "slot"       - where a mod button goes (index = which one, top to bottom)
        ///   "minus", "plus" - the - and + buttons used on number settings (index = slot)
        /// Text and icons belong to a part with the same role and index.
        /// </summary>
        public string role = "decor";
        public int index;

        /// <summary>"box" (a rounded rectangle), "frame" (a hollow rounded rectangle), "text" or "icon".</summary>
        public string kind = "box";

        public float x, y, w, h;
        /// <summary>Corner rounding, in metres.</summary>
        public float radius;
        /// <summary>For frames: how thick the edge is.</summary>
        public float thickness;
        /// <summary>Colour as a hex string, e.g. "2B265BFF".</summary>
        public string color = "FFFFFFFF";

        // Text only
        public string text = "";
        public string align = "center";
        public bool bold, italic, caps;
        /// <summary>Text only: how tall a capital letter is in the original's font at its size (0 = unknown,
        /// then h is used). Flow sizes its own font so capitals come out exactly this tall.</summary>
        public float cap;


        /// <summary>Optional second colour: the part fades from "color" at the top to this at the bottom.</summary>
        public string color2 = "";

        /// <summary>For kind "shape": the exact outline (see ThemeRenderer.Shape for the format).</summary>
        public string shape = "";

        // Icons only: which of Flow's icons to show (home, search, back, left, right, close, logout...)
        public string icon = "";

        /// <summary>Optional colour animation: colours (comma separated) the part goes through, evenly
        /// spaced over cycleTime seconds, then round again. cycle2 is the same for the bottom colour.</summary>
        public string cycle = "", cycle2 = "";
        public float cycleTime;
    }
}
