using System.Collections.Generic;
using UnityEngine;

namespace GTagMenu.Core
{
    public struct PlayerInfo
    {
        public NetPlayer Player;
        public string Name;
        public Color Color;
        /// <summary>"Steam", "Quest", "PC" or "Unknown".</summary>
        public string Platform;
        public bool IsLocal;
        public bool IsMaster;
        public int Actor;
        public string UserId;

        /// <summary>Gorilla Tag colour numbers (0-9 each), as typed into the in-game computer.</summary>
        public string ColourCode => $"{Mathf.RoundToInt(Color.r * 9)} {Mathf.RoundToInt(Color.g * 9)} {Mathf.RoundToInt(Color.b * 9)}";
    }

    /// <summary>
    /// Everything the menu reads from Gorilla Tag lives here, so if a game update renames
    /// something, this is the only file to fix.
    /// </summary>
    public static class Game
    {
        public static bool Ready => GorillaTagger.Instance != null && ControllerInputPoller.instance != null;

        public static bool InRoom => NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom;

        public static bool InPrivateRoom => InRoom && NetworkSystem.Instance.SessionIsPrivate;

        /// <summary>The menu runs in any lobby (the mod-checker interference broke the private-room check).
        /// The Console's player-affecting tools stay gated to private rooms separately (see FlowConsole / Console.cs).</summary>
        public static bool MenuAllowed => true;

        /// <summary>True while the PC menu, screen hand menu or screen Deck OS is open (so the mouse belongs to the menu).</summary>
        public static bool PcUiOpen;
        private static float lastMouseAction = -10f;
        /// <summary>True if the mouse was moved or clicked in the last few seconds (PC controls are in use).</summary>
        public static bool MouseRecentlyUsed => Time.unscaledTime - lastMouseAction < 4f;
        public static void NoteMouse() { lastMouseAction = Time.unscaledTime; }

        public static string RoomName => InRoom ? NetworkSystem.Instance.RoomName : "Not in a room";

        public static int PlayerCount => InRoom ? NetworkSystem.Instance.AllNetPlayers.Length : 0;

        public static Transform LeftHand => GorillaTagger.Instance.leftHandTransform;
        public static Transform RightHand => GorillaTagger.Instance.rightHandTransform;
        public static Transform Head => GorillaTagger.Instance.headCollider.transform;

        private static Camera screenCam;

        /// <summary>The camera drawing to your monitor (used for the PC test keys and mouse).</summary>
        public static Camera ScreenCamera
        {
            get
            {
                if (screenCam != null && screenCam.isActiveAndEnabled && screenCam.targetTexture == null) return screenCam;
                screenCam = null;
                // The player's own camera first: custom maps (Virtual Stump) can add extra cameras that would win the depth test.
                Camera main = Camera.main;
                if (main != null && main.isActiveAndEnabled && main.targetTexture == null && !main.name.StartsWith("GTagMenu")) return screenCam = main;
                foreach (var c in Camera.allCameras)
                {
                    if (c.targetTexture != null || c.name.StartsWith("GTagMenu")) continue;
                    if (screenCam == null || c.depth > screenCam.depth) screenCam = c;
                }
                return screenCam ?? Camera.main;
            }
        }

        public static Ray MouseRay
        {
            get
            {
                var cam = ScreenCamera;
                return cam != null ? cam.ScreenPointToRay(BepInEx.UnityInput.Current.mousePosition) : new Ray(Vector3.zero, Vector3.forward);
            }
        }

        public static Transform MenuHand => MenuSettings.MenuOnRightHand ? RightHand : LeftHand;
        public static Transform PointerHand => MenuSettings.MenuOnRightHand ? LeftHand : RightHand;
        public static bool PointerIsLeft => MenuSettings.MenuOnRightHand;

        public static void Disconnect()
        {
            if (InRoom) _ = NetworkSystem.Instance.ReturnToSinglePlayer();
        }

        /// <summary>Small buzz + tap sound when you press a button.</summary>
        public static void Click(bool leftHand)
        {
            var tagger = GorillaTagger.Instance;
            if (tagger == null) return;
            tagger.StartVibration(leftHand, tagger.tapHapticStrength / 2f, tagger.tapHapticDuration);
            if (tagger.offlineVRRig != null) tagger.offlineVRRig.PlayHandTapLocal(66, leftHand, 0.4f);
        }

        public static List<PlayerInfo> GetPlayers()
        {
            var list = new List<PlayerInfo>();
            if (!InRoom)
            {
                var me = GorillaTagger.Instance?.offlineVRRig;
                if (me != null)
                    list.Add(new PlayerInfo { Name = me.playerNameVisible, Color = me.playerColor, Platform = "This device", IsLocal = true, Actor = -1, UserId = "Offline" });
                return list;
            }

            foreach (var p in NetworkSystem.Instance.AllNetPlayers)
            {
                if (p == null) continue;
                list.Add(new PlayerInfo
                {
                    Player = p,
                    Name = string.IsNullOrEmpty(p.SanitizedNickName) ? p.NickName : p.SanitizedNickName,
                    Color = ColorOf(p),
                    Platform = PlatformName(p.Platform),
                    IsLocal = p.IsLocal,
                    IsMaster = p.IsMasterClient,
                    Actor = p.ActorNumber,
                    UserId = p.UserId,
                });
            }
            return list;
        }

        /// <summary>The head of a player (by actor number, -1 = you), or null if they're gone.</summary>
        /// <summary>A player's rig (-1 = you), or null.</summary>
        public static VRRig RigOf(int actor)
        {
            if (actor == -1 || (InRoom && NetworkSystem.Instance.LocalPlayer != null && NetworkSystem.Instance.LocalPlayer.ActorNumber == actor))
                return GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
            foreach (var r in VRRigCache.ActiveRigs)
                if (r != null && r.Creator != null && r.Creator.ActorNumber == actor) return r;
            return null;
        }

        /// <summary>The hand of a player's rig as everyone sees it (-1 = you).</summary>
        public static Transform RigHand(int actor, bool right)
        {
            var rig = RigOf(actor);
            if (rig == null) return null;
            var map = right ? rig.rightHand : rig.leftHand;
            if (map != null && map.rigTarget != null) return map.rigTarget;
            return right ? rig.rightHandTransform : rig.leftHandTransform;
        }

        public static Transform HeadOf(int actor)
        {
            VRRig rig = null;
            if (actor == -1 || (InRoom && NetworkSystem.Instance.LocalPlayer != null && NetworkSystem.Instance.LocalPlayer.ActorNumber == actor))
                rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
            else
                foreach (var r in VRRigCache.ActiveRigs)
                    if (r != null && r.Creator != null && r.Creator.ActorNumber == actor) { rig = r; break; }
            if (rig == null) return null;
            if (rig.head != null && rig.head.rigTarget != null) return rig.head.rigTarget;
            return rig.transform;
        }

        // ---------------- refresh rate ----------------

        /// <summary>The headset's refresh rate right now (Hz), or 0 if unknown.</summary>
        public static float CurrentHz
        {
            get
            {
                var list = new List<UnityEngine.XR.XRDisplaySubsystem>();
                SubsystemManager.GetInstances(list);
                foreach (var d in list)
                    if (d.running && d.TryGetDisplayRefreshRate(out float hz) && hz > 1f) return hz;
                return 0f;
            }
        }

        /// <summary>Rates the headset lets us pick (Oculus / Quest Link runtime only; empty on SteamVR).</summary>
        public static float[] HzOptions
        {
            get
            {
                try { return OvrRates(); }
                catch { return new float[0]; }
            }
        }

        public static bool SetHz(float hz)
        {
            try { return OvrSet(hz); }
            catch { return false; }
        }

        private static float[] OvrRates() => OVRPlugin.initialized ? (OVRPlugin.systemDisplayFrequenciesAvailable ?? new float[0]) : new float[0];
        private static bool OvrSet(float hz)
        {
            if (!OVRPlugin.initialized) return false;
            OVRPlugin.systemDisplayFrequency = hz;
            return true;
        }

        public static void Copy(string text) => GUIUtility.systemCopyBuffer = text ?? "";

        private static Color ColorOf(NetPlayer p)
        {
            if (p.IsLocal && GorillaTagger.Instance?.offlineVRRig != null)
                return GorillaTagger.Instance.offlineVRRig.playerColor;

            foreach (var rig in VRRigCache.ActiveRigs)
            {
                if (rig != null && rig.Creator != null && rig.Creator.ActorNumber == p.ActorNumber)
                    return rig.playerColor;
            }
            return Color.gray;
        }

        private static string PlatformName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Unknown";
            var up = raw.ToUpperInvariant();
            if (up.Contains("STEAM")) return "Steam";
            if (up.Contains("QUEST") || up.Contains("OCULUS") || up.Contains("META")) return "Quest";
            if (up.Contains("PC")) return "PC";
            return raw;
        }
    }

    /// <summary>Controller buttons, read from the game's own input poller.</summary>
    public static class Inputs
    {
        private static ControllerInputPoller P => ControllerInputPoller.instance;

        public static bool MenuHandSecondary => P != null && (MenuSettings.MenuOnRightHand ? P.rightControllerSecondaryButton : P.leftControllerSecondaryButton);
        public static bool PointerSecondary => P != null && (MenuSettings.MenuOnRightHand ? P.leftControllerSecondaryButton : P.rightControllerSecondaryButton);
        public static bool PointerTrigger => P != null && (MenuSettings.MenuOnRightHand ? P.leftControllerIndexFloat : P.rightControllerIndexFloat) > 0.6f;
        public static bool PointerGrip => P != null && (MenuSettings.MenuOnRightHand ? P.leftControllerGripFloat : P.rightControllerGripFloat) > 0.6f;
        public static Vector2 PointerStick => P == null ? Vector2.zero : (MenuSettings.MenuOnRightHand ? P.leftControllerPrimary2DAxis : P.rightControllerPrimary2DAxis);
    }

    /// <summary>Turns a held button into a single "just pressed" event.</summary>
    public class Edge
    {
        private bool last;
        public bool Down(bool now)
        {
            bool down = now && !last;
            last = now;
            return down;
        }
    }
}
