using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace GTagMenu.Core
{
    /// <summary>Saved settings (BepInEx\config\com.gtagmenu.menu.cfg). Change them in-game under Settings.</summary>
    public static class MenuSettings
    {
        public const int MinButtonsPerPage = 3;
        public const int MaxButtonsPerPage = 8;

        private static ConfigEntry<int> buttonsPerPage;
        private static ConfigEntry<bool> menuOnRightHand;
        private static ConfigEntry<bool> flipHandMenu;
        private static ConfigEntry<float> deckOpacity;
        private static ConfigEntry<float> deckDistance;
        private static ConfigEntry<bool> deckFollow;
        private static ConfigEntry<KeyCode> desktopKey;
        private static ConfigEntry<string> favourites;
        private static ConfigEntry<string> catalogUrl;
        private static ConfigEntry<float> soundVolume;
        private static ConfigEntry<bool> soundThroughVoice;
        private static ConfigEntry<float> pcScale;
        private static ConfigEntry<float> refreshRate;
        private static ConfigEntry<string> handTheme;
        private static ConfigEntry<bool> customBoards;
        private static ConfigEntry<int> boardNameColour;
        private static ConfigEntry<string> boardAnnTitle, boardAnnBody, boardMotdTitle, boardMotdBody, boardRulesTitle, boardRulesBody, boardCandyTitle, boardCandyBody;
        private static ConfigEntry<int> boardStumpRight;
        private static ConfigEntry<int> platformsLeft, platformsRight;

        private static HashSet<string> favSet;

        /// <summary>Fires whenever a setting changes, so the menus can rebuild.</summary>
        public static event Action Changed;
        /// <summary>Fires when a button is added to / removed from favourites.</summary>
        public static event Action FavouritesChanged;

        public static void Init(ConfigFile cfg)
        {
            // "V2" so everyone gets the new, bigger default (4) instead of the old 6.
            buttonsPerPage = cfg.Bind("Hand menu", "ButtonsPerPageV3", 5, "How many buttons show on each page of the hand menu (3-8). Fewer = bigger buttons.");
            menuOnRightHand = cfg.Bind("Hand menu", "MenuOnRightHand", false, "Hold the menu in your right hand and press with your left.");
            flipHandMenu = cfg.Bind("Hand menu", "FlipFacing", false, "Turn the hand menu around if it faces the wrong way.");
            deckOpacity = cfg.Bind("Deck OS", "Opacity", 0.82f, "How solid the Deck OS panel is (0.3-1).");
            deckDistance = cfg.Bind("Deck OS", "Distance", 0.7f, "How far in front of you the Deck OS floats, in metres.");
            deckFollow = cfg.Bind("Deck OS", "FollowView", true, "Deck OS drifts back in front of you when you look away.");
            desktopKey = cfg.Bind("Desktop", "OpenKey", KeyCode.Tab, "Key that opens the on-screen menu on PC.");
            favourites = cfg.Bind("Favourites", "Buttons", "", "Favourited buttons (managed by the menu).");
            // "V3" so existing installs pick up the new flow-menu.com catalog instead of the saved old one.
            catalogUrl = cfg.Bind("Soundboard", "CatalogUrlV3", DefaultCatalogUrl, "Web address of the sound library (catalog JSON, see README). Leave empty to only use catalog.json in the plugin folder.");
            soundVolume = cfg.Bind("Soundboard", "Volume", 0.8f, "Soundboard volume (0-1).");
            soundThroughVoice = cfg.Bind("Soundboard", "PlayThroughVoice", true, "Play sounds through your in-game voice chat so others hear them.");

            pcScale = cfg.Bind("Desktop", "Size", 0.8f, "Size of the PC menu (0.6-1.3). Drag its bottom-right corner to change it.");
            sidebarRight = cfg.Bind("Hand menu", "SidebarRight", false, "Flow Sidebar theme: put the category column on the right instead of the left.");
            sidebarGap = cfg.Bind("Hand menu", "SidebarGapMm", DefaultSidebarGap, "Flow Sidebar theme: space between the menu and the category column, in millimetres (0-60).");
            handTheme = cfg.Bind("Hand menu", "Theme", "flow", "Look of the hand menu (theme id, pick it in Settings > Themes).");
            refreshRate = cfg.Bind("Performance", "RefreshRate", 0f, "Headset refresh rate in Hz (0 = leave it alone). Quest / Oculus runtime only.");

            customBoards = cfg.Bind("Custom Boards", "On", true, "Blue background on the game's boards, custom board text and coloured leaderboard names.");
            boardNameColour = cfg.Bind("Custom Boards", "NameColour", 2, "Leaderboard name colour: 0 White, 1 Flow blue, 2 Blue + white mix, 3 Cyan + blue mix, 4 Blue + purple mix, 5 Rainbow, 6 Gold, 7 Red, 8 Green, 9 Pink, 10 Player colour.");
            boardAnnTitle = cfg.Bind("Custom Boards", "AnnouncementTitle", GTagMenu.Core.CustomBoards.DefaultAnnTitle, "Title on the Stump announcement board.");
            boardAnnBody = cfg.Bind("Custom Boards", "AnnouncementMessage", GTagMenu.Core.CustomBoards.DefaultAnnBody, "Message on the Stump announcement board.");
            boardMotdTitle = cfg.Bind("Custom Boards", "DailyTitle", GTagMenu.Core.CustomBoards.DefaultMotdTitle, "Title on the Stump message of the day board.");
            boardMotdBody = cfg.Bind("Custom Boards", "DailyMessage", GTagMenu.Core.CustomBoards.DefaultMotdBody, "Message on the Stump message of the day board.");
            boardRulesTitle = cfg.Bind("Custom Boards", "RulesTitle", GTagMenu.Core.CustomBoards.DefaultRulesTitle, "Title on the Stump rules board.");
            boardRulesBody = cfg.Bind("Custom Boards", "RulesMessage", GTagMenu.Core.CustomBoards.DefaultRulesBody, "Message on the Stump rules board.");
            boardCandyTitle = cfg.Bind("Custom Boards", "CandyCaneTitle", GTagMenu.Core.CustomBoards.DefaultCandyTitle, "Title on the Candy Cane store board in Stump.");
            boardCandyBody = cfg.Bind("Custom Boards", "CandyCaneMessage", GTagMenu.Core.CustomBoards.DefaultCandyBody, "Message on the Candy Cane store board in Stump.");
            boardStumpRight = cfg.Bind("Custom Boards", "StumpRightBoard", 0, "What the right Stump board shows: 0 Announcement, 1 Rules. The game puts both texts on that one board.");
            platformsLeft = cfg.Bind("Movement", "PlatformsLeftButton", 0, "Platforms mod, left hand: 0 Grip, 1 Trigger, 2 Off.");
            platformsRight = cfg.Bind("Movement", "PlatformsRightButton", 0, "Platforms mod, right hand: 0 Grip, 1 Trigger, 2 Off.");

            favSet = new HashSet<string>(favourites.Value.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public const int DefaultSidebarGap = 8, MaxSidebarGap = 60;
        private static ConfigEntry<bool> sidebarRight;
        private static ConfigEntry<int> sidebarGap;

        public static bool SidebarRight
        {
            get => sidebarRight.Value;
            set { sidebarRight.Value = value; Changed?.Invoke(); }
        }

        /// <summary>Space between the menu and its category column, in millimetres.</summary>
        public static int SidebarGap
        {
            get => sidebarGap.Value;
            set { sidebarGap.Value = Mathf.Clamp(value, 0, MaxSidebarGap); Changed?.Invoke(); }
        }

        public static int ButtonsPerPage
        {
            get => buttonsPerPage.Value;
            set { buttonsPerPage.Value = Mathf.Clamp(value, MinButtonsPerPage, MaxButtonsPerPage); Changed?.Invoke(); }
        }

        public static bool MenuOnRightHand
        {
            get => menuOnRightHand.Value;
            set { menuOnRightHand.Value = value; Changed?.Invoke(); }
        }

        public static bool FlipHandMenu
        {
            get => flipHandMenu.Value;
            set { flipHandMenu.Value = value; Changed?.Invoke(); }
        }

        public static float DeckOpacity
        {
            get => deckOpacity.Value;
            set { deckOpacity.Value = Mathf.Clamp(value, 0.3f, 1f); Changed?.Invoke(); }
        }

        public static float DeckDistance
        {
            get => deckDistance.Value;
            set { deckDistance.Value = Mathf.Clamp(value, 0.4f, 1.5f); Changed?.Invoke(); }
        }

        public static bool DeckFollow
        {
            get => deckFollow.Value;
            set { deckFollow.Value = value; Changed?.Invoke(); }
        }

        public static KeyCode DesktopKey => desktopKey.Value;

        public static float PcScale
        {
            get => pcScale.Value;
            set { pcScale.Value = Mathf.Clamp(value, 0.6f, 1.3f); Changed?.Invoke(); }
        }

        public static string HandTheme
        {
            get => handTheme.Value;
            set { handTheme.Value = value; Changed?.Invoke(); }
        }

        public static float RefreshRate
        {
            get => refreshRate.Value;
            set { refreshRate.Value = value; Changed?.Invoke(); }
        }

        public static bool CustomBoards
        {
            get => customBoards.Value;
            set { customBoards.Value = value; Changed?.Invoke(); }
        }

        public static int BoardNameColour
        {
            get => Mathf.Max(0, boardNameColour.Value);
            set { boardNameColour.Value = Mathf.Max(0, value); Changed?.Invoke(); }
        }

        public static string BoardAnnTitle { get => boardAnnTitle.Value; set { boardAnnTitle.Value = value ?? ""; Changed?.Invoke(); } }
        public static string BoardAnnBody { get => boardAnnBody.Value; set { boardAnnBody.Value = value ?? ""; Changed?.Invoke(); } }
        public static string BoardMotdTitle { get => boardMotdTitle.Value; set { boardMotdTitle.Value = value ?? ""; Changed?.Invoke(); } }
        public static string BoardMotdBody { get => boardMotdBody.Value; set { boardMotdBody.Value = value ?? ""; Changed?.Invoke(); } }
        public static string BoardRulesTitle { get => boardRulesTitle.Value; set { boardRulesTitle.Value = value ?? ""; Changed?.Invoke(); } }
        public static string BoardRulesBody { get => boardRulesBody.Value; set { boardRulesBody.Value = value ?? ""; Changed?.Invoke(); } }
        public static bool BoardRightIsRules
        {
            get => boardStumpRight.Value != 0;
            set { boardStumpRight.Value = value ? 1 : 0; Changed?.Invoke(); }
        }
        public static string BoardCandyTitle { get => boardCandyTitle.Value; set { boardCandyTitle.Value = value ?? ""; Changed?.Invoke(); } }
        public static string BoardCandyBody { get => boardCandyBody.Value; set { boardCandyBody.Value = value ?? ""; Changed?.Invoke(); } }

        /// <summary>Platforms mod: 0 Grip, 1 Trigger, 2 Off.</summary>
        public static int PlatformsLeftButton
        {
            get => platformsLeft.Value;
            set { platformsLeft.Value = Mathf.Clamp(value, 0, 2); Changed?.Invoke(); }
        }

        public static int PlatformsRightButton
        {
            get => platformsRight.Value;
            set { platformsRight.Value = Mathf.Clamp(value, 0, 2); Changed?.Invoke(); }
        }

        /// <summary>Flow's sound API (flow-menu.com, a Cloudflare Worker). Swap this when the API moves.</summary>
        public const string DefaultCatalogUrl = "https://flow-menu.com/catalog.json";

        public static string CatalogUrl => catalogUrl.Value.Trim();

        public static float SoundVolume
        {
            get => soundVolume.Value;
            set { soundVolume.Value = Mathf.Clamp01(value); Changed?.Invoke(); }
        }

        public static bool SoundThroughVoice
        {
            get => soundThroughVoice.Value;
            set { soundThroughVoice.Value = value; Changed?.Invoke(); }
        }

        // ---- favourites ----

        public static bool IsFavourite(string key) => favSet != null && favSet.Contains(key);

        public static void SetFavourite(string key, bool on)
        {
            if (favSet == null) return;
            if (on) favSet.Add(key); else favSet.Remove(key);
            favourites.Value = string.Join("\n", favSet.ToArray());
            FavouritesChanged?.Invoke();
            Changed?.Invoke();
        }
    }
}
