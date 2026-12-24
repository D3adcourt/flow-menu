using System.IO;
using BepInEx;

namespace GTagMenu.Core
{
    /// <summary>
    /// Everything Flow writes at runtime lives under one folder next to the game:
    /// <c>Gorilla Tag\flow</c>. The folder and its subfolders are created the first time the
    /// plugin loads (see <see cref="Ensure"/>), so the BepInEx\plugins folder only ever
    /// holds the single DLL (Wisp.dll).
    /// </summary>
    public static class FlowPaths
    {
        /// <summary>The game's install folder, where Gorilla Tag.exe lives.</summary>
        public static string GameRoot => Paths.GameRootPath;

        /// <summary>Gorilla Tag\flow — the home for everything Flow stores on disk.</summary>
        public static string Root => Path.Combine(GameRoot, "flow");

        /// <summary>Downloaded library sounds, kept so each one is only fetched once.</summary>
        public static string Cache => Path.Combine(Root, "cache");

        /// <summary>.mp3 / .ogg / .wav files you drop in yourself ("My sounds").</summary>
        public static string Sounds => Path.Combine(Root, "Sounds");

        /// <summary>Console textures, asset bundles and its block list.</summary>
        public static string Console => Path.Combine(Root, "Console");

        /// <summary>BotEngine.exe, its saved accounts and bots.json (kept on this PC only).</summary>
        public static string Bots => Path.Combine(Root, "Bots");

        /// <summary>Saved mod on/off states (config/mods.txt).</summary>
        public static string Config => Path.Combine(Root, "config");

        /// <summary>Your own extra sound list, and the offline fallback.</summary>
        public static string Catalog => Path.Combine(Root, "catalog.json");

        /// <summary>Saved login (device token + role).</summary>
        public static string Account => Path.Combine(Root, "account.json");

        private static bool ready;

        /// <summary>Create the flow folder and its subfolders. Safe to call repeatedly.</summary>
        public static void Ensure()
        {
            if (ready) return;
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Cache);
            Directory.CreateDirectory(Sounds);
            Directory.CreateDirectory(Console);
            Directory.CreateDirectory(Config);

            // Drop the starter sound list in on the first run, if it isn't there yet.
            // (Your own edits are kept: we never overwrite an existing catalog.json.)
            if (!File.Exists(Catalog))
            {
                try
                {
                    using (var s = typeof(FlowPaths).Assembly.GetManifestResourceStream("Soundboard.catalog.json"))
                    using (var f = File.Create(Catalog))
                        s?.CopyTo(f);
                }
                catch { /* no starter list embedded; the online library still works */ }
            }

            ready = true;
        }
    }
}
