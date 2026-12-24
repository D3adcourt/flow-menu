using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GTagMenu.UI.Themes
{
    /// <summary>
    /// Reads and writes theme files (simple JSON). Unity's own JsonUtility can't see the theme
    /// classes inside a mod, so this small reader/writer does the job instead.
    /// </summary>
    public static class ThemeJson
    {
        // ---------------- writing ----------------

        public static string Write(ThemeFile f)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"id\": ").Append(Quote(f.id)).Append(",\n");
            sb.Append("  \"name\": ").Append(Quote(f.name)).Append(",\n");
            sb.Append("  \"keyColor\": ").Append(Quote(f.keyColor)).Append(",\n");
            sb.Append("  \"keyBackColor\": ").Append(Quote(f.keyBackColor)).Append(",\n");
            sb.Append("  \"parts\": [\n");
            for (int i = 0; i < f.parts.Count; i++)
            {
                var p = f.parts[i];
                sb.Append("    { ");
                sb.Append("\"role\": ").Append(Quote(p.role));
                if (p.index != 0) sb.Append(", \"index\": ").Append(p.index);
                sb.Append(", \"kind\": ").Append(Quote(p.kind));
                sb.Append(", \"x\": ").Append(Num(p.x)).Append(", \"y\": ").Append(Num(p.y));
                sb.Append(", \"w\": ").Append(Num(p.w)).Append(", \"h\": ").Append(Num(p.h));
                if (p.radius > 0f) sb.Append(", \"radius\": ").Append(Num(p.radius));
                if (p.thickness > 0f) sb.Append(", \"thickness\": ").Append(Num(p.thickness));
                sb.Append(", \"color\": ").Append(Quote(p.color));
                if (p.kind == "text")
                {
                    sb.Append(", \"text\": ").Append(Quote(p.text));
                    sb.Append(", \"align\": ").Append(Quote(p.align));
                    if (p.bold) sb.Append(", \"bold\": true");
                    if (p.italic) sb.Append(", \"italic\": true");
                    if (p.caps) sb.Append(", \"caps\": true");
                    if (p.cap > 0f) sb.Append(", \"cap\": ").Append(Num(p.cap));
                }
                if (!string.IsNullOrEmpty(p.color2)) sb.Append(", \"color2\": ").Append(Quote(p.color2));
                if (!string.IsNullOrEmpty(p.shape)) sb.Append(", \"shape\": ").Append(Quote(p.shape));
                if (!string.IsNullOrEmpty(p.icon)) sb.Append(", \"icon\": ").Append(Quote(p.icon));
                if (!string.IsNullOrEmpty(p.cycle)) sb.Append(", \"cycle\": ").Append(Quote(p.cycle)).Append(", \"cycleTime\": ").Append(Num(p.cycleTime));
                if (!string.IsNullOrEmpty(p.cycle2)) sb.Append(", \"cycle2\": ").Append(Quote(p.cycle2));
                sb.Append(" }").Append(i < f.parts.Count - 1 ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        private static string Num(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

        private static string Quote(string s)
        {
            s = s ?? "";
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') { }
                else if (c < ' ') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        // ---------------- reading ----------------

        public static ThemeFile Read(string json)
        {
            int i = 0;
            var root = Value(json, ref i) as Dictionary<string, object>;
            if (root == null) return null;
            var f = new ThemeFile { id = Str(root, "id"), name = Str(root, "name"), keyColor = Str(root, "keyColor"), keyBackColor = Str(root, "keyBackColor") };
            if (root.TryGetValue("parts", out var list) && list is List<object> items)
                foreach (var o in items)
                {
                    if (!(o is Dictionary<string, object> d)) continue;
                    f.parts.Add(new ThemePart
                    {
                        role = Str(d, "role", "decor"), index = (int)Flt(d, "index"), kind = Str(d, "kind", "box"),
                        x = Flt(d, "x"), y = Flt(d, "y"), w = Flt(d, "w"), h = Flt(d, "h"),
                        radius = Flt(d, "radius"), thickness = Flt(d, "thickness"), color = Str(d, "color", "FFFFFFFF"),
                        text = Str(d, "text"), align = Str(d, "align", "center"),
                        bold = Bool(d, "bold"), italic = Bool(d, "italic"), caps = Bool(d, "caps"), color2 = Str(d, "color2"), shape = Str(d, "shape"), icon = Str(d, "icon"),
                        cycle = Str(d, "cycle"), cycle2 = Str(d, "cycle2"), cycleTime = Flt(d, "cycleTime"), cap = Flt(d, "cap"),
                    });
                }
            return f;
        }

        private static string Str(Dictionary<string, object> d, string k, string def = "") => d.TryGetValue(k, out var v) && v is string s ? s : def;
        private static float Flt(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is double n ? (float)n : 0f;
        private static bool Bool(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is bool b && b;

        // A tiny JSON parser: objects, arrays, strings, numbers, true/false/null.
        private static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>();
                i++;
                while (true)
                {
                    Skip(s, ref i);
                    if (s[i] == '}') { i++; return d; }
                    string key = (string)Value(s, ref i);
                    Skip(s, ref i); i++;   // ':'
                    d[key] = Value(s, ref i);
                    Skip(s, ref i);
                    if (s[i] == ',') i++;
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++;
                while (true)
                {
                    Skip(s, ref i);
                    if (s[i] == ']') { i++; return l; }
                    l.Add(Value(s, ref i));
                    Skip(s, ref i);
                    if (s[i] == ',') i++;
                }
            }
            if (c == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (s[i] != '"')
                {
                    if (s[i] == '\\')
                    {
                        i++;
                        if (s[i] == 'u')
                        {
                            // \u2212 and so on: a character by its number.
                            sb.Append((char)System.Convert.ToInt32(s.Substring(i + 1, 4), 16));
                            i += 4;
                        }
                        else sb.Append(s[i] == 'n' ? '\n' : s[i] == 't' ? '\t' : s[i]);
                    }
                    else sb.Append(s[i]);
                    i++;
                }
                i++;
                return sb.ToString();
            }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        private static void Skip(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }
    }
}
