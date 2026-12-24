using System.Collections.Generic;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GTagMenu.Core.Splash
{
    /// <summary>A mini game shows up in the local list by being added to <see cref="Game.All"/>.</summary>
    public interface IMiniGame { string Group { get; } string Title { get; } bool Playing { get; } string Status { get; } void Play(); void Leave(); }

    /// <summary>Shared helpers for the Don't Splash mini game (from the Don't Splash mod).</summary>
    public static class Game
    {
        public static readonly List<IMiniGame> All = new List<IMiniGame>();
        public static bool Ready => GTPlayer.Instance != null && GorillaTagger.Instance != null && GTPlayer.Instance.playerRigidBody != null;
        public static Transform Head => GTPlayer.Instance.mainCamera != null ? GTPlayer.Instance.mainCamera.transform : GTPlayer.Instance.headCollider.transform;

        /// <summary>Offline, in a private room or in a modded room. Never in public lobbies.</summary>
        public static bool Allowed
        {
            get
            {
                var net = NetworkSystem.Instance; if (net == null || !net.InRoom) return true;
                return net.SessionIsPrivate || (net.GameModeString ?? "").Contains("MODDED");
            }
        }
    }

    /// <summary>Flow has its own PC Fly mod, so Don't Splash does not fly with WASD itself.</summary>
    public class Fly : MonoBehaviour
    {
        public static Fly Instance { get; private set; }
        public bool On => false;
        void Awake() => Instance = this;
    }

    static class Input
    {
        internal static Mouse Mouse => UnityEngine.InputSystem.Mouse.current;
        internal static Keyboard Keys => Keyboard.current;
        internal static bool Focused => Application.isFocused;
    }

    /// <summary>Don't Splash for Flow: three maps (Beginner, Deep Water, Skyrise) and seven rounds.</summary>
    public static class SplashGames
    {
        public static readonly string[] Maps = { "Beginner", "Deep Water", "Skyrise" };
        private static GameObject host;
        private static readonly Dictionary<string, DontSplash> games = new Dictionary<string, DontSplash>();

        public static bool Playing => DontSplash.Current != null && DontSplash.Current.Playing;
        public static string Map => DontSplash.Current != null ? DontSplash.Current.Title : "";
        public static int Round => DontSplash.Current != null ? DontSplash.Current.Round : 0;
        public static string Status => Playing ? Map + " - round " + Round + " of 7" : "Not playing";

        public static void Init()
        {
            if (host != null) return;
            host = new GameObject("Flow Don't Splash");
            Object.DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<Fly>();
            host.AddComponent<Stage>();
            foreach (var m in Maps)
            {
                var g = host.AddComponent<DontSplash>();
                g.Setup(m);
                games[m] = g;
            }
        }

        public static void Play(string map)
        {
            Init();
            if (!games.TryGetValue(map, out var g)) return;
            var cur = DontSplash.Current;
            if (cur != null && cur != g && cur.Playing) cur.Leave();
            if (!g.Playing) g.Play();
        }

        public static void Leave()
        {
            var cur = DontSplash.Current;
            if (cur != null) cur.Leave();
        }
    }
}
