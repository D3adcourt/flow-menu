using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using GTagMenu.Core;
using TMPro;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// Deck OS: a see-through glass panel floating in front of you, styled like the PC menu.
    /// VR: B opens/closes, aim the laser with your pointer hand, trigger clicks, thumbstick scrolls,
    ///     hold grip while clicking a mod to open its settings.
    /// PC test: Q opens/closes, mouse points, left click clicks, right click = settings,
    ///     middle click = favourite, scroll wheel scrolls.
    /// It floats in front of you and drifts back in front if you turn away (Settings > Deck OS).
    ///
    ///  ┌───────────┬──────────────────────────────────────────┐
    ///  │ GTag Menu │ Mods                       [Disconnect]  │  header
    ///  │ [⌂ Home ] │ [<] [Movement] [Visual] [Fun] ...   [>]  │  sub-categories
    ///  │ [▣ Mods ] │ ┌────────┐ ┌────────┐ ┌────────┐         │
    ///  │ [👤 Plyr] │ │ card   │ │ card   │ │ card   │         │  cards with switches
    ///  │ [⚙ Sett ] │ └────────┘ └────────┘ └────────┘         │
    ///  │ ● Offline │                              [<] 1/2 [>] │
    ///  └───────────┴──────────────────────────────────────────┘
    /// </summary>
    public class DeckOS
    {
        private const float W = 1.00f, H = 0.60f, T = 0.016f, R = 0.026f;
        private const float SideW = 0.215f, Pad = 0.022f, Gap = 0.011f;
        private const float HeaderH = 0.075f, TabH = 0.042f, TabW = 0.105f;
        private const float Corner = 0.009f;
        private const int Cols = 3, Rows = 3, PlayerCols = 2, PlayerRows = 4;
        /// <summary>Overall size. 1 = 1 metre wide. Lower = smaller.</summary>
        private const float Scale = 0.8f;

        private static readonly Color Card = new Color(0.17f, 0.19f, 0.25f, 0.92f);
        private static readonly Color SideBg = new Color(1f, 1f, 1f, 0.05f);

        /// <summary>Which way the laser points out of your hand.</summary>
        private static Vector3 LaserDirection(Transform hand) => -hand.up;

        private readonly Panel panel = new Panel("GTagMenu DeckOS", T);
        private readonly HoverRing hover;
        private LineRenderer laser;
        private Transform dot;

        private Category category;
        private readonly Dictionary<Category, int> subIndex = new Dictionary<Category, int>();
        private readonly Dictionary<Category, int> tabScroll = new Dictionary<Category, int>();
        private int pageIndex;
        private PlayerInfo? selectedPlayer;

        // BOTS screen
        private string botsView = "";       // "" = All Bots, else bot id
        private string botsPick;             // follow | circle | stack | music
        private string botsPickBotId;        // "" = all bots
        private string textTitle;
        private Action<string> textDone;
        private string textValue = "";
        private int textMax = 100;
        private bool TextMode => textDone != null;
        private readonly List<MenuButton> folders = new List<MenuButton>();
        private MenuButton settingsFor;
        private bool following;
        private bool gunSliderDrag;
        private int gunSliderKind;               // 1 = line thickness, 2 = ball size
        private float gunBarX0, gunBarX1;

        // Search: a keyboard floats near your hands, results show on the panel.
        private readonly Panel kbPanel = new Panel("GTagMenu DeckKeyboard", 0.012f);
        private readonly HandKeyboard keyboard;
        private bool searching;
        private string query = "";
        private bool kbDirty = true;

        /// <summary>True while the Deck search keyboard is up in PC mode (so Q/W type letters).</summary>
        public bool CapturingKeys => open && pcMode && keyboard.Open;

        private bool open;
        private bool pcMode;
        private float openedAt;
        private bool dirty = true;
        private float nextRefresh;
        private TextMeshPro fpsLabel;
        private float nextFps;
        private string liveKey;
        private readonly Edge trigger = new Edge();
        private Hit held;
        private float repeatAt;
        private float stickAt;
        private int pages = 1;

        public bool Open => open;
        public bool PcMode => pcMode;
        public Transform Root => panel.Root;
        /// <summary>What's on screen right now, for other players to see (MenuNet).</summary>
        public readonly MenuSnapshot Snapshot = new MenuSnapshot();

        public DeckOS()
        {
            category = MenuRegistry.Home;
            hover = new HoverRing(panel);
            keyboard = new HandKeyboard(kbPanel, 0f, OnKey);
            kbPanel.SetVisible(false);
            MenuSettings.Changed += () => { dirty = true; if (open) PlaceInFront(); };
            panel.SetVisible(false);
        }

        public void SetOpen(bool value, bool onScreen = false)
        {
            open = value;
            pcMode = onScreen;
            panel.SetVisible(open);
            EnsureLaser();
            laser.gameObject.SetActive(open && !pcMode);
            dot.gameObject.SetActive(open && !pcMode);
            if (open) { PlaceInFront(); openedAt = Time.time; dirty = false; Rebuild(); }   // draw now, so the old page never flashes
            else { if (textDone != null) { textDone = null; textValue = ""; } CloseKeyboard(); }
        }

        public void Tick()
        {
            if (!open) return;

            float t = Mathf.Clamp01((Time.time - openedAt) / 0.18f);
            float s = Mathf.Lerp(0.94f, 1f, 1f - (1f - t) * (1f - t) * (1f - t));   // gentle ease-out, no overshoot
            panel.Root.localScale = Vector3.one * s * Scale;
            if (MenuSettings.DeckFollow) Follow();

            bool live = category == MenuRegistry.Home || category == MenuRegistry.Players || category == MenuRegistry.Sound || category == MenuRegistry.Favourites || category == MenuRegistry.Bots;
            if (live && Time.time > nextRefresh)
            {
                nextRefresh = Time.time + (category == MenuRegistry.Players ? 1f : 0.5f);
                if (LiveKey() != liveKey) dirty = true;
            }
            if (promptStamp != Updater.Stamp) { promptStamp = Updater.Stamp; dirty = true; }
            if (dirty) { dirty = false; Rebuild(); liveKey = live ? LiveKey() : null; }

            // Live FPS number on the dashboard, refreshed 4 times a second without rebuilding the page.
            if (fpsLabel != null && category == MenuRegistry.Home && Time.unscaledTime >= nextFps)
            {
                nextFps = Time.unscaledTime + 0.25f;
                string f = Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f)).ToString();
                if (fpsLabel.text != f) fpsLabel.text = f;
            }

            TickKeyboard();
            if (pcMode) PointMouse();
            else PointLaser();
        }

        /// <summary>Floats the panel at eye level in front of where you're looking.</summary>
        public void PlaceInFront()
        {
            Target(out var pos, out var rot);
            panel.Root.SetPositionAndRotation(pos, rot);
            following = false;
        }

        // PC search: the keyboard hangs under the Deck, so the Deck steps back and up to make room.
        private const float PcKeyboardScale = 2.2f, PcKeyboardGap = 0.02f;
        private static float PcKeyboardH => HandKeyboard.Height * PcKeyboardScale;
        private bool PcKeyboard => pcMode && keyboard != null && keyboard.Open;

        private void Target(out Vector3 pos, out Quaternion rot)
        {
            var head = Game.Head;
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            pos = head.position + fwd * MenuSettings.DeckDistance - Vector3.up * 0.06f;
            if (PcKeyboard) pos += Vector3.up * (PcKeyboardH + PcKeyboardGap) / 2f + fwd * 0.28f;
            rot = Quaternion.LookRotation(fwd, Vector3.up);
        }

        /// <summary>Lazy follow: once you look well away (or move off), glide back in front of you.</summary>
        private void Follow()
        {
            Target(out var pos, out var rot);
            var head = Game.Head.position;
            var toPanel = Vector3.ProjectOnPlane(panel.Root.position - head, Vector3.up);
            var toTarget = Vector3.ProjectOnPlane(pos - head, Vector3.up);
            float angle = Vector3.Angle(toPanel, toTarget);
            float off = Vector3.Distance(panel.Root.position, pos);
            if (!following && (angle > 38f || off > 0.45f)) following = true;
            if (!following) return;

            float k = 1f - Mathf.Exp(-Time.deltaTime * 5f);
            panel.Root.SetPositionAndRotation(Vector3.Lerp(panel.Root.position, pos, k), Quaternion.Slerp(panel.Root.rotation, rot, k));
            if (angle < 2f && off < 0.02f) following = false;
        }

        public void Show(Category c) => SelectCategory(c);
        public void ShowPlayer(PlayerInfo p) { selectedPlayer = p; dirty = true; }
        public void StartSearch(string text) { OpenSearch(); query = text; kbDirty = true; dirty = true; }

        // ---------------- pointing ----------------

        private void EnsureLaser()
        {
            if (laser != null) return;
            var go = new GameObject("GTagMenu Laser");
            UnityEngine.Object.DontDestroyOnLoad(go);
            laser = go.AddComponent<LineRenderer>();
            laser.positionCount = 2;
            laser.startWidth = 0.005f;
            laser.endWidth = 0.002f;
            laser.useWorldSpace = true;
            laser.sharedMaterial = UIKit.Mat(Color.white, Panel.QText + 1);
            laser.startColor = new Color(1f, 1f, 1f, 0f);
            laser.endColor = new Color(1f, 1f, 1f, 0.85f);
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            dot = UIKit.Dot("GTagMenu LaserDot", 0.012f, Panel.QText + 2).transform;
        }

        private Hit Aim(Ray ray, out Vector3 point, out bool onPanel)
        {
            if (keyboard.Open)
            {
                var k = UIKit.RayHit(kbPanel, ray, kbPanel.Front - 0.005f, out point, out onPanel, new Vector2(0.3f, HandKeyboard.Height + 0.02f));
                if (onPanel) { hover.Show(panel, null); kbHover.Show(kbPanel, k); return k; }
            }
            if (kbHover != null) kbHover.Show(kbPanel, null);
            return UIKit.RayHit(panel, ray, panel.Front - 0.006f, out point, out onPanel, new Vector2(W, H));
        }

        private HoverRing kbHover;

        private void OnKey(string key)
        {
            if (TextMode)
            {
                switch (key)
                {
                    case HandKeyboard.Delete: if (textValue.Length > 0) textValue = textValue.Substring(0, textValue.Length - 1); break;
                    case HandKeyboard.Clear: textValue = ""; break;
                    case HandKeyboard.Space: if (textValue.Length < textMax) textValue += " "; break;
                    case HandKeyboard.Done:
                        var done = textDone; string value = textValue.Trim();
                        textDone = null; textValue = ""; CloseKeyboard();
                        done?.Invoke(value);
                        break;
                    default: if (textValue.Length < textMax) textValue += textValue.Length == 0 ? key.ToUpperInvariant() : key.ToLowerInvariant(); break;
                }
                kbDirty = true;
                dirty = true;
                return;
            }
            switch (key)
            {
                case HandKeyboard.Delete: if (query.Length > 0) query = query.Substring(0, query.Length - 1); break;
                case HandKeyboard.Clear: query = ""; break;
                case HandKeyboard.Done: CloseKeyboard(); break;
                case HandKeyboard.Space: query += " "; break;
                default: if (query.Length < 24) query += key.ToLowerInvariant(); break;
            }
            pageIndex = 0;
            kbDirty = true;
            dirty = true;
        }

        /// <summary>Opens the floating keyboard to type one line of text.</summary>
        public void AskText(string title, int max, Action<string> done)
        {
            textTitle = title; textMax = max; textDone = done; textValue = "";
            keyboard.Open = true;
            kbPanel.SetVisible(true);
            if (kbHover == null) kbHover = new HoverRing(kbPanel);
            if (pcMode) PlaceInFront();
            PlaceKeyboard();
            kbDirty = true;
            dirty = true;
        }

        private void CancelText()
        {
            if (!TextMode) return;
            textDone = null; textValue = "";
            CloseKeyboard();
            dirty = true;
        }

        private void OpenSearch()
        {
            searching = true;
            keyboard.Open = true;
            kbPanel.SetVisible(true);
            if (kbHover == null) kbHover = new HoverRing(kbPanel);
            if (pcMode) PlaceInFront();
            PlaceKeyboard();
            kbDirty = true;
            pageIndex = 0;
        }

        private void CloseKeyboard()
        {
            bool was = keyboard.Open;
            keyboard.Open = false;
            kbPanel.SetVisible(false);
            if (was && open && pcMode) PlaceInFront();
        }

        /// <summary>Close to you, low down in front of your hands, tilted up towards your face.</summary>
        private void PlaceKeyboard()
        {
            if (pcMode)
            {
                // PC: the screen can't see down to your hands, so it sits neatly under the Deck.
                var root = panel.Root;
                float deckH = H * root.localScale.y;
                var p = root.position - root.up * (deckH / 2f + PcKeyboardGap + PcKeyboardH / 2f) - root.forward * 0.01f;
                kbPanel.Root.SetPositionAndRotation(p, root.rotation);
                kbPanel.Root.localScale = Vector3.one * PcKeyboardScale;
                return;
            }
            var head = Game.Head;
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            // Lying almost flat a few inches in front of your stomach, tilted up towards you
            // like a desk keyboard with its little legs out.
            const float tilt = 22f;
            var pos = head.position + fwd * 0.38f - Vector3.up * 0.42f;
            float t = tilt * Mathf.Deg2Rad;
            var faceUp = Vector3.up * Mathf.Cos(t) - fwd * Mathf.Sin(t);    // the side with the keys
            var topEdge = fwd * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t);   // far edge (Q-P row) away from you
            kbPanel.Root.SetPositionAndRotation(pos, Quaternion.LookRotation(-faceUp, topEdge));
            kbPanel.Root.localScale = Vector3.one * 1.6f;
        }

        private void TickKeyboard()
        {
            if (!keyboard.Open) return;
            if (pcMode) PlaceKeyboard();
            if (kbDirty) { kbDirty = false; kbPanel.Clear(); keyboard.Draw(TextMode ? textValue : query); }
            if (pcMode)
            {
                var input = UnityInput.Current;
                for (var k = KeyCode.A; k <= KeyCode.Z; k++)
                    if (input.GetKeyDown(k)) OnKey(k.ToString());
                if (input.GetKeyDown(KeyCode.Backspace)) OnKey(HandKeyboard.Delete);
                if (input.GetKeyDown(KeyCode.Space)) OnKey(HandKeyboard.Space);
                if (input.GetKeyDown(KeyCode.Return)) OnKey(HandKeyboard.Done);
            }
        }

        /// <summary>Where the laser starts: the tip of the index finger (same point the hand menu uses), not the wrist.</summary>
        private static readonly Vector3 FingerPoint = new Vector3(0f, -0.10f, 0f);

        private void PointLaser()
        {
            var hand = Game.PointerHand;
            var ray = new Ray(hand.TransformPoint(FingerPoint), LaserDirection(hand));
            var over = Aim(ray, out var end, out bool onPanel);

            laser.SetPosition(0, ray.origin);
            laser.SetPosition(1, end);
            dot.gameObject.SetActive(onPanel);
            dot.SetPositionAndRotation(end, panel.Root.rotation);
            hover.Show(panel, over);

            bool down = Inputs.PointerTrigger;
            if (trigger.Down(down) && over != null)
            {
                Press(over, true, Inputs.PointerGrip);
                held = over;
                repeatAt = Time.time + 0.35f;
            }
            else if (down && held != null && held == over && held.Repeat && Time.time >= repeatAt)
            {
                Press(held, true);
                repeatAt = Time.time + 0.12f;
            }
            if (!down) held = null;
            if (gunSliderDrag)
            {
                if (down) SetGunSlider(panel.Root.InverseTransformPoint(end).x);
                else gunSliderDrag = false;
            }

            var stick = Inputs.PointerStick;
            if (over != null && Mathf.Abs(stick.x) > 0.6f && Time.time >= stickAt)
            {
                stickAt = Time.time + 0.22f;
                Scroll(over, stick.x > 0 ? 1 : -1);
            }
        }

        private void PointMouse()
        {
            var input = UnityInput.Current;
            var over = Aim(Game.MouseRay, out var mpoint, out bool onPanel);
            hover.Show(panel, over);

            if (input.GetMouseButtonDown(0) && over != null)
            {
                Press(over, false);
                held = over;
                repeatAt = Time.time + 0.35f;
            }
            else if (input.GetMouseButtonDown(1) && over != null) Press(over, false, settings: true);
            else if (input.GetMouseButtonDown(2) && over != null) Press(over, false, favourite: true);
            else if (input.GetMouseButton(0) && held != null && held == over && held.Repeat && Time.time >= repeatAt)
            {
                Press(held, false);
                repeatAt = Time.time + 0.12f;
            }
            if (!input.GetMouseButton(0)) held = null;
            if (gunSliderDrag)
            {
                if (input.GetMouseButton(0)) SetGunSlider(panel.Root.InverseTransformPoint(mpoint).x);
                else gunSliderDrag = false;
            }

            float wheel = input.mouseScrollDelta.y;
            if (onPanel && Mathf.Abs(wheel) > 0.01f)
                Scroll(over, wheel < 0 ? 1 : -1, fallbackMain: true);
        }

        private void Scroll(Hit over, int step, bool fallbackMain = false)
        {
            if (over != null && over.Tag == "tabs") ScrollTabs(step);
            else if ((over != null && over.Tag == "main") || fallbackMain) ChangePage(step);
        }

        private void Press(Hit h, bool vr, bool settings = false, bool favourite = false)
        {
            if (vr) Game.Click(Game.PointerIsLeft);
            if (h.Box != null && h.Box.IsChildOf(kbPanel.Root)) { kbPanel.Flash(h); h.Action?.Invoke(); return; }
            panel.Flash(h);
            var b = h.Button;
            try
            {
                if (b != null && settings && !b.IsFolder) { settingsFor = b; pageIndex = 0; }
                else if (b != null && favourite && b.CanFavourite) b.ToggleFavourite();
                else h.Action?.Invoke();
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
            dirty = true;
        }

        /// <summary>What pressing a card does: open a folder, or press the button.</summary>
        private void Use(MenuButton b)
        {
            if (b.IsFolder) { folders.Add(b); pageIndex = 0; }
            else if (b.TextPrompt != null)
                AskText(b.TextPrompt, b.TextMax, t => { b.TextSet?.Invoke(t); Plugin.Log.LogInfo($"{b.Name}: " + t); });
            else b.Press();
        }

        // ---------------- navigation ----------------

        private void SelectCategory(Category c)
        {
            category = c;
            c?.Opened?.Invoke();
            pageIndex = 0;
            selectedPlayer = null;
            settingsFor = null;
            folders.Clear();
            searching = false;
            query = "";
            botsView = "";
            botsPick = null;
            gunSliderDrag = false;
            gunSliderKind = 0;
            if (textDone != null) { textDone = null; textValue = ""; }
            CloseKeyboard();
            dirty = true;
        }

        private int SubIndex(Category c) => subIndex.TryGetValue(c, out var i) ? i : 0;
        private int ScrollOf(Category c) => tabScroll.TryGetValue(c, out var i) ? i : 0;

        private void ScrollTabs(int step)
        {
            if (category == null || category.Subs.Count == 0) return;
            tabScroll[category] = Mathf.Clamp(ScrollOf(category) + step, 0, Mathf.Max(0, category.Subs.Count - VisibleTabs()));
            dirty = true;
        }

        private void ChangePage(int step)
        {
            pageIndex = Mathf.Clamp(pageIndex + step, 0, pages - 1);
            dirty = true;
        }

        private static float MainLeftS => -W / 2f + SideW + Pad;
        private static float MainRightS => W / 2f - Pad;

        private const float TabGap = Gap * 0.7f;
        private static float TabArea => MainRightS - MainLeftS - (TabH + Gap) * 2f;
        private static int VisibleTabs() => Mathf.Max(1, Mathf.FloorToInt((TabArea + TabGap) / (TabW + TabGap)));

        // ---------------- drawing ----------------

        private float MainLeft => MainLeftS;
        private float MainRight => MainRightS;
        private float Top => H / 2f - Pad;
        private float Bottom => -H / 2f + Pad;
        private float BtnZ => panel.Front - 0.005f;
        private float FaceZ => panel.Front - 0.001f;

        private Hit Flat(float x, float y, float w, float h, Action press, Color? color = null) =>
            panel.Button(x, y, w, h, null, press, color ?? Card, depth: 0.004f, radius: Corner);

        private int promptStamp = -1;

        private void DrawUpdatePrompt(float y)
        {
            float x0 = MainLeft, w = MainRight - MainLeft;
            float cy = y - 0.09f;
            panel.Slab(MainLeft + w / 2f, cy, BtnZ - 0.0005f, w, 0.34f, 0.006f, Corner, new Color(0.16f, 0.23f, 0.40f, 0.86f), new Color(0.06f, 0.09f, 0.18f, 0.92f), Panel.QBody);
            panel.Label(Updater.Title, MainLeft + w / 2f, cy + 0.11f, FaceZ, w - 0.05f, 0.035f, Theme.Text, TextAlignmentOptions.Center, bold: true);
            panel.Label(Updater.Message, MainLeft + w / 2f, cy + 0.03f, FaceZ, w - 0.06f, 0.09f, Theme.SubText, TextAlignmentOptions.Center, wrap: true);
            if (Updater.Busy)
            {
                panel.Label("Please wait...", MainLeft + w / 2f, cy - 0.10f, FaceZ, w - 0.06f, 0.03f, Theme.SubText, TextAlignmentOptions.Center);
                return;
            }
            float bw = 0.19f, bh = 0.052f, by = cy - 0.105f;
            Flat(MainLeft + w / 2f - bw / 2f - 0.01f, by, bw, bh, Updater.Yes, Theme.ButtonOn).Tag = "main";
            panel.Label(Updater.YesLabel, MainLeft + w / 2f - bw / 2f - 0.01f, by, FaceZ, bw - 0.02f, bh * 0.34f, Theme.Text, TextAlignmentOptions.Center, bold: true);
            Flat(MainLeft + w / 2f + bw / 2f + 0.01f, by, bw, bh, Updater.No, Card).Tag = "main";
            panel.Label(Updater.NoLabel, MainLeft + w / 2f + bw / 2f + 0.01f, by, FaceZ, bw - 0.02f, bh * 0.34f, Theme.Text, TextAlignmentOptions.Center, bold: true);
        }

        /// <summary>Changes only when what a live page shows has really changed, so the panel is not rebuilt for nothing.</summary>
        private string LiveKey()
        {
            if (category == MenuRegistry.Players)
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(Game.PlayerCount);
                if (Game.InRoom)
                    foreach (var p in NetworkSystem.Instance.AllNetPlayers)
                        if (p != null) sb.Append('|').Append(p.ActorNumber).Append(p.NickName);
                return sb.ToString();
            }
            if (category == MenuRegistry.Sound) return Soundboard.Status ?? "";
            if (category == MenuRegistry.Favourites)
            {
                var list = MenuRegistry.FavouriteButtons;
                var sb = new System.Text.StringBuilder();
                if (list != null) foreach (var b in list) sb.Append(b.Label).Append(b.Active ? '1' : '0').Append('|');
                return sb.ToString();
            }
            if (category == MenuRegistry.Bots)
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(BotManager.Connected ? '1' : '0').Append(BotManager.LastLog).Append('|')
                  .Append(BotManager.Linking != null ? BotManager.Linking.Status : "").Append('|');
                foreach (var b in BotManager.Bots) sb.Append(b.Id).Append(BotManager.StatusText(b)).Append('|');
                return sb.ToString();
            }
            return (Game.InRoom ? "1" : "0") + "|" + Game.RoomName + "|" + Game.PlayerCount + "|" + (FlowAccount.Online ? "1" : "0") + "|" + FlowAccount.Rank;
        }

        private void Rebuild()
        {
            panel.Alpha = MenuSettings.DeckOpacity;
            panel.Clear();
            fpsLabel = null;
            Snapshot.Clear();
            Snapshot.Category = MenuRegistry.Categories.IndexOf(category);
            Snapshot.Title = category == MenuRegistry.Home ? "Dashboard" : category.Name;
            panel.GlassBody(W, H, R);

            DrawSidebar();
            float y = DrawHeader();

            if (Updater.ShowPrompt)
            {
                DrawUpdatePrompt(y - TabH / 2f);
                return;
            }

            if (settingsFor != null)
            {
                DrawBackRow(y - TabH / 2f, "Settings  >  " + settingsFor.Name, () => settingsFor = null);
                DrawSettings(y - TabH - Gap * 1.4f, settingsFor);
                return;
            }
            if (folders.Count > 0)
            {
                DrawBackRow(y - TabH / 2f, string.Join("  >  ", folders.ConvertAll(f => f.Name)), () => { folders.RemoveAt(folders.Count - 1); pageIndex = 0; });
                var kids = folders[folders.Count - 1].Children();
                if (category == MenuRegistry.Sound) DrawPads(y - TabH - Gap * 1.4f, kids);
                else DrawButtons(y - TabH - Gap * 1.4f, kids);
                return;
            }

            if (searching)
            {
                DrawBackRow(y - TabH / 2f, string.IsNullOrEmpty(query) ? "Search: type on the keyboard" : "Search: " + query,
                    () => { searching = false; query = ""; CloseKeyboard(); });
                var results = MenuRegistry.Search(query);
                DrawButtons(y - TabH - Gap * 1.4f, results, true);
                return;
            }

            if (category == MenuRegistry.Bots)
            {
                DrawBots(y - TabH / 2f);
                return;
            }

            if (category.Subs.Count > 1 && category != MenuRegistry.Settings)
            {
                DrawTabs(y - TabH / 2f);
                y -= TabH + Gap * 1.4f;
            }

            if (Updater.ShowPrompt) DrawUpdatePrompt(y - TabH / 2f);
            else if (category == MenuRegistry.Home) DrawDashboard(y);
            else if (category == MenuRegistry.Players) DrawPlayers(y);
            else if (category == MenuRegistry.Settings) DrawSettingsList(y);
            else if (category == MenuRegistry.Sound) DrawPads(y, category.Subs[Mathf.Clamp(SubIndex(category), 0, category.Subs.Count - 1)].Buttons);
            else DrawButtons(y, category.Subs[Mathf.Clamp(SubIndex(category), 0, category.Subs.Count - 1)].Buttons, category == MenuRegistry.Favourites);
        }

        private void DrawSidebar()
        {
            float x0 = -W / 2f + 0.012f, w = SideW - 0.012f, cx = x0 + w / 2f;
            // No separate sidebar box: just a thin divider line between it and the main area.
            panel.Shape(-W / 2f + SideW, 0f, panel.Front - 0.0004f, 0.0012f, H - 0.08f, 0.0006f, new Color(1f, 1f, 1f, 0.08f));

            float left = x0 + 0.02f, tw = w - 0.04f;
            panel.Label(Plugin.Name, left + tw / 2f, Top - 0.02f, FaceZ, tw, 0.028f, Theme.Text, TextAlignmentOptions.Left, bold: true);
            panel.Label("v" + Plugin.Version, left + tw / 2f, Top - 0.047f, FaceZ, tw, 0.014f, Theme.SubText, TextAlignmentOptions.Left);

            float iw = w - 0.024f;
            float y = Top - 0.1f;
            // Same look as before; with more categories (Friends, Staff, Admin, Owner) they just sit closer.
            int count = MenuRegistry.Categories.Count;
            float room = y - (Bottom + 0.02f + 0.038f / 2f + 0.012f);
            float step = Mathf.Min(0.058f, room / Mathf.Max(1, count)), itemH = Mathf.Min(0.05f, step - 0.006f);
            foreach (var c in MenuRegistry.Categories)
            {
                var cc = c;
                bool on = c == category;
                // Flat items; the open one gets a soft flat highlight (no raised slab).
                panel.Button(cx, y, iw, itemH, null, () => SelectCategory(cc), Theme.WithAlpha(Card, 0f), depth: 0.001f, radius: Corner);
                if (on) panel.Shape(cx, y, panel.Front - 0.0012f, iw, itemH, Corner, new Color(1f, 1f, 1f, 0.1f));
                float iz = panel.Front - 0.0015f;
                panel.Icon(c.Icon, x0 + 0.038f, y, iz, itemH * 0.44f, on ? Color.white : new Color(1f, 1f, 1f, 0.75f));
                panel.Label(c.Name, x0 + 0.066f + (iw - 0.06f) / 2f, y, iz, iw - 0.06f, itemH * 0.44f, on ? Theme.Text : new Color(1f, 1f, 1f, 0.82f), TextAlignmentOptions.Left, bold: true);
                y -= step;
            }

            // Lobby status
            string lobby = !Game.InRoom ? "Offline" : Game.InPrivateRoom ? "Private lobby" : "Public lobby";
            var lc = !Game.InRoom ? Theme.Off : Game.InPrivateRoom ? Theme.On : Theme.Danger;
            float py = Bottom + 0.02f, ph = 0.038f;
            panel.Shape(cx, py, panel.Front, iw, ph, Corner, Theme.WithAlpha(lc, 0.25f));
            panel.Circle(x0 + 0.03f, py, panel.Front, 0.011f, lc, 1);
            panel.Label(lobby, x0 + 0.045f + (iw - 0.04f) / 2f, py, FaceZ - 0.001f, iw - 0.05f, ph * 0.5f, Theme.Text, TextAlignmentOptions.Left, bold: true);
        }

        /// <summary>Title, subtitle and the action buttons. Returns where the content starts.</summary>
        private float DrawHeader()
        {
            string title = category == MenuRegistry.Home ? "Dashboard" : category.Name;
            string subtitle = category == MenuRegistry.Home ? "Your room at a glance"
                : category == MenuRegistry.Players ? (Game.InRoom ? $"{Game.PlayerCount} in this room" : "Join a room to see players")
                : category == MenuRegistry.Bots ? "Link Steam accounts and control bots. Stays on this PC only"
                : category == MenuRegistry.Settings ? "Change how the menus look and work"
                : category == MenuRegistry.Favourites ? "Hold grip and click a mod, then Favourite"
                : category == MenuRegistry.Sound ? (string.IsNullOrEmpty(Soundboard.Status) ? "Click a sound to play it, click again to stop" : Soundboard.Status)
                : "Click to switch on. Hold grip + click for settings";

            float tw = 0.4f;
            panel.Label(title, MainLeft + tw / 2f, Top - 0.022f, FaceZ, tw, 0.042f, Theme.Text, TextAlignmentOptions.Left, bold: true);
            panel.Label(subtitle, MainLeft + 0.25f, Top - 0.056f, FaceZ, 0.5f, 0.022f, Theme.SubText, TextAlignmentOptions.Left);

            float bh = 0.042f, bw = 0.13f;
            panel.Button(MainRight - bw / 2f, Top - bh / 2f - 0.006f, bw, bh, "Disconnect", Game.Disconnect,
                Game.InRoom ? Theme.Danger : Card, depth: 0.004f, textScale: 0.42f, radius: Corner);
            // Search and Recenter: same pills as Disconnect, icon + word.
            float sy = Top - bh / 2f - 0.006f, sw = 0.12f;
            float sx = MainRight - bw - Gap - sw / 2f;
            HeaderPill(sx, sy, sw, bh, IconKind.Search, "Search", OpenSearch);
            sx -= sw + Gap;
            HeaderPill(sx, sy, sw, bh, IconKind.Refresh, "Recenter", PlaceInFront);

            return Top - HeaderH - 0.008f;
        }

        private void HeaderPill(float x, float y, float w, float h, IconKind icon, string text, Action press)
        {
            panel.Button(x, y, w, h, null, press, Card, depth: 0.004f, radius: Corner);
            float iconS = h * 0.42f, tw = 0.07f;
            float total = iconS + 0.008f + tw * 0.8f;
            float ix = x - total / 2f + iconS / 2f;
            panel.Icon(icon, ix, y, BtnZ, iconS, new Color(1f, 1f, 1f, 0.85f));
            panel.Label(text, ix + iconS / 2f + 0.008f + tw / 2f, y, BtnZ, tw, h * 0.4f, Theme.Text, TextAlignmentOptions.Left, bold: true);
        }

        private void DrawTabs(float y)
        {
            var l = panel.Button(MainLeft + TabH / 2f, y, TabH, TabH, null, () => ScrollTabs(-1), Card, depth: 0.004f, radius: Corner);
            l.Repeat = true; l.Tag = "tabs";
            panel.Icon(IconKind.ChevronLeft, MainLeft + TabH / 2f, y, BtnZ, TabH * 0.5f);
            var r = panel.Button(MainRight - TabH / 2f, y, TabH, TabH, null, () => ScrollTabs(1), Card, depth: 0.004f, radius: Corner);
            r.Repeat = true; r.Tag = "tabs";
            panel.Icon(IconKind.ChevronRight, MainRight - TabH / 2f, y, BtnZ, TabH * 0.5f);

            int visible = VisibleTabs();
            int scroll = Mathf.Clamp(ScrollOf(category), 0, Mathf.Max(0, category.Subs.Count - visible));
            // Fill the whole tab strip: show as many tabs as fit, then stretch them to close any gap.
            int shown = Mathf.Min(category.Subs.Count, visible);
            float tabW = shown > 0 ? (TabArea - (shown - 1) * TabGap) / shown : TabW;
            float x = MainLeft + TabH + Gap + tabW / 2f;
            int current = SubIndex(category);
            for (int i = scroll; i < Mathf.Min(category.Subs.Count, scroll + visible); i++)
            {
                int ii = i;
                bool on = i == current;
                var tab = panel.Button(x, y, tabW, TabH, category.Subs[i].Name, () => { subIndex[category] = ii; pageIndex = 0; },
                    on ? new Color(0.42f, 0.45f, 0.54f, 0.9f) : Theme.WithAlpha(Card, 0.6f), depth: 0.004f, textScale: 0.44f, radius: Corner);
                tab.Tag = "tabs";
                x += tabW + TabGap;
            }
        }

        private void DrawButtons(float top, List<MenuButton> buttons, bool showPath = false)
        {
            DrawGrid(top, buttons.Count, Cols, Rows, (i, x, y, w, h) =>
            {
                var b = buttons[i];
                var hit = Flat(x, y, w, h, () => Use(b), Theme.ButtonFor(b, Card));
                hit.Tag = "main";
                hit.Button = b;
                Snapshot.Add(b.Label, showPath ? b.Path : b.Description, b.Active);

                float left = x - w / 2f + 0.018f, right = x + w / 2f - 0.018f;
                if (b.IsFolder)
                {
                    panel.Icon(IconKind.ChevronRight, right - 0.008f, y, BtnZ, 0.018f, Theme.SubText);
                    right -= 0.024f;
                }
                if (b.Favourite)
                {
                    panel.FavMark(right - 0.006f, y + h * 0.22f, BtnZ, 0.012f);
                    right -= 0.02f;
                }
                float tw = right - left, tx = left + tw / 2f;
                string small = showPath ? b.Path : b.Description;
                panel.Label(b.Label, tx, y + h * 0.18f, BtnZ, tw, h * 0.27f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                if (!string.IsNullOrEmpty(small))
                    panel.Label(small, tx, y - h * 0.17f, BtnZ, tw, h * 0.38f, Theme.SubText, TextAlignmentOptions.TopLeft, wrap: true)
                        .fontSizeMax = h * 0.19f * 12f;   // short text mustn't blow up big
            });
        }

        private void DrawBackRow(float y, string crumb, Action back)
        {
            var bw = 0.1f;
            panel.Button(MainLeft + bw / 2f, y, bw, TabH, "Back", back, Card, depth: 0.004f, textScale: 0.44f, radius: Corner).Tag = "tabs";
            float tw = MainRight - MainLeft - bw - Gap * 1.5f;
            panel.Label(crumb, MainLeft + bw + Gap * 1.5f + tw / 2f, y, FaceZ, tw, TabH * 0.5f, Theme.SubText, TextAlignmentOptions.Left, bold: true);
        }

        /// <summary>A mod's settings: favourite, on/off, and each of its own settings.</summary>
        private void DrawSettings(float top, MenuButton b)
        {
            float x0 = MainLeft, w = MainRight - MainLeft, rowH = 0.05f;
            float y = top - rowH / 2f;

            void Row(string name, string value, bool on, Action press, ModSetting number = null)
            {
                var hit = Flat(x0 + w / 2f, y, w, rowH, press, on ? Theme.ButtonOn : Card);
                hit.Tag = "main";
                panel.Label(name, x0 + 0.02f + 0.2f, y, BtnZ, 0.4f, rowH * 0.44f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                float r = MainRight - 0.016f;
                if (number != null)
                {
                    float bs = rowH * 0.72f;
                    var n = number;
                    panel.Button(r - bs / 2f, y, bs, bs, "+", () => n.Nudge(1), Theme.Lighter(Card, 1.4f), depth: 0.003f, textScale: 0.55f, radius: Corner * 0.7f);
                    panel.Label(value, r - bs - 0.03f, y, BtnZ, 0.05f, rowH * 0.36f, Theme.Text, bold: true);
                    panel.Button(r - bs * 1.5f - 0.06f, y, bs, bs, "-", () => n.Nudge(-1), Theme.Lighter(Card, 1.4f), depth: 0.003f, textScale: 0.55f, radius: Corner * 0.7f);
                }
                else panel.Label(value, r - 0.08f, y, BtnZ, 0.16f, rowH * 0.34f, Theme.SubText, TextAlignmentOptions.Right, bold: true);
                y -= rowH + Gap * 0.8f;
            }

            if (b.CanFavourite) Row("Favourite", b.Favourite ? "Yes" : "No", b.Favourite, b.ToggleFavourite);
            if (b.IsToggle) Row("Turned on", b.Enabled ? "On" : "Off", b.Enabled, b.Press);
            foreach (var st in b.Settings)
            {
                var s2 = st;
                if (st.Kind == SettingKind.Number) Row(st.Name, st.Display, false, null, st);
                else Row(st.Name, st.Display, st.Kind == SettingKind.Toggle && st.On, st.Cycle);
            }
            if (b.Settings.Count == 0)
                panel.Label("This one has no extra settings.", x0 + w / 2f, y, FaceZ, w, 0.02f, Theme.SubText);
        }

        // ---------------- BOTS ----------------

        private static Color BotColor(BotAccount b)
        {
            if (b == null) return Color.gray;
            switch (b.Status)
            {
                case "in_room": return new Color(0.35f, 0.9f, 0.5f);
                case "joining": case "leaving": case "logging_in": return new Color(0.95f, 0.8f, 0.35f);
                case "waiting": return new Color(0.95f, 0.6f, 0.3f);
                case "error": return new Color(1f, 0.4f, 0.4f);
                case "ready": return new Color(0.55f, 0.75f, 1f);
                default: return Color.gray;
            }
        }

        private void AddAccountChain()
        {
            AskText("Steam username", 64, u => AskText("Steam password", 64, p =>
            {
                BotManager.AddAccount(u, p, "");
            }));
        }

        private static MenuButton BotBtn(string name, string desc, Action press, Func<bool> active = null, Func<string> live = null, bool disabled = false, string badge = null) =>
            new MenuButton { Name = name, Description = desc, OnPress = press, LiveLabel = live, LiveActive = active, Disabled = disabled, Badge = badge };

        /// <summary>Where the Deck laser (or PC mouse) touches the world. Used to point bots at a spot.</summary>
        private Vector3 PointedWorldPoint()
        {
            if (pcMode) return BotManager.LookPoint();
            var hand = Game.PointerHand;
            var ray = new Ray(hand.TransformPoint(FingerPoint), LaserDirection(hand));
            if (Physics.Raycast(ray, out var hit, 30f)) return hit.point;
            return ray.GetPoint(6f);
        }

        private void DrawBots(float top)
        {
            if (TextMode)
            {
                float h = 0.044f;
                Flat(MainLeft + (MainRight - MainLeft) / 2f, top, MainRight - MainLeft, h, null);
                panel.Label(textTitle + ": " + textValue + "_", MainLeft + 0.012f + (MainRight - MainLeft - 0.1f) / 2f, top, BtnZ, MainRight - MainLeft - 0.1f, h * 0.5f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                panel.Button(MainRight - 0.04f, top, 0.075f, h, "Cancel", CancelText, Card, depth: 0.004f, textScale: 0.4f, radius: Corner).Tag = "main";
                top -= h + Gap * 1.1f;
            }
            if (botsPick != null) { DrawBotPick(top); return; }

            const float listW = 0.165f;
            float listX0 = MainLeft, listCx = listX0 + listW / 2f;
            float rx0 = MainLeft + listW + Gap, rw = MainRight - rx0;
            float rowH = 0.062f, ly = top - rowH / 2f;

            void ListRow(string title, string sub, Color dot, bool on, Action press)
            {
                var hit = Flat(listCx, ly, listW, rowH, press, on ? Theme.ButtonOn : Theme.WithAlpha(Card, 0.55f));
                hit.Tag = "main";
                panel.Circle(listX0 + 0.013f, ly, BtnZ, 0.009f, dot, 1);
                float tx = listX0 + 0.022f, tw = listW - 0.03f;
                panel.Label(title, tx + tw / 2f, ly + rowH * 0.16f, BtnZ, tw, rowH * 0.32f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                panel.Label(sub, tx + tw / 2f, ly - rowH * 0.18f, BtnZ, tw, rowH * 0.26f, Theme.SubText, TextAlignmentOptions.Left);
                ly -= rowH + 0.006f;
            }

            ListRow("All Bots", BotManager.Bots.Count + (BotManager.Connected ? " · engine on" : " · engine off"), BotManager.Connected ? new Color(0.55f, 0.75f, 1f) : Color.gray, botsView == "", () => { botsView = ""; pageIndex = 0; });
            foreach (var b in BotManager.Bots)
            {
                var bb = b;
                ListRow(bb.Name, BotManager.StatusText(bb), BotColor(bb), botsView == bb.Id, () => { botsView = bb.Id; pageIndex = 0; });
            }
            if (BotManager.Bots.Count == 0)
                panel.Label("No bots yet.\nPress Add Steam account.", listX0 + listW / 2f, ly - 0.03f, FaceZ, listW - 0.02f, 0.06f, Theme.SubText, TextAlignmentOptions.TopLeft, wrap: true);

            var sel = string.IsNullOrEmpty(botsView) ? null : BotManager.Find(botsView);
            var buttons = new List<MenuButton>();
            float gridTop = top;

            if (sel == null)
            {
                float ih = 0.046f;
                Flat(rx0 + rw / 2f, top - ih / 2f, rw, ih, null, Theme.WithAlpha(Card, 0.45f));
                panel.Label(BotManager.Connected ? "All bots · BotEngine connected" : (string.IsNullOrEmpty(BotManager.LastLog) ? "All bots · BotEngine starting..." : "All bots · " + BotManager.LastLog),
                    rx0 + 0.012f + (rw - 0.024f) / 2f, top - ih / 2f, BtnZ, rw - 0.024f, ih * 0.46f, Theme.SubText, TextAlignmentOptions.Left);
                gridTop = top - ih - Gap;
                bool allMic = BotManager.Bots.Count > 0 && BotManager.Bots.All(b => b.CopyMic);
                buttons.Add(BotBtn("Add Steam account", "Link a Steam account. Stays on this PC only.", AddAccountChain));
                var linking = BotManager.Linking;
                if (linking != null)
                {
                    string lu = linking.Username;
                    if (linking.Status == "guard")
                        buttons.Add(BotBtn("Steam Guard code", BotManager.GuardText(linking.GuardKind), () => AskText("Steam Guard code", 10, c => BotManager.SendGuard(linking, c))));
                    else if (linking.Status == "error")
                    {
                        buttons.Add(BotBtn("Link failed: " + BotManager.FriendlyError(linking.Error), "Press to type the password again.", () => AskText("Steam password for " + lu, 64, p => BotManager.AddAccount(lu, p, ""))));
                    }
                    else buttons.Add(BotBtn("Linking " + lu + "...", "Wait for Steam. Not linked yet.", null, null, null, true));
                    buttons.Add(BotBtn("Cancel linking", "Stop linking this account", BotManager.CancelLink));
                }
                foreach (var acc in BotManager.DetectSteamAccounts())
                {
                    var a = acc;
                    bool locked = a.Current || a.Added;
                    string title = string.IsNullOrEmpty(a.Persona) || a.Persona == a.Username ? a.Username : a.Persona + " (" + a.Username + ")";
                    string badge = a.Current ? "Currently using" : a.Added ? "Already added" : "";
                    Action press = () => AskText("Steam password for " + a.Username, 64, p => BotManager.AddAccount(a.Username, p, ""));
                    buttons.Add(BotBtn(title, locked ? "Steam account on this PC" : "Steam account on this PC. Pick it to add.", locked ? null : press, null, null, locked, badge));
                }
                buttons.Add(BotBtn("Join Your Room (all)", Game.InRoom ? "Room " + Game.RoomName + ". Full rooms wait." : "Join a room first", BotManager.JoinAll));
                buttons.Add(BotBtn("Leave room (all)", "Every bot leaves your room", BotManager.LeaveAll));
                buttons.Add(BotBtn("Mount", "Spread bots around the map and copy your mic", BotManager.Mount));
                buttons.Add(BotBtn("Follow (all)", "Pick a player for all bots to follow", () => { botsPick = "follow"; botsPickBotId = ""; pageIndex = 0; }));
                buttons.Add(BotBtn("Circle (all)", "Pick a player for all bots to circle", () => { botsPick = "circle"; botsPickBotId = ""; pageIndex = 0; }));
                buttons.Add(BotBtn("Stack on head (all)", "Pick a player for all bots to stack on", () => { botsPick = "stack"; botsPickBotId = ""; pageIndex = 0; }));
                buttons.Add(BotBtn("Point where I point (all)", "Laser point: all bots walk there", () => BotManager.MoveToAll(PointedWorldPoint())));
                buttons.Add(BotBtn("Stop moving (all)", "Stop following and stay still", () => { foreach (var b in BotManager.Bots) BotManager.ClearTarget(b); BotManager.MoveToAll(BotManager.MyPoint()); }));
                buttons.Add(BotBtn("Copy my mic (all): " + (allMic ? "On" : "Off"), "Bots talk with your mic in real time", () => BotManager.SetMic(null, !allMic), () => allMic));
                buttons.Add(BotBtn("Text to speech (all)", "Type words. Every bot says them.", () => AskText("Say on all bots", 140, t => BotManager.SayAll(t))));
                buttons.Add(BotBtn("Stop text to speech", "Stop all bots talking", () => BotManager.StopTts(null)));
                buttons.Add(BotBtn("Play music (all)", "Pick a song from the Flow sound library", () => { botsPick = "music"; botsPickBotId = ""; pageIndex = 0; }));
                buttons.Add(BotBtn("Stop music (all)", "Stop music on every bot", () => BotManager.StopMusic(null)));
            }
            else
            {
                float ih = 0.062f;
                Flat(rx0 + rw / 2f, top - ih / 2f, rw, ih, null, Theme.WithAlpha(Card, 0.45f));
                panel.Circle(rx0 + 0.018f, top - ih * 0.36f, BtnZ, 0.011f, BotColor(sel), 1);
                panel.Label(sel.Name, rx0 + 0.032f + (rw - 0.044f) / 2f, top - ih * 0.3f, BtnZ, rw - 0.044f, ih * 0.38f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                string line2 = BotManager.StatusText(sel) + (string.IsNullOrEmpty(BotManager.ModeText(sel)) ? "" : " · " + BotManager.ModeText(sel)) + (string.IsNullOrEmpty(sel.MusicName) ? "" : " · Music: " + sel.MusicName);
                panel.Label(line2, rx0 + 0.032f + (rw - 0.044f) / 2f, top - ih * 0.72f, BtnZ, rw - 0.044f, ih * 0.26f, Theme.SubText, TextAlignmentOptions.Left);
                if (sel.Status == "waiting") panel.Label("Room full. Joins as soon as a slot opens.", rx0 + rw - 0.085f, top - ih * 0.5f, BtnZ, 0.165f, ih * 0.5f, Theme.On, TextAlignmentOptions.Right, bold: true);
                gridTop = top - ih - Gap;

                var bot = sel;
                buttons.Add(BotBtn("Rename", "Now: " + bot.Name, () => AskText("Bot name", 12, n => BotManager.Rename(bot, n))));
                if (bot.Status == "guard") buttons.Add(BotBtn("Steam Guard code", "Code from email or Steam app", () => AskText("Steam Guard code", 10, c => BotManager.SendGuard(bot, c))));
                buttons.Add(BotBtn("Join Your Room", Game.InRoom ? "Room " + Game.RoomName : "Join a room first", () => BotManager.JoinYourRoom(bot)));
                buttons.Add(BotBtn("Leave room", "This bot leaves your room", () => BotManager.Leave(bot)));
                buttons.Add(BotBtn("Follow", "Pick a player to follow", () => { botsPick = "follow"; botsPickBotId = bot.Id; pageIndex = 0; }));
                buttons.Add(BotBtn("Circle", "Pick a player to circle", () => { botsPick = "circle"; botsPickBotId = bot.Id; pageIndex = 0; }));
                buttons.Add(BotBtn("Stack on head", "Pick a player to sit on", () => { botsPick = "stack"; botsPickBotId = bot.Id; pageIndex = 0; }));
                buttons.Add(BotBtn("Point where I point", "Laser point: the bot walks to that spot", () => BotManager.MoveTo(bot, PointedWorldPoint())));
                buttons.Add(BotBtn("Point where I look", "Walk to the spot you are looking at", () => BotManager.MoveTo(bot, BotManager.LookPoint())));
                buttons.Add(BotBtn("Point at my position", "Walk to where you stand", () => BotManager.MoveTo(bot, BotManager.MyPoint())));
                buttons.Add(BotBtn("Stop moving", "Stop following and stay still", () => { BotManager.ClearTarget(bot); BotManager.MoveTo(bot, BotManager.MyPoint()); }));
                buttons.Add(BotBtn("Copy my mic: " + (bot.CopyMic ? "On" : "Off"), "The bot talks with your mic in real time", () => BotManager.SetMic(bot, !bot.CopyMic), () => bot.CopyMic));
                buttons.Add(BotBtn("Play music", "Pick a song from the Flow sound library", () => { botsPick = "music"; botsPickBotId = bot.Id; pageIndex = 0; }));
                buttons.Add(BotBtn("Stop music", "Stop the music on this bot", () => BotManager.StopMusic(bot)));
                buttons.Add(BotBtn("Text to speech", "Type words. The bot says them.", () => AskText("Say on " + bot.Name, 140, t => BotManager.Say(bot, t))));
                buttons.Add(BotBtn("Stop text to speech", "Stop this bot talking", () => BotManager.StopTts(bot)));
                buttons.Add(BotBtn("Remove account", "Unlink this account from this PC", () => { BotManager.RemoveAccount(bot); botsView = ""; }));
            }

            DrawBotButtons(gridTop, rx0, rw, buttons);
        }

        private void DrawBotButtons(float top, float x0, float width, List<MenuButton> buttons)
        {
            const int cols = 2, rows = 3;
            float w = (width - (cols - 1) * Gap) / cols;
            float h = 0.07f;
            int perPage = cols * rows;
            pages = Mathf.Max(1, Mathf.CeilToInt(buttons.Count / (float)perPage));
            pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);
            float navH = pages > 1 ? 0.04f : 0f;
            float avail = top - (Bottom + (navH > 0 ? navH + Gap : 0f));
            h = Mathf.Min(h, (avail - (rows - 1) * Gap) / rows);
            for (int i = 0; i < perPage; i++)
            {
                int idx = pageIndex * perPage + i;
                if (idx >= buttons.Count) break;
                var b = buttons[idx];
                int c = i % cols, r = i / cols;
                float x = x0 + w / 2f + c * (w + Gap), y = top - h / 2f - r * (h + Gap);
                float margin = 0.018f;
                string desc = b.Description;
                float tw = w - margin * 2f;
                float ty = y;
                Color btnBg = b.Disabled ? Theme.WithAlpha(Card, 0.28f) : Theme.ButtonFor(b, Card);
                var hit = Flat(x, y, w, h, b.Disabled ? (Action)null : () => Use(b), btnBg);
                hit.Tag = "main"; hit.Button = b.Disabled ? null : b;
                Color titleCol = b.Disabled ? Theme.WithAlpha(Theme.SubText, 0.8f) : Theme.Text;
                bool hasBadge = !string.IsNullOrEmpty(b.Badge);
                float titleW = hasBadge ? tw - 0.075f : tw;
                if (hasBadge) panel.Label(b.Badge, x + w / 2f - margin - 0.036f, ty + h * 0.2f, BtnZ, 0.072f, h * 0.22f, Theme.SubText, TextAlignmentOptions.Right, bold: true);
                panel.Label(b.Label, x - w / 2f + margin + titleW / 2f, ty + h * 0.2f, BtnZ, titleW, h * 0.26f, titleCol, TextAlignmentOptions.Left, bold: true);
                if (!b.IsFolder && !b.Disabled) panel.Icon(IconKind.ChevronRight, x + w / 2f - margin - 0.006f, ty + h * 0.2f, BtnZ, 0.014f, Theme.SubText);
                panel.Label(desc, x - w / 2f + margin + tw / 2f, ty - h * 0.17f, BtnZ, tw, h * 0.4f, Theme.WithAlpha(Theme.SubText, b.Disabled ? 0.7f : 1f), TextAlignmentOptions.TopLeft, wrap: true).fontSizeMax = h * 0.19f * 12f;
            }
            if (pages > 1)
            {
                float ny = Bottom + navH / 2f;
                panel.Button(MainRight - 0.16f, ny, navH, navH, null, () => ChangePage(-1), Card, depth: 0.004f, radius: Corner).Tag = "main";
                panel.Icon(IconKind.ChevronLeft, MainRight - 0.16f, ny, BtnZ, navH * 0.5f);
                panel.Label($"{pageIndex + 1} / {pages}", MainRight - 0.095f, ny, FaceZ, 0.07f, navH * 0.42f, Theme.SubText, bold: true);
                panel.Button(MainRight - navH / 2f, ny, navH, navH, null, () => ChangePage(1), Card, depth: 0.004f, radius: Corner).Tag = "main";
                panel.Icon(IconKind.ChevronRight, MainRight - navH / 2f, ny, BtnZ, navH * 0.5f);
            }
        }

        private static float PluginWidth(string text, float height, float max)
        {
            return max; // TMP wraps the label inside the card; the chevron stays at the right edge.
        }

        private void DrawBotPick(float top)
        {
            var b = string.IsNullOrEmpty(botsPickBotId) ? null : BotManager.Find(botsPickBotId);
            string who = b != null ? b.Name : "all bots";
            string title = botsPick == "music" ? "Play music on " + who
                : (botsPick == "follow" ? "Follow" : botsPick == "circle" ? "Circle" : "Stack on") + " — " + who;
            DrawBackRow(top, title, () => { botsPick = null; pageIndex = 0; });
            float contentTop = top - TabH - Gap * 1.4f;

            if (botsPick == "music")
            {
                var songs = BotManager.MusicChoices();
                float rowH = 0.038f, step = rowH + 0.005f;
                int perPage = Mathf.Max(1, Mathf.FloorToInt((contentTop - Bottom - 0.05f) / step));
                pages = Mathf.Max(1, Mathf.CeilToInt(songs.Count / (float)perPage));
                pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);
                if (songs.Count == 0) panel.Label("No sounds in the Flow library yet.", MainLeft + (MainRight - MainLeft) / 2f, contentTop - 0.03f, FaceZ, MainRight - MainLeft, 0.024f, Theme.SubText);
                float y = contentTop - rowH / 2f;
                for (int i = 0; i < perPage; i++)
                {
                    int idx = pageIndex * perPage + i;
                    if (idx >= songs.Count) break;
                    var s = songs[idx];
                    float w = MainRight - MainLeft;
                    var hit = Flat(MainLeft + w / 2f, y, w, rowH, () => { BotManager.PlayMusic(b, s); botsPick = null; pageIndex = 0; }, Card);
                    hit.Tag = "main";
                    panel.Label(s.Name, MainLeft + 0.012f + (w - 0.1f) / 2f, y, BtnZ, w - 0.1f, rowH * 0.45f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                    panel.Label(string.IsNullOrEmpty(s.Path) ? "Library" : "My sounds", MainRight - 0.05f, y, BtnZ, 0.08f, rowH * 0.4f, Theme.SubText, TextAlignmentOptions.Right);
                    y -= step;
                }
                DrawPickNav();
                return;
            }

            var players = Game.GetPlayers();
            float prH = 0.042f, pstep = prH + 0.005f;
            int pper = Mathf.Max(1, Mathf.FloorToInt((contentTop - Bottom - 0.05f) / pstep));
            pages = Mathf.Max(1, Mathf.CeilToInt(players.Count / (float)pper));
            pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);
            float py = contentTop - prH / 2f;
            float pw = MainRight - MainLeft;
            for (int i = 0; i < pper; i++)
            {
                int idx = pageIndex * pper + i;
                if (idx >= players.Count) break;
                var p = players[idx];
                var hit = Flat(MainLeft + pw / 2f, py, pw, prH, () =>
                {
                    if (b != null) BotManager.SetTarget(b, botsPick, p.Actor);
                    else BotManager.SetTargetAll(botsPick, p.Actor);
                    botsPick = null; pageIndex = 0;
                }, Card);
                hit.Tag = "main";
                panel.Shape(MainLeft + 0.008f + prH * 0.36f, py, BtnZ, prH * 0.72f, prH * 0.72f, 0.003f, p.Color);
                panel.Label(p.Name + (p.IsLocal ? " (you)" : ""), MainLeft + 0.018f + prH + (pw - prH - 0.1f) / 2f, py, BtnZ, pw - prH - 0.1f, prH * 0.42f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                panel.Label(p.Platform, MainRight - 0.05f, py, BtnZ, 0.08f, prH * 0.38f, Theme.SubText, TextAlignmentOptions.Right);
                py -= pstep;
            }
            if (players.Count == 0) panel.Label("No players found.", MainLeft + pw / 2f, contentTop - 0.03f, FaceZ, pw, 0.024f, Theme.SubText);
            DrawPickNav();
        }

        private void DrawPickNav()
        {
            if (pages <= 1) return;
            float navH = 0.036f, ny = Bottom + navH / 2f;
            panel.Button(MainRight - 0.16f, ny, navH, navH, null, () => ChangePage(-1), Card, depth: 0.004f, radius: Corner).Tag = "main";
            panel.Icon(IconKind.ChevronLeft, MainRight - 0.16f, ny, BtnZ, navH * 0.5f);
            panel.Label($"{pageIndex + 1} / {pages}", MainRight - 0.095f, ny, FaceZ, 0.07f, navH * 0.42f, Theme.SubText, bold: true);
            panel.Button(MainRight - navH / 2f, ny, navH, navH, null, () => ChangePage(1), Card, depth: 0.004f, radius: Corner).Tag = "main";
            panel.Icon(IconKind.ChevronRight, MainRight - navH / 2f, ny, BtnZ, navH * 0.5f);
        }

        private void DrawPlayers(float top)
        {
            if (selectedPlayer.HasValue) { DrawPlayerDetail(top, selectedPlayer.Value); return; }

            var players = Game.GetPlayers();
            DrawGrid(top, players.Count, PlayerCols, PlayerRows, (i, x, y, w, h) =>
            {
                var p = players[i];
                Flat(x, y, w, h, () => { selectedPlayer = p; pageIndex = 0; }).Tag = "main";
                Snapshot.Add(p.Name, p.Platform, false);
                float s = h * 0.78f;
                float left = x - w / 2f + 0.012f;
                panel.Shape(left + s / 2f, y, BtnZ, s + 0.004f, s + 0.004f, 0.003f, p.Color);
                panel.Picture(PlayerViews.Face(p), left + s / 2f, y, BtnZ, s, s, 2);
                float tx = left + s + 0.016f;

                float pw = 0.09f, ph = h * 0.42f, px = x + w / 2f - 0.016f - pw / 2f;
                panel.Shape(px, y, BtnZ, pw, ph, 0.006f, new Color(1f, 1f, 1f, 0.12f));
                panel.Label(p.Platform, px, y, BtnZ - 0.001f, pw - 0.012f, ph * 0.5f, Theme.Text, bold: true);

                float tw = px - pw / 2f - 0.012f - tx;
                panel.Label(p.Name + (p.IsLocal ? " (you)" : ""), tx + tw / 2f, y + h * 0.14f, BtnZ, tw, h * 0.32f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                panel.Label(p.IsMaster ? "Room host" : "Player", tx + tw / 2f, y - h * 0.2f, BtnZ, tw, h * 0.24f, Theme.SubText, TextAlignmentOptions.Left);
            });
        }

        private void DrawPlayerDetail(float top, PlayerInfo p)
        {
            foreach (var q in Game.GetPlayers()) if (q.Actor == p.Actor) { p = q; break; }
            DrawBackRow(top - TabH / 2f, "Players  >  " + p.Name, () => selectedPlayer = null);
            top -= TabH + Gap * 1.4f;

            float x0 = MainLeft, w = MainRight - MainLeft;
            float s = 0.15f;
            panel.Shape(x0 + s / 2f, top - s / 2f, FaceZ, s + 0.005f, s + 0.005f, 0.004f, p.Color);
            panel.Picture(PlayerViews.Face(p), x0 + s / 2f, top - s / 2f, FaceZ, s, s, 2);

            // Info rows to the right of the picture
            float ix = x0 + s + 0.02f, iw = MainRight - ix;
            var info = new (string, string)[]
            {
                ("Name", p.Name + (p.IsLocal ? " (you)" : "")),
                ("User ID", string.IsNullOrEmpty(p.UserId) ? "-" : p.UserId),
                ("Colour", p.ColourCode),
                ("Platform", p.Platform),
                ("Room host", p.IsMaster ? "Yes" : "No"),
            };
            float ry = top - 0.014f;
            foreach (var (k, v) in info)
            {
                panel.Label(k, ix + 0.06f, ry, FaceZ, 0.12f, 0.02f, Theme.SubText, TextAlignmentOptions.Left);
                panel.Label(v, ix + 0.13f + (iw - 0.13f) / 2f, ry, FaceZ, iw - 0.13f, 0.022f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                ry -= 0.031f;
            }

            // Actions
            float by = top - s - 0.035f, bw = (w - Gap * 2f) / 3f, bh = 0.044f;
            ActionButton(x0 + bw / 2f, by, bw, bh, IconKind.Copy, "Copy colour", () => Game.Copy(p.ColourCode), false);
            ActionButton(x0 + bw * 1.5f + Gap, by, bw, bh, IconKind.Copy, "Copy user ID", () => Game.Copy(p.UserId), false);
            if (!p.IsLocal)
            {
                var pp = p;
                bool spec = PlayerViews.IsSpectating(p);
                ActionButton(x0 + bw * 2.5f + Gap * 2f, by, bw, bh, IconKind.Eye, spec ? "Stop spectating" : "Spectate", () => PlayerViews.ToggleSpectate(pp), spec);
            }

            float bottomY = by - bh / 2f;
            if (!p.IsLocal)
            {
                var pp = p;
                bool tracking = PlayerTracker.IsTracking(p.UserId);
                float ty = by - bh - Gap * 0.8f;
                ActionButton(x0 + w / 2f, ty, w, bh, IconKind.Players, tracking ? "Stop tracking" : "Track player",
                    () => { if (PlayerTracker.IsTracking(pp.UserId)) PlayerTracker.Untrack(pp.UserId); else PlayerTracker.Track(pp.UserId, pp.Name); }, tracking);
                bottomY = ty - bh / 2f;
            }

            var tex = PlayerViews.SpectateTexture;
            if (tex != null && PlayerViews.IsSpectating(p))
            {
                float vh = bottomY - Gap - Bottom, vw = Mathf.Min(w, vh * 16f / 9f);
                panel.Picture(tex, x0 + vw / 2f, Bottom + vh / 2f, FaceZ, vw, vh, 2);
            }
        }

        private void ActionButton(float x, float y, float w, float h, IconKind icon, string text, Action press, bool on)
        {
            panel.Button(x, y, w, h, null, press, on ? Theme.ButtonOn : Card, depth: 0.004f, radius: Corner).Tag = "main";
            panel.Icon(icon, x - w / 2f + 0.022f, y, BtnZ, h * 0.45f);
            panel.Label(text, x + 0.014f, y, BtnZ, w - 0.06f, h * 0.42f, Theme.Text, TextAlignmentOptions.Left, bold: true);
        }

        /// <summary>Soundboard: square pads with an icon and the name underneath.</summary>
        private void DrawPads(float top, List<MenuButton> buttons)
        {
            DrawGrid(top, buttons.Count, 4, 2, (i, x, y, w, h) =>
            {
                var b = buttons[i];
                bool active = b.Active;
                var hit = Flat(x, y, w, h, () => Use(b), active ? Theme.ButtonOn : Card);
                hit.Tag = "main";
                hit.Button = b;
                Snapshot.Add(b.Label, active ? "Playing" : b.Description, active);
                var icon = b.IsFolder ? IconKind.Folder : b.Name.StartsWith("Stop") ? IconKind.Stop : b.Name.StartsWith("Reload") ? IconKind.Refresh
                    : b.Name.StartsWith("Open") ? IconKind.Folder : active ? IconKind.Stop : IconKind.Sound;
                // Icon in a circle up top, name and info underneath, with room to breathe.
                float cs = Mathf.Min(h * 0.38f, 0.07f);
                float iy = y + h * 0.17f;
                panel.Shape(x, iy, BtnZ, cs, cs, cs / 2f, new Color(1f, 1f, 1f, active ? 0.25f : 0.08f));
                panel.Icon(icon, x, iy, BtnZ, cs * 0.46f, layer: 2);
                panel.Label(b.Label, x, y - h * 0.15f, BtnZ, w - 0.03f, Mathf.Min(h * 0.15f, 0.026f), Theme.Text, bold: true);
                panel.Label(active ? "Playing" : b.Description, x, y - h * 0.31f, BtnZ, w - 0.03f, Mathf.Min(h * 0.11f, 0.019f), Theme.SubText);
                if (b.Favourite) panel.FavMark(x + w / 2f - 0.014f, y + h / 2f - 0.014f, BtnZ, 0.01f);
            }, maxH: 0.2f, gap: Gap * 1.6f);
        }

        private void SetGunSlider(float localX)
        {
            if (gunBarX1 <= gunBarX0) return;
            float t = Mathf.Clamp01(Mathf.InverseLerp(gunBarX0, gunBarX1, localX));
            if (gunSliderKind == 2)
            {
                float vm = Mathf.Round(Mathf.Lerp(0.01f, 0.15f, t) * 200f) / 200f;
                if (Mathf.Abs(vm - GunSettings.MarkerSize) > 0.0001f)
                {
                    GunSettings.MarkerSize = vm;
                    dirty = true;
                }
                return;
            }
            float v = Mathf.Round(Mathf.Lerp(0.2f, 2f, t) * 10f) / 10f;
            if (Mathf.Abs(v - GunSettings.Thickness) > 0.001f)
            {
                GunSettings.Thickness = v;
                dirty = true;
            }
        }

        /// <summary>Gun look at the very top of Settings: thickness slider, then gun type buttons.</summary>
        private float DrawGunSection(float top)
        {
            float x0 = MainLeft, w = MainRight - MainLeft;
            panel.Label("GUN", x0 + w / 2f, top - 0.012f, FaceZ, w, 0.024f, Theme.SubText, TextAlignmentOptions.Left, bold: true);
            float y = top - 0.028f - 0.024f;   // centre of the slider card
            float rh = 0.05f;
            var hit = Flat(x0 + w / 2f, y, w, rh, () => { gunSliderDrag = true; gunSliderKind = 1; }, Theme.WithAlpha(Card, 0.6f));
            hit.Tag = "main";
            panel.Label("Gun line thickness", x0 + 0.014f + 0.09f, y + rh * 0.14f, BtnZ, 0.18f, rh * 0.3f, Theme.Text, TextAlignmentOptions.Left, bold: true);
            panel.Label("Drag the slider", x0 + 0.014f + 0.09f, y - rh * 0.18f, BtnZ, 0.18f, rh * 0.24f, Theme.SubText, TextAlignmentOptions.Left);
            float bx0 = x0 + 0.2f, bx1 = MainRight - 0.07f, bw = bx1 - bx0;
            gunBarX0 = bx0; gunBarX1 = bx1;
            float t = Mathf.InverseLerp(0.2f, 2f, GunSettings.Thickness);
            panel.Shape(bx0 + bw / 2f, y, BtnZ, bw, 0.008f, 0.004f, new Color(1f, 1f, 1f, 0.16f));
            panel.Shape(bx0 + Mathf.Max(0.008f, bw * t) / 2f, y, BtnZ + 0.0002f, Mathf.Max(0.008f, bw * t), 0.008f, 0.004f, new Color(0.55f, 0.75f, 1f, 0.95f));
            panel.Circle(bx0 + bw * t, y, BtnZ + 0.0005f, 0.016f, Color.white, 2);
            panel.Label(GunSettings.Thickness.ToString("0.0"), MainRight - 0.03f, y, BtnZ, 0.05f, rh * 0.36f, Theme.Text, TextAlignmentOptions.Right, bold: true);

            // Ball size slider
            float y2 = y - rh - Gap;
            var hit2 = Flat(x0 + w / 2f, y2, w, rh, () => { gunSliderDrag = true; gunSliderKind = 2; }, Theme.WithAlpha(Card, 0.6f));
            hit2.Tag = "main";
            panel.Label("Gun ball size", x0 + 0.014f + 0.09f, y2 + rh * 0.14f, BtnZ, 0.18f, rh * 0.3f, Theme.Text, TextAlignmentOptions.Left, bold: true);
            panel.Label("Ball at the mouse", x0 + 0.014f + 0.09f, y2 - rh * 0.18f, BtnZ, 0.18f, rh * 0.24f, Theme.SubText, TextAlignmentOptions.Left);
            float tm = Mathf.InverseLerp(0.01f, 0.15f, GunSettings.MarkerSize);
            panel.Shape(bx0 + bw / 2f, y2, BtnZ, bw, 0.008f, 0.004f, new Color(1f, 1f, 1f, 0.16f));
            panel.Shape(bx0 + Mathf.Max(0.008f, bw * tm) / 2f, y2, BtnZ + 0.0002f, Mathf.Max(0.008f, bw * tm), 0.008f, 0.004f, new Color(0.55f, 0.75f, 1f, 0.95f));
            panel.Circle(bx0 + bw * tm, y2, BtnZ + 0.0005f, 0.016f, Color.white, 2);
            panel.Label((GunSettings.MarkerSize * 100f).ToString("0") + "cm", MainRight - 0.034f, y2, BtnZ, 0.06f, rh * 0.36f, Theme.Text, TextAlignmentOptions.Right, bold: true);

            float gy = y2 - rh / 2f - Gap - 0.017f;
            const int cols = 5;
            float gap = 0.006f;
            float bwid = (w - gap * (cols - 1)) / cols, bh = 0.034f;
            for (int i = 0; i < GunSettings.TypeNames.Length; i++)
            {
                int ii = i;
                bool on = (int)GunSettings.Current == i;
                float bx = x0 + bwid / 2f + (i % cols) * (bwid + gap);
                float by = gy - (i / cols) * (bh + gap);
                var b = panel.Button(bx, by, bwid, bh, GunSettings.TypeNames[i], () => { GunSettings.Current = (ConsoleCore.Libs.GunType)ii; }, on ? Theme.ButtonOn : Card, depth: 0.004f, textScale: 0.34f, radius: Corner);
                b.Tag = "main";
            }
            int rows = Mathf.CeilToInt(GunSettings.TypeNames.Length / (float)cols);
            return 0.028f + 0.048f + rh * 2f + Gap * 2f + 0.006f + rows * (bh + gap) + 0.004f;
        }

        /// <summary>Settings: one list with section headings and a control on each row (pages if long).</summary>
        private void DrawSettingsList(float top)
        {
            float gunH = DrawGunSection(top);
            float listTop = top - gunH;

            // Flatten into heading + rows, then page it. The Gun section is drawn above.
            var items = new List<(string head, MenuButton b)>();
            foreach (var sub in category.Subs)
            {
                if (sub.Name == "Gun") continue;
                items.Add((sub.Name, null));
                foreach (var b in sub.Buttons) items.Add((null, b));
            }
            const float rowH = 0.064f, headH = 0.036f;
            float avail = listTop - Bottom - 0.05f;
            var pagesList = new List<List<(string, MenuButton)>> { new List<(string, MenuButton)>() };
            float used = 0f;
            foreach (var it in items)
            {
                float hgt = it.head != null ? headH : rowH + 0.004f;
                if (used + hgt > avail || (it.head != null && used + hgt + rowH > avail))
                {
                    pagesList.Add(new List<(string, MenuButton)>());
                    used = 0f;
                }
                pagesList[pagesList.Count - 1].Add(it);
                used += hgt;
            }
            pages = pagesList.Count;
            pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);

            float x0 = MainLeft, w = MainRight - MainLeft, y = listTop;
            foreach (var (head, b) in pagesList[pageIndex])
            {
                if (head != null)
                {
                    panel.Label(head.ToUpperInvariant(), x0 + w / 2f, y - headH * 0.6f, FaceZ, w, headH * 0.6f, Theme.SubText, TextAlignmentOptions.Left, bold: true);
                    y -= headH;
                    continue;
                }
                float cy = y - rowH / 2f;
                var row = Flat(x0 + w / 2f, cy, w, rowH, b.IsSettingRow ? (b.Row.Kind == SettingKind.Number ? (Action)null : b.Row.Cycle) : b.Press,
                    b.IsSettingRow && b.Row.IsOn ? Theme.ButtonOn : Card);
                row.Tag = "main";
                row.Button = b;
                Snapshot.Add(b.Name, b.IsSettingRow ? b.Row.Display : b.Description, b.IsSettingRow && b.Row.IsOn);
                panel.Label(b.Name, x0 + 0.022f + 0.2f, cy + rowH * 0.15f, BtnZ, 0.4f, rowH * 0.42f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                panel.Label(b.Description, x0 + 0.022f + 0.22f, cy - rowH * 0.21f, BtnZ, 0.44f, rowH * 0.32f, Theme.SubText, TextAlignmentOptions.Left);
                float r = MainRight - 0.014f;
                if (!b.IsSettingRow) panel.Icon(IconKind.ChevronRight, r - 0.012f, cy, BtnZ, 0.022f, Theme.SubText);
                else if (b.Row.Kind == SettingKind.Number)
                {
                    var st = b.Row;
                    float bs = rowH * 0.62f;
                    panel.Button(r - bs / 2f, cy, bs, bs, "+", () => st.Nudge(1), Theme.Lighter(Card, 1.4f), depth: 0.003f, textScale: 0.6f, radius: Corner * 0.7f).Repeat = true;
                    panel.Label(st.Display, r - bs - 0.04f, cy, BtnZ, 0.07f, rowH * 0.42f, Theme.Text, bold: true);
                    panel.Button(r - bs * 1.5f - 0.08f, cy, bs, bs, "-", () => st.Nudge(-1), Theme.Lighter(Card, 1.4f), depth: 0.003f, textScale: 0.6f, radius: Corner * 0.7f).Repeat = true;
                }
                else panel.Label(b.Row.Display, r - 0.08f, cy, BtnZ, 0.16f, rowH * 0.42f, Theme.Text, TextAlignmentOptions.Right, bold: true);
                y -= rowH + 0.004f;
            }

            if (pages > 1)
            {
                float navH = 0.04f, ny = Bottom + navH / 2f, right = MainRight;
                panel.Button(right - 0.16f, ny, navH, navH, null, () => ChangePage(-1), Card, depth: 0.004f, radius: Corner).Tag = "main";
                panel.Icon(IconKind.ChevronLeft, right - 0.16f, ny, BtnZ, navH * 0.5f);
                panel.Label($"{pageIndex + 1} / {pages}", right - 0.095f, ny, FaceZ, 0.07f, navH * 0.42f, Theme.SubText, bold: true);
                panel.Button(right - navH / 2f, ny, navH, navH, null, () => ChangePage(1), Card, depth: 0.004f, radius: Corner).Tag = "main";
                panel.Icon(IconKind.ChevronRight, right - navH / 2f, ny, BtnZ, navH * 0.5f);
            }
        }

        private void DrawDashboard(float top)
        {
            float x0 = MainLeft, x1 = MainRight;
            string lobby = !Game.InRoom ? "Offline" : Game.InPrivateRoom ? "Private" : "Public";
            string fps = Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f)).ToString();
            var stats = new[] { ("Room", Game.InRoom ? Game.RoomName : "-"), ("Lobby", lobby), ("Players", Game.PlayerCount.ToString()), ("FPS", fps) };

            float tileH = 0.1f, tileW = (x1 - x0 - Gap * 3f) / 4f;
            for (int i = 0; i < stats.Length; i++)
            {
                float cx = x0 + tileW / 2f + i * (tileW + Gap), cy = top - tileH / 2f;
                Flat(cx, cy, tileW, tileH, null);
                panel.Label(stats[i].Item1, cx, cy + tileH * 0.22f, BtnZ, tileW - 0.036f, tileH * 0.22f, Theme.SubText, TextAlignmentOptions.Left);
                var val = panel.Label(stats[i].Item2, cx, cy - tileH * 0.12f, BtnZ, tileW - 0.036f, tileH * 0.34f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                if (i == 3) fpsLabel = val;
            }

            float y = top - tileH - Gap * 2.4f;

            // Dashboard shows Favourite mods only when there are any. No "Mods on" or Quick actions.
            var favs = MenuRegistry.AllButtons.Where(b => b.Favourite && !b.IsFolder).ToList();
            if (favs.Count == 0) return;
            float fullW = x1 - x0;
            panel.Label("Favourite mods", x0 + fullW / 2f, y - 0.012f, FaceZ, fullW, 0.024f, Theme.Text, TextAlignmentOptions.Left, bold: true);
            float ly = y - 0.055f, rowH = 0.046f, fgap = Gap * 0.8f;
            float colW = (fullW - fgap) / 2f;
            for (int i = 0; i < favs.Count && i < 8; i++)
            {
                var b = favs[i];
                float cx = x0 + colW / 2f + (i % 2) * (colW + fgap);
                float cy = ly - (i / 2) * (rowH + fgap);
                Flat(cx, cy, colW, rowH, b.Press, Theme.ButtonFor(b, Card)).Button = b;
                Snapshot.Add(b.Label, "Favourite", b.Active);
                panel.Label(b.Label, cx - colW / 2f + 0.016f + (colW - 0.06f) / 2f, cy, BtnZ, colW - 0.06f, rowH * 0.38f, Theme.Text, TextAlignmentOptions.Left, bold: true);
                panel.Label(b.Active ? "On" : "", cx + colW / 2f - 0.03f, cy, BtnZ, 0.04f, rowH * 0.32f, Theme.Text, TextAlignmentOptions.Right, bold: true);
            }
        }

        /// <summary>Lays out `count` items in a cols×rows grid with page controls if they don't fit.</summary>
        private void DrawGrid(float top, int count, int cols, int rows, Action<int, float, float, float, float> drawItem, float maxH = 0.12f, float gap = Gap)
        {
            var Gap = gap;
            int perPage = cols * rows;
            pages = Mathf.Max(1, Mathf.CeilToInt(count / (float)perPage));
            pageIndex = Mathf.Clamp(pageIndex, 0, pages - 1);

            float navH = pages > 1 ? 0.04f : 0f;
            float left = MainLeft, right = MainRight, bottom = Bottom + (navH > 0 ? navH + Gap : 0f);
            float w = (right - left - (cols - 1) * Gap) / cols;
            float h = Mathf.Min(maxH, (top - bottom - (rows - 1) * Gap) / rows);

            if (count == 0)
                panel.Label("Nothing here yet", (left + right) / 2f, (top + bottom) / 2f, FaceZ, right - left, 0.026f, Theme.SubText);

            for (int i = 0; i < perPage; i++)
            {
                int idx = pageIndex * perPage + i;
                if (idx >= count) break;
                int c = i % cols, r = i / cols;
                drawItem(idx, left + w / 2f + c * (w + Gap), top - h / 2f - r * (h + Gap), w, h);
            }

            if (pages > 1)
            {
                float ny = Bottom + navH / 2f;
                panel.Button(right - 0.16f, ny, navH, navH, null, () => ChangePage(-1), Card, depth: 0.004f, radius: Corner).Tag = "main";
                panel.Icon(IconKind.ChevronLeft, right - 0.16f, ny, BtnZ, navH * 0.5f);
                panel.Label($"{pageIndex + 1} / {pages}", right - 0.095f, ny, FaceZ, 0.07f, navH * 0.42f, Theme.SubText, bold: true);
                panel.Button(right - navH / 2f, ny, navH, navH, null, () => ChangePage(1), Card, depth: 0.004f, radius: Corner).Tag = "main";
                panel.Icon(IconKind.ChevronRight, right - navH / 2f, ny, BtnZ, navH * 0.5f);
            }
        }

        public void Destroy()
        {
            if (panel.Root != null) UnityEngine.Object.Destroy(panel.Root.gameObject);
            if (laser != null) UnityEngine.Object.Destroy(laser.gameObject);
            if (dot != null) UnityEngine.Object.Destroy(dot.gameObject);
            if (kbPanel.Root != null) UnityEngine.Object.Destroy(kbPanel.Root.gameObject);
        }
    }
}
