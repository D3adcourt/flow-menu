using BepInEx;
using BepInEx.Logging;
using GTagMenu.Core;
using UnityEngine;

namespace GTagMenu
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.gtagmenu.menu";
        public const string Name = "Flow";
        public const string Version = "0.1.0";

        internal static ManualLogSource Log;
        /// <summary>Runs coroutines for code that isn't a MonoBehaviour (the Console).</summary>
        public static MonoBehaviour Runner;

        private void Awake()
        {
            Log = Logger;
            // Put Unity errors and exceptions in the Flow log too (BepInEx's own Unity log writer can fail).
            Application.logMessageReceived += (msg, stack, type) =>
            {
                try
                {
                    if (type != LogType.Exception && type != LogType.Error) return;
                    string first = string.IsNullOrEmpty(stack) ? "" : " | " + stack.Split('\n')[0];
                    Log.LogWarning("Unity " + type + ": " + msg + first);
                }
                catch { }
            };
            FlowPaths.Ensure();   // first run: make Gorilla Tag\flow (cache, sounds, Console, catalog)
            MenuSettings.Init(Config);
            MenuRegistry.Build();
            ModConfig.Load();
            GunSettings.Load();

            var host = new GameObject("GTagMenu");
            DontDestroyOnLoad(host);
            Runner = host.AddComponent<MenuController>();

            // FlowConsole's voice patch: the game's voice recorder reads from FlowConsole's VoiceManager, so
            // Console sounds ("sb", Femboy Gun and other talk guns) go out through your microphone.
            try
            {
                var harmony = new HarmonyLib.Harmony(Guid);
                harmony.PatchAll(typeof(Plugin).Assembly);
                // Join/leave hologram: catch the player before the game removes their rig.
                var left = HarmonyLib.AccessTools.Method(typeof(NetworkSystem), "PlayerLeft");
                if (left != null)
                    harmony.Patch(left, prefix: new HarmonyLib.HarmonyMethod(typeof(JoinLeavePatch), nameof(JoinLeavePatch.Prefix)));
            }
            catch (System.Exception e) { Log.LogWarning("Voice patch failed: " + e.Message); }

            var fx = new GameObject("Flow JoinLeave FX");
            DontDestroyOnLoad(fx);
            fx.AddComponent<JoinLeaveFxRunner>();
            host.AddComponent<CustomBoardsRunner>();
            host.AddComponent<GTagMenu.Mods.CustomScreensRunner>();
            Updater.Start(Runner);

            Log.LogInfo($"{Name} {Version} loaded. Files in {FlowPaths.Root}");
        }
    }

    /// <summary>Harmony prefix for NetworkSystem.PlayerLeft (set up in Plugin.Awake).</summary>
    public static class JoinLeavePatch
    {
        public static void Prefix(NetPlayer __0)
        {
            try { JoinLeaveFx.OnPlayerLeaving(__0); }
            catch (System.Exception e) { Plugin.Log.LogWarning("Join/leave patch: " + e.Message); }
        }
    }
}
