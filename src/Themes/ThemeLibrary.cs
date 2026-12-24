using System.Collections.Generic;
using System.IO;

namespace GTagMenu.UI.Themes
{
    /// <summary>
    /// Finds theme files. Every file in the Themes folder is built into the mod, so nothing extra has
    /// to be installed. Want to try a change without rebuilding? Put an edited copy in
    /// BepInEx/plugins/GTagMenu/Themes/ and it's used instead.
    /// </summary>
    public static class ThemeLibrary
    {
        private static readonly Dictionary<string, ThemeFile> cache = new Dictionary<string, ThemeFile>();

        /// <summary>The theme file with this id, or null if there isn't one (like Flow's own theme).</summary>
        public static ThemeFile Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (cache.TryGetValue(id, out var f)) return f;
            f = Load(id);
            cache[id] = f;
            return f;
        }

        /// <summary>The theme ids in menu order (from Themes/Files/order.txt).</summary>
        public static IEnumerable<string> Order()
        {
            using (var s = typeof(ThemeLibrary).Assembly.GetManifestResourceStream("Themes.order.txt"))
            {
                if (s == null) yield break;
                using (var r = new StreamReader(s))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                        if (line.Trim().Length > 0 && line.Trim() != "flow") yield return line.Trim();
                }
            }
        }

        /// <summary>Forget loaded files so edited copies are picked up again.</summary>
        public static void Reload() => cache.Clear();

        private static ThemeFile Load(string id)
        {
            try
            {
                string folder = Path.Combine(Path.GetDirectoryName(typeof(ThemeLibrary).Assembly.Location) ?? "", "Themes");
                string loose = Path.Combine(folder, id + ".json");
                if (File.Exists(loose)) return ThemeJson.Read(File.ReadAllText(loose));

                using (var s = typeof(ThemeLibrary).Assembly.GetManifestResourceStream("Themes." + id + ".json"))
                {
                    if (s == null) return null;
                    using (var r = new StreamReader(s)) return ThemeJson.Read(r.ReadToEnd());
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"Theme '{id}' couldn't be read: {e.Message}");
                return null;
            }
        }
    }
}
