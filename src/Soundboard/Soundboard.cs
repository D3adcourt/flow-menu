using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Photon.Voice.Unity;
using UnityEngine;
using UnityEngine.Networking;

namespace GTagMenu.Core
{
    [Serializable]
    public class SoundEntry
    {
        public string name;
        /// <summary>Songs, Memes, Sound effects or Sounds.</summary>
        public string type;
        /// <summary>Anything you like: Chill, Lo-fi, Fun, Cartoon...</summary>
        public string category;
        public string url;
    }

    /// <summary>Just enough JSON reading for catalog files: objects, lists, text, numbers, true/false/null.</summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            int i = 0;
            return Value(json, ref i);
        }

        private static void Skip(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        private static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>();
                i++; Skip(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Skip(s, ref i);
                    string key = Str(s, ref i);
                    Skip(s, ref i);
                    if (s[i] != ':') throw new FormatException("expected : at " + i);
                    i++;
                    d[key] = Value(s, ref i);
                    Skip(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw new FormatException("expected , or } at " + i);
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++; Skip(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i));
                    Skip(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return l; }
                    throw new FormatException("expected , or ] at " + i);
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Substring(i).StartsWith("true")) { i += 4; return true; }
            if (s.Substring(i).StartsWith("false")) { i += 5; return false; }
            if (s.Substring(i).StartsWith("null")) { i += 4; return null; }
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("unexpected '" + c + "' at " + i);
            return double.Parse(s.Substring(start, i - start), System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Str(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("expected text at " + i);
            i++;
            var sb = new System.Text.StringBuilder();
            while (s[i] != '"')
            {
                char c = s[i++];
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            i++;
            return sb.ToString();
        }
    }

    /// <summary>
    /// The soundboard. Two sections:
    ///  * Library: sounds listed in catalog.json (and the optional CatalogUrl). Press one and it
    ///    downloads once (cached in the "cache" folder), then plays.
    ///  * My sounds: .mp3 / .ogg / .wav files you drop in Gorilla Tag\flow\Sounds.
    /// Sounds play for you, and (if "Play through voice" is on and you're in a private room)
    /// through your voice chat so everyone in the room hears them.
    /// </summary>
    public static class Soundboard
    {
        public static readonly string[] Types = { "Songs", "Memes", "Sound effects", "Sounds" };

        public static string Dir => GTagMenu.Core.FlowPaths.Root;
        public static string SoundsDir => GTagMenu.Core.FlowPaths.Sounds;
        private static string CacheDir => GTagMenu.Core.FlowPaths.Cache;

        /// <summary>Something to run downloads on (set by MenuController).</summary>
        public static MonoBehaviour Runner;

        public static string Status { get; private set; } = "";
        public static bool Playing => playingKey != null;

        private static readonly List<SoundEntry> catalog = new List<SoundEntry>();
        private static readonly List<MenuButton> libraryButtons = new List<MenuButton>();
        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private static readonly HashSet<string> loading = new HashSet<string>();

        private static SubCategory library, mine;
        private static AudioSource source;
        private static string playingKey;
        private static float playingUntil;
        private static bool voiceTaken;
        private static string[] lastFiles = new string[0];
        private static float nextScan;

        /// <summary>Every library sound button (for search and favourites).</summary>
        public static IEnumerable<MenuButton> SoundButtons => libraryButtons;

        /// <summary>The raw library list (used by the Bots music picker).</summary>
        public static IReadOnlyList<SoundEntry> AllSounds => catalog;

        public static void Setup(Category cat)
        {
            library = cat.Sub("Library");
            mine = cat.Sub("My sounds");
            RebuildLibrary();
            RebuildMine(new string[0]);
        }

        // ---------------- catalog ----------------

        public static void Reload()
        {
            if (Runner != null) Runner.StartCoroutine(LoadCatalog());
        }

        private static IEnumerator LoadCatalog()
        {
            catalog.Clear();
            string url = MenuSettings.CatalogUrl;
            if (!string.IsNullOrEmpty(url))
            {
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 15;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) AddCatalog(req.downloadHandler.text, url);
                    else Plugin.Log.LogWarning($"Couldn't load sound catalog from {url}: {req.error}");
                }
            }

            // The local catalog.json adds your own entries, and works as a fallback when you're offline.
            string local = GTagMenu.Core.FlowPaths.Catalog;
            if (File.Exists(local)) AddCatalog(File.ReadAllText(local), "catalog.json");

            RebuildLibrary();
            MenuRegistry.RefreshFavourites();
            Plugin.Log.LogInfo($"Soundboard: {catalog.Count} sounds in the library.");
        }

        private static void AddCatalog(string json, string from)
        {
            try
            {
                // Unity's JsonUtility can't see this mod's types in Gorilla Tag, so use a tiny parser.
                var root = MiniJson.Parse(json) as Dictionary<string, object>;
                var list = root != null && root.TryGetValue("sounds", out var v) ? v as List<object> : null;
                if (list == null) { Plugin.Log.LogWarning($"Sound catalog {from} has no \"sounds\" list."); return; }
                foreach (var item in list)
                {
                    if (!(item is Dictionary<string, object> d)) continue;
                    string Get(string k) => d.TryGetValue(k, out var o) ? o as string : null;
                    var s = new SoundEntry { name = Get("name"), type = Get("type"), category = Get("category"), url = Get("url") };
                    if (s == null || string.IsNullOrEmpty(s.url) || string.IsNullOrEmpty(s.name)) continue;
                    if (string.IsNullOrEmpty(s.type)) s.type = "Sounds";
                    if (string.IsNullOrEmpty(s.category)) s.category = "Other";
                    if (catalog.Any(c => c.url == s.url || (c.name == s.name && c.type == s.type))) continue;
                    catalog.Add(s);
                }
            }
            catch (Exception e) { Plugin.Log.LogError($"Bad sound catalog ({from}): {e.Message}"); }
        }

        private static void RebuildLibrary()
        {
            if (library == null) return;
            const string root = "Soundboard > Library";

            // Keep button objects for sounds we already had, so favourites and settings survive a reload.
            var old = libraryButtons.ToDictionary(b => b.Key);
            libraryButtons.Clear();
            foreach (var s in catalog)
            {
                var path = $"{root} > {s.type} > {s.category}";
                var b = SoundButton(s.name, s.category, s.url, false);
                b.Path = path;
                if (old.TryGetValue(b.Key, out var existing)) b = existing;
                libraryButtons.Add(b);
            }

            library.Buttons.Clear();
            library.Folder("All", $"Every sound ({catalog.Count})", () => libraryButtons.OrderBy(b => b.Name).ToList());
            foreach (var type in Types)
            {
                var t = type;
                int count = libraryButtons.Count(b => TypeOf(b) == t);
                library.Folder(t, count == 0 ? "Empty. Add some to catalog.json" : $"{count} sounds", () => TypeFolders(t));
            }
            library.Button("Stop sound", "Stops whatever is playing.", Stop);
            library.Button("Reload library", "Reads catalog.json again.", Reload);
            foreach (var b in library.Buttons) b.Path = root;
            MenuRegistry.InvalidateAll();
        }

        private static string TypeOf(MenuButton b)
        {
            var parts = b.Path.Split(new[] { " > " }, StringSplitOptions.None);
            return parts.Length >= 3 ? parts[2] : "";
        }

        private static string CategoryOf(MenuButton b)
        {
            var parts = b.Path.Split(new[] { " > " }, StringSplitOptions.None);
            return parts.Length >= 4 ? parts[3] : "";
        }

        /// <summary>Inside a type: "All songs" plus one folder per category (Chill, Lo-fi, Fun...).</summary>
        private static List<MenuButton> TypeFolders(string type)
        {
            var sounds = libraryButtons.Where(b => TypeOf(b) == type).ToList();
            var list = new List<MenuButton>();
            if (sounds.Count == 0) return list;
            string path = $"Soundboard > Library > {type}";
            list.Add(new MenuButton { Name = $"All {type.ToLowerInvariant()}", Description = $"{sounds.Count} sounds", Path = path, Children = () => sounds.OrderBy(b => b.Name).ToList() });
            foreach (var g in sounds.GroupBy(CategoryOf).OrderBy(g => g.Key))
            {
                var items = g.OrderBy(b => b.Name).ToList();
                list.Add(new MenuButton { Name = g.Key, Description = $"{items.Count} sounds", Path = path, Children = () => items });
            }
            return list;
        }

        // ---------------- my sounds ----------------

        private static void RebuildMine(string[] files)
        {
            if (mine == null) return;
            var old = mine.Buttons.Where(b => !b.IsFolder).ToDictionary(b => b.Name + "|" + b.Description);
            mine.Buttons.Clear();
            mine.Button("Open folder", "Drop .mp3, .ogg or .wav files in here.", OpenFolder);
            mine.Button("Stop sound", "Stops whatever is playing.", Stop);
            foreach (var f in files)
            {
                string name = Path.GetFileNameWithoutExtension(f);
                string ext = Path.GetExtension(f).TrimStart('.').ToUpperInvariant();
                if (old.TryGetValue(name + "|" + ext + " file", out var b)) { mine.Buttons.Add(b); continue; }
                b = SoundButton(name, ext + " file", f, true);
                mine.Buttons.Add(b);
            }
            foreach (var b in mine.Buttons) b.Path = "Soundboard > My sounds";
            MenuRegistry.InvalidateAll();
        }

        private static void ScanFolder()
        {
            try
            {
                Directory.CreateDirectory(SoundsDir);
                var files = Directory.GetFiles(SoundsDir)
                    .Where(f => f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
                if (files.SequenceEqual(lastFiles)) return;
                lastFiles = files;
                RebuildMine(files);
                MenuRegistry.RefreshFavourites();
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't read the Sounds folder: " + e.Message); }
        }

        public static void OpenFolder()
        {
            Directory.CreateDirectory(SoundsDir);
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + SoundsDir + "\""); }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't open folder: " + e.Message); }
        }

        // ---------------- buttons ----------------

        private static MenuButton SoundButton(string name, string description, string source, bool local)
        {
            string key = source;
            var b = new MenuButton
            {
                Name = name,
                Description = description,
                LiveActive = () => playingKey == key,
            };
            b.LiveLabel = () => loading.Contains(key) ? name + "  ..." : name;
            b.OnPress = () => Play(key, source, local, b);
            b.Switch("Loop", false);
            b.Number("Volume %", 100, 10, 100, 10);
            return b;
        }

        // ---------------- playback ----------------

        private static void Play(string key, string src, bool local, MenuButton b)
        {
            if (playingKey == key) { Stop(); return; }
            if (clips.TryGetValue(key, out var clip) && clip != null) { Start(key, clip, b); return; }
            if (loading.Contains(key) || Runner == null) return;
            Runner.StartCoroutine(Load(key, src, local, b));
        }

        private static IEnumerator Load(string key, string src, bool local, MenuButton b)
        {
            loading.Add(key);
            Status = "Loading " + b.Name;
            string path = local ? src : CachePath(src);

            if (!local && !File.Exists(path))
            {
                using (var req = UnityWebRequest.Get(src))
                {
                    req.timeout = 20;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        loading.Remove(key);
                        Status = $"Couldn't download {b.Name}";
                        Plugin.Log.LogWarning($"{Status}: {req.error}");
                        yield break;
                    }
                    Directory.CreateDirectory(CacheDir);
                    File.WriteAllBytes(path, req.downloadHandler.data);
                }
            }

            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioTypeOf(path)))
            {
                var dh = (DownloadHandlerAudioClip)req.downloadHandler;
                dh.streamAudio = false;
                dh.compressed = false;   // voice chat needs the raw samples
                yield return req.SendWebRequest();
                loading.Remove(key);
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Status = $"Couldn't play {b.Name}";
                    Plugin.Log.LogWarning($"{Status}: {req.error}");
                    yield break;
                }
                var clip = DownloadHandlerAudioClip.GetContent(req);
                clip.name = b.Name;
                clips[key] = clip;
                Start(key, clip, b);
            }
        }

        private static void Start(string key, AudioClip clip, MenuButton b)
        {
            Stop();
            bool loop = b.Setting("Loop")?.On ?? false;
            float vol = (b.Setting("Volume %")?.Value ?? 100f) / 100f * MenuSettings.SoundVolume;

            if (source == null)
            {
                var go = new GameObject("GTagMenu Soundboard");
                UnityEngine.Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.spatialBlend = 0f;
                source.playOnAwake = false;
            }
            source.clip = clip;
            source.loop = loop;
            source.volume = vol;

            playingKey = key;
            playingUntil = loop ? float.MaxValue : Time.time + clip.length + 0.1f;
            Status = "Playing " + b.Name;

            // Through voice, VoiceManager plays the clip for you and sends it over your voice chat.
            if (!(MenuSettings.SoundThroughVoice && Game.InRoom && Game.MenuAllowed && TakeVoice(clip, loop)))
                source.Play();
        }

        /// <summary>Play a ready-made clip (Text to Speech) the same way as a sound: through voice chat in a room, else locally.</summary>
        public static void PlayClip(string name, AudioClip clip, bool throughVoice = true)
        {
            if (clip == null) return;
            Stop();
            if (source == null)
            {
                var go = new GameObject("GTagMenu Soundboard");
                UnityEngine.Object.DontDestroyOnLoad(go);
                source = go.AddComponent<AudioSource>();
                source.spatialBlend = 0f;
                source.playOnAwake = false;
            }
            source.clip = clip;
            source.loop = false;
            source.volume = MenuSettings.SoundVolume;
            playingKey = "tts";
            playingUntil = Time.time + clip.length + 0.15f;
            Status = "Speaking...";
            if (!(throughVoice && MenuSettings.SoundThroughVoice && Game.InRoom && Game.MenuAllowed && TakeVoice(clip, false)))
                source.Play();
        }

        public static void Stop()
        {
            if (source != null) source.Stop();
            if (voiceTaken) ReleaseVoice();
            playingKey = null;
            Status = "";
        }

        private static AudioClip voiceClip;
        private static bool voiceLoop;
        private static Guid voiceId;

        public static void Tick()
        {
            if (playingKey != null && (Time.time > playingUntil || !Game.MenuAllowed)) Stop();
            if (voiceTaken && !Game.InRoom) { voiceTaken = false; voiceId = Guid.Empty; } // leaving the room resets the mic
            if (voiceTaken && voiceLoop && voiceId != Guid.Empty &&
                !ConsoleCore.Managers.VoiceManager.Get().AudioClips.Any(c => c.Id == voiceId))
                voiceId = ConsoleCore.Managers.VoiceManager.Get().AudioClip(voiceClip);

            if (Time.time >= nextScan)
            {
                nextScan = Time.time + 3f;
                ScanFolder();
            }
        }

        // ---------------- voice chat ----------------

        private static Recorder Recorder
        {
            get
            {
                var r = NetworkSystem.Instance != null ? NetworkSystem.Instance.LocalRecorder : null;
                if (r == null && GorillaTagger.Instance != null) r = GorillaTagger.Instance.myRecorder;
                return r;
            }
        }

        private static bool TakeVoice(AudioClip clip, bool loop)
        {
            try
            {
                voiceClip = clip;
                voiceLoop = loop;
                voiceId = ConsoleCore.Managers.VoiceManager.Get().AudioClip(clip);
                voiceTaken = true;
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Couldn't play through voice: " + e.Message);
                return false;
            }
        }

        private static void ReleaseVoice()
        {
            voiceTaken = false;
            try { if (voiceId != Guid.Empty) ConsoleCore.Managers.VoiceManager.Get().StopAudioClip(voiceId); }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't stop voice clip: " + e.Message); }
            voiceId = Guid.Empty;
        }

        // ---------------- helpers ----------------

        private static string CachePath(string url)
        {
            uint h = 2166136261;
            foreach (char c in url) { h ^= c; h *= 16777619; }
            string clean = url.Split('?', '#')[0];
            string ext = Path.GetExtension(clean);
            if (ext != ".mp3" && ext != ".ogg" && ext != ".wav") ext = ".mp3";
            return Path.Combine(CacheDir, h.ToString("x8") + ext);
        }

        private static AudioType AudioTypeOf(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".ogg": return AudioType.OGGVORBIS;
                case ".wav": return AudioType.WAV;
                default: return AudioType.MPEG;
            }
        }
    }
}
