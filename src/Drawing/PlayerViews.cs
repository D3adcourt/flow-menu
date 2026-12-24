using System.Collections.Generic;
using GTagMenu.Core;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// Live pictures of players. A small camera takes turns rendering each player's face into its own
    /// texture (only players a menu is showing right now), and a second camera follows whoever you
    /// spectate. Menus just draw the textures.
    /// </summary>
    public static class PlayerViews
    {
        private const int PortraitSize = 160;

        private class Portrait { public RenderTexture Tex; public float WantedAt; }

        private static readonly Dictionary<int, Portrait> portraits = new Dictionary<int, Portrait>();
        private static Camera portraitCam, spectateCam;
        private static RenderTexture spectateTex;
        private static int turn;

        /// <summary>Actor number of the player you're spectating, or null.</summary>
        public static int? Spectating { get; private set; }
        public static string SpectatingName { get; private set; } = "";
        public static Texture SpectateTexture => Spectating.HasValue ? spectateTex : null;

        private static int KeyOf(PlayerInfo p) => p.IsLocal ? -1 : p.Actor;

        /// <summary>The player's live face. Call it every time you draw: it keeps the picture updating.</summary>
        public static Texture Face(PlayerInfo p)
        {
            int key = KeyOf(p);
            if (!portraits.TryGetValue(key, out var pt))
            {
                pt = new Portrait { Tex = new RenderTexture(PortraitSize, PortraitSize, 16) { name = "GTagMenu Portrait" } };
                portraits[key] = pt;
            }
            pt.WantedAt = Time.unscaledTime;
            return pt.Tex;
        }

        public static void ToggleSpectate(PlayerInfo p)
        {
            int key = KeyOf(p);
            if (Spectating == key) { StopSpectating(); return; }
            Spectating = key;
            SpectatingName = p.Name;
        }

        public static void StopSpectating() { Spectating = null; SpectatingName = ""; }

        public static bool IsSpectating(PlayerInfo p) => Spectating == KeyOf(p);

        public static void Tick()
        {
            UpdatePortraits();
            UpdateSpectate();
        }

        private static int baseMask = ~0;
        private static readonly Dictionary<int, int> rigMasks = new Dictionary<int, int>();

        private static int RigMask(int key)
        {
            if (rigMasks.TryGetValue(key, out int m) && m != 0) return m;
            m = 0;
            var head = Game.HeadOf(key);
            var rig = head != null ? head.GetComponentInParent<VRRig>() : null;
            if (key == -1 && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
            if (rig != null)
                foreach (var r in rig.GetComponentsInChildren<Renderer>(true)) m |= 1 << r.gameObject.layer;
            rigMasks[key] = m;
            return m;
        }

        private static Camera MakeCam(string name, float fov)
        {
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            var c = go.AddComponent<Camera>();
            var src = Game.ScreenCamera;
            if (src != null) { c.CopyFrom(src); baseMask = src.cullingMask; }
            c.stereoTargetEye = StereoTargetEyeMask.None;
            c.fieldOfView = fov;
            c.nearClipPlane = 0.03f;
            c.farClipPlane = 60f;
            c.depth = -50;
            c.enabled = false;
            return c;
        }

        private static readonly List<int> wanted = new List<int>();

        private static void UpdatePortraits()
        {
            wanted.Clear();
            foreach (var kv in portraits)
                if (Time.unscaledTime - kv.Value.WantedAt < 1.5f) wanted.Add(kv.Key);

            if (wanted.Count == 0) { if (portraitCam != null) portraitCam.enabled = false; return; }
            if (portraitCam == null) portraitCam = MakeCam("GTagMenu PortraitCam", 58f);

            // One player per frame, round-robin, so it stays cheap.
            turn = (turn + 1) % wanted.Count;
            int key = wanted[turn];
            // Your own face: use the real head camera (its forward is reliable). Others: their rig's head.
            var head = key == -1 && Game.Head != null ? Game.Head : Game.HeadOf(key);
            if (head == null) { portraitCam.enabled = false; return; }

            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            // In front of the player, looking back at their face. If a wall is in the way,
            // stop the camera just in front of the wall instead of going through it.
            var want = head.position + fwd * 1.15f + Vector3.up * 0.24f;
            var dir = want - head.position;
            float len = dir.magnitude;
            var start = head.position + fwd * 0.25f + Vector3.up * 0.05f;   // skip their own head
            var camPos = want;
            if (Physics.Raycast(start, dir / len, out var hit, len - 0.25f, ~0, QueryTriggerInteraction.Ignore))
                camPos = hit.point - dir / len * 0.08f;
            portraitCam.transform.position = camPos;
            portraitCam.transform.LookAt(head.position + Vector3.up * 0.03f);
            // The game hides your own body from your camera with a layer: include every layer the rig draws on.
            portraitCam.cullingMask = baseMask | RigMask(key);
            portraitCam.targetTexture = portraits[key].Tex;
            portraitCam.enabled = true;
        }

        private static void UpdateSpectate()
        {
            if (!Spectating.HasValue) { if (spectateCam != null) spectateCam.enabled = false; return; }
            var head = Game.HeadOf(Spectating.Value);
            if (head == null) { StopSpectating(); return; }

            if (spectateCam == null)
            {
                spectateCam = MakeCam("GTagMenu SpectateCam", 70f);
                spectateTex = new RenderTexture(640, 360, 16) { name = "GTagMenu Spectate" };
            }
            // Over-the-shoulder, a little behind and above them.
            var back = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (back.sqrMagnitude < 0.01f) back = Vector3.forward;
            var target = head.position - back * 1.3f + Vector3.up * 0.45f;
            var t = spectateCam.transform;
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 8f);
            t.position = Vector3.Lerp(t.position, target, spectateCam.enabled ? k : 1f);
            t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(head.position + head.forward * 2f - t.position), spectateCam.enabled ? k : 1f);
            spectateCam.targetTexture = spectateTex;
            spectateCam.enabled = true;
        }

        public static void Destroy()
        {
            if (portraitCam != null) Object.Destroy(portraitCam.gameObject);
            if (spectateCam != null) Object.Destroy(spectateCam.gameObject);
        }
    }
}
