using System;
using System.Collections.Generic;
using System.Linq;
using GTagMenu.Core;
using UnityEngine;

namespace GTagMenu.UI
{
    /// <summary>
    /// The on-screen menu for PC: a frosted-glass window with rounded everything.
    /// Tab opens/closes it. Click with the mouse, scroll with the wheel, drag the window by its top.
    /// Click a mod's name (or right click its card) to open its settings on the side.
    /// Middle click a card to favourite it.
    /// </summary>
    public class DesktopMenu
    {
        // Layout in "design pixels" (scaled to your screen).
        private const float BaseW = 980, WinH = 620, SideW = 210, Pad = 18, Radius = 22, PanelW = 320;
        private float WinW = BaseW;

        public bool Open
        {
            get => open;
            set { if (value && !open) openedAt = Time.unscaledTime; open = value; }
        }

        /// <summary>True while you're typing in the search box (so Q/W don't trigger).</summary>
        public bool Typing { get; private set; }

        private bool open;
        private float openedAt;
        private Vector2 pos = new Vector2(80, 70);
        private bool dragging;
        private bool resizing;
        private Vector2 resizeStart;
        private float resizeStartScale;
        private Vector2 dragOffset;

        private Category category;
        private readonly Dictionary<Category, int> subIndex = new Dictionary<Category, int>();
        private float tabScroll, contentScroll, contentHeight;
        private string search = "";
        private PlayerInfo? selectedPlayer;
        private readonly List<MenuButton> folders = new List<MenuButton>();
        private MenuButton settingsFor;
        private float settingsAnim;
        private bool gunSliderDrag;
        private bool gunMarkerDrag;
        private MenuButton flashed;
        private float flashUntil;
        private string colorInput;
        private string ttsInput = "";
        private string roomInput = "";
        private string nameInput;
        private MenuButton textPromptButton;
        private string textPromptValue = "";
        private bool textPromptFresh;

        // BOTS screen
        private string selectedBotId;          // null = All Bots
        private string botUser = "", botPass = "", botGuard = "";
        private string botPromptKind, botPromptBotId, botPromptText = "";
        private bool botPassFocus;
        private string botPick;                 // follow | circle | stack | music
        private string botPickBotId;            // null = all bots
        private float botsScroll;
        // Names must match the game's GameModeType names: the game reads these exact strings.
        private static readonly string[][] GameModes =
        {
            new[] { "Casual", "Casual" }, new[] { "Infection", "Infection" },
            new[] { "Paintbrawl", "Paintbrawl" }, new[] { "Freeze Tag", "FreezeTag" },
        };
        private static readonly string[][] SuperGameModes =
        {
            new[] { "Super Casual", "SuperCasual" }, new[] { "Super Infection", "SuperInfect" },
        };

        private readonly BlurBackdrop blur = new BlurBackdrop();
        private float alpha = 1f;
        private float scale = 1f;

        public DesktopMenu()
        {
            category = MenuRegistry.Home;
            BotManager.Linked += OnBotLinked;
        }

        private void OnBotLinked(BotAccount bot)
        {
            // Select the new bot only after Steam login really worked.
            selectedBotId = bot.Id;
            botUser = ""; botPass = ""; botGuard = "";
            botPassFocus = false;
            botPick = null; botPromptKind = null;
        }

        /// <summary>Window rect in real screen pixels, for the blur.</summary>
        private Rect ScreenRect => new Rect(pos.x * scale, pos.y * scale, WinW * scale, WinH * scale);

        public void LateUpdate()
        {
            scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2f) * MenuSettings.PcScale;
            blur.Update(open, ScreenRect);
        }

        public void OnGUI()
        {
            if (!open) { Typing = false; return; }
            Kit.Init();

            HandleResize();
            float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.18f);
            alpha = t;
            var oldMatrix = GUI.matrix;
            float pop = Mathf.Lerp(0.96f, 1f, 1f - Mathf.Pow(1f - t, 3f));
            var pivot = new Vector2((pos.x + WinW / 2f) * scale, (pos.y + WinH / 2f) * scale);
            GUI.matrix = Matrix4x4.TRS(new Vector3(pivot.x, pivot.y), Quaternion.identity, Vector3.one * scale * pop)
                       * Matrix4x4.TRS(new Vector3(-pivot.x / scale, -pivot.y / scale), Quaternion.identity, Vector3.one);

            settingsAnim = Mathf.MoveTowards(settingsAnim, settingsFor != null ? 1f : 0f, Time.unscaledDeltaTime * 7f);
            float ease = 1f - Mathf.Pow(1f - settingsAnim, 3f);
            WinW = BaseW + PanelW * ease;
            var win = new Rect(pos.x, pos.y, WinW, WinH);
            HandleDrag(win);

            // Glass: blurred game behind, dark tint, thin bright border
            blur.Draw(win, Radius, alpha);
            Kit.Fill(win, new Color(0.06f, 0.07f, 0.10f, (blur.Ready ? 0.55f : 0.9f) * alpha), Radius);
            Kit.Outline(win, new Color(1f, 1f, 1f, 0.12f * alpha), Radius);

            DrawSidebar(new Rect(win.x + 10, win.y + 10, SideW, win.height - 20));
            var main = new Rect(win.x + SideW + 26, win.y + Pad, BaseW - SideW - 26 - Pad, win.height - Pad * 2);
            DrawMain(main);
            if (ease > 0.02f)
            {
                var side = new Rect(win.x + BaseW, win.y + 10, PanelW * ease - 10, win.height - 20);
                GUI.BeginGroup(side);
                DrawSettingsPanel(new Rect(0, 0, PanelW - 10, side.height), ease);
                GUI.EndGroup();
            }

            if (Updater.ShowPrompt) DrawUpdatePrompt(win);
            if (textPromptButton != null) DrawTextPrompt(win);

            // Resize grip: three little dots in the bottom-right corner
            for (int i = 0; i < 3; i++)
                for (int j = 0; j <= i; j++)
                    Kit.Circle(new Rect(win.xMax - 10 - (i - j) * 5, win.yMax - 10 - j * 5, 3, 3), A(new Color(1, 1, 1, 0.35f)));

            GUI.matrix = oldMatrix;
            string focused = GUI.GetNameOfFocusedControl();
            Typing = focused == "gtm_search" || focused == "gtm_color" || focused == "gtm_room" || focused == "gtm_name" || textPromptButton != null
                || focused == "gtm_bot_user" || focused == "gtm_bot_guard" || focused == "gtm_bot_text" || botPassFocus;
            // Tab must not jump between boxes or highlight all their text.
            var tabEvent = Event.current;
            if (tabEvent.type == EventType.KeyDown && tabEvent.keyCode == KeyCode.Tab && !botPassFocus) tabEvent.Use();
        }

        /// <summary>Drag the bottom-right corner to make the whole menu bigger or smaller.</summary>
        private void HandleResize()
        {
            var e = Event.current;
            var topLeft = pos * scale;
            var grip = new Rect((pos.x + WinW) * scale - 22, (pos.y + WinH) * scale - 22, 22, 22);
            if (e.type == EventType.MouseDown && e.button == 0 && grip.Contains(e.mousePosition))
            {
                resizing = true;
                resizeStart = e.mousePosition - topLeft;
                resizeStartScale = MenuSettings.PcScale;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && resizing)
            {
                var now = e.mousePosition - topLeft;
                float k = (now.x / Mathf.Max(1f, resizeStart.x) + now.y / Mathf.Max(1f, resizeStart.y)) / 2f;
                float baseScale = scale / MenuSettings.PcScale;
                MenuSettings.PcScale = resizeStartScale * k;
                scale = baseScale * MenuSettings.PcScale;
                pos = topLeft / scale;  // keep the top-left corner where it is
                e.Use();
            }
            else if (e.type == EventType.MouseUp) resizing = false;
        }

        private void HandleDrag(Rect win)
        {
            var e = Event.current;
            var grab = new Rect(win.x, win.y, win.width, 16);
            var sideGrab = new Rect(win.x, win.y, SideW, 70);
            if (e.type == EventType.MouseDown && e.button == 0 && (grab.Contains(e.mousePosition) || sideGrab.Contains(e.mousePosition)))
            {
                dragging = true;
                dragOffset = e.mousePosition - pos;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && dragging)
            {
                pos = e.mousePosition - dragOffset;
                e.Use();
            }
            else if (e.type == EventType.MouseUp) dragging = false;
        }

        // ---------------- sidebar ----------------

        private void DrawSidebar(Rect r)
        {
            Kit.Fill(r, new Color(1f, 1f, 1f, 0.04f * alpha), Radius - 6);

            Kit.Text(new Rect(r.x + 18, r.y + 16, r.width - 30, 28), Plugin.Name, 20, A(Color.white), bold: true);
            Kit.Text(new Rect(r.x + 18, r.y + 42, r.width - 30, 18), "v" + Plugin.Version, 12, A(Theme.SubText));

            float y = r.y + 82;
            float step = Mathf.Min(50f, (r.yMax - 46 - 8 - y) / Mathf.Max(1, MenuRegistry.Categories.Count));
            foreach (var c in MenuRegistry.Categories)
            {
                var item = new Rect(r.x + 10, y, r.width - 20, step - 6);
                bool on = c == category && string.IsNullOrEmpty(search);
                bool hover = item.Contains(Event.current.mousePosition);
                if (on) Kit.Fill(item, A(new Color(1, 1, 1, 0.14f)), 12);
                else if (hover) Kit.Fill(item, A(new Color(1, 1, 1, 0.07f)), 12);
                Kit.NavIcon(new Rect(item.x + 14, item.y + (item.height - 20) / 2f, 20, 20), c.Icon, A(on ? Color.white : new Color(1, 1, 1, 0.75f)));
                Kit.Text(new Rect(item.x + 46, item.y, item.width - 50, item.height), c.Name, 15, A(on ? Color.white : new Color(1, 1, 1, 0.8f)), bold: on);
                if (Kit.Clicked(item))
                {
                    category = c;
                    c.Opened?.Invoke();
                    search = "";
                    selectedPlayer = null;
                    selectedBotId = null;
                    botPassFocus = false;
                    botPick = null;
                    botPromptKind = null;
                    folders.Clear();
                    contentScroll = 0;
                    GUI.FocusControl(null);
                }
                y += step;
            }

                        // Flow API status + controls at the bottom
            bool apiOnline = FlowAccount.Online;
            string lobby = apiOnline ? "Online" : "Offline";
            var col = apiOnline ? Theme.On : Theme.Danger;
            var pill = new Rect(r.x + 14, r.yMax - 46, r.width - 28, 32);
            Kit.Fill(pill, A(Theme.WithAlpha(col, 0.22f)), 16);
            Kit.Circle(new Rect(pill.x + 12, pill.y + 11, 10, 10), A(col));
            Kit.Text(new Rect(pill.x + 30, pill.y, pill.width - 34, pill.height), lobby, 13, A(Color.white), bold: true);

        }

        // ---------------- main area ----------------

        private void DrawMain(Rect r)
        {
            // Header: title, search box, disconnect
            string title = !string.IsNullOrEmpty(search) ? "Search" : category == MenuRegistry.Home ? "Dashboard" : category.Name;
            string subtitle = !string.IsNullOrEmpty(search) ? $"Results for \"{search}\""
                : category == MenuRegistry.Home ? "Your room at a glance"
                : category == MenuRegistry.Players ? (Game.InRoom ? $"{Game.PlayerCount} in this room" : "Join a room to see players")
                : category == MenuRegistry.Bots ? "Link Steam accounts and control bots. Stays on this PC only"
                : category == MenuRegistry.Favourites ? "Middle click any mod to add it here"
                : category == MenuRegistry.Sound ? (string.IsNullOrEmpty(Soundboard.Status) ? "Click a sound to play it, click again to stop" : Soundboard.Status)
                : category == MenuRegistry.Settings ? "Change how the menus look and work"
                : "Click to switch on. Click the name for settings";
            Kit.Text(new Rect(r.x, r.y, 400, 32), title, 26, A(Color.white), bold: true);
            Kit.Text(new Rect(r.x, r.y + 32, 420, 20), subtitle, 13, A(Theme.SubText));

            var disc = new Rect(r.xMax - 120, r.y + 6, 120, 38);
            if (Kit.Pill(disc, "Disconnect", Game.InRoom ? Theme.Danger : new Color(1, 1, 1, 0.08f), alpha)) Game.Disconnect();

            var field = new Rect(disc.x - 250, r.y + 6, 238, 38);
            Kit.Fill(field, A(new Color(1, 1, 1, Typing ? 0.14f : 0.08f)), 19);
            if (Typing) Kit.Outline(field, A(new Color(1, 1, 1, 0.25f)), 19);
            Kit.NavIcon(new Rect(field.x + 13, field.y + 11, 16, 16), IconKind.Search, A(Theme.SubText));
            GUI.SetNextControlName("gtm_search");
            var before = search;
            search = GUI.TextField(new Rect(field.x + 38, field.y + 2, field.width - 48, field.height - 4), search, 24, Kit.Field(alpha));
            if (string.IsNullOrEmpty(search) && !Typing)
                Kit.Text(new Rect(field.x + 40, field.y, field.width - 48, field.height), "Search mods", 14, A(Theme.SubText));
            if (search != before) contentScroll = 0;

            float y = r.y + 66;

            // Sub-category tabs, or a back button inside a folder
            if (string.IsNullOrEmpty(search) && folders.Count > 0)
            {
                if (Kit.Pill(new Rect(r.x, y, 90, 36), "< Back", new Color(1, 1, 1, 0.08f), alpha)) { folders.RemoveAt(folders.Count - 1); contentScroll = 0; }
                Kit.Text(new Rect(r.x + 104, y, r.width - 110, 36), string.Join("  >  ", folders.ConvertAll(f => f.Name)), 14, A(Theme.SubText), bold: true);
                y += 50;
            }
            else if (string.IsNullOrEmpty(search) && category.Subs.Count > 1 && category != MenuRegistry.Settings)
            {
                DrawTabs(new Rect(r.x, y, r.width, 36));
                y += 50;
            }

            var content = new Rect(r.x, y, r.width, r.yMax - y);
            HandleWheel(content);

            GUI.BeginGroup(content);
            var inner = new Rect(0, -contentScroll, content.width - 10, 10000);
            float used;
            if (!string.IsNullOrEmpty(search)) used = DrawCards(inner, MenuRegistry.Search(search), showPath: true);
            else if (folders.Count > 0 && category == MenuRegistry.Sound) used = DrawPads(inner, folders[folders.Count - 1].Children());
            else if (folders.Count > 0) used = DrawCards(inner, folders[folders.Count - 1].Children(), showPath: false);
            else if (category == MenuRegistry.Sound) used = DrawPads(inner, category.Subs[Mathf.Clamp(Sub(category), 0, category.Subs.Count - 1)].Buttons);
            else if (category == MenuRegistry.Settings) used = DrawSettingsList(inner);
            else if (category == MenuRegistry.Home) used = DrawDashboard(inner);
            else if (category == MenuRegistry.Players) used = DrawPlayers(inner);
            else if (category == MenuRegistry.Bots) used = DrawBots(inner);
            else used = DrawCards(inner, category.Subs[Mathf.Clamp(Sub(category), 0, category.Subs.Count - 1)].Buttons, showPath: category == MenuRegistry.Favourites);
            GUI.EndGroup();
            contentHeight = used;

            // Scroll bar
            float max = Mathf.Max(0, contentHeight - content.height);
            contentScroll = Mathf.Clamp(contentScroll, 0, max);
            if (max > 0)
            {
                float barH = content.height * content.height / contentHeight;
                float barY = content.y + (content.height - barH) * (contentScroll / max);
                Kit.Fill(new Rect(content.xMax - 4, barY, 4, barH), A(new Color(1, 1, 1, 0.25f)), 2);
            }
        }

        private int Sub(Category c) => subIndex.TryGetValue(c, out var i) ? i : 0;

        private void HandleWheel(Rect content)
        {
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && content.Contains(e.mousePosition))
            {
                contentScroll += e.delta.y * 18f;
                e.Use();
            }
        }

        private void DrawTabs(Rect r)
        {
            var widths = category.Subs.Select(s => Kit.Measure(s.Name, 14, true) + 36).ToList();
            float total = widths.Sum() + (widths.Count - 1) * 8;
            bool overflow = total > r.width;
            var strip = overflow ? new Rect(r.x + 44, r.y, r.width - 88, r.height) : r;
            float maxScroll = Mathf.Max(0, total - strip.width);

            if (overflow)
            {
                if (Kit.Pill(new Rect(r.x, r.y, 36, 36), "<", new Color(1, 1, 1, 0.08f), alpha)) tabScroll -= 140;
                if (Kit.Pill(new Rect(r.xMax - 36, r.y, 36, 36), ">", new Color(1, 1, 1, 0.08f), alpha)) tabScroll += 140;
                var e = Event.current;
                if (e.type == EventType.ScrollWheel && strip.Contains(e.mousePosition)) { tabScroll += e.delta.y * 20f; e.Use(); }
            }
            tabScroll = Mathf.Clamp(tabScroll, 0, maxScroll);

            GUI.BeginGroup(strip);
            float x = -tabScroll;
            int cur = Sub(category);
            for (int i = 0; i < category.Subs.Count; i++)
            {
                var tab = new Rect(x, 0, widths[i], 36);
                bool on = i == cur;
                if (Kit.Pill(tab, category.Subs[i].Name, on ? new Color(1, 1, 1, 0.2f) : new Color(1, 1, 1, 0.07f), alpha, bold: on))
                {
                    subIndex[category] = i;
                    contentScroll = 0;
                }
                x += widths[i] + 8;
            }
            GUI.EndGroup();
        }

        /// <summary>3-column grid of mod cards. Returns the height used.</summary>
        private float DrawCards(Rect r, List<MenuButton> buttons, bool showPath)
        {
            if (buttons.Count == 0)
            {
                Kit.Text(new Rect(r.x, r.y + 30, r.width, 30), string.IsNullOrEmpty(search) ? "Nothing here yet" : "No buttons match that", 15, A(Theme.SubText), anchor: TextAnchor.MiddleCenter);
                return 100;
            }

            const int cols = 3;
            const float gap = 12, h = 88;
            float w = (r.width - gap * (cols - 1)) / cols;
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                var card = new Rect(r.x + (i % cols) * (w + gap), r.y + (i / cols) * (h + gap), w, h);
                var mouse = Event.current.mousePosition;
                bool hover = card.Contains(mouse);
                bool flash = b == flashed && Time.unscaledTime < flashUntil;
                bool active = b.Active;
                float fill = flash ? 0.26f : active ? (hover ? 0.24f : 0.2f) : (hover ? 0.11f : 0.06f);
                Kit.Fill(card, A(new Color(1, 1, 1, fill)), 16);
                if (b == settingsFor) Kit.Outline(card, A(new Color(1, 1, 1, 0.35f)), 16);

                float textRight = card.xMax - 16;
                if (b.IsFolder)
                {
                    Kit.NavIcon(new Rect(card.xMax - 30, card.y + card.height / 2 - 8, 16, 16), IconKind.ChevronRight, A(Theme.SubText));
                    textRight -= 22;
                }
                else if (active)
                {
                    Kit.Text(new Rect(card.xMax - 52, card.y + 12, 40, 24), b.IsToggle ? "ON" : "", 11, A(new Color(1, 1, 1, 0.75f)), bold: true, anchor: TextAnchor.MiddleRight);
                }
                if (b.Favourite)
                {
                    Kit.NavIcon(new Rect(textRight - 14, card.y + 16, 14, 14), IconKind.Favourites, A(Theme.Star));
                    textRight -= 20;
                }

                // The name opens the settings panel (not for folders).
                float nameW = Mathf.Min(Kit.Measure(b.Label, 15, true), textRight - card.x - 16);
                var nameRect = new Rect(card.x + 16, card.y + 14, nameW, 22);
                bool nameHover = !b.IsFolder && nameRect.Contains(mouse);
                Kit.Text(new Rect(card.x + 16, card.y + 14, textRight - card.x - 16, 22), b.Label, 15, A(Color.white), bold: true);
                if (nameHover) Kit.NavIcon(new Rect(Mathf.Min(nameRect.xMax + 6, textRight - 12), nameRect.y + 5, 12, 12), IconKind.Settings, A(new Color(1, 1, 1, 0.6f)));
                string small = showPath ? b.Path : b.Description;
                Kit.Text(new Rect(card.x + 16, card.y + 38, textRight - card.x - 16, 38), small, 12, A(Theme.SubText), wrap: true, anchor: TextAnchor.UpperLeft);

                if (!b.IsFolder && (Kit.Clicked(nameRect) || Kit.Clicked(card, 1))) settingsFor = settingsFor == b ? null : b;
                else if (b.CanFavourite && Kit.Clicked(card, 2)) b.ToggleFavourite();
                else if (Kit.Clicked(card))
                {
                    flashed = b;
                    flashUntil = Time.unscaledTime + 0.15f;
                    if (b.IsFolder) { folders.Add(b); contentScroll = 0; }
                    else PressButton(b);
                }
            }
            int rows = Mathf.CeilToInt(buttons.Count / (float)cols);
            return rows * (h + gap);
        }

        // ---------------- BOTS ----------------

        private void PressButton(MenuButton b)
        {
            if (b == null) return;
            if (b.TextPrompt != null)
            {
                textPromptButton = b;
                textPromptValue = "";
                textPromptFresh = true;
                return;
            }
            b.Press();
        }

        private void DrawTextPrompt(Rect win)
        {
            Kit.Fill(win, new Color(0.02f, 0.03f, 0.06f, 0.55f * alpha), Radius);
            var card = new Rect(win.x + win.width / 2f - 240, win.y + win.height / 2f - 100, 480, 200);
            Kit.Fill(card, A(new Color(0.08f, 0.11f, 0.18f, 0.98f)), 18);
            Kit.Outline(card, A(new Color(0.65f, 0.8f, 1f, 0.35f)), 18);
            Kit.Text(new Rect(card.x + 22, card.y + 16, card.width - 44, 24), textPromptButton.TextPrompt, 17, A(Color.white), bold: true);
            var fr = new Rect(card.x + 22, card.y + 56, card.width - 44, 40);
            GUI.SetNextControlName("gtm_text");
            textPromptValue = GUI.TextField(fr, textPromptValue ?? "", textPromptButton.TextMax, Kit.Field(alpha));
            if (textPromptFresh) { GUI.FocusControl("gtm_text"); textPromptFresh = false; }
            Kit.Text(new Rect(card.x + 22, card.y + 102, card.width - 44, 18), "Type the new text and press Save. Empty text does nothing.", 11, A(Theme.SubText));
            if (Kit.Pill(new Rect(card.x + 22, card.y + 140, 130, 38), "Save", new Color(0.25f, 0.45f, 0.9f, 0.85f), alpha))
            {
                string t = (textPromptValue ?? "").Trim();
                if (t.Length > 0) textPromptButton.TextSet?.Invoke(t);
                textPromptButton = null; GUI.FocusControl(null);
            }
            if (Kit.Pill(new Rect(card.x + 164, card.y + 140, 110, 38), "Cancel", new Color(1f, 1f, 1f, 0.08f), alpha) || Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                textPromptButton = null; GUI.FocusControl(null);
            }
        }

        private void DrawUpdatePrompt(Rect win)
        {
            Kit.Fill(win, new Color(0.02f, 0.03f, 0.06f, 0.6f * alpha), Radius);
            var card = new Rect(win.x + win.width / 2f - 260, win.y + win.height / 2f - 125, 520, 250);
            Kit.Fill(card, A(new Color(0.07f, 0.1f, 0.18f, 0.98f)), 20);
            Kit.Outline(card, A(new Color(0.65f, 0.8f, 1f, 0.4f)), 20);
            Kit.Text(new Rect(card.x + 26, card.y + 20, card.width - 52, 28), Updater.Title, 20, A(Color.white), bold: true);
            Kit.Text(new Rect(card.x + 26, card.y + 60, card.width - 52, 90), Updater.Message, 14, A(new Color(0.85f, 0.9f, 1f)), wrap: true, anchor: TextAnchor.UpperLeft);
            if (Updater.Busy)
            {
                Kit.Text(new Rect(card.x + 26, card.y + 180, card.width - 52, 24), "Please wait...", 13, A(Theme.SubText));
                return;
            }
            if (Kit.Pill(new Rect(card.x + 26, card.y + 180, 200, 40), Updater.YesLabel, new Color(0.25f, 0.45f, 0.9f, 0.9f), alpha)) Updater.Yes();
            if (Kit.Pill(new Rect(card.x + 240, card.y + 180, 100, 40), Updater.NoLabel, new Color(1f, 1f, 1f, 0.08f), alpha)) Updater.No();
        }

        private BotAccount SelectedBot => string.IsNullOrEmpty(selectedBotId) ? null : BotManager.Find(selectedBotId);

        private float DrawBots(Rect r)
        {
            if (SelectedBot != null) botPassFocus = false;
            if (botPick != null) return DrawBotPicker(r);
            if (botPromptKind != null) return DrawBotPrompt(r);

            const float listW = 204, gap = 14;
            var list = new Rect(r.x, r.y, listW, Mathf.Min(470f, 60f + (BotManager.Bots.Count + 1) * 56f));
            Kit.Fill(list, A(new Color(1, 1, 1, 0.04f)), 14);
            float ly = list.y + 8;

            var allRow = new Rect(list.x + 8, ly, list.width - 16, 50);
            bool allOn = string.IsNullOrEmpty(selectedBotId);
            bool allHover = allRow.Contains(Event.current.mousePosition);
            Kit.Fill(allRow, A(new Color(1, 1, 1, allOn ? 0.2f : allHover ? 0.1f : 0.04f)), 12);
            Kit.Text(new Rect(allRow.x + 12, allRow.y + 5, allRow.width - 20, 20), "All Bots", 14, A(Color.white), bold: true);
            Kit.Text(new Rect(allRow.x + 12, allRow.y + 24, allRow.width - 20, 16), BotManager.Bots.Count + (BotManager.Bots.Count == 1 ? " bot" : " bots"), 11, A(Theme.SubText));
            if (Kit.Clicked(allRow)) { selectedBotId = null; botPassFocus = false; botPick = null; botPromptKind = null; }
            ly += 56;

            foreach (var b in BotManager.Bots.ToList())
            {
                var bb = b;
                var row = new Rect(list.x + 8, ly, list.width - 16, 50);
                bool on = selectedBotId == b.Id;
                bool hover = row.Contains(Event.current.mousePosition);
                Kit.Fill(row, A(new Color(1, 1, 1, on ? 0.2f : hover ? 0.1f : 0.04f)), 12);
                Color sc = BotStatusColor(b);
                Kit.Circle(new Rect(row.x + 10, row.y + 10, 8, 8), A(sc));
                Kit.Text(new Rect(row.x + 24, row.y + 5, row.width - 30, 20), b.Name, 14, A(Color.white), bold: true);
                Kit.Text(new Rect(row.x + 24, row.y + 24, row.width - 30, 16), BotManager.StatusText(b), 10, A(Theme.SubText));
                if (Kit.Clicked(row)) { selectedBotId = b.Id; botPassFocus = false; botPick = null; botPromptKind = null; }
                ly += 56;
            }
            if (BotManager.Bots.Count == 0)
                Kit.Text(new Rect(list.x + 12, ly + 4, list.width - 24, 60), "No bots yet. Link a Steam account on the right.", 12, A(Theme.SubText), wrap: true, anchor: TextAnchor.UpperLeft);

            var body = new Rect(r.x + listW + gap, r.y, r.width - listW - gap, 10);
            float by = body.y, bw = body.width;
            var sel = SelectedBot;

            // engine line
            string eng = BotManager.Connected ? "BotEngine connected" : (string.IsNullOrEmpty(BotManager.LastLog) ? "BotEngine starting..." : BotManager.LastLog);
            Kit.Text(new Rect(body.x, by, bw, 20), eng, 12, A(BotManager.Connected ? Theme.SubText : Theme.Danger));
            by += 28;

            if (sel == null)
            {
                // Add account card: manual login + Steam accounts already saved on this PC.
                var locals = BotManager.DetectSteamAccounts();
                var linking = BotManager.Linking;
                float linkBlockH = 0f;
                if (linking != null)
                {
                    linkBlockH = 28f;
                    if (linking.Status == "guard") linkBlockH += 46f;
                }
                float listY = 160f + (linking != null ? linkBlockH + 8f : 34f);
                float cardH = listY + (locals.Count > 0 ? locals.Count * 40 + 6 : 24) + 14;
                var card = new Rect(body.x, by, bw, cardH);
                Kit.Fill(card, A(new Color(1, 1, 1, 0.05f)), 16);
                Kit.Text(new Rect(card.x + 16, card.y + 12, card.width - 32, 22), "Add Steam account", 16, A(Color.white), bold: true);
                Kit.Text(new Rect(card.x + 16, card.y + 36, card.width - 32, 18), "Saved on this PC only (flow/Bots/accounts.json). Never sent to the Flow server.", 11, A(Theme.SubText));
                float fy = card.y + 64;
                float fwidth = (card.width - 32 - 8) / 2f;
                BotField(new Rect(card.x + 16, fy, fwidth, 40), "Steam username", "gtm_bot_user", ref botUser, false);
                BotPassField(new Rect(card.x + 16 + fwidth + 8, fy, fwidth, 40), "Steam password", ref botPass);
                if (Kit.Pill(new Rect(card.x + 16, fy + 50, 130, 38), "Link account", new Color(1, 1, 1, 0.18f), alpha))
                {
                    var added = BotManager.AddAccount(botUser, botPass, "");
                    if (added != null) { botPass = ""; botGuard = ""; botPassFocus = false; GUI.FocusControl(null); }
                }
                Kit.Text(new Rect(card.x + 158, fy + 52, card.width - 174, 36), "The account joins the bot list only after Steam login works.", 11, A(Theme.SubText), wrap: true);

                // Pending link: wait for Steam, ask for Steam Guard here, or show the error.
                                float linkY = card.y + 160;
                if (linking != null)
                {
                    bool guard = linking.Status == "guard";
                    bool err = linking.Status == "error";
                    string text = err ? BotManager.FriendlyError(linking.Error)
                        : guard ? (string.IsNullOrEmpty(linking.GuardNote) ? BotManager.GuardText(linking.GuardKind) : "Wrong code. Enter the newest code from your email.")
                        : "Linking " + linking.Username + "...";
                    Color linkCol = err ? Theme.Danger : guard ? Theme.On : Theme.SubText;
                    Kit.Text(new Rect(card.x + 16, linkY, card.width - 32 - 68, 24), text, 12, A(linkCol), wrap: false);
                    if (Kit.Pill(new Rect(card.xMax - 16 - 58, linkY - 1, 58, 26), "Cancel", new Color(1, 1, 1, 0.08f), alpha))
                    {
                        BotManager.CancelLink();
                        botGuard = "";
                        linking = null;
                    }
                    linkY += 28;
                    if (linking != null && guard)
                    {
                        float gw = card.width - 32 - 88;
                        BotField(new Rect(card.x + 16, linkY, gw, 38), "Steam Guard code", "gtm_bot_guard", ref botGuard, false);
                        if (Kit.Pill(new Rect(card.x + 16 + gw + 8, linkY + 1, 80, 36), "Send", new Color(1, 1, 1, 0.18f), alpha))
                        {
                            if (string.IsNullOrWhiteSpace(botGuard)) FlowNotice.Show("Type the Steam Guard code first");
                            else { BotManager.SendGuard(linking, botGuard); botGuard = ""; GUI.FocusControl(null); }
                        }
                        linkY += 46;
                    }
                }

                float sy = card.y + listY;
                Kit.Text(new Rect(card.x + 16, sy, card.width - 32, 20), "Use the Steam account already on your PC", 13, A(Color.white), bold: true);
                if (locals.Count == 0)
                    Kit.Text(new Rect(card.x + 16, sy + 24, card.width - 32, 20), "No saved Steam accounts found on this PC.", 11, A(Theme.SubText));
                for (int i = 0; i < locals.Count; i++)
                {
                    var acc = locals[i];
                    var row = new Rect(card.x + 16, sy + 26 + i * 40, card.width - 32, 34);
                    bool locked = acc.Current || acc.Added;
                    bool hover = !locked && row.Contains(Event.current.mousePosition);
                    Kit.Fill(row, A(new Color(1, 1, 1, locked ? 0.025f : hover ? 0.13f : 0.06f)), 10);
                    string title = string.IsNullOrEmpty(acc.Persona) || acc.Persona == acc.Username ? acc.Username : acc.Persona + "  (" + acc.Username + ")";
                    Color tc = locked ? new Color(1, 1, 1, 0.38f) : Color.white;
                    Kit.Text(new Rect(row.x + 12, row.y, row.width - 150, row.height), title, 13, A(tc), bold: true);
                    string badge = acc.Current ? "Currently using" : acc.Added ? "Already added" : "Select";
                    Color bc = acc.Current ? new Color(0.55f, 0.75f, 1f, locked ? 0.65f : 1f) : acc.Added ? new Color(1, 1, 1, 0.4f) : new Color(0.55f, 0.9f, 0.6f);
                    Kit.Text(new Rect(row.xMax - 140, row.y, 128, row.height), badge, 11, A(bc), bold: true, anchor: TextAnchor.MiddleRight);
                    if (!locked && Kit.Clicked(row))
                    {
                        botUser = acc.Username; botPass = ""; botPassFocus = true;
                        GUI.FocusControl(null);
                    }
                }
                by += cardH + gap * 1.6f;

                Kit.Text(new Rect(body.x, by, bw, 22), "All bots", 15, A(Color.white), bold: true);
                by += 30;
                float hw = (bw - 10) / 2f;
                int col = 0;
                void Row(string label, string sub, Action press, bool on = false)
                {
                    var rr = new Rect(body.x + (col % 2) * (hw + 10), by + (col / 2) * 66, hw, 58);
                    BotAction(rr, label, sub, press, on);
                    col++;
                }
                Row("Join Your Room", Game.InRoom ? "Room " + Game.RoomName + ". Full rooms wait for space." : "Join a room first", BotManager.JoinAll);
                Row("Leave room", "Every bot leaves your room", BotManager.LeaveAll);
                Row("Mount", "Spread bots around the map and copy your mic", BotManager.Mount);
                Row("Follow", "Pick a player for all bots to follow", () => OpenBotPick("follow", null));
                Row("Circle", "Pick a player for all bots to circle", () => OpenBotPick("circle", null));
                Row("Stack on head", "Pick a player for all bots to stack on", () => OpenBotPick("stack", null));
                Row("Stop moving", "All bots stop and stay still", () => { foreach (var b in BotManager.Bots) BotManager.ClearTarget(b); BotManager.MoveToAll(BotManager.MyPoint()); });
                bool allMic = BotManager.Bots.Count > 0 && BotManager.Bots.All(b => b.CopyMic);
                Row("Copy my microphone: " + (allMic ? "On" : "Off"), "Bots talk with your mic in real time", () => BotManager.SetMic(null, !allMic), allMic);
                Row("Text to speech (all)", "Type words. Every bot says them.", () => OpenBotPrompt("tts", null, "Say on all bots"));
                Row("Stop text to speech", "Stop all bots talking", () => BotManager.StopTts(null));
                Row("Play music (all)", "Pick a song from the Flow sound library", () => OpenBotPick("music", null));
                Row("Stop music (all)", "Stop music on every bot", () => BotManager.StopMusic(null));
                by += ((col + 1) / 2) * 66;
                return by - r.y + 20;
            }

            // Single bot
            var info = new Rect(body.x, by, bw, 96);
            Kit.Fill(info, A(new Color(1, 1, 1, 0.05f)), 16);
            Kit.Circle(new Rect(info.x + 16, info.y + 20, 12, 12), A(BotStatusColor(sel)));
            Kit.Text(new Rect(info.x + 38, info.y + 12, info.width - 150, 26), sel.Name, 20, A(Color.white), bold: true);
            Kit.Text(new Rect(info.x + 38, info.y + 38, info.width - 150, 20), BotManager.StatusText(sel), 13, A(Theme.SubText));
            Kit.Text(new Rect(info.x + 38, info.y + 60, info.width - 150, 18), "Steam: " + sel.Username + (string.IsNullOrEmpty(BotManager.ModeText(sel)) ? "" : "  ·  " + BotManager.ModeText(sel)) + (string.IsNullOrEmpty(sel.MusicName) ? "" : "  ·  Music: " + sel.MusicName), 11, A(Theme.SubText));
            if (Kit.Pill(new Rect(info.xMax - 116, info.y + 16, 100, 34), "< All Bots", new Color(1, 1, 1, 0.08f), alpha)) { selectedBotId = null; }
            if (sel.Status == "waiting") Kit.Text(new Rect(info.x, info.yMax + 4, bw, 20), "Room is full. This bot joins the instant a slot opens.", 12, A(Theme.On));
            by += 104;

            if (sel.Status == "guard")
                if (Kit.Pill(new Rect(body.x, by, 190, 34), "Enter Steam Guard code", new Color(1, 1, 1, 0.16f), alpha)) OpenBotPrompt("guard", sel.Id, "Steam Guard code");
            if (sel.Status == "guard") by += 42;

            float hw2 = (bw - 10) / 2f;
            int c2 = 0;
            void Act(string label, string sub, Action press, bool on = false)
            {
                var rr = new Rect(body.x + (c2 % 2) * (hw2 + 10), by + (c2 / 2) * 66, hw2, 58);
                BotAction(rr, label, sub, press, on);
                c2++;
            }
            Act("Rename", "Name: " + sel.Name, () => OpenBotPrompt("rename", sel.Id, "Bot name"));
            Act("Join Your Room", Game.InRoom ? "Room " + Game.RoomName + " · " + BotManager.StatusText(sel) : "Join a room first", () => BotManager.JoinYourRoom(sel));
            Act("Leave room", "This bot leaves your room", () => BotManager.Leave(sel));
            Act("Follow", "Pick a player to follow", () => OpenBotPick("follow", sel.Id));
            Act("Circle", "Pick a player to circle", () => OpenBotPick("circle", sel.Id));
            Act("Stack on head", "Pick a player to sit on", () => OpenBotPick("stack", sel.Id));
            Act("Point where I look", "Walk to the spot you are looking at", () => BotManager.MoveTo(sel, BotManager.LookPoint()));
            Act("Point at my position", "Walk to where you stand", () => BotManager.MoveTo(sel, BotManager.MyPoint()));
            Act("Stop moving", "Stop following and stay still", () => { BotManager.ClearTarget(sel); BotManager.MoveTo(sel, BotManager.MyPoint()); });
            Act("Copy my microphone: " + (sel.CopyMic ? "On" : "Off"), "The bot talks with your mic in real time", () => BotManager.SetMic(sel, !sel.CopyMic), sel.CopyMic);
            Act("Play music", "Pick a song from the Flow sound library", () => OpenBotPick("music", sel.Id));
            Act("Stop music", "Stop the music on this bot", () => BotManager.StopMusic(sel));
            Act("Text to speech", "Type words. The bot says them.", () => OpenBotPrompt("tts", sel.Id, "Say on " + sel.Name));
            Act("Stop text to speech", "Stop this bot talking", () => BotManager.StopTts(sel));
            Act("Remove account", "Unlink this Steam account from this PC", () => { BotManager.RemoveAccount(sel); selectedBotId = null; });
            by += ((c2 + 1) / 2) * 66;
            return by - r.y + 20;
        }

        private void BotField(Rect r, string label, string control, ref string value, bool password)
        {
            Kit.Fill(r, A(new Color(1, 1, 1, 0.08f)), 14);
            string v = value ?? "";
            var fr = new Rect(r.x + 10, r.y + 2, r.width - 20, r.height - 4);
            if (string.IsNullOrEmpty(v)) Kit.Text(new Rect(r.x + 12, r.y, r.width - 24, r.height), label, 12, A(Theme.SubText));
            GUI.SetNextControlName(control);
            value = GUI.TextField(fr, v, 80, Kit.Field(alpha));
        }

        /// <summary>Our own masked password box so it looks the same as the other fields.</summary>
        private void BotPassField(Rect r, string label, ref string value)
        {
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition);
            Kit.Fill(r, A(new Color(1, 1, 1, botPassFocus ? 0.14f : hover ? 0.1f : 0.08f)), 14);
            if (botPassFocus) Kit.Outline(r, A(new Color(1, 1, 1, 0.3f)), 14);

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (r.Contains(e.mousePosition))
                {
                    botPassFocus = true;
                    GUI.FocusControl(null);
                    e.Use();
                }
                else if (botPassFocus) botPassFocus = false;
            }
                        if (botPassFocus && e.type == EventType.KeyDown)
            {
                if ((e.control || e.command) && e.keyCode == KeyCode.V)
                {
                    // Paste from the clipboard, e.g. from a password manager.
                    string paste = GUIUtility.systemCopyBuffer ?? "";
                    foreach (char ch in paste)
                        if (!char.IsControl(ch) && value.Length < 80) value += ch;
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Backspace)
                {
                    if (value.Length > 0) value = value.Substring(0, value.Length - 1);
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Tab)
                {
                    botPassFocus = false;
                    e.Use();
                }
                else if (e.character != '\0' && !char.IsControl(e.character) && value.Length < 80)
                {
                    value += e.character;
                    e.Use();
                }
            }
            if (string.IsNullOrEmpty(value))
                Kit.Text(new Rect(r.x + 12, r.y, r.width - 24, r.height), label, 12, A(Theme.SubText));
            else
                Kit.Text(new Rect(r.x + 12, r.y, r.width - 24, r.height), new string('\u2022', value.Length) + (botPassFocus ? "|" : ""), 14, A(Color.white));
        }

        private void BotAction(Rect r, string label, string sub, Action press, bool on)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            Kit.Fill(r, A(new Color(1, 1, 1, on ? 0.2f : hover ? 0.11f : 0.06f)), 14);
            Kit.Text(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), label, 14, A(Color.white), bold: true);
            if (!string.IsNullOrEmpty(sub)) Kit.Text(new Rect(r.x + 14, r.y + 28, r.width - 28, 26), sub, 11, A(Theme.SubText), wrap: true, anchor: TextAnchor.UpperLeft);
            if (Kit.Clicked(r)) press?.Invoke();
        }

        private static Color BotStatusColor(BotAccount b)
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

        private void OpenBotPrompt(string kind, string botId, string title)
        {
            botPromptKind = kind; botPromptBotId = botId; botPromptText = "";
            botPick = null; contentScroll = 0;
            if (kind == "tts" || kind == "rename") botPromptTitle = title;
        }
        private string botPromptTitle = "";

        private float DrawBotPrompt(Rect r)
        {
            Kit.Text(new Rect(r.x, r.y, r.width, 24), botPromptTitle, 16, A(Color.white), bold: true);
            var f = new Rect(r.x, r.y + 36, r.width, 42);
            Kit.Fill(f, A(new Color(1, 1, 1, 0.1f)), 16);
            GUI.SetNextControlName("gtm_bot_text");
            botPromptText = GUI.TextField(new Rect(f.x + 14, f.y + 4, f.width - 28, f.height - 8), botPromptText ?? "", botPromptKind == "rename" ? 12 : botPromptKind == "guard" ? 10 : 140, Kit.Field(alpha));
            if (Kit.Pill(new Rect(r.x, r.y + 90, 110, 36), "Apply", new Color(1, 1, 1, 0.18f), alpha))
            {
                var b = string.IsNullOrEmpty(botPromptBotId) ? null : BotManager.Find(botPromptBotId);
                string t = botPromptText.Trim();
                if (botPromptKind == "rename" && b != null) BotManager.Rename(b, t);
                else if (botPromptKind == "tts") BotManager.Say(b, t);
                else if (botPromptKind == "guard" && b != null) BotManager.SendGuard(b, t);
                botPromptKind = null;
                GUI.FocusControl(null);
            }
            if (Kit.Pill(new Rect(r.x + 122, r.y + 90, 110, 36), "Cancel", new Color(1, 1, 1, 0.08f), alpha)) { botPromptKind = null; GUI.FocusControl(null); }
            return 150;
        }

        private void OpenBotPick(string mode, string botId)
        {
            botPick = mode; botPickBotId = botId; botPromptKind = null; contentScroll = 0;
        }

        private float DrawBotPicker(Rect r)
        {
            var b = string.IsNullOrEmpty(botPickBotId) ? null : BotManager.Find(botPickBotId);
            string title = botPick == "music" ? "Play music on " + (b != null ? b.Name : "all bots")
                : (botPick == "follow" ? "Follow" : botPick == "circle" ? "Circle" : "Stack on") + " — " + (b != null ? b.Name : "all bots");
            Kit.Text(new Rect(r.x, r.y, r.width - 110, 30), title, 16, A(Color.white), bold: true);
            if (Kit.Pill(new Rect(r.xMax - 100, r.y, 100, 32), "< Back", new Color(1, 1, 1, 0.08f), alpha)) { botPick = null; return 50; }
            float y = r.y + 44;
            if (botPick == "music")
            {
                var songs = BotManager.MusicChoices();
                if (songs.Count == 0) Kit.Text(new Rect(r.x, y, r.width, 24), "No sounds in the Flow library yet.", 13, A(Theme.SubText));
                foreach (var s in songs)
                {
                    var ss = s;
                    if (y > r.y + 1400) break;
                    var row = new Rect(r.x, y, r.width, 38);
                    bool hover = row.Contains(Event.current.mousePosition);
                    Kit.Fill(row, A(new Color(1, 1, 1, hover ? 0.12f : 0.05f)), 12);
                    Kit.Text(new Rect(row.x + 14, row.y, row.width - 140, 38), ss.Name, 13, A(Color.white), bold: true);
                    Kit.Text(new Rect(row.xMax - 120, row.y, 106, 38), string.IsNullOrEmpty(ss.Path) ? "Library" : "My sounds", 11, A(Theme.SubText), anchor: TextAnchor.MiddleRight);
                    if (Kit.Clicked(row)) { BotManager.PlayMusic(b, ss); botPick = null; }
                    y += 44;
                }
                return y - r.y + 10;
            }
            foreach (var p in Game.GetPlayers())
            {
                var pp = p;
                var row = new Rect(r.x, y, r.width, 44);
                bool hover = row.Contains(Event.current.mousePosition);
                Kit.Fill(row, A(new Color(1, 1, 1, hover ? 0.12f : 0.05f)), 14);
                Kit.Face(new Rect(row.x + 8, row.y + 5, 34, 34), pp, alpha);
                Kit.Text(new Rect(row.x + 52, row.y, row.width - 160, 44), pp.Name + (pp.IsLocal ? " (you)" : ""), 14, A(Color.white), bold: true);
                Kit.Text(new Rect(row.xMax - 100, row.y, 86, 44), pp.Platform, 11, A(Theme.SubText), anchor: TextAnchor.MiddleRight);
                if (Kit.Clicked(row))
                {
                    if (b != null) BotManager.SetTarget(b, botPick, pp.Actor);
                    else BotManager.SetTargetAll(botPick, pp.Actor);
                    botPick = null;
                }
                y += 50;
            }
            if (Game.GetPlayers().Count == 0) Kit.Text(new Rect(r.x, y, r.width, 24), "No players found.", 13, A(Theme.SubText));
            return y - r.y + 10;
        }

        private float DrawPlayers(Rect r)
        {
            if (selectedPlayer.HasValue) return DrawPlayerDetail(r, selectedPlayer.Value);

            var players = Game.GetPlayers();
            if (players.Count == 0) { Kit.Text(new Rect(r.x, r.y + 30, r.width, 30), "No players", 15, A(Theme.SubText), anchor: TextAnchor.MiddleCenter); return 100; }

            const int cols = 2;
            const float gap = 12, h = 78;
            float w = (r.width - gap) / cols;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                var card = new Rect(r.x + (i % cols) * (w + gap), r.y + (i / cols) * (h + gap), w, h);
                bool hover = card.Contains(Event.current.mousePosition);
                Kit.Fill(card, A(new Color(1, 1, 1, hover ? 0.11f : 0.06f)), 16);
                Kit.Face(new Rect(card.x + 12, card.y + 12, 54, 54), p, alpha);
                Kit.Text(new Rect(card.x + 80, card.y + 17, w - 190, 22), p.Name + (p.IsLocal ? " (you)" : ""), 15, A(Color.white), bold: true);
                Kit.Text(new Rect(card.x + 80, card.y + 40, w - 190, 20), p.IsMaster ? "Room host" : "Player", 12, A(Theme.SubText));

                var pill = new Rect(card.xMax - 104, card.y + 24, 88, 30);
                Kit.Fill(pill, A(new Color(1, 1, 1, 0.1f)), 15);
                Kit.Text(pill, p.Platform, 12, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);

                if (Kit.Clicked(card)) selectedPlayer = p;
            }
            return Mathf.CeilToInt(players.Count / (float)cols) * (h + gap);
        }

        private float DrawPlayerDetail(Rect r, PlayerInfo p)
        {
            // Refresh the info (colour can change) but keep the same person.
            foreach (var q in Game.GetPlayers()) if (q.Actor == p.Actor) { p = q; break; }

            if (Kit.Pill(new Rect(r.x, r.y, 90, 34), "< Back", new Color(1, 1, 1, 0.08f), alpha)) { selectedPlayer = null; return 60; }

            var card = new Rect(r.x, r.y + 46, r.width, 172);
            Kit.Fill(card, A(new Color(1, 1, 1, 0.06f)), 18);
            Kit.Face(new Rect(card.x + 18, card.y + 18, 136, 136), p, alpha);
            float tx = card.x + 176;
            Kit.Text(new Rect(tx, card.y + 18, card.width - 190, 34), p.Name + (p.IsLocal ? " (you)" : ""), 26, A(Color.white), bold: true);
            Kit.Text(new Rect(tx, card.y + 52, card.width - 190, 20), p.IsMaster ? "Room host" : "Player", 13, A(Theme.SubText));

            // Actions
            float by = card.y + 118, bx = tx;
            if (Kit.IconPill(new Rect(bx, by, 126, 36), IconKind.Copy, "Copy colour", alpha)) Game.Copy(p.ColourCode);
            bx += 134;
            if (Kit.IconPill(new Rect(bx, by, 132, 36), IconKind.Copy, "Copy user ID", alpha)) Game.Copy(p.UserId);
            bx += 140;
            if (!p.IsLocal && Kit.IconPill(new Rect(bx, by, 140, 36), IconKind.Eye, PlayerViews.IsSpectating(p) ? "Stop spectating" : "Spectate", alpha, PlayerViews.IsSpectating(p)))
                PlayerViews.ToggleSpectate(p);
            bx += 148;
            if (!p.IsLocal)
            {
                bool tracking = PlayerTracker.IsTracking(p.UserId);
                if (Kit.IconPill(new Rect(bx, by, 150, 36), IconKind.Players, tracking ? "Stop tracking" : "Track player", alpha, tracking))
                {
                    if (tracking) PlayerTracker.Untrack(p.UserId); else PlayerTracker.Track(p.UserId, p.Name);
                }
            }

            // Details grid
            var info = new (string, string)[]
            {
                ("User ID", string.IsNullOrEmpty(p.UserId) ? "-" : p.UserId),
                ("Platform", p.Platform),
                ("Colour", p.ColourCode),
                ("Actor number", p.Actor < 0 ? "-" : p.Actor.ToString()),
                ("Room host", p.IsMaster ? "Yes" : "No"),
                ("Room", Game.InRoom ? Game.RoomName : "Offline"),
            };
            float gy = card.yMax + 14, gw = (r.width - 12) / 2f;
            for (int i = 0; i < info.Length; i++)
            {
                var cell = new Rect(r.x + (i % 2) * (gw + 12), gy + (i / 2) * 58, gw, 50);
                Kit.Fill(cell, A(new Color(1, 1, 1, 0.05f)), 12);
                Kit.Text(new Rect(cell.x + 14, cell.y + 6, cell.width - 28, 16), info[i].Item1, 11, A(Theme.SubText));
                Kit.Text(new Rect(cell.x + 14, cell.y + 22, cell.width - 28, 22), info[i].Item2, 14, A(Color.white), bold: true);
                if (info[i].Item1 == "Colour") Kit.Fill(new Rect(cell.xMax - 34, cell.y + 13, 22, 24), A(p.Color), 5);
            }
            float y = gy + 3 * 58 + 6;

            var tex = PlayerViews.SpectateTexture;
            if (tex != null && PlayerViews.IsSpectating(p))
            {
                float vw = Mathf.Min(r.width, 560), vh = vw * 9f / 16f;
                var view = new Rect(r.x, y, vw, vh);
                if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(view, tex, ScaleMode.ScaleAndCrop, false, 0, new Color(1, 1, 1, alpha), 0, 14);
                y += vh + 10;
            }
            return y - r.y;
        }

        /// <summary>Soundboard: square pads with an icon, not the mod cards.</summary>
        private float DrawPads(Rect r, List<MenuButton> buttons)
        {
            if (buttons.Count == 0)
            {
                Kit.Text(new Rect(r.x, r.y + 30, r.width, 30), "Nothing here yet", 15, A(Theme.SubText), anchor: TextAnchor.MiddleCenter);
                return 100;
            }
            const int cols = 5;
            const float gap = 12, h = 118;
            float w = (r.width - gap * (cols - 1)) / cols;
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                var pad = new Rect(r.x + (i % cols) * (w + gap), r.y + (i / cols) * (h + gap), w, h);
                bool hover = pad.Contains(Event.current.mousePosition);
                bool flash = b == flashed && Time.unscaledTime < flashUntil;
                bool active = b.Active;
                Kit.Fill(pad, A(new Color(1, 1, 1, flash ? 0.28f : active ? 0.22f : hover ? 0.1f : 0.05f)), 18);

                var icon = b.IsFolder ? IconKind.Folder : b.Name.StartsWith("Stop") ? IconKind.Stop : b.Name.StartsWith("Reload") ? IconKind.Refresh
                    : b.Name.StartsWith("Open") ? IconKind.Folder : active ? IconKind.Stop : IconKind.Sound;
                var circle = new Rect(pad.center.x - 22, pad.y + 16, 44, 44);
                Kit.Fill(circle, A(new Color(1, 1, 1, active ? 0.25f : 0.08f)), 22);
                Kit.NavIcon(new Rect(circle.x + 12, circle.y + 12, 20, 20), icon, A(Color.white));
                Kit.Text(new Rect(pad.x + 8, pad.y + 66, pad.width - 16, 22), b.Label, 13, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);
                string small = active ? "Playing" : b.IsFolder ? b.Description : b.Description;
                Kit.Text(new Rect(pad.x + 8, pad.y + 88, pad.width - 16, 18), small, 11, A(Theme.SubText), anchor: TextAnchor.MiddleCenter);
                if (b.Favourite) Kit.NavIcon(new Rect(pad.xMax - 22, pad.y + 10, 12, 12), IconKind.Favourites, A(Theme.Star));

                if (!b.IsFolder && Kit.Clicked(pad, 1)) settingsFor = settingsFor == b ? null : b;
                else if (b.CanFavourite && Kit.Clicked(pad, 2)) b.ToggleFavourite();
                else if (Kit.Clicked(pad))
                {
                    flashed = b;
                    flashUntil = Time.unscaledTime + 0.15f;
                    if (b.IsFolder) { folders.Add(b); contentScroll = 0; }
                    else PressButton(b);
                }
            }
            return Mathf.CeilToInt(buttons.Count / (float)cols) * (h + gap);
        }

        /// <summary>Settings: one long list with section headings and a control on each row.</summary>
        private float DrawGunSettings(Rect r, float y)
        {
            Kit.Text(new Rect(r.x + 4, y, r.width, 22), "GUN", 11, A(Theme.SubText), bold: true);
            y += 26;

            // Thickness slider
            var card = new Rect(r.x, y, r.width, 52);
            Kit.Fill(card, A(new Color(1, 1, 1, 0.05f)), 14);
            Kit.Text(new Rect(card.x + 16, card.y + 6, 210, 18), "Gun line thickness", 14, A(Color.white), bold: true);
            Kit.Text(new Rect(card.x + 16, card.y + 27, 210, 16), "Drag the slider to change it.", 11, A(Theme.SubText));
            float bx = card.x + 236, bw = Mathf.Max(70f, card.width - 236 - 72), by = card.y + 26;
            Kit.Fill(new Rect(bx, by - 4, bw, 8), A(new Color(1, 1, 1, 0.16f)), 4);
            float t = Mathf.InverseLerp(0.2f, 2f, GunSettings.Thickness);
            Kit.Fill(new Rect(bx, by - 4, Mathf.Max(8f, bw * t), 8), A(new Color(0.55f, 0.75f, 1f, 0.95f)), 4);
            Kit.Circle(new Rect(bx + bw * t - 9, by - 9, 18, 18), A(Color.white));
            Kit.Text(new Rect(card.xMax - 64, card.y, 50, 52), GunSettings.Thickness.ToString("0.0"), 14, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);
            var e = Event.current;
            var hitBar = new Rect(bx - 6, by - 14, bw + 12, 28);
            if (e.type == EventType.MouseDown && e.button == 0 && hitBar.Contains(e.mousePosition))
            {
                gunSliderDrag = true;
                GUI.FocusControl(null);
                e.Use();
            }
            if (gunSliderDrag && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown))
            {
                float nt = Mathf.InverseLerp(bx, bx + bw, e.mousePosition.x);
                GunSettings.Thickness = Mathf.Round(Mathf.Lerp(0.2f, 2f, nt) * 10f) / 10f;
                e.Use();
            }
            if (e.type == EventType.MouseUp && gunSliderDrag) { gunSliderDrag = false; e.Use(); }
            y += 58;

            // Ball size slider
            var card2 = new Rect(r.x, y, r.width, 52);
            Kit.Fill(card2, A(new Color(1, 1, 1, 0.05f)), 14);
            Kit.Text(new Rect(card2.x + 16, card2.y + 6, 210, 18), "Gun ball size", 14, A(Color.white), bold: true);
            Kit.Text(new Rect(card2.x + 16, card2.y + 27, 210, 16), "Ball at the mouse. Drag to change.", 11, A(Theme.SubText));
            float bx2 = card2.x + 236, bw2 = Mathf.Max(70f, card2.width - 236 - 72), by2 = card2.y + 26;
            Kit.Fill(new Rect(bx2, by2 - 4, bw2, 8), A(new Color(1, 1, 1, 0.16f)), 4);
            float tm = Mathf.InverseLerp(0.01f, 0.15f, GunSettings.MarkerSize);
            Kit.Fill(new Rect(bx2, by2 - 4, Mathf.Max(8f, bw2 * tm), 8), A(new Color(0.55f, 0.75f, 1f, 0.95f)), 4);
            Kit.Circle(new Rect(bx2 + bw2 * tm - 9, by2 - 9, 18, 18), A(Color.white));
            Kit.Text(new Rect(card2.xMax - 64, card2.y, 50, 52), (GunSettings.MarkerSize * 100f).ToString("0") + " cm", 12, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);
            var hitBar2 = new Rect(bx2 - 6, by2 - 14, bw2 + 12, 28);
            if (e.type == EventType.MouseDown && e.button == 0 && hitBar2.Contains(e.mousePosition))
            {
                gunMarkerDrag = true;
                GUI.FocusControl(null);
                e.Use();
            }
            if (gunMarkerDrag && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown))
            {
                float nm = Mathf.InverseLerp(bx2, bx2 + bw2, e.mousePosition.x);
                GunSettings.MarkerSize = Mathf.Round(Mathf.Lerp(0.01f, 0.15f, nm) * 200f) / 200f;
                e.Use();
            }
            if (e.type == EventType.MouseUp && gunMarkerDrag) { gunMarkerDrag = false; e.Use(); }
            y += 62;

            // Gun type buttons
            const int cols = 4;
            const float gap = 8f, bh = 34f;
            float bwid = (r.width - gap * (cols - 1)) / cols;
            for (int i = 0; i < GunSettings.TypeNames.Length; i++)
            {
                var b = new Rect(r.x + (i % cols) * (bwid + gap), y + (i / cols) * (bh + 8f), bwid, bh);
                bool on = (int)GunSettings.Current == i;
                if (Kit.Pill(b, GunSettings.TypeNames[i], on ? new Color(1, 1, 1, 0.26f) : new Color(1, 1, 1, 0.07f), alpha, bold: on))
                    GunSettings.Current = (ConsoleCore.Libs.GunType)i;
            }
            int rows = Mathf.CeilToInt(GunSettings.TypeNames.Length / (float)cols);
            y += rows * (bh + 8f) + 8f;
            return y;
        }

        private float DrawSettingsList(Rect r)
        {
            float y = r.y;
            y = DrawGunSettings(r, y);
            foreach (var sub in category.Subs)
            {
                if (sub.Name == "Gun") continue;   // drawn above with the slider and type buttons
                Kit.Text(new Rect(r.x + 4, y, r.width, 22), sub.Name.ToUpperInvariant(), 11, A(Theme.SubText), bold: true);
                y += 26;
                var group = new Rect(r.x, y, r.width, sub.Buttons.Count * 54);
                Kit.Fill(group, A(new Color(1, 1, 1, 0.05f)), 14);
                for (int i = 0; i < sub.Buttons.Count; i++)
                {
                    var b = sub.Buttons[i];
                    var row = new Rect(r.x, y, r.width, 54);
                    if (i > 0) Kit.Fill(new Rect(row.x + 16, row.y, row.width - 32, 1), A(new Color(1, 1, 1, 0.07f)), 0);
                    bool hover = row.Contains(Event.current.mousePosition);
                    if (hover && !b.IsSettingRow) Kit.Fill(row, A(new Color(1, 1, 1, 0.05f)), 14);
                    Kit.Text(new Rect(row.x + 16, row.y + 8, row.width * 0.55f, 20), b.Name, 14, A(Color.white), bold: true);
                    Kit.Text(new Rect(row.x + 16, row.y + 28, row.width * 0.6f, 18), b.Description, 11, A(Theme.SubText));
                    SettingControl(row, b);
                    y += 54;
                }
                y += 16;
            }
            return y - r.y;
        }

        private void SettingControl(Rect row, MenuButton b)
        {
            float cy = row.y + 11;
            if (!b.IsSettingRow)
            {
                Kit.NavIcon(new Rect(row.xMax - 32, row.y + 19, 16, 16), IconKind.ChevronRight, A(Theme.SubText));
                if (Kit.Clicked(row)) PressButton(b);
                return;
            }
            var st = b.Row;
            switch (st.Kind)
            {
                case SettingKind.Toggle:
                {
                    bool on = st.IsOn;
                    var t = new Rect(row.xMax - 76, cy + 2, 56, 28);
                    Kit.Fill(t, A(new Color(1, 1, 1, on ? 0.55f : 0.12f)), 14);
                    Kit.Circle(new Rect(on ? t.xMax - 25 : t.x + 3, t.y + 3, 22, 22), A(on ? new Color(0.12f, 0.13f, 0.17f) : new Color(1, 1, 1, 0.8f)));
                    if (Kit.Clicked(row)) st.Cycle();
                    break;
                }
                case SettingKind.Number:
                    if (Kit.IconPill(new Rect(row.xMax - 52, cy, 32, 32), IconKind.None, "+", alpha)) st.Nudge(1);
                    Kit.Text(new Rect(row.xMax - 126, cy, 70, 32), st.Display, 14, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);
                    if (Kit.IconPill(new Rect(row.xMax - 162, cy, 32, 32), IconKind.None, "-", alpha)) st.Nudge(-1);
                    break;
                default:
                    if (Kit.IconPill(new Rect(row.xMax - 52, cy, 32, 32), IconKind.ChevronRight, "", alpha)) st.Nudge(1);
                    Kit.Text(new Rect(row.xMax - 196, cy, 140, 32), st.Display, 13, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);
                    if (Kit.IconPill(new Rect(row.xMax - 232, cy, 32, 32), IconKind.ChevronLeft, "", alpha)) st.Nudge(-1);
                    break;
            }
        }

        private float DrawDashboard(Rect r)
        {
            string lobby = !Game.InRoom ? "Offline" : Game.InPrivateRoom ? "Private" : "Public";
            string fps = Mathf.RoundToInt(1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f)).ToString();
            var stats = new[] { ("Room", Game.InRoom ? Game.RoomName : "-"), ("Lobby", lobby), ("Players", Game.PlayerCount.ToString()), ("FPS", fps) };

            const float gap = 12;
            float tw = (r.width - gap * 3) / 4;
            for (int i = 0; i < 4; i++)
            {
                var tile = new Rect(r.x + i * (tw + gap), r.y, tw, 92);
                Kit.Fill(tile, A(new Color(1, 1, 1, 0.06f)), 16);
                Kit.Text(new Rect(tile.x + 16, tile.y + 14, tile.width - 24, 18), stats[i].Item1, 12, A(Theme.SubText));
                Kit.Text(new Rect(tile.x + 16, tile.y + 36, tile.width - 24, 40), stats[i].Item2, 24, A(Color.white), bold: true);
            }

            float y = r.y + 92 + 24;

            // Favourite mods only appears when there is at least one favourite. No "Mods on", no Quick actions.
            var favs = MenuRegistry.AllButtons.Where(b => b.Favourite && !b.IsFolder).ToList();
            if (favs.Count > 0)
            {
                Kit.Text(new Rect(r.x, y, r.width, 24), "Favourite mods", 16, A(Color.white), bold: true);
                float fy = y + 32, fgap = 10f, fw = (r.width - fgap) / 2f, fh = 48f;
                for (int i = 0; i < favs.Count; i++)
                {
                    var b = favs[i];
                    var row = new Rect(r.x + (i % 2) * (fw + fgap), fy + (i / 2) * (fh + 8f), fw, fh);
                    bool hover = row.Contains(Event.current.mousePosition);
                    Kit.Fill(row, A(new Color(1, 1, 1, b.Active ? 0.16f : hover ? 0.11f : 0.06f)), 14);
                    float tr = row.xMax - 56f;
                    Kit.Text(new Rect(row.x + 16, row.y, tr - row.x - 16, row.height), b.Label, 14, A(Color.white), bold: true);
                    if (b.Active) Kit.Text(new Rect(row.xMax - 50, row.y, 38, row.height), "ON", 11, A(new Color(1, 1, 1, 0.75f)), bold: true, anchor: TextAnchor.MiddleRight);
                    if (Kit.Clicked(row)) b.Press();
                }
                int frows = Mathf.CeilToInt(favs.Count / 2f);
                y = fy + frows * (fh + 8f) + 8f;
            }

            float sy = y + 8;
            Kit.Text(new Rect(r.x, sy, r.width, 24), "Room & player", 16, A(Color.white), bold: true);
            float ry = sy + 32;
            float halfW = (r.width - gap) / 2f;
            const float cardH = 172f, nameH = 92f, modeH = 158f;

            // Colour code card
            var cc = new Rect(r.x, ry, halfW, cardH);
            Kit.Fill(cc, A(new Color(1, 1, 1, 0.05f)), 16);
            Kit.Text(new Rect(cc.x + 14, cc.y + 10, cc.width - 28, 18), "Colour code", 12, A(Theme.SubText));
            if (colorInput == null)
            {
                var rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                Color c = rig != null ? rig.playerColor : Color.white;
                colorInput = $"{Mathf.RoundToInt(Mathf.Clamp01(c.r) * 9f)} {Mathf.RoundToInt(Mathf.Clamp01(c.g) * 9f)} {Mathf.RoundToInt(Mathf.Clamp01(c.b) * 9f)}";
            }
            var cf = new Rect(cc.x + 14, cc.y + 34, cc.width - 28 - 92, 36);
            Kit.Fill(cf, A(new Color(1, 1, 1, 0.08f)), 14);
            GUI.SetNextControlName("gtm_color");
            colorInput = GUI.TextField(new Rect(cf.x + 12, cf.y + 2, cf.width - 20, cf.height - 4), colorInput, 8, Kit.Field(alpha));
            if (Kit.Pill(new Rect(cc.xMax - 14 - 84, cc.y + 34, 84, 36), "Apply", new Color(1, 1, 1, 0.14f), alpha)) ApplyColorCode();
            Kit.Text(new Rect(cc.x + 14, cc.y + 78, cc.width - 28, 36), "Type 3 digits (0-9) for red, green and blue.", 11, A(Theme.SubText), wrap: true, anchor: TextAnchor.UpperLeft);

            // Join room card
            var jc = new Rect(r.x + halfW + gap, ry, halfW, cardH);
            Kit.Fill(jc, A(new Color(1, 1, 1, 0.05f)), 16);
            Kit.Text(new Rect(jc.x + 14, jc.y + 10, jc.width - 28, 18), "Join a room", 12, A(Theme.SubText));
            var rf = new Rect(jc.x + 14, jc.y + 34, jc.width - 28 - 92, 36);
            Kit.Fill(rf, A(new Color(1, 1, 1, 0.08f)), 14);
            GUI.SetNextControlName("gtm_room");
            if (string.IsNullOrEmpty(roomInput) && !Typing) Kit.Text(new Rect(rf.x + 12, rf.y, rf.width - 20, rf.height), "Room code", 13, A(Theme.SubText));
            roomInput = GUI.TextField(new Rect(rf.x + 12, rf.y + 2, rf.width - 20, rf.height - 4), roomInput, 24, Kit.Field(alpha));
            if (Kit.Pill(new Rect(jc.xMax - 14 - 84, jc.y + 34, 84, 36), "Join", new Color(1, 1, 1, 0.14f), alpha)) JoinTypedRoom();
            float jbw = (jc.width - 28 - 8) / 2f;
            if (Kit.Pill(new Rect(jc.x + 14, jc.y + 78, jbw, 34), "Join public", new Color(1, 1, 1, 0.14f), alpha)) SocialMenu.JoinPublicRoom();
            if (Kit.Pill(new Rect(jc.x + 14 + jbw + 8, jc.y + 78, jbw, 34), "Join this code", new Color(1, 1, 1, 0.08f), alpha)) JoinTypedRoom();
            Kit.Text(new Rect(jc.x + 14, jc.y + 118, jc.width - 28, 36), Game.InRoom ? "Now in: " + Game.RoomName : "Not in a room", 11, A(Theme.SubText), wrap: true, anchor: TextAnchor.UpperLeft);

            // Your name card
            var nc = new Rect(r.x, ry + cardH + gap, r.width, nameH);
            Kit.Fill(nc, A(new Color(1, 1, 1, 0.05f)), 16);
            Kit.Text(new Rect(nc.x + 14, nc.y + 10, nc.width - 28, 18), "Your name", 12, A(Theme.SubText));
            if (nameInput == null)
            {
                var rig = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                nameInput = rig != null && !string.IsNullOrEmpty(rig.playerNameVisible) ? rig.playerNameVisible : PlayerPrefs.GetString("playerName", NetworkSystem.Instance != null ? NetworkSystem.Instance.GetMyNickName() : "");
            }
            var nf = new Rect(nc.x + 14, nc.y + 34, nc.width - 28 - 92, 36);
            Kit.Fill(nf, A(new Color(1, 1, 1, 0.08f)), 14);
            GUI.SetNextControlName("gtm_name");
            if (string.IsNullOrEmpty(nameInput)) Kit.Text(new Rect(nf.x + 12, nf.y, nf.width - 20, nf.height), "Name", 13, A(Theme.SubText));
            nameInput = GUI.TextField(new Rect(nf.x + 12, nf.y + 2, nf.width - 20, nf.height - 4), nameInput, 20, Kit.Field(alpha));
            if (Kit.Pill(new Rect(nc.xMax - 14 - 84, nc.y + 34, 84, 36), "Apply", new Color(1, 1, 1, 0.14f), alpha)) ApplyName();
            Kit.Text(new Rect(nc.x + 14, nc.y + 76, nc.width - 28, 16), "Caps and symbols are allowed.", 11, A(Theme.SubText));

            // Game mode card: four main modes on top, super versions under Casual and Infection.
            var mc = new Rect(r.x, ry + cardH + gap + nameH + gap, r.width, modeH);
            Kit.Fill(mc, A(new Color(1, 1, 1, 0.05f)), 16);
            Kit.Text(new Rect(mc.x + 16, mc.y + 14, 120, 20), "Game mode", 13, A(Theme.SubText));
            string curMode = CurrentGameMode();
            if (!string.IsNullOrEmpty(curMode)) Kit.Text(new Rect(mc.x + 120, mc.y + 14, mc.width - 136, 20), "Now: " + curMode, 13, A(Theme.SubText), anchor: TextAnchor.MiddleRight);
            const int mcCols = 4;
            float mbw = (mc.width - 32 - (mcCols - 1) * 10) / mcCols, mbh = 40;
            for (int i = 0; i < GameModes.Length; i++)
            {
                var b = new Rect(mc.x + 16 + (i % mcCols) * (mbw + 10), mc.y + 46 + (i / mcCols) * (mbh + 10), mbw, mbh);
                bool isOn = string.Equals(curMode, GameModes[i][1], StringComparison.OrdinalIgnoreCase);
                if (Kit.Pill(b, GameModes[i][0], isOn ? new Color(1, 1, 1, 0.24f) : new Color(1, 1, 1, 0.08f), alpha, bold: isOn)) SetGameMode(GameModes[i][1]);
            }
            for (int i = 0; i < SuperGameModes.Length; i++)
            {
                var b = new Rect(mc.x + 16 + i * (mbw + 10), mc.y + 46 + mbh + 8, mbw, 34);
                bool isOn = string.Equals(curMode, SuperGameModes[i][1], StringComparison.OrdinalIgnoreCase);
                if (Kit.Pill(b, SuperGameModes[i][0], isOn ? new Color(0.55f, 0.75f, 1f, 0.30f) : new Color(1, 1, 1, 0.06f), alpha, bold: isOn)) SetGameMode(SuperGameModes[i][1]);
            }

            // Text to speech card: type words, press Speak. Others hear it through your voice when in a room.
            float ty = ry + cardH + gap + nameH + gap + modeH + gap;
            var tc = new Rect(r.x, ty, r.width, 128f);
            Kit.Fill(tc, A(new Color(0.35f, 0.62f, 1f, 0.07f)), 16);
            Kit.Outline(tc, A(new Color(0.45f, 0.70f, 1f, 0.22f)), 16);
            Kit.Text(new Rect(tc.x + 16, tc.y + 12, 220, 20), "Text to speech", 14, A(Color.white), bold: true);
            bool speaking = TextToSpeech.Speaking;
            string ttsState = TextToSpeech.Status;
            Color stateCol = speaking ? new Color(0.55f, 0.80f, 1f) : ttsState.StartsWith("TTS failed") || ttsState.StartsWith("Type") ? new Color(1f, 0.55f, 0.5f) : Theme.SubText;
            Kit.Text(new Rect(tc.xMax - 316, tc.y + 12, 300, 20), ttsState, 12, A(stateCol), anchor: TextAnchor.MiddleRight);
            var tf = new Rect(tc.x + 16, tc.y + 42, tc.width - 32 - 100, 40);
            Kit.Fill(tf, A(new Color(1, 1, 1, 0.09f)), 14);
            GUI.SetNextControlName("gtm_tts");
            if (string.IsNullOrEmpty(ttsInput)) Kit.Text(new Rect(tf.x + 12, tf.y, tf.width - 20, tf.height), "Type words to speak...", 13, A(Theme.SubText));
            ttsInput = GUI.TextField(new Rect(tf.x + 12, tf.y + 2, tf.width - 20, tf.height - 4), ttsInput, 240, Kit.Field(alpha));
            if (Kit.Pill(new Rect(tc.xMax - 16 - 88, tc.y + 42, 88, 40), "Speak", new Color(0.30f, 0.58f, 1f, 0.85f), alpha, bold: true))
            {
                TextToSpeech.Speak(ttsInput);
                Event.current.Use();
            }
            if (speaking && Kit.Pill(new Rect(tc.xMax - 16 - 88 - 8 - 76, tc.y + 42, 76, 40), "Stop", new Color(1, 1, 1, 0.14f), alpha))
            {
                TextToSpeech.Stop();
                Event.current.Use();
            }
            Kit.Text(new Rect(tc.x + 16, tc.y + 90, tc.width - 32, 18), Game.InRoom && MenuSettings.SoundThroughVoice ? "Plays through your voice chat so players in the room hear it." : "Plays on your speakers. In a room it goes through your voice chat.", 11, A(Theme.SubText));

            return tc.yMax + 12 - r.y;
        }

        private void ApplyName()
        {
            string name = (nameInput ?? "").Trim();
            if (name.Length == 0) { FlowNotice.Show("Type a name first"); return; }
            if (name.Length > 20) name = name.Substring(0, 20);
            try
            {
                var comp = GorillaNetworking.GorillaComputer.instance;
                if (comp != null) { comp.currentName = name; comp.savedName = name; }
                if (NetworkSystem.Instance != null) NetworkSystem.Instance.SetMyNickName(name);
                if (Photon.Pun.PhotonNetwork.LocalPlayer != null) Photon.Pun.PhotonNetwork.LocalPlayer.NickName = name;
                PlayerPrefs.SetString("playerName", name);
                PlayerPrefs.Save();
                VRRig rig = null;
                try { if (VRRigCache.Instance != null && VRRigCache.Instance.localRig != null) rig = VRRigCache.Instance.localRig.Rig; } catch { }
                if (rig == null && GorillaTagger.Instance != null) rig = GorillaTagger.Instance.offlineVRRig;
                if (rig != null)
                {
                    rig.UpdateName();
                    rig.SetNameTagText(name);
                    if (rig.Creator != null) rig.Creator.SanitizedNickName = name;
                }
                nameInput = name;
                FlowNotice.Show("Name changed", name);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Name: " + e.Message);
                FlowNotice.Show("Could not change name");
            }
        }

        private void ApplyColorCode()
        {
            string digits = new string((colorInput ?? "").Where(char.IsDigit).ToArray());
            if (digits.Length != 3) { FlowNotice.Show("Colour code needs 3 digits"); return; }
            float r = (digits[0] - '0') / 9f, g = (digits[1] - '0') / 9f, b = (digits[2] - '0') / 9f;
            try
            {
                var tagger = GorillaTagger.Instance;
                if (tagger != null) tagger.UpdateColor(r, g, b);
                var comp = GorillaNetworking.GorillaComputer.instance;
                if (comp != null) comp.UpdateColor(r, g, b);
                PlayerPrefs.SetFloat("redValue", r);
                PlayerPrefs.SetFloat("greenValue", g);
                PlayerPrefs.SetFloat("blueValue", b);
                PlayerPrefs.Save();
                if (tagger != null && tagger.myVRRig != null && NetworkSystem.Instance != null && NetworkSystem.Instance.InRoom)
                    tagger.myVRRig.SendRPC("RPC_InitializeNoobMaterial", Photon.Pun.RpcTarget.All, new object[] { r, g, b });
                FlowNotice.Show("Colour changed", digits);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Colour: " + e.Message);
                FlowNotice.Show("Could not change colour");
            }
        }

        private void JoinTypedRoom()
        {
            // Keep brackets and symbols exactly as typed: some custom rooms use them in the code.
            string code = (roomInput ?? "").Trim();
            if (code.Length == 0) { FlowNotice.Show("Type a room code first"); return; }
            roomInput = code;
            SocialMenu.JoinRoom(code);
        }

        private static string CurrentGameMode()
        {
            try
            {
                var comp = GorillaNetworking.GorillaComputer.instance;
                return comp != null && comp.currentGameMode != null ? comp.currentGameMode.Value : "";
            }
            catch { return ""; }
        }

        private static void SetGameMode(string mode)
        {
            try
            {
                var comp = GorillaNetworking.GorillaComputer.instance;
                if (comp == null) { FlowNotice.Show("Not ready yet"); return; }
                comp.OnModeSelectButtonPress(mode, false);
                FlowNotice.Show("Game mode set", mode);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Game mode: " + e.Message);
                FlowNotice.Show("Could not change game mode");
            }
        }

        /// <summary>The side panel with one mod's settings.</summary>
        private void DrawSettingsPanel(Rect r, float ease)
        {
            var b = settingsFor;
            if (b == null) return;
            float a0 = alpha;
            alpha *= ease;
            Kit.Fill(new Rect(r.x, r.y, 1, r.height), A(new Color(1, 1, 1, 0.1f)), 0);
            var p = new Rect(r.x + 16, r.y + 8, r.width - 24, r.height - 16);

            Kit.Text(new Rect(p.x, p.y, p.width - 44, 30), b.Name, 20, A(Color.white), bold: true);
            Kit.Text(new Rect(p.x, p.y + 30, p.width - 10, 18), b.Path, 12, A(Theme.SubText));
            if (Kit.Pill(new Rect(p.xMax - 34, p.y, 34, 34), "x", new Color(1, 1, 1, 0.08f), alpha)) settingsFor = null;
            if (!string.IsNullOrEmpty(b.Description))
                Kit.Text(new Rect(p.x, p.y + 54, p.width, 40), b.Description, 12, A(Theme.SubText), wrap: true, anchor: TextAnchor.UpperLeft);

            float y = p.y + 104;
            void Row(string name, string value, bool on, Action press, ModSetting number = null)
            {
                var row = new Rect(p.x, y, p.width, 46);
                bool hover = row.Contains(Event.current.mousePosition);
                Kit.Fill(row, A(new Color(1, 1, 1, on ? 0.2f : hover && number == null ? 0.11f : 0.06f)), 12);
                Kit.Text(new Rect(row.x + 14, row.y, row.width * 0.5f, row.height), name, 14, A(Color.white), bold: true);
                if (number != null)
                {
                    var n = number;
                    if (Kit.Pill(new Rect(row.xMax - 34, row.y + 8, 28, 30), "+", new Color(1, 1, 1, 0.1f), alpha)) n.Nudge(1);
                    Kit.Text(new Rect(row.xMax - 84, row.y, 48, row.height), value, 14, A(Color.white), bold: true, anchor: TextAnchor.MiddleCenter);
                    if (Kit.Pill(new Rect(row.xMax - 114, row.y + 8, 28, 30), "-", new Color(1, 1, 1, 0.1f), alpha)) n.Nudge(-1);
                }
                else
                {
                    Kit.Text(new Rect(row.xMax - 130, row.y, 116, row.height), value, 13, A(on ? Color.white : Theme.SubText), bold: true, anchor: TextAnchor.MiddleRight);
                    if (press != null && Kit.Clicked(row)) press();
                }
                y += 54;
            }

            Row("Favourite", b.Favourite ? "Yes" : "No", b.Favourite, b.ToggleFavourite);
            if (b.IsToggle) Row("Turned on", b.Enabled ? "On" : "Off", b.Enabled, b.Press);
            foreach (var st in b.Settings)
            {
                if (st.Kind == SettingKind.Number) Row(st.Name, st.Display, false, null, st);
                else Row(st.Name, st.Display, st.Kind == SettingKind.Toggle && st.On, st.Cycle);
            }
            if (b.Settings.Count == 0)
                Kit.Text(new Rect(p.x, y + 4, p.width, 20), "No extra settings for this one.", 13, A(Theme.SubText));

            Kit.Text(new Rect(p.x, p.yMax - 36, p.width, 36), "Right click a card: settings\nMiddle click a card: favourite", 11, A(Theme.SubText), wrap: true);
            alpha = a0;
        }

        /// <summary>Jump to a category (used by the preview).</summary>
        public void Show(Category c) { category = c; search = ""; selectedPlayer = null; folders.Clear(); contentScroll = 0; }

        public void ShowPlayer(PlayerInfo p) => selectedPlayer = p;

        /// <summary>Open a button's settings panel (used by the preview).</summary>
        public void ShowSettings(MenuButton b) => settingsFor = b;

        private Color A(Color c) { c.a *= alpha; return c; }

        public void Destroy() => blur.Destroy();

        // ---------------- drawing kit ----------------

        /// <summary>Small IMGUI helpers: rounded fills, pills, switches, text.</summary>
        private static class Kit
        {
            private static bool ready;
            private static readonly Dictionary<int, GUIStyle> rounded = new Dictionary<int, GUIStyle>();
            private static readonly Dictionary<int, GUIStyle> outlines = new Dictionary<int, GUIStyle>();
            private static readonly Dictionary<string, GUIStyle> texts = new Dictionary<string, GUIStyle>();
            private static Texture2D circle;
            private static GUIStyle field;

            public static void Init()
            {
                if (ready) return;
                ready = true;
                // Replace the game's orange selected-text colour with soft blue.
                GUI.skin.settings.selectionColor = new Color(0.35f, 0.55f, 0.95f, 0.55f);
                GUI.skin.settings.cursorColor = Color.white;
                circle = RoundTex(64, 32, false);
            }

            /// <summary>A white rounded-corner texture, sliced so the corners stay round at any size.</summary>
            private static Texture2D RoundTex(int size, float radius, bool outline)
            {
                var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var px = new Color[size * size];
                float c = size / 2f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        // Signed distance to a rounded square covering the whole texture.
                        float dx = Mathf.Max(Mathf.Abs(x + 0.5f - c) - (c - radius), 0);
                        float dy = Mathf.Max(Mathf.Abs(y + 0.5f - c) - (c - radius), 0);
                        float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                        float a = Mathf.Clamp01(0.5f - d);
                        if (outline) a *= Mathf.Clamp01(d + 1.6f);
                        px[y * size + x] = new Color(1, 1, 1, a);
                    }
                t.SetPixels(px);
                t.Apply();
                return t;
            }

            private static GUIStyle Rounded(int r, bool outline)
            {
                r = Mathf.Clamp(r, 2, 40);
                var dict = outline ? outlines : rounded;
                if (dict.TryGetValue(r, out var s)) return s;
                int size = r * 2 + 8;   // wide solid middle so stretching never shows a seam
                s = new GUIStyle { border = new RectOffset(r + 2, r + 2, r + 2, r + 2) };
                s.normal.background = RoundTex(size, r, outline);
                dict[r] = s;
                return s;
            }

            public static void Fill(Rect r, Color c, float radius)
            {
                if (Event.current.type != EventType.Repaint) return;
                int rad = Mathf.FloorToInt(Mathf.Min(radius, Mathf.Min(r.width, r.height) / 2f - 3f));
                var old = GUI.color;
                GUI.color = c;
                Rounded(rad, false).Draw(r, false, false, false, false);
                GUI.color = old;
            }

            public static void Outline(Rect r, Color c, float radius)
            {
                if (Event.current.type != EventType.Repaint) return;
                int rad = Mathf.FloorToInt(Mathf.Min(radius, Mathf.Min(r.width, r.height) / 2f - 3f));
                var old = GUI.color;
                GUI.color = c;
                Rounded(rad, true).Draw(r, false, false, false, false);
                GUI.color = old;
            }

            public static void Circle(Rect r, Color c)
            {
                if (Event.current.type != EventType.Repaint) return;
                var old = GUI.color;
                GUI.color = c;
                GUI.DrawTexture(r, circle);
                GUI.color = old;
            }

            public static void Text(Rect r, string text, int size, Color c, bool bold = false, bool wrap = false, TextAnchor anchor = TextAnchor.MiddleLeft)
            {
                string key = $"{size}|{bold}|{wrap}|{anchor}";
                if (!texts.TryGetValue(key, out var s))
                {
                    s = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, wordWrap = wrap, alignment = anchor, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0), richText = false };
                    texts[key] = s;
                }
                s.normal.textColor = c;
                GUI.Label(r, text, s);
            }

            public static float Measure(string text, int size, bool bold)
            {
                Text(Rect.zero, "", size, Color.clear, bold);
                return texts[$"{size}|{bold}|{false}|{TextAnchor.MiddleLeft}"].CalcSize(new GUIContent(text)).x;
            }

            public static GUIStyle Field(float alpha)
            {
                if (field == null)
                {
                    field = new GUIStyle(GUI.skin.textField) { fontSize = 14, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(2, 2, 2, 2), border = new RectOffset(0, 0, 0, 0) };
                    field.normal.background = field.focused.background = field.hover.background = field.active.background = null;
                }
                field.normal.textColor = field.focused.textColor = field.hover.textColor = new Color(1, 1, 1, alpha);
                return field;
            }

            /// <summary>True on the frame the mouse is clicked inside r.</summary>
            public static bool Clicked(Rect r, int button = 0)
            {
                var e = Event.current;
                if (e.type == EventType.MouseDown && e.button == button && r.Contains(e.mousePosition))
                {
                    e.Use();
                    GUI.FocusControl(null);
                    return true;
                }
                return false;
            }

            /// <summary>A rounded button. Returns true when clicked.</summary>
            public static bool Pill(Rect r, string label, Color bg, float alpha, bool bold = true)
            {
                bool hover = r.Contains(Event.current.mousePosition);
                var c = hover ? Theme.Lighter(bg, 1.15f) : bg;
                if (hover && bg.a < 0.5f) c.a = bg.a + 0.06f;
                c.a *= alpha;
                Fill(r, c, r.height / 2f);
                Text(r, label, 14, new Color(1, 1, 1, alpha), bold, anchor: TextAnchor.MiddleCenter);
                return Clicked(r);
            }

            public static void Switch(Rect r, bool on, float alpha)
            {
                var track = on ? Theme.On : new Color(1, 1, 1, 0.18f);
                track.a *= alpha;
                Fill(r, track, r.height / 2f);
                float k = r.height - 6;
                Circle(new Rect(on ? r.xMax - k - 3 : r.x + 3, r.y + 3, k, k), new Color(1, 1, 1, alpha));
            }

            /// <summary>A player's live square picture with a thin frame in their colour.</summary>
            public static void Face(Rect r, PlayerInfo p, float alpha)
            {
                var tex = PlayerViews.Face(p);
                Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(p.Color.r, p.Color.g, p.Color.b, alpha), 10);
                if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(r, tex, ScaleMode.ScaleAndCrop, false, 0, new Color(1, 1, 1, alpha), 0, 8);
            }

            /// <summary>A rounded button with an icon and/or text.</summary>
            public static bool IconPill(Rect r, IconKind icon, string label, float alpha, bool on = false)
            {
                bool hover = r.Contains(Event.current.mousePosition);
                Fill(r, new Color(1, 1, 1, (on ? 0.24f : hover ? 0.14f : 0.08f) * alpha), Mathf.Min(r.height / 2f, 12f));
                bool hasText = !string.IsNullOrEmpty(label);
                if (icon != IconKind.None)
                {
                    float s = 16;
                    float ix = hasText ? r.x + 12 : r.center.x - s / 2f;
                    NavIcon(new Rect(ix, r.center.y - s / 2f, s, s), icon, new Color(1, 1, 1, alpha));
                }
                if (hasText)
                {
                    var tr = icon != IconKind.None ? new Rect(r.x + 34, r.y, r.width - 40, r.height) : r;
                    Text(tr, label, 13, new Color(1, 1, 1, alpha), true, anchor: icon != IconKind.None ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                }
                return Clicked(r);
            }

            /// <summary>Line icons (same set as the 3D menus).</summary>
            public static void NavIcon(Rect r, IconKind kind, Color c)
            {
                if (Event.current.type != EventType.Repaint || kind == IconKind.None) return;
                var old = GUI.color;
                GUI.color = c;
                GUI.DrawTexture(r, Icons.Get(kind), ScaleMode.ScaleToFit, true);
                GUI.color = old;
            }
        }
    }
}
