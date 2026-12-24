using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GTagMenu.Core;

namespace GTagMenu.Core
{
    /// <summary>
    /// Saves which Flow mods (toggles) are on in flow/config/mods.txt. Each toggle gets a number,
    /// and the file holds lines like "1=true" or "2=false". Console mods are not included.
    /// </summary>
    public static class ModConfig
    {
        private static readonly List<MenuButton> toggles = new List<MenuButton>();
        private static MenuButton pcFlyToggle;
        private static bool loading;

        public static string FilePath => Path.Combine(FlowPaths.Config, "mods.txt");

        /// <summary>Give every Flow toggle its number and turn on the ones saved as true.</summary>
        public static void Load()
        {
            toggles.Clear();
            pcFlyToggle = null;
            var seen = new HashSet<MenuButton>();
            foreach (var c in MenuRegistry.Categories)
            {
                if (c == MenuRegistry.Favourites || c == SocialMenu.Console) continue;
                foreach (var s in c.Subs)
                    foreach (var b in s.Buttons)
                    {
                        if (b == null || !b.IsToggle || !seen.Add(b)) continue;
                        // PC Fly was added later: give it the last number so the saved numbers of all other mods stay the same.
                        if (b.Name == "PC Fly") { pcFlyToggle = b; continue; }
                        toggles.Add(b);
                    }
            }
            if (pcFlyToggle != null && seen.Add(pcFlyToggle)) toggles.Add(pcFlyToggle);

            for (int i = 0; i < toggles.Count; i++) toggles[i].ConfigNumber = i + 1;

            if (!File.Exists(FilePath)) { Save(); return; }

            var want = new Dictionary<int, bool>();
            try
            {
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (!int.TryParse(line.Substring(0, eq).Trim(), out int num)) continue;
                    string val = line.Substring(eq + 1).Trim().ToLowerInvariant();
                    if (val == "true" || val == "false") want[num] = val == "true";
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Mod config read failed: " + e.Message); return; }

            loading = true;
            try
            {
                foreach (var b in toggles)
                    if (b.ConfigNumber > 0 && want.TryGetValue(b.ConfigNumber, out bool on) && on != b.Enabled)
                        b.SetEnabled(on, false);
            }
            finally { loading = false; }

            // Write the full list back so every mod has a line (new mods start as false).
            Save();
        }

        /// <summary>Write every Flow toggle's state to flow/config/mods.txt.</summary>
        public static void Save()
        {
            if (loading) return;
            try
            {
                Directory.CreateDirectory(FlowPaths.Config);
                var sb = new StringBuilder();
                foreach (var b in toggles)
                    if (b.ConfigNumber > 0) sb.Append(b.ConfigNumber).Append('=').Append(b.Enabled ? "true" : "false").Append('\n');
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch (Exception e) { Plugin.Log.LogWarning("Mod config save failed: " + e.Message); }
        }
    }
}
