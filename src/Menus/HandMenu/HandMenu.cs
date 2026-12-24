using System;
using System.Collections.Generic;
using BepInEx;
using GTagMenu.Core;
using TMPro;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// The menu you hold in your hand. Hold Y (left secondary) to show it and press buttons with your
    /// other hand's fingertip. On PC, W shows it in front of the screen and you click with the mouse.
    ///   Hold grip  + press a button  -> that button's settings page
    ///   Hold trigger + press a button -> add / remove it from Favourites
    ///   (PC: right click = settings, middle click = favourite)
    ///
    ///  +-----------------------------+
    ///  | [ Disconnect ] [P] [S] [H]  |  top bar
    ///  |  Mods > Movement     . .    |  title + page dots
    ///  |  [ button                ]  |
    ///  |  [ button  (lighter = on)]  |  x ButtonsPerPage
    ///  | [<]   [    Back    ]   [>]  |  bottom bar
    ///  +-----------------------------+
    /// </summary>
    public class HandMenu
    {
        // ---- size of the menu, in metres ----
        private const float W = 0.20f, H = 0.28f, T = 0.016f, R = 0.014f;
        private const float BarH = 0.036f, Edge = 0.010f, Gap = 0.0045f, Sq = 0.028f;

        // ---- where it sits on your hand. Tweak these if it feels off. ----
        private static readonly Vector3 HandPositionOffset = new Vector3(0.04f, 0f, 0.03f);
        private static readonly Vector3 FingertipOffset = new Vector3(0f, -0.1f, 0f);
        /// <summary>How far in front of the screen camera it floats in PC test mode.</summary>
        private const float ScreenDistance = 0.36f;

        /// <summary>Corner size for buttons: square with slightly rounded corners.</summary>
        private const float Corner = 0.0045f;

        private enum Page { Home, Category, Sub, Folder, Players, Player, Search, ButtonSettings }

        private readonly Panel panel = new Panel("GTagMenu Hand", T);

        /// <summary>Screenshot helper: light up this button as if you were pointing at it.</summary>
        public Hit PreviewHit;

        /// <summary>Screenshot helper: the menu's buttons, in the order they were made.</summary>
        public System.Collections.Generic.List<Hit> Hits => panel.Hits;
        private readonly HandKeyboard keyboard;
        private readonly HoverRing hover;
        private Transform fingertip;
        private Transform fingertipHand;
        private GameObject backCover, backCoverSide;
        private string liveKey;

        private Page page = Page.Home;
        private Category category;
        private SubCategory sub;
        private int pageIndex;
        private PlayerInfo selectedPlayer;
        private string query = "";
        private readonly List<MenuButton> folders = new List<MenuButton>();
        private MenuButton settingsFor;
        private Page settingsReturn;
        private int settingsReturnIndex;

        private bool dirty = true;
        private bool shown;
        /// <summary>The theme being drawn right now.</summary>
        private HandTheme S = HandTheme.Find("flow");
        public bool PcMode => pcMode;
        public Transform Root => panel.Root;
        /// <summary>What's on the page right now, for other players to see (MenuNet).</summary>
        public readonly MenuSnapshot Snapshot = new MenuSnapshot();
        private bool pcMode;
        private float openedAt;
        private Hit touching;
        private float cooldownUntil;
        /// <summary>Where the touched / clicked button was. The menu redraws after a press (new Hit objects),
        /// so "still on the same button" is judged by place.</summary>
        private Vector3? heldAt;
        private float repeatAt;
        private const float HoldDelay = 0.7f, HoldEvery = 0.1f;   // same as the original menus

        private bool SamePlace(Hit h) => h != null && h.Box != null && heldAt.HasValue && (h.Box.localPosition - heldAt.Value).sqrMagnitude < 1e-8f;
        private float nextPlayerRefresh;

        public HandMenu()
        {
            // The keyboard hangs just below the menu.
            keyboard = new HandKeyboard(panel, y: -H / 2f - HandKeyboard.Height / 2f - 0.008f, onKey: OnKey);
            hover = new HoverRing(panel);
            MenuSettings.Changed += () => dirty = true;
            panel.SetVisible(false);
        }

        public bool Shown => shown;
        /// <summary>True while the search keyboard is up in PC mode, so W/Q type letters instead.</summary>
        public bool CapturingKeys => shown && pcMode && keyboard.Open;

        /// <param name="wantShown">Show it this frame?</param>
        /// <param name="onScreen">PC test mode: float in front of the screen and use the mouse.</param>
        public void Tick(bool wantShown, bool onScreen)
        {
            if (shown != wantShown || (wantShown && pcMode != onScreen))
            {
                shown = wantShown;
                pcMode = onScreen;
                panel.SetVisible(shown);
                if (fingertip != null) fingertip.gameObject.SetActive(shown && !pcMode);
                touching = null;
                if (shown) { dirty = true; openedAt = Time.time; }
            }
            if (!shown) return;

            Place();
            bool social = category != null && category.Late;
            FlowAccount.Watching = social;
            if (TextEntry.Active && !keyboard.Open) { keyboard.Open = true; dirty = true; }
            bool live = page == Page.Players || page == Page.Player || category == MenuRegistry.Sound || category == MenuRegistry.Favourites || social;
            if (live && Time.time > nextPlayerRefresh)
            {
                nextPlayerRefresh = Time.time + (page == Page.Players ? 1f : 0.5f);
                if (LiveKey(social) != liveKey) dirty = true;
            }
            if (promptStamp != Updater.Stamp) { promptStamp = Updater.Stamp; dirty = true; }
            if (dirty) { dirty = false; Rebuild(); liveKey = live ? LiveKey(social) : null; }

            // Seen from the back (you turned the menu around): show a plain dark cover instead of the mirrored front.
            bool fromBehind = Vector3.Dot(Game.Head.position - panel.Root.position, panel.Root.forward) > 0f;
            if (backCover != null && backCover.activeSelf != fromBehind) backCover.SetActive(fromBehind);
            bool sideBehind = fromBehind && backCoverSide != null && S.Sidebar;
            if (backCoverSide != null && backCoverSide.activeSelf != sideBehind) backCoverSide.SetActive(sideBehind);

            if (pcMode) HandleMouse();
            else { EnsureFingertip(); HandleFingertip(); }
        }

        /// <summary>Changes only when what a live page shows has really changed, so the panel is not rebuilt for nothing.</summary>
        private string LiveKey(bool social)
        {
            if (page == Page.Players)
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(Game.PlayerCount);
                if (Game.InRoom)
                    foreach (var p in NetworkSystem.Instance.AllNetPlayers)
                        if (p != null) sb.Append('|').Append(p.ActorNumber).Append(p.NickName);
                return sb.ToString();
            }
            if (page == Page.Player)
                return selectedPlayer.Actor + "|" + (selectedPlayer.IsLocal ? "1" : "0") + "|" + (PlayerTracker.IsTracking(selectedPlayer.UserId) ? "1" : "0");
            if (category == MenuRegistry.Sound) return Soundboard.Status ?? "";
            if (category == MenuRegistry.Favourites)
            {
                var list = MenuRegistry.FavouriteButtons;
                var sb = new System.Text.StringBuilder();
                if (list != null) foreach (var b in list) sb.Append(b.Label).Append(b.Active ? '1' : '0').Append('|');
                return sb.ToString();
            }
            if (social)
                return (category != null ? category.Name : "") + "|" + FlowAccount.Rank + "|" + FlowAccount.Friends.Count + "|" + FlowAccount.Requests.Count
                    + "|" + FlowAccount.Invites.Count + "|" + FlowAccount.Status + "|" + (FlowAccount.Online ? "1" : "0") + (FlowAccount.Ghost ? "1" : "0") + (FlowAccount.HideAll ? "1" : "0") + "|" + PlayerTracker.Version;
            return "";
        }

        public string Debug()
        {
            var cam = Game.ScreenCamera;
            return $"hand shown={shown} pc={pcMode} active={panel.Root.gameObject.activeInHierarchy} pos={panel.Root.position} scale={panel.Root.localScale} cam={(cam ? cam.name + " " + cam.transform.position + " fwd " + cam.transform.forward + " near " + cam.nearClipPlane : "none")} layer={panel.Root.gameObject.layer} children={panel.Root.childCount}";
        }

        public void Hide() => Tick(false, pcMode);

        // ---------------- placement + input ----------------

        private void Place()
        {
            float s = Mathf.LerpUnclamped(0.6f, 1f, UIKit.EaseOutBack((Time.time - openedAt) / 0.22f));
            panel.Root.localScale = Vector3.one * s;

            if (pcMode)
            {
                var cam = Game.ScreenCamera;
                if (cam == null) return;
                var ct = cam.transform;
                // With the keyboard open, step back and lift so menu + keyboard both fit on screen.
                // The game's camera may not draw things this close (near clip), so push the menu
                // further away and scale it up by the same amount: it looks the same size on screen.
                float k = Mathf.Max(1f, (cam.nearClipPlane + 0.08f) / ScreenDistance);
                panel.Root.localScale = Vector3.one * s * k;
                bool kb = keyboard.Open;
                float dist = (kb ? ScreenDistance + 0.13f : ScreenDistance) * k;
                var up = (kb ? ct.up * (HandKeyboard.Height / 2f + 0.004f) : -ct.up * 0.02f) * k;
                var look = Quaternion.LookRotation(ct.forward, ct.up);
                // Keep the middle of what's drawn (some themes sit off-centre, the sidebar adds a column)
                // in the middle of the screen.
                var shift = look * new Vector3(screenCentre.x, 0f, 0f) * panel.Root.localScale.x;
                panel.Root.SetPositionAndRotation(ct.position + ct.forward * dist + up - shift, look);
                return;
            }

            var hand = Game.MenuHand;
            bool right = MenuSettings.MenuOnRightHand;
            var offset = HandPositionOffset;
            if (right) offset.x = -offset.x;

            // Panel front (-Z) faces out of your palm, its top runs along the hand's forward axis.
            var facing = Quaternion.LookRotation(right ? Vector3.right : Vector3.left, Vector3.forward);
            if (MenuSettings.FlipHandMenu) facing *= Quaternion.Euler(0f, 180f, 0f);
            panel.Root.SetPositionAndRotation(hand.position + hand.rotation * offset, hand.rotation * facing);
        }

        private void EnsureFingertip()
        {
            var hand = Game.PointerHand;
            if (fingertip == null)
            {
                fingertip = UIKit.Dot("GTagMenu Fingertip", 0.012f, Panel.QText + 1).transform;
            }
            if (fingertipHand != hand)
            {
                fingertipHand = hand;
                fingertip.SetParent(hand, false);
                fingertip.localPosition = FingertipOffset;
            }
        }

        private void HandleFingertip()
        {
            var tip = fingertip.position;
            Hit over = null, near = null;
            for (int i = panel.Hits.Count - 1; i >= 0; i--)
            {
                var h = panel.Hits[i];
                if (over == null && h.Covers(tip, 0.004f, 0.012f)) over = h;
                if (near == null && h.Covers(tip, 0.002f, 0.04f)) near = h;
            }
            hover.Show(panel, PreviewHit ?? over ?? near);

            bool same = over != null && (over == touching || SamePlace(over));
            if (over != null && !same && Time.time >= cooldownUntil)
            {
                cooldownUntil = Time.time + 0.2f;
                repeatAt = Time.time + HoldDelay;
                Game.Click(Game.PointerIsLeft);
                Press(over, Inputs.PointerGrip, Inputs.PointerTrigger);
            }
            else if (same && over.Repeat && Time.time >= repeatAt)
            {
                // Holding - or +: keep counting.
                repeatAt = Time.time + HoldEvery;
                Press(over, false, false);
            }
            touching = over;
            heldAt = over != null && over.Box != null ? over.Box.localPosition : (Vector3?)null;
        }

        private void HandleMouse()
        {
            var input = UnityInput.Current;
            var over = UIKit.RayHit(panel, Game.MouseRay, panel.Front - rayDepth, out _, out _, new Vector2(W + 0.6f, H + 0.3f));   // the theme's button faces
            hover.Show(panel, PreviewHit ?? over);
            if (over != null)
            {
                bool shift = input.GetKey(KeyCode.LeftShift) || input.GetKey(KeyCode.RightShift);
                if (input.GetMouseButtonDown(0)) { Press(over, false, shift); repeatAt = Time.time + HoldDelay; heldAt = over.Box.localPosition; }
                else if (input.GetMouseButton(0) && over.Repeat && SamePlace(over) && Time.time >= repeatAt) { repeatAt = Time.time + HoldEvery; Press(over, false, false); }
                else if (input.GetMouseButtonDown(1)) Press(over, true, false);
                else if (input.GetMouseButtonDown(2)) Press(over, false, true);
            }

            float wheel = input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f) ChangePage(wheel < 0 ? 1 : -1);

            if (keyboard.Open)
            {
                for (var k = KeyCode.A; k <= KeyCode.Z; k++)
                    if (input.GetKeyDown(k)) OnKey(k.ToString());
                if (input.GetKeyDown(KeyCode.Backspace)) OnKey(HandKeyboard.Delete);
                if (input.GetKeyDown(KeyCode.Space)) OnKey(HandKeyboard.Space);
                if (input.GetKeyDown(KeyCode.Return)) OnKey(HandKeyboard.Done);
            }
        }

        /// <param name="settings">Grip held: open the button's settings instead.</param>
        /// <param name="favourite">Trigger held: add / remove it from Favourites instead.</param>
        private void Press(Hit h, bool settings = false, bool favourite = false)
        {
            // (No white flash on press: the button's grow-and-spring-back shows the press instead.)
            var b = h.Button;
            try
            {
                if (b != null && settings && !b.IsFolder) OpenSettings(b);
                else if (b != null && favourite && b.CanFavourite) b.ToggleFavourite();
                else h.Action?.Invoke();
            }
            catch (Exception e) { Plugin.Log.LogError(e); }
            dirty = true;
        }

        private void OpenSettings(MenuButton b)
        {
            if (page != Page.ButtonSettings) { settingsReturn = page; settingsReturnIndex = pageIndex; }
            settingsFor = b;
            keyboard.Open = false;
            Go(Page.ButtonSettings);
        }

        private void OpenFolder(MenuButton f)
        {
            folders.Add(f);
            Go(Page.Folder);
        }

        // ---------------- navigation ----------------

        private void Go(Page p)
        {
            page = p;
            pageIndex = 0;
            dirty = true;
        }

        /// <summary>Jump straight to a sub-category (used by the preview).</summary>
        public void Show(Category c, SubCategory s) { category = c; sub = s; folders.Clear(); Go(Page.Sub); }

        public void ShowPlayer(PlayerInfo p) { selectedPlayer = p; Go(Page.Player); }
        public void StartSearch(string text) { OpenSearch(); query = text; dirty = true; }

        /// <summary>Open a button's settings page (used by the preview).</summary>
        public void ShowSettings(MenuButton b) => OpenSettings(b);

        public void GoHome() { category = null; sub = null; folders.Clear(); keyboard.Open = false; Go(Page.Home); }

        private void OpenCategory(Category c)
        {
            category = c;
            c.Opened?.Invoke();
            folders.Clear();
            if (c.Subs.Count == 1) { sub = c.Subs[0]; Go(Page.Sub); }
            else Go(Page.Category);
        }

        private void ChangePage(int step) { pageIndex += step; dirty = true; }
        public void NextPage() => ChangePage(1);

        private int categoryPage;
        private string placeTheme;
        private int placePerPage;

        /// <summary>When the theme changes (so a page holds a different number of buttons), stay on the page
        /// that shows the same thing: the selected (on) row if there is one, otherwise the first one you saw.</summary>
        private void KeepPlace(List<Row> rows, int perPage)
        {
            if (placeTheme != null && placeTheme != S.Id && placePerPage > 0 && perPage != placePerPage)
            {
                int anchor = rows.FindIndex(r => r.On && r.Button != null && r.Button.LiveActive != null);
                if (anchor < 0) anchor = pageIndex * placePerPage;
                pageIndex = anchor / perPage;
            }
            placeTheme = S.Id;
            placePerPage = perPage;
        }

        private void BackCategory()
        {
            if (TextEntry.Active) { TextEntry.Cancel(); keyboard.Open = false; dirty = true; return; }
            switch (page)
            {
                case Page.ButtonSettings: page = settingsReturn; pageIndex = settingsReturnIndex; dirty = true; break;
                case Page.Folder:
                    if (folders.Count > 0) folders.RemoveAt(folders.Count - 1);
                    Go(folders.Count > 0 ? Page.Folder : Page.Sub);
                    break;
                case Page.Sub:
                    if (category != null && category.Subs.Count > 1) Go(Page.Category); else GoHome();
                    break;
                case Page.Player: Go(Page.Players); break;
                default: GoHome(); break;
            }
        }

        private void OpenSearch()
        {
            keyboard.Open = true;
            Go(Page.Search);
        }

        private static string FriendsSmall()
        {
            int on = 0; foreach (var f in FlowAccount.Friends) if (f.Online) on++;
            int asks = FlowAccount.Requests.Count;
            return (FlowAccount.Friends.Count == 0 ? "Add friends" : $"{on} online") + (asks > 0 ? $" · {asks} request{(asks == 1 ? "" : "s")}" : "");
        }

        private void OnKey(string key)
        {
            if (TextEntry.Active)
            {
                TextEntry.Key(key);
                if (!TextEntry.Active) keyboard.Open = false;
                dirty = true;
                return;
            }
            switch (key)
            {
                case HandKeyboard.Delete: if (query.Length > 0) query = query.Substring(0, query.Length - 1); break;
                case HandKeyboard.Clear: query = ""; break;
                case HandKeyboard.Done: keyboard.Open = false; break;
                case HandKeyboard.Space: query += " "; break;
                default: if (query.Length < 24) query += key.ToLowerInvariant(); break;
            }
            pageIndex = 0;
            dirty = true;
        }

        // ---------------- drawing ----------------

        private enum RowKind { Nav, Toggle, Action, Player, Info, Setting }

        private struct Row
        {
            public string Text, Small;
            public Action Press;
            public RowKind Kind;
            public bool On;
            public Color? Swatch;
            public MenuButton Button;
            public ModSetting Setting;
            /// <summary>Text shown on the right of the row (settings page).</summary>
            public string Value;
            public PlayerInfo? Player;
        }

        private void Rebuild()
        {
            panel.Clear();
            S = HandTheme.Current;
            UpdateBackCover();
            var file = S.File;
            keyboard.KeyColor = keyboard.BackColor = null;
            keyboard.Layout = null;
            keyboard.CenterY = -H / 2f - HandKeyboard.Height / 2f - 0.008f;
            rayDepth = S.Depth;
            panel.BackShade = 0.6f;   // Flow's own look; theme files switch this to 1
            screenCentre = Vector2.zero;
            if (S.Sidebar) screenCentre.x = (MenuSettings.SidebarRight ? 1f : -1f) * (MenuSettings.SidebarGap / 1000f + SidebarW) / 2f;
            if (file != null) { RebuildFromFile(file); return; }
            if (S.Sidebar && page == Page.Home) OpenFirstCategory();
            S.DrawBody(panel, W, H, () => ChangePage(-1), () => ChangePage(1));
            if (S.Sidebar) DrawSidebar();

            float topY = H / 2f - Edge - BarH / 2f;
            float botY = -H / 2f + Edge + BarH / 2f;

            DrawTopBar(topY);

            var rows = RowsForPage(out string title);
            if (TextEntry.Active) title = $"{TextEntry.Prompt}: {TextEntry.Text}_";
            int perPage = MenuSettings.ButtonsPerPage;
            KeepPlace(rows, perPage);
            int pages = Mathf.Max(1, Mathf.CeilToInt(rows.Count / (float)perPage));
            pageIndex = ((pageIndex % pages) + pages) % pages;

            DrawBottomBar(botY, pages);

            // Title row: breadcrumb + page dots
            // Title sits right under the top bar's buttons, list right under the title.
            float contentTop = topY - Sq / 2f - 0.0032f;
            float titleH = 0.013f;
            float innerW = W - Edge * 2f;
            float z = panel.Front;
            panel.Label(title, -innerW / 2f + (innerW - 0.05f) / 2f, contentTop - titleH / 2f, z, innerW - 0.05f, titleH * 0.95f, S.Title, TextAlignmentOptions.Left, bold: true);
            DrawPageDots(innerW / 2f - 0.022f, contentTop - titleH / 2f, pages);

            float listTop = contentTop - titleH - 0.0028f;
            float listBottom = botY + BarH / 2f + 0.007f;
            float bh = (listTop - listBottom - (perPage - 1) * Gap) / perPage;

            if (rows.Count == 0)
                panel.Label(EmptyText(), 0, (listTop + listBottom) / 2f, z, innerW, 0.014f, S.SubText, TextAlignmentOptions.Center, wrap: true);

            Snapshot.Clear();
            Snapshot.Title = title;
            Snapshot.Theme = S.Id;
            Snapshot.Page = pages > 1 ? (pageIndex + 1) + "/" + pages : "";
            if (S.Sidebar)
            {
                Snapshot.Side = (MenuSettings.SidebarRight ? "R" : "L") + MenuSettings.SidebarGap;
                foreach (var it in sidebarShown) { if (it.on) Snapshot.CatOn = Snapshot.Cats.Count; Snapshot.Cats.Add(it.name); }
            }
            for (int i = 0; i < perPage; i++)
            {
                int idx = pageIndex * perPage + i;
                if (idx >= rows.Count) break;
                DrawRow(rows[idx], listTop - bh / 2f - i * (bh + Gap), innerW, bh);
                var rr = rows[idx];
                Snapshot.Add(rr.Text, string.IsNullOrEmpty(rr.Value) ? rr.Small : rr.Value, rr.On);
            }

            keyboard.Draw(TextEntry.Active ? TextEntry.Text : query);
            DrawSpectate();
        }

        /// <summary>A plain dark slab just behind the menu, shown only when you look at the back,
        /// so the front (text, buttons) is not seen mirrored through the panel.</summary>
        private void UpdateBackCover()
        {
            if (backCover == null)
            {
                backCover = MakeCover("GTagMenu Back Cover");
                backCoverSide = MakeCover("GTagMenu Back Cover Side");
            }
            Color top = S.FlowLook ? Opaque(S.BodyTop) : new Color(0.13f, 0.15f, 0.20f, 1f);
            Color bottom = S.FlowLook ? Opaque(S.BodyBottom) : new Color(0.06f, 0.07f, 0.10f, 1f);
            SetCover(backCover, 0f, W + 0.004f, H + 0.004f, top, bottom);
            float side = MenuSettings.SidebarRight ? 1f : -1f;
            float gap = MenuSettings.SidebarGap / 1000f;
            SetCover(backCoverSide, side * (W / 2f + gap + SidebarW / 2f), SidebarW + 0.004f, H + 0.004f, top, bottom);
            backCover.SetActive(false);
            backCoverSide.SetActive(false);
        }

        private GameObject MakeCover(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(panel.Root, false);
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = UIKit.Mat(Color.white, Panel.QText + 6);   // drawn after the labels: covers them from behind
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        private static void SetCover(GameObject go, float x, float w, float h, Color top, Color bottom)
        {
            go.transform.localPosition = new Vector3(x, 0f, T / 2f + 0.002f);
            go.GetComponent<MeshFilter>().sharedMesh = UIKit.RoundedSlab(w, h, 0.004f, R, top, bottom, 0.85f);
        }

        private static Color Opaque(Color c) { c.a = 1f; return c; }

        /// <summary>Middle of what's drawn, in the panel's own units (used to centre it on the PC screen).</summary>
        private Vector2 screenCentre;

        /// <summary>How far in front of the panel the buttons' faces are (the mouse aims at that).</summary>
        private float rayDepth = 0.007f;

        /// <summary>
        /// Themes that come from a theme file (Themes/&lt;id&gt;.json): the file says where everything goes,
        /// this just fills in Flow's buttons.
        /// </summary>
        private void RebuildFromFile(Themes.ThemeFile file)
        {
            // Themes with a side column of categories (like Juul) list the categories there and show
            // the open category's buttons in the middle. They never show the home list: like the
            // original, they start on a category of mods.
            int catSlots = Themes.ThemeRenderer.CategorySlots(file);
            if (catSlots > 0 && page == Page.Home) OpenFirstCategory();
            var rows = RowsForPage(out string title);
            if (TextEntry.Active) title = $"{TextEntry.Prompt}: {TextEntry.Text}_";
            bool home = page == Page.Home;
            // Recreated menus only have the buttons the original had. Flow's extras go at the very start of
            // the list instead: Search on the home page (if the theme has no Search button), and Home on
            // other pages (if the theme has no Home or Return button).
            if (home && !Themes.ThemeRenderer.Has(file, "search"))
                rows.Insert(0, new Row { Text = "Search", Kind = RowKind.Nav, Press = OpenSearch });
            if (!home && !Themes.ThemeRenderer.Has(file, "home") && !Themes.ThemeRenderer.Has(file, "return"))
                rows.Insert(0, new Row { Text = "Home", Kind = RowKind.Nav, Press = GoHome });
            int perPage = Themes.ThemeRenderer.Slots(file);
            KeepPlace(rows, perPage);
            int pages = Mathf.Max(1, Mathf.CeilToInt(rows.Count / (float)perPage));
            pageIndex = ((pageIndex % pages) + pages) % pages;

            var view = new Themes.ThemeView
            {
                // Recreated menus always show the menu's name and version, like the originals.
                Title = Plugin.Name,
                Version = "v" + Plugin.Version,
                Home = home,
                Disconnect = Game.Disconnect,
                Prev = () => ChangePage(-1),
                Next = () => ChangePage(1),
                Back = BackCategory,
                GoHome = GoHome,
                Search = OpenSearch,
                Players = () => { keyboard.Open = false; Go(Page.Players); },
                OnSearch = page == Page.Search,
                OnPlayers = page == Page.Players || page == Page.Player,
            };

            if (catSlots > 0)
            {
                var cats = new List<Themes.ThemeRow>();
                foreach (var c in MenuRegistry.ButtonCategories)
                {
                    var cc = c;
                    bool open = category == c && (page == Page.Category || page == Page.Sub || page == Page.Folder);
                    cats.Add(new Themes.ThemeRow { Text = c.Name, On = open, Press = () => OpenCategory(cc) });
                }
                cats.Add(new Themes.ThemeRow { Text = "Players", On = page == Page.Players || page == Page.Player, Press = () => { keyboard.Open = false; Go(Page.Players); } });
                foreach (var c in MenuRegistry.LateCategories)
                {
                    if (c == BotsMenu.Bots) continue;   // Bots lives in Deck OS and the PC menu only.
                    var cc = c;
                    bool open = category == c && (page == Page.Category || page == Page.Sub || page == Page.Folder);
                    cats.Add(new Themes.ThemeRow { Text = c.Name, On = open, Press = () => OpenCategory(cc) });
                }
                if (!Themes.ThemeRenderer.Has(file, "search"))
                    cats.Add(new Themes.ThemeRow { Text = "Search", On = page == Page.Search, Press = OpenSearch });
                int catPages = Mathf.Max(1, Mathf.CeilToInt(cats.Count / (float)catSlots));
                categoryPage = ((categoryPage % catPages) + catPages) % catPages;
                for (int i = categoryPage * catSlots; i < Mathf.Min(cats.Count, (categoryPage + 1) * catSlots); i++) view.Categories.Add(cats[i]);
                view.CategoryPages = catPages;
                view.CategoryPrev = () => { categoryPage--; dirty = true; };
                view.CategoryNext = () => { categoryPage++; dirty = true; };
            }

            Snapshot.Clear();
            Snapshot.Title = view.Title;
            Snapshot.Theme = S.Id;
            Snapshot.Page = pages > 1 ? (pageIndex + 1) + "/" + pages : "";
            foreach (var c in view.Categories) { if (c.On) Snapshot.CatOn = Snapshot.Cats.Count; Snapshot.Cats.Add(c.Text); }
            for (int i = 0; i < perPage; i++)
            {
                int idx = pageIndex * perPage + i;
                if (idx >= rows.Count) break;
                var r = rows[idx];
                var tr = new Themes.ThemeRow { Text = r.Text, On = r.On, Press = r.Press, Button = r.Button };
                if (r.Kind == RowKind.Setting && r.Setting != null)
                {
                    var st = r.Setting;
                    tr.Text = r.Text + ": " + st.Display;
                    if (st.Kind == SettingKind.Number) { tr.Minus = () => st.Nudge(-1); tr.Plus = () => st.Nudge(1); }
                }
                else if (!string.IsNullOrEmpty(r.Value)) tr.Text = r.Text + ": " + r.Value;
                if (r.Button != null && r.Button.Favourite) tr.Text = "* " + tr.Text;
                view.Rows.Add(tr);
                Snapshot.Add(tr.Text, "", r.On);
            }
            if (rows.Count == 0) view.Rows.Add(new Themes.ThemeRow { Text = EmptyText() });

            Themes.ThemeRenderer.Draw(panel, file, view);
            rayDepth = 0.0012f;
            float leftEdge = 0f, rightEdge = 0f;
            foreach (var fp in file.parts) { leftEdge = Mathf.Min(leftEdge, fp.x - fp.w / 2f); rightEdge = Mathf.Max(rightEdge, fp.x + fp.w / 2f); }
            screenCentre = new Vector2((leftEdge + rightEdge) / 2f, 0f);

            // The keyboard goes under this theme's menu, in its colours.
            float bottom = 0f;
            foreach (var p in file.parts) bottom = Mathf.Min(bottom, p.y - p.h / 2f);
            keyboard.Layout = Themes.ThemeLibrary.Get("keyboard");
            keyboard.CenterY = bottom - keyboard.CurrentHeight / 2f - 0.008f;
            if (!string.IsNullOrEmpty(file.keyColor)) keyboard.KeyColor = Themes.ThemeRenderer.Colour(file.keyColor);
            if (!string.IsNullOrEmpty(file.keyBackColor)) keyboard.BackColor = Themes.ThemeRenderer.Colour(file.keyBackColor);
            keyboard.Draw(TextEntry.Active ? TextEntry.Text : query);
            DrawSpectate();
        }

        /// <summary>Menus with a category column never show the home list: they open on Mods.</summary>
        private void OpenFirstCategory()
        {
            var start = System.Linq.Enumerable.FirstOrDefault(MenuRegistry.ButtonCategories, c => c.Name == "Mods") ?? System.Linq.Enumerable.First(MenuRegistry.ButtonCategories);
            category = start; folders.Clear();
            if (start.Subs.Count == 1) { sub = start.Subs[0]; page = Page.Sub; } else page = Page.Category;
            pageIndex = 0;
        }

        private const float SidebarW = 0.088f;
        private const int SidebarPerPage = 6;
        /// <summary>The sidebar's buttons as last drawn (sent to others in the room).</summary>
        private readonly List<(string name, bool on)> sidebarShown = new List<(string name, bool on)>();

        /// <summary>Flow Sidebar: a glass column next to the menu with every category in it, and two small
        /// arrow buttons at the bottom to page through them. Which side and how far away come from
        /// Settings > Hand Menu.</summary>
        private void DrawSidebar()
        {
            var items = new List<(string name, bool on, Action press)>();
            foreach (var c in MenuRegistry.ButtonCategories)
            {
                var cc = c;
                bool open = category == c && (page == Page.Category || page == Page.Sub || page == Page.Folder);
                items.Add((c.Name, open, () => OpenCategory(cc)));
            }
            items.Add(("Players", page == Page.Players || page == Page.Player, () => { keyboard.Open = false; Go(Page.Players); }));
            foreach (var c in MenuRegistry.LateCategories)
            {
                if (c == BotsMenu.Bots) continue;   // Bots lives in Deck OS and the PC menu only.
                var cc = c;
                bool open = category == c && (page == Page.Category || page == Page.Sub || page == Page.Folder);
                items.Add((c.Name, open, () => OpenCategory(cc)));
            }
            items.Add(("Search", page == Page.Search, OpenSearch));
            int pages = Mathf.Max(1, Mathf.CeilToInt(items.Count / (float)SidebarPerPage));
            categoryPage = ((categoryPage % pages) + pages) % pages;

            float side = MenuSettings.SidebarRight ? 1f : -1f;
            float gap = MenuSettings.SidebarGap / 1000f;
            float x = side * (W / 2f + gap + SidebarW / 2f);
            panel.Slab(x, 0f, 0f, SidebarW, H, T, R, S.BodyTop, S.BodyBottom, Panel.QBody);
            float innerW = SidebarW - Edge * 2f;

            // Page arrows along the bottom (same height as the menu's own bottom bar).
            float botY = -H / 2f + Edge + BarH / 2f;
            float aw = (innerW - Gap) / 2f;
            for (int k = 0; k < 2; k++)
            {
                float ax = x - innerW / 2f + aw / 2f + k * (aw + Gap);
                int dir = k == 0 ? -1 : 1;
                Action press = pages > 1 ? () => { categoryPage += dir; dirty = true; } : (Action)null;
                S.Btn(panel, ax, botY, aw, BarH, null, press, pages > 1 ? S.Button : Theme.WithAlpha(S.Button, S.Button.a * 0.5f));
                panel.Icon(k == 0 ? IconKind.ChevronLeft : IconKind.ChevronRight, ax, botY, S.ButtonFront(panel), BarH * 0.45f, pages > 1 ? S.Text : S.SubText);
            }

            float listTop = H / 2f - Edge, listBottom = botY + BarH / 2f + Gap;
            float bh = (listTop - listBottom - (SidebarPerPage - 1) * Gap) / SidebarPerPage;
            var labels = new List<TextMeshPro>();
            sidebarShown.Clear();
            for (int i = 0; i < SidebarPerPage; i++)
            {
                int idx = categoryPage * SidebarPerPage + i;
                if (idx >= items.Count) break;
                var it = items[idx];
                sidebarShown.Add((it.name, it.on));
                float y = listTop - bh / 2f - i * (bh + Gap);
                S.Btn(panel, x, y, innerW, bh, null, it.press, it.on ? S.ButtonOn : S.Button);
                labels.Add(panel.Label(it.name, x, y, S.ButtonFront(panel), innerW - 0.008f, Mathf.Min(bh * 0.42f, 0.0135f), S.Text, TextAlignmentOptions.Center, bold: true));
            }
            // Every word the same size: the size the longest one needs to fit.
            float size = float.MaxValue;
            foreach (var l in labels) { l.ForceMeshUpdate(); size = Mathf.Min(size, l.fontSize); }
            foreach (var l in labels) { l.enableAutoSizing = false; l.fontSize = size; }
        }

        /// <summary>Live view of whoever you're spectating, floating next to the menu.</summary>
        private void DrawSpectate()
        {
            var tex = PlayerViews.SpectateTexture;
            if (tex == null) return;
            float w = 0.26f, h = w * 9f / 16f;
            float x = W / 2f + 0.012f + w / 2f, y = H / 2f - h / 2f - 0.02f;
            if (S.Sidebar && MenuSettings.SidebarRight) x += MenuSettings.SidebarGap / 1000f + SidebarW;
            panel.Slab(x, y, 0f, w + 0.01f, h + 0.03f, T * 0.6f, 0.008f, Theme.GlassTop, Theme.GlassBottom, Panel.QBody);
            panel.Picture(tex, x, y - 0.01f, panel.Front * 0.6f, w, h, 1);
            panel.Label("Spectating " + PlayerViews.SpectatingName, x - 0.01f, y + h / 2f, panel.Front * 0.6f, w - 0.03f, 0.012f, Theme.Text, TextAlignmentOptions.Left, bold: true);
            float bx = x + w / 2f - 0.008f, by = y + h / 2f + 0.001f;
            panel.Button(bx, by, 0.016f, 0.016f, null, PlayerViews.StopSpectating, Theme.Button, depth: 0.003f, radius: 0.003f);
            panel.Icon(IconKind.Close, bx, by, panel.Front - 0.003f, 0.01f);
        }

        private void DrawPageDots(float x, float y, int pages)
        {
            if (pages <= 1) return;
            if (pages > 5) { panel.Label($"{pageIndex + 1}/{pages}", x, y, panel.Front, 0.04f, 0.012f, S.SubText); return; }
            float d = 0.005f, step = 0.009f;
            float start = x - (pages - 1) * step / 2f;
            for (int i = 0; i < pages; i++)
            {
                bool cur = i == pageIndex;
                float w = cur ? d * 2.2f : d;
                panel.Shape(start + i * step, y, panel.Front, w, d, d / 2f, cur ? S.Title : Theme.WithAlpha(S.Title, 0.3f));
            }
        }

        private void DrawTopBar(float y)
        {
            float right = W / 2f - Edge - 0.002f;
            float homeX = right - Sq / 2f;
            float searchX = homeX - Sq - Gap;
            float playersX = searchX - Sq - Gap;
            float discRight = playersX - Sq / 2f - Gap;
            float discLeft = -W / 2f + Edge + 0.002f;

            S.Btn(panel, (discLeft + discRight) / 2f, y, discRight - discLeft, Sq, "Disconnect", Game.Disconnect, S.Danger);

            IconButton(playersX, y, IconKind.Players, () => { keyboard.Open = false; Go(Page.Players); }, page == Page.Players || page == Page.Player);
            IconButton(searchX, y, IconKind.Search, OpenSearch, page == Page.Search);
            IconButton(homeX, y, IconKind.Home, GoHome, page == Page.Home);
        }

        private void IconButton(float x, float y, IconKind icon, Action press, bool active)
        {
            // Same button for all three; the page you're on just gets a small bar under its icon.
            S.Btn(panel, x, y, Sq, Sq, null, press);
            float f = S.ButtonFront(panel);
            panel.Icon(icon, x, y + (active ? 0.0015f : 0f), f, Sq * 0.5f, active ? S.Text : Theme.WithAlpha(S.Text, 0.8f));
            if (active) panel.Shape(x, y - Sq * 0.36f, f + 0.0002f, Sq * 0.32f, 0.0013f, 0.00065f, Theme.WithAlpha(S.Text, 0.85f));
        }

        private void DrawBottomBar(float y, int pages)
        {
            float left = -W / 2f + Edge + 0.002f + Sq / 2f;
            float right = W / 2f - Edge - 0.002f - Sq / 2f;

            float f = S.ButtonFront(panel);
            S.Btn(panel, left, y, Sq, Sq, null, () => ChangePage(-1));
            panel.Icon(IconKind.ChevronLeft, left, y, f, Sq * 0.5f, S.Text);
            S.Btn(panel, right, y, Sq, Sq, null, () => ChangePage(1));
            panel.Icon(IconKind.ChevronRight, right, y, f, Sq * 0.5f, S.Text);
            float midW = right - left - Sq - Gap * 2f;
            S.Btn(panel, 0f, y, midW, Sq, page == Page.Home ? "Home" : "Back", BackCategory);
        }

        private void DrawRow(Row row, float y, float w, float h)
        {
            var col = row.Kind == RowKind.Info ? Theme.WithAlpha(S.Button, S.Button.a * 0.5f) : row.On ? S.ButtonOn : S.Button;
            var hit = S.Btn(panel, 0f, y, w, h, null, row.Press, col);
            hit.Button = row.Button;
            float z = S.ButtonFront(panel);
            float left = -w / 2f + 0.009f;
            float right = w / 2f - 0.009f;

            if (row.Player.HasValue)
            {
                // Live square picture of the player, framed in their colour.
                float s = h * 0.78f;
                var p = row.Player.Value;
                panel.Shape(left + s / 2f, y, z, s + 0.003f, s + 0.003f, 0.002f, p.Color);
                panel.Picture(PlayerViews.Face(p), left + s / 2f, y, z, s, s, 2);
                left += s + 0.007f;
            }
            else if (row.Swatch.HasValue)
            {
                float s = h * 0.62f;
                panel.Shape(left + s / 2f, y, z, s, s, 0.002f, row.Swatch.Value);
                left += s + 0.006f;
            }

            if (row.Kind == RowKind.Setting && row.Setting != null && row.Setting.Kind == SettingKind.Number)
            {
                // - value + : the little buttons sit on top of the row
                var st = row.Setting;
                float bs = Mathf.Min(h * 0.72f, 0.026f);
                panel.Button(right - bs / 2f, y, bs, bs, "+", () => st.Nudge(1), Theme.Lighter(S.Button, 1.25f), depth: 0.004f, radius: S.Corner * 0.8f, textScale: 0.6f, textColor: S.Text);
                panel.Button(right - bs * 1.5f - 0.026f, y, bs, bs, "-", () => st.Nudge(-1), Theme.Lighter(S.Button, 1.25f), depth: 0.004f, radius: S.Corner * 0.8f, textScale: 0.6f, textColor: S.Text);
                panel.Label(st.Display, right - bs - 0.013f, y, z, 0.024f, h * 0.36f, S.Text, bold: true);
                right -= bs * 2f + 0.032f;
            }
            else if (row.Kind == RowKind.Setting && row.Setting != null)
            {
                panel.Label(row.Setting.Display, right - 0.02f, y, z, 0.04f, Mathf.Min(h * 0.34f, 0.011f), S.Text, TextAlignmentOptions.Right, bold: true);
                right -= 0.044f;
            }
            else if (row.Value != null)
            {
                panel.Label(row.Value, right - 0.02f, y, z, 0.04f, Mathf.Min(h * 0.34f, 0.011f), S.Text, TextAlignmentOptions.Right, bold: true);
                right -= 0.044f;
            }
            else if (row.Kind == RowKind.Nav)
            {
                panel.Icon(IconKind.ChevronRight, right - 0.006f, y, z, 0.013f, S.SubText);
                right -= 0.016f;
            }

            if (row.Button != null && row.Button.Favourite)
            {
                float fs = Mathf.Min(h * 0.28f, 0.008f);
                panel.FavMark(right - fs / 2f, y, z, fs);
                right -= fs + 0.006f;
            }

            float tw = right - left, tx = left + tw / 2f;
            var align = TextAlignmentOptions.Left;
            if (string.IsNullOrEmpty(row.Small))
                panel.Label(row.Text, tx, y, z, tw, Mathf.Min(h * 0.36f, 0.0155f), S.Text, align, bold: true);
            else
            {
                panel.Label(row.Text, tx, y + h * 0.15f, z, tw, Mathf.Min(h * 0.32f, 0.0145f), S.Text, align, bold: true);
                panel.Label(row.Small, tx, y - h * 0.2f, z, tw, Mathf.Min(h * 0.25f, 0.0108f), S.SubText, align);
            }
        }

        private int promptStamp = -1;

        private List<Row> RowsForPage(out string title)
        {
            var rows = new List<Row>();
            if (Updater.ShowPrompt)
            {
                title = Updater.Title;
                rows.Add(new Row { Text = Updater.Message, Kind = RowKind.Info });
                if (Updater.Busy)
                {
                    rows.Add(new Row { Text = "Please wait...", Kind = RowKind.Info });
                }
                else
                {
                    rows.Add(new Row { Text = Updater.YesLabel, Small = "Download Flow " + Updater.RemoteVersion + " and restart the game", Kind = RowKind.Action, Press = Updater.Yes });
                    rows.Add(new Row { Text = Updater.NoLabel, Small = "Keep this version", Kind = RowKind.Action, Press = Updater.No });
                }
                return rows;
            }
            switch (page)
            {
                case Page.Home:
                    title = "Home";
                    foreach (var c in MenuRegistry.ButtonCategories)
                    {
                        var cc = c;
                        string small = c.Subs.Count == 1 ? $"{c.Subs[0].Buttons.Count} buttons" : $"{c.Subs.Count} sections";
                        rows.Add(new Row { Text = c.Name, Small = small, Kind = RowKind.Nav, Press = () => OpenCategory(cc) });
                    }
                    rows.Add(new Row { Text = "Players", Small = Game.InRoom ? $"{Game.PlayerCount} in room" : "Not in a room", Kind = RowKind.Nav, Press = () => Go(Page.Players) });
                    foreach (var c in MenuRegistry.LateCategories)
                    {
                        if (c == BotsMenu.Bots) continue;   // Bots lives in Deck OS and the PC menu only.
                        var cc = c;
                        string small = c == SocialMenu.Friends ? FriendsSmall() : FlowAccount.Rank > 0 ? "Signed in as " + FlowAccount.RoleName : "Staff only";
                        rows.Add(new Row { Text = c.Name, Small = small, Kind = RowKind.Nav, Press = () => OpenCategory(cc) });
                    }
                    break;

                case Page.Category:
                    title = category?.Name ?? "";
                    if (category != null)
                        foreach (var s in category.Subs)
                        {
                            var ss = s;
                            rows.Add(new Row { Text = s.Name, Small = $"{s.Buttons.Count} buttons", Kind = RowKind.Nav, Press = () => { sub = ss; Go(Page.Sub); } });
                        }
                    break;

                case Page.Sub:
                    title = category != null && category.Subs.Count == 1 ? category.Name : $"{category?.Name} > {sub?.Name}";
                    if (sub != null) foreach (var b in sub.Buttons) rows.Add(ButtonRow(b, category == MenuRegistry.Favourites ? b.Path : null));
                    if (category == MenuRegistry.Sound && !string.IsNullOrEmpty(Soundboard.Status)) title = Soundboard.Status;
                    break;

                case Page.Folder:
                    title = folders.Count > 0 ? $"{sub?.Name} > {string.Join(" > ", folders.ConvertAll(f => f.Name))}" : "";
                    if (folders.Count > 0)
                        foreach (var b in folders[folders.Count - 1].Children()) rows.Add(ButtonRow(b, null));
                    if (category == MenuRegistry.Sound && !string.IsNullOrEmpty(Soundboard.Status)) title = Soundboard.Status;
                    break;

                case Page.ButtonSettings:
                    var t = settingsFor;
                    title = t != null ? $"Settings: {t.Name}" : "Settings";
                    if (t == null) break;
                    rows.Add(new Row { Text = "Favourite", Value = t.Favourite ? "Yes" : "No", Kind = RowKind.Toggle, On = t.Favourite, Press = t.ToggleFavourite });
                    if (t.IsToggle)
                        rows.Add(new Row { Text = "Turned on", Value = t.Enabled ? "On" : "Off", Kind = RowKind.Toggle, On = t.Enabled, Press = t.Press });
                    foreach (var st in t.Settings)
                    {
                        var s2 = st;
                        rows.Add(new Row { Text = st.Name, Kind = RowKind.Setting, Setting = st, On = st.Kind == SettingKind.Toggle && st.On, Press = st.Kind == SettingKind.Number ? (Action)null : st.Cycle });
                    }
                    if (t.Settings.Count == 0)
                        rows.Add(new Row { Text = "No extra settings", Small = "This button has nothing to change", Kind = RowKind.Info });
                    break;

                case Page.Search:
                    title = $"Search: {query}{(keyboard.Open ? "_" : "")}";
                    foreach (var b in MenuRegistry.Search(query))
                    {
                        if ((b.Path ?? "").StartsWith("Bots")) continue;   // Bots is not in the hand menu.
                        rows.Add(ButtonRow(b, b.Path));
                    }
                    break;

                case Page.Players:
                    title = Game.InRoom ? $"Players ({Game.PlayerCount})" : "Players";
                    foreach (var p in Game.GetPlayers())
                    {
                        var pp = p;
                        string name = p.Name + (p.IsLocal ? " (you)" : "") + (p.IsMaster ? " (host)" : "");
                        rows.Add(new Row { Text = name, Small = p.Platform, Player = p, Kind = RowKind.Player, Press = () => { selectedPlayer = pp; Go(Page.Player); } });
                    }
                    break;

                case Page.Player:
                {
                    var sp = selectedPlayer;
                    title = $"Players > {sp.Name}";
                    rows.Add(new Row { Text = sp.Name, Small = sp.IsLocal ? "This is you" : sp.IsMaster ? "Room host" : "Player", Player = sp, Kind = RowKind.Info });
                    rows.Add(new Row { Text = "User ID", Value = Short(sp.UserId), Kind = RowKind.Setting, Press = () => Game.Copy(sp.UserId), Small = "Press to copy" });
                    rows.Add(new Row { Text = "Colour", Value = sp.ColourCode, Swatch = sp.Color, Kind = RowKind.Setting, Press = () => Game.Copy(sp.ColourCode), Small = "Press to copy" });
                    rows.Add(new Row { Text = "Platform", Value = sp.Platform, Kind = RowKind.Info });
                    if (!sp.IsLocal)
                        rows.Add(new Row { Text = PlayerViews.IsSpectating(sp) ? "Stop spectating" : "Spectate", Small = "Live view next to the menu", Kind = RowKind.Toggle, On = PlayerViews.IsSpectating(sp), Press = () => PlayerViews.ToggleSpectate(sp) });
                    if (!sp.IsLocal)
                    {
                        bool tracking = PlayerTracker.IsTracking(sp.UserId);
                        rows.Add(new Row { Text = tracking ? "Stop tracking" : "Track player", Small = tracking ? "In Friends > Tracked Players" : "Uses Photon to see when they are online", Kind = RowKind.Toggle, On = tracking,
                            Press = () => { if (PlayerTracker.IsTracking(sp.UserId)) PlayerTracker.Untrack(sp.UserId); else PlayerTracker.Track(sp.UserId, sp.Name); } });
                        string fid = FlowConsole.FidOf(sp.Actor);
                        rows.Add(new Row { Text = "Add friend", Small = fid != null ? "They use Flow" : "Works if they use Flow", Kind = RowKind.Action,
                            Press = () => FlowAccount.Do("/v1/friend/request", new { to = fid ?? sp.UserId }, "Friend request sent") });
                        if (fid != null && FlowAccount.Rank > 0)
                        {
                            rows.Add(new Row { Text = "Bring to me", Small = FlowAccount.RoleName + " command", Kind = RowKind.Action, Press = () => FlowAccount.Command("bring", fid) });
                            if (FlowAccount.Rank >= 2) rows.Add(new Row { Text = "Kick from room", Small = FlowAccount.RoleName + " command", Kind = RowKind.Action, Press = () => FlowAccount.Command("kick", fid) });
                        }
                    }
                    rows.Add(new Row { Text = "Actor number", Value = sp.Actor < 0 ? "-" : sp.Actor.ToString(), Kind = RowKind.Info });
                    rows.Add(new Row { Text = "Room host", Value = sp.IsMaster ? "Yes" : "No", Kind = RowKind.Info });
                    break;
                }

                default:
                    title = "";
                    break;
            }
            return rows;
        }

        private Row ButtonRow(MenuButton b, string small) => b.IsSettingRow ? new Row
        {
            Text = b.Label,
            Kind = RowKind.Setting,
            Setting = b.Row,
            On = b.Row.IsOn,
            Press = b.Row.Kind == SettingKind.Number ? (Action)null : b.Row.Cycle,
            Button = b,
        } : new Row
        {
            Text = b.Label,
            Small = small ?? (b.IsFolder ? b.Description : null),
            Kind = b.IsFolder ? RowKind.Nav : b.IsToggle ? RowKind.Toggle : RowKind.Action,
            On = b.Active,
            Press = b.IsFolder ? () => OpenFolder(b) : (Action)b.Press,
            Button = b,
        };

        private static string Short(string id) => string.IsNullOrEmpty(id) ? "-" : id.Length > 10 ? id.Substring(0, 8) + "..." : id;

        private string EmptyText()
        {
            switch (page)
            {
                case Page.Search: return string.IsNullOrWhiteSpace(query) ? "Type to search every button" : "Nothing found";
                case Page.Players: return "No players";
                case Page.Sub when category == MenuRegistry.Favourites: return "Nothing yet. Hold trigger and press a button to favourite it";
                default: return "Nothing here yet";
            }
        }

        public void Destroy()
        {
            if (panel.Root != null) UnityEngine.Object.Destroy(panel.Root.gameObject);
            if (fingertip != null) UnityEngine.Object.Destroy(fingertip.gameObject);
        }
    }
}
