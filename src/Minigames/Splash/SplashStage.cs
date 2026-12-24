using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GorillaLocomotion;
using GTagMenu.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace GTagMenu.Core.Splash
{
    /// <summary>What every mini game needs: unpack a level from this DLL, put you in it, and take you back afterwards. One level at a time.</summary>
    public class Stage : MonoBehaviour
    {
        public static bool Active => level != null;
        static readonly Dictionary<string, GameObject[]> loaded = new Dictionary<string, GameObject[]>();
        internal static GameObject Level => level; static GameObject level; static bool hidCamera, haveHome; static Vector3 homePos; static Quaternion homeRot; static IMiniGame owner; static GlobalKeyword stereo;

        static Playspace space; static readonly System.Reflection.FieldInfo spaceHead = HarmonyLib.AccessTools.Field(typeof(Playspace), "_localGorillaHead");
        /// Moves the player. The game's "playspace" walks after your head and pulls it back if it is left behind, which spoils short teleports, so it is taken along.
        public static void Teleport(Action go)
        {
            go(); if (space == null) space = FindFirstObjectByType<Playspace>(); if (space == null) return;
            var head = spaceHead?.GetValue(space) as GameObject; if (head != null) space.transform.position = head.transform.position;
        }
        public static void Teleport(Transform to) => Teleport(() => GTPlayer.Instance.TeleportTo(to, true, false));

        void Awake() { stereo = GlobalKeyword.Create("_MG_STEREO"); RenderPipelineManager.beginCameraRendering += BeforeCamera; }
        void OnDestroy() => RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        // Our shaders need telling when a camera draws both headset eyes in one go.
        void BeforeCamera(ScriptableRenderContext _, Camera cam)
        { if (level != null) Shader.SetKeyword(stereo, cam.stereoEnabled && cam.targetTexture == null && XRSettings.enabled && XRSettings.stereoRenderingMode == XRSettings.StereoRenderingMode.SinglePassInstanced); }

        public static bool CanStart()
        {
            if (!Game.Ready) { ExtraKit.Notice("Wait for the game to finish loading first."); return false; }
            if (!Game.Allowed) { ExtraKit.Notice("Mini games only work offline, in private rooms and in modded rooms."); return false; }
            return true;
        }
        public static IEnumerator Load(string bundle)
        {
            if (loaded.ContainsKey(bundle)) yield break;
            byte[] data; using (var s = typeof(Stage).Assembly.GetManifestResourceStream(bundle)) using (var m = new MemoryStream()) { s.CopyTo(m); data = m.ToArray(); }
            var load = AssetBundle.LoadFromMemoryAsync(data); yield return load; if (load.assetBundle == null || loaded.ContainsKey(bundle)) yield break;
            var get = load.assetBundle.LoadAllAssetsAsync<GameObject>(); yield return get; loaded[bundle] = get.allAssets.OfType<GameObject>().ToArray();   // the bundle stays open: sounds are read from it when they first play
        }
        public static GameObject Get(string bundle, string name)
        {
            var g = loaded.TryGetValue(bundle, out var all) ? all.FirstOrDefault(x => x.name == name) : null;
            if (g == null) { Plugin.Log.LogError($"Level {name} is missing from {bundle}."); ExtraKit.Notice("That level could not be loaded."); } return g;
        }

        /// Puts the level in the world. The caller then teleports the player to where they should start.
        public static GameObject Open(IMiniGame game, GameObject prefab, Vector3 at, string surface)
        {
            if (owner != null && owner != game && owner.Playing) owner.Leave();
            var player = GTPlayer.Instance; homePos = player.transform.position; homeRot = player.transform.rotation; haveHome = true; owner = game;
            level = Instantiate(prefab, at, Quaternion.identity); Shader.SetGlobalFloat("_MGBaseY", at.y);
            // put solid things on a layer the gorilla's hands can push off
            int mask = player.locomotionEnabledLayers.value, layer = LayerMask.NameToLayer("Gorilla Object"); if (layer < 0 || (mask & (1 << layer)) == 0) layer = Enumerable.Range(0, 32).First(i => (mask & (1 << i)) != 0);
            int sound = Mathf.Max(0, player.materialData.FindIndex(m => (m.matName ?? "").ToLowerInvariant().Contains(surface)));
            foreach (var g in level.GetComponentsInChildren<Collider>().Select(c => c.gameObject).Distinct()) { g.layer = layer; g.AddComponent<GorillaSurfaceOverride>().overrideIndex = sound; }
            // the over-the-shoulder PC camera would sit behind walls: show the view from your eyes instead
            var shoulder = GorillaTagger.Instance.thirdPersonCamera; if (shoulder != null && shoulder.activeSelf) { shoulder.SetActive(false); hidCamera = true; }
            Plugin.Log.LogInfo($"{game.Title} opened (layer {LayerMask.LayerToName(layer)}, surface {sound}).");
            return level;
        }
        public static void Close(bool goHome)
        {
            Shader.SetKeyword(stereo, false); if (level != null) Destroy(level); level = null; owner = null;
            if (hidCamera && GorillaTagger.Instance != null && GorillaTagger.Instance.thirdPersonCamera != null) GorillaTagger.Instance.thirdPersonCamera.SetActive(true); hidCamera = false;
            if (goHome && haveHome && Game.Ready) Teleport(() => GTPlayer.Instance.TeleportTo(homePos, homeRot)); haveHome = false;
        }
    }
}
