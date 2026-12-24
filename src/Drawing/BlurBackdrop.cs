using GTagMenu.Core;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// Frosted-glass background for the PC menu. A second camera renders the game at low resolution,
    /// it gets shrunk twice (which blurs it), and the part behind the window is drawn under it.
    /// Only runs while the PC menu is open.
    /// </summary>
    public class BlurBackdrop
    {
        private Camera cam;
        private RenderTexture full, half, quarter, region;
        private Rect lastScreenRect;
        public bool Ready { get; private set; }

        /// <summary>Call every frame from LateUpdate. `screenRect` is the window in screen pixels (top-left origin).</summary>
        public void Update(bool active, Rect screenRect)
        {
            if (!active)
            {
                if (cam != null) cam.enabled = false;
                Ready = false;
                return;
            }

            var src = Game.ScreenCamera;
            if (src == null) { Ready = false; return; }

            if (cam == null)
            {
                var go = new GameObject("GTagMenu BlurCam");
                Object.DontDestroyOnLoad(go);
                cam = go.AddComponent<Camera>();
            }

            int w = Mathf.Max(64, Screen.width / 4), h = Mathf.Max(36, Screen.height / 4);
            full = Ensure(full, w, h, 16);
            half = Ensure(half, w / 2, h / 2, 0);
            quarter = Ensure(quarter, w / 4, h / 4, 0);

            cam.CopyFrom(src);
            cam.targetTexture = full;
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.depth = src.depth - 1;
            cam.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
            cam.enabled = true;

            // Shrinking with bilinear filtering = cheap blur. Uses the frame rendered last time.
            Graphics.Blit(full, half);
            Graphics.Blit(half, quarter);

            // Cut out just the part behind the window.
            int rw = Mathf.Max(8, (int)(screenRect.width / 6f)), rh = Mathf.Max(8, (int)(screenRect.height / 6f));
            region = Ensure(region, rw, rh, 0);
            var scale = new Vector2(screenRect.width / Screen.width, screenRect.height / Screen.height);
            var offset = new Vector2(screenRect.x / Screen.width, 1f - (screenRect.y + screenRect.height) / Screen.height);
            Graphics.Blit(quarter, region, scale, offset);
            lastScreenRect = screenRect;
            Ready = true;
        }

        /// <summary>Draws the blurred backdrop into a rounded rect (GUI coordinates).</summary>
        public void Draw(Rect guiRect, float radius, float alpha)
        {
            if (!Ready || region == null) return;
            GUI.DrawTexture(guiRect, region, ScaleMode.StretchToFill, false, 0f, new Color(1f, 1f, 1f, alpha), 0f, radius);
        }

        private static RenderTexture Ensure(RenderTexture rt, int w, int h, int depth)
        {
            if (rt != null && rt.width == w && rt.height == h) return rt;
            if (rt != null) rt.Release();
            rt = new RenderTexture(w, h, depth, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            rt.Create();
            return rt;
        }

        public void Destroy()
        {
            if (cam != null) Object.Destroy(cam.gameObject);
            foreach (var rt in new[] { full, half, quarter, region }) if (rt != null) rt.Release();
        }
    }
}
