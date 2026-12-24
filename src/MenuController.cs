using BepInEx;
using GTagMenu.Core;
using GTagMenu.UI;
using UnityEngine;

namespace GTagMenu
{
    /// <summary>
    /// Runs every frame: checks you're allowed to use the menu (offline or private lobby only),
    /// reads the controls, and drives the three menus.
    ///
    /// VR (menu in left hand, the default):
    ///   Hold Y   show the hand menu, press buttons with your right fingertip
    ///            (hold grip while pressing = settings, hold trigger = favourite)
    ///   B        open / close Deck OS, aim with your right hand, trigger to click
    ///
    /// PC / testing:
    ///   Tab            open / close the on-screen PC menu
    ///   Ctrl + Alt     show / hide the hand menu in front of the screen (mouse to click)
    ///   Shift + Ctrl   open / close Deck OS where it would be in VR (mouse to click)
    /// </summary>
    public class MenuController : MonoBehaviour
    {
        private HandMenu hand;
        private DeckOS deck;
        private DesktopMenu desktop;
        private readonly Edge deckButton = new Edge();
        private bool wasAllowed = true;
        private bool desktopKeyHeld;
        private bool handComboHeld;
        private bool deckComboHeld;
        private bool guiShift, guiCtrl, guiAlt;
        private bool loggedCam;
        private bool handOnScreen;
        private bool hzApplied;

        private void Start()
        {
            desktop = new DesktopMenu();
            Soundboard.Runner = this;
            Soundboard.Reload();
            FlowAccount.Start(this);
            StartCoroutine(PreviewShots());
            StartCoroutine(DevTools.ThemeCompare.Run(Core.FlowPaths.Root));
        }

        /// <summary>
        /// Dev helper: if BepInEx\plugins\GTagMenu\preview.txt exists, open each menu once, save a
        /// screenshot of it into the "previews" folder next to it, then delete the trigger file.
        /// </summary>
        private System.Collections.IEnumerator PreviewShots()
        {
            string dir = Core.FlowPaths.Root;
            string trigger = System.IO.Path.Combine(dir, "preview.txt");
            if (!System.IO.File.Exists(trigger)) yield break;
            string what = System.IO.File.ReadAllText(trigger).Trim();
            bool handOnly = what == "hand";
            if (what == "hand all")
            {
                System.IO.File.Delete(trigger);
                string allDir = System.IO.Path.Combine(dir, "previews");
                System.IO.Directory.CreateDirectory(allDir);
                yield return AllThemeShots(allDir);
                yield break;
            }
            System.IO.File.Delete(trigger);
            string outDir = System.IO.Path.Combine(dir, "previews");
            System.IO.Directory.CreateDirectory(outDir);
            if (what == "hover") { yield return HoverShots(outDir); yield break; }
            if (what == "social") { yield return SocialShots(outDir); yield break; }
            if (handOnly) { yield return HandThemeShots(outDir); yield break; }

            while (!Game.Ready || hand == null || deck == null) yield return null;
            yield return new WaitForSeconds(4f);
            foreach (var cam in Camera.allCameras)
                Plugin.Log.LogInfo($"Camera {cam.name} depth={cam.depth} target={(cam.targetTexture != null)} eye={cam.stereoTargetEye} fov={cam.fieldOfView} main={(cam == Camera.main)}");
            Plugin.Log.LogInfo("ScreenCamera = " + (Game.ScreenCamera != null ? Game.ScreenCamera.name : "null"));

            var movement = MenuRegistry.Mods.Subs[0];
            if (movement.Buttons.Count > 0) movement.Buttons[0].SetEnabled(true);
            if (movement.Buttons.Count > 1) movement.Buttons[1].ToggleFavourite();
            var me = Game.GetPlayers()[0];

            desktop.Open = true;
            desktop.Show(MenuRegistry.Settings);
            yield return Shot(outDir, "1_pc_settings");
            desktop.Show(MenuRegistry.Players);
            desktop.ShowPlayer(me);
            yield return Shot(outDir, "2_pc_player");
            desktop.Show(MenuRegistry.Sound);
            yield return Shot(outDir, "3_pc_soundboard");
            desktop.Open = false;

            deck.SetOpen(true, onScreen: true);
            deck.Show(MenuRegistry.Sound);
            yield return Shot(outDir, "4_deck_soundboard");
            deck.Show(MenuRegistry.Settings);
            yield return Shot(outDir, "5_deck_settings");
            deck.Show(MenuRegistry.Players);
            deck.ShowPlayer(me);
            yield return Shot(outDir, "6_deck_player");
            deck.Show(MenuRegistry.Mods);
            deck.StartSearch("move");
            yield return Shot(outDir, "7_deck_search");
            deck.SetOpen(false);

            handOnScreen = true;
            hand.GoHome();
            yield return new WaitForSeconds(0.5f);
            yield return Shot(outDir, "8_hand_home");
            hand.Show(MenuRegistry.Players, null);
            hand.ShowPlayer(me);
            yield return Shot(outDir, "9_hand_player");
            hand.StartSearch("mod");
            yield return Shot(outDir, "10_hand_search");
            hand.GoHome();
            // Networking test: hide the real menus and show only the copies rebuilt from network messages.
            hand.GoHome();
            MenuSettings.HandTheme = "destiny";   // the copy should come out in the sender's theme
            MenuNet.Echo = true;
            yield return new WaitForSeconds(0.5f);
            hand.Root.gameObject.SetActive(false);
            yield return Shot(outDir, "11_net_hand");
            hand.Root.gameObject.SetActive(true);
            MenuSettings.HandTheme = "flow";
            handOnScreen = false;
            deck.SetOpen(true, onScreen: true);
            deck.Show(MenuRegistry.Mods);
            yield return new WaitForSeconds(0.8f);
            deck.Root.gameObject.SetActive(false);
            yield return Shot(outDir, "12_net_deck");
            deck.Root.gameObject.SetActive(true);
            MenuNet.Echo = false;
            MenuNet.Clear();
            deck.SetOpen(false);
            handOnScreen = false;
            // Every hand menu theme, 16 per shot.
            for (int g = 0; g * 14 < HandTheme.All.Count; g++)
            {
                var grid = ThemeGrid(g * 14, 14);
                yield return new WaitForSeconds(0.4f);
                yield return Shot(outDir, "13_themes_" + (g + 1));
                foreach (var p in grid) Destroy(p.Root.gameObject);
            }
            if (movement.Buttons.Count > 1) movement.Buttons[1].ToggleFavourite();
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "done.ready"), "");
            MenuRegistry.DisableAll();
            Plugin.Log.LogInfo("Preview screenshots saved to " + outDir);
        }

        /// <summary>Dev helper (preview.txt containing "social"): the Friends / Staff / Owner pages in Flow's look.</summary>
        private System.Collections.IEnumerator SocialShots(string outDir)
        {
            while (!Game.Ready || hand == null || deck == null) yield return null;
            yield return new WaitForSeconds(8f);
            handOnScreen = true;
            MenuSettings.HandTheme = "flow";
            hand.GoHome();
            yield return Shot(outDir, "s1_home", 0.5f, 2f);
            hand.NextPage();
            yield return Shot(outDir, "s2_home_page2", 0.5f, 2f);
            hand.Show(SocialMenu.Friends, SocialMenu.Friends.Subs[0]);
            yield return Shot(outDir, "s3_friends", 0.5f, 2f);
            hand.Show(SocialMenu.Friends, SocialMenu.Friends.Subs[3]);
            yield return Shot(outDir, "s4_add", 0.5f, 2f);
            hand.Show(SocialMenu.Console, SocialMenu.Console.Subs[0]);
            yield return Shot(outDir, "s5_console", 0.5f, 2f);
            handOnScreen = false;
            hand.Tick(false, false);
            deck.SetOpen(true, onScreen: true);
            yield return Shot(outDir, "s6_deck", 0.8f, 2f);
            deck.SetOpen(false, onScreen: true);
            desktop.Open = true;
            yield return Shot(outDir, "s7_pc", 0.5f, 2f);
            desktop.Open = false;
        }

        /// <summary>Dev helper (preview.txt containing "hover"): Flow's home page, hovering a few different buttons.</summary>
        private System.Collections.IEnumerator HoverShots(string outDir)
        {
            while (!Game.Ready || hand == null) yield return null;
            yield return new WaitForSeconds(4f);
            handOnScreen = true;
            MenuSettings.HandTheme = "flow";
            hand.GoHome();
            yield return null;
            int count = hand.Hits.Count;
            int[] pick = { 0, 2, count - 3, count - 1 };
            for (int i = 0; i < pick.Length; i++)
            {
                hand.PreviewHit = pick[i] >= 0 && pick[i] < hand.Hits.Count ? hand.Hits[pick[i]] : null;
                yield return Shot(outDir, $"hover_{i}", 0.5f, 2f);
            }
            hand.PreviewHit = null;
        }

        /// <summary>
        /// Dev helper (preview.txt containing "hand all"): every theme on a page of mods, with the
        /// hover light on the second button, then on the home page with the light on the last button.
        /// </summary>
        private System.Collections.IEnumerator AllThemeShots(string outDir)
        {
            while (!Game.Ready || hand == null) yield return null;
            yield return new WaitForSeconds(4f);
            var movement = MenuRegistry.Mods.Subs[0];
            if (movement.Buttons.Count > 0) movement.Buttons[0].SetEnabled(true);
            handOnScreen = true;
            int n = 0;
            foreach (var theme in HandTheme.All)
            {
                if (theme.Id == "flow") continue;
                n++;
                MenuSettings.HandTheme = theme.Id;
                hand.Show(MenuRegistry.Mods, movement);
                yield return null;
                var rows = hand.Hits.FindAll(h => h.Button != null);
                hand.PreviewHit = rows.Count > 1 ? rows[1] : null;
                yield return Shot(outDir, $"all_{n:00}_a_{theme.Id}", 0.5f, 2f);
                hand.GoHome();
                yield return null;
                hand.PreviewHit = hand.Hits.Count > 0 ? hand.Hits[hand.Hits.Count - 1] : null;
                yield return Shot(outDir, $"all_{n:00}_b_{theme.Id}", 0.5f, 2f);
                hand.PreviewHit = null;
            }
            // Flow Sidebar's settings: column on the right, further away.
            bool wasRight = MenuSettings.SidebarRight; int wasGap = MenuSettings.SidebarGap;
            MenuSettings.HandTheme = "flowside";
            MenuSettings.SidebarRight = true; MenuSettings.SidebarGap = 30;
            hand.Show(MenuRegistry.Mods, movement);
            yield return Shot(outDir, "hand_flowside_5_right_gap30");
            MenuSettings.SidebarRight = wasRight; MenuSettings.SidebarGap = wasGap;
            MenuRegistry.DisableAll();
            MenuSettings.HandTheme = "flow";
            hand.GoHome();
            handOnScreen = false;
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "done.ready"), "");
        }

        /// <summary>
        /// Dev helper (preview.txt containing "hand"): the real hand menu in a few themes, on the home
        /// page, a page of mods with one switched on, a number setting, and searching with the keyboard.
        /// </summary>
        private System.Collections.IEnumerator HandThemeShots(string outDir)
        {
            while (!Game.Ready || hand == null) yield return null;
            yield return new WaitForSeconds(4f);
            var movement = MenuRegistry.Mods.Subs[0];
            if (movement.Buttons.Count > 0) movement.Buttons[0].SetEnabled(true);
            handOnScreen = true;
            foreach (var id in new[] { "flowside", "jewel" })
            {
                MenuSettings.HandTheme = id;
                hand.GoHome();
                yield return Shot(outDir, $"hand_{id}_1_home");
                hand.Show(MenuRegistry.Mods, movement);
                yield return Shot(outDir, $"hand_{id}_2_mods");
                var withNumber = movement.Buttons.Find(b => b.Settings.Exists(x => x.Kind == SettingKind.Number));
                if (withNumber != null) { hand.ShowSettings(withNumber); yield return Shot(outDir, $"hand_{id}_3_settings"); }
                hand.StartSearch("fl");
                yield return Shot(outDir, $"hand_{id}_4_search");
            }
            // Flow Sidebar's settings: column on the right, further away.
            bool wasRight = MenuSettings.SidebarRight; int wasGap = MenuSettings.SidebarGap;
            MenuSettings.HandTheme = "flowside";
            MenuSettings.SidebarRight = true; MenuSettings.SidebarGap = 30;
            hand.Show(MenuRegistry.Mods, movement);
            yield return Shot(outDir, "hand_flowside_5_right_gap30");
            MenuSettings.SidebarRight = wasRight; MenuSettings.SidebarGap = wasGap;
            MenuRegistry.DisableAll();
            MenuSettings.HandTheme = "flow";
            hand.GoHome();
            handOnScreen = false;
            System.IO.File.WriteAllText(System.IO.Path.Combine(outDir, "done.ready"), "");
        }

        /// <summary>Test only: a wall of hand menus in front of the screen camera, one per theme.</summary>
        private System.Collections.Generic.List<Panel> ThemeGrid(int start, int count)
        {
            var list = new System.Collections.Generic.List<Panel>();
            var cam = Game.ScreenCamera.transform;
            var fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, fwd);
            var centre = cam.position + fwd * 1.0f;
            const int cols = 7;
            for (int i = 0; i < count && start + i < HandTheme.All.Count; i++)
            {
                var th = HandTheme.All[start + i];
                var s = new MenuSnapshot { Title = Plugin.Name, Theme = th.Id };
                s.Add("Favourites", "2 buttons", false);
                s.Add("Mods", "7 sections", true);
                s.Add("Soundboard", "", false);
                s.Add("Settings", "6 sections", false);
                s.Add("Players", "", false);
                var p = new Panel("GTagMenu ThemePreview", 0.016f);
                MenuNet.DrawHandCopy(p, s);
                p.Caps = false; p.Italic = false;
                p.Label(th.Name, 0f, -0.205f, p.Front, 0.26f, 0.022f, Color.white, TMPro.TextAlignmentOptions.Center, bold: true);
                int c = i % cols, r = i / cols;
                var pos = centre + right * ((c - (cols - 1) / 2f) * 0.345f) + Vector3.up * (0.23f - r * 0.47f);
                p.Root.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));
                list.Add(p);
            }
            return list;
        }

        private System.Collections.IEnumerator Shot(string dir, string name, float before = 1.2f, float after = 3f)
        {
            yield return new WaitForSeconds(before);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name + ".ready"), "");
            yield return new WaitForSeconds(after);
        }

        private bool consoleLoaded;

        private void Update()
        {
            if (!Game.Ready) return;
            SocialMenu.ConsoleTick(false);
        }

        private void LateUpdate()
        {
            if (!Game.Ready) return;
            if (!consoleLoaded && NetworkSystem.Instance != null)
            {
                consoleLoaded = true;
                try { ConsoleCore.Components.Console.LoadConsole(); }
                catch (System.Exception e) { Plugin.Log.LogWarning("Console: " + e.Message); }
            }
            Soundboard.Tick();
            PlayerViews.Tick();
            if (!hzApplied && MenuSettings.RefreshRate > 0 && Game.HzOptions.Length > 0) { hzApplied = true; Game.SetHz(MenuSettings.RefreshRate); }

            bool allowed = Game.MenuAllowed;
            if (!allowed)
            {
                if (wasAllowed)
                {
                    // Keep mods running in public lobbies (owner-code servers).
                    Plugin.Log.LogInfo("Public lobby detected: keeping mods enabled.");
                }
                wasAllowed = false;
                desktop.LateUpdate();
            }
            else
            {
                wasAllowed = true;
            }

            // Built lazily: the game's hands and fonts only exist once the player has loaded.
            if (hand == null) hand = new HandMenu();
            if (deck == null) deck = new DeckOS();

            var input = UnityInput.Current;
            bool typing = desktop.Typing || hand.CapturingKeys || deck.CapturingKeys;
            Movement.Typing = typing;
            bool pcUi = desktop.Open || handOnScreen || (deck.Open && deck.PcMode);
            Game.PcUiOpen = pcUi;
            Movement.BlockLook = pcUi || typing;
            Movement.MouseLookTick();
            MovementMods.MacroTick();

            var mouseNow = UnityEngine.InputSystem.Mouse.current;
            if (mouseNow != null && (mouseNow.delta.ReadValue().sqrMagnitude > 0.0001f || mouseNow.leftButton.isPressed || mouseNow.rightButton.isPressed || mouseNow.middleButton.isPressed || Mathf.Abs(mouseNow.scroll.ReadValue().y) > 0.01f))
                Game.NoteMouse();

            if (!loggedCam && Game.Ready && Game.ScreenCamera != null)
            {
                loggedCam = true;
                var cam = Game.ScreenCamera;
                string chain = cam.name;
                for (var t = cam.transform.parent; t != null; t = t.parent) chain += " <- " + t.name;
                Plugin.Log.LogInfo("Look debug camera: " + chain);
                foreach (var mb in cam.GetComponents<MonoBehaviour>())
                    if (mb != null) Plugin.Log.LogInfo("Look debug camera component: " + mb.GetType().FullName);
                foreach (var c in Camera.allCameras)
                {
                    string cchain = c.name;
                    for (var t = c.transform.parent; t != null; t = t.parent) cchain += " <- " + t.name;
                    Plugin.Log.LogInfo($"Look debug all camera: {cchain} depth={c.depth} enabled={c.isActiveAndEnabled} target={c.targetTexture != null}");
                }
                foreach (var mb in cam.GetComponentsInParent<MonoBehaviour>(true))
                    if (mb != null && mb != cam) Plugin.Log.LogInfo("Look debug parent component: " + mb.gameObject.name + " : " + mb.GetType().FullName);
                try
                {
                    foreach (var mb in cam.GetComponents<MonoBehaviour>())
                    {
                        if (mb == null || !mb.GetType().FullName.Contains("CinemachineBrain")) continue;
                        var prop = mb.GetType().GetProperty("ActiveVirtualCamera");
                        var vcam = prop != null ? prop.GetValue(mb) : null;
                        if (vcam != null)
                        {
                            var comp = vcam as Component;
                            Plugin.Log.LogInfo("Look debug active vcam: " + (comp != null ? comp.gameObject.name : vcam.ToString()) + " type=" + vcam.GetType().FullName);
                            foreach (var f in new[] { "Follow", "LookAt" })
                            {
                                var fp = vcam.GetType().GetProperty(f);
                                var val = fp != null ? fp.GetValue(vcam) as Component : null;
                                Plugin.Log.LogInfo($"Look debug vcam {f}: {(val != null ? val.name + " (" + val.GetType().Name + ")" : "null")}");
                            }
                        }
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogInfo("Look debug vcam error: " + e.Message); }
                var head = GorillaTagger.Instance != null ? GorillaTagger.Instance.headCollider : null;
                if (head != null)
                {
                    string hchain = head.name;
                    for (var t = head.transform.parent; t != null; t = t.parent) hchain += " <- " + t.name;
                    Plugin.Log.LogInfo("Look debug head collider: " + hchain);
                    var pc = GorillaLocomotion.GTPlayer.Instance;
                    Plugin.Log.LogInfo("Look debug GTPlayer.mainCamera = " + (pc != null && pc.mainCamera != null ? pc.mainCamera.name : "null")
                        + ", turnParent = " + (pc != null && pc.turnParent != null ? pc.turnParent.name : "null"));
                }
            }

            bool shiftHeld = guiShift || input.GetKey(KeyCode.LeftShift) || input.GetKey(KeyCode.RightShift);
            bool ctrlHeld = guiCtrl || input.GetKey(KeyCode.LeftControl) || input.GetKey(KeyCode.RightControl);
            bool altHeld = guiAlt || input.GetKey(KeyCode.LeftAlt) || input.GetKey(KeyCode.RightAlt) || input.GetKey(KeyCode.AltGr);

            // Own edge check: holding the key must not toggle the menu again and again.
            bool desktopKeyDown = input.GetKey(MenuSettings.DesktopKey);
            if (!desktop.Typing && desktopKeyDown && !desktopKeyHeld) desktop.Open = !desktop.Open;
            desktopKeyHeld = desktopKeyDown;

            // Ctrl + Alt = hand menu. Shift + Ctrl = Deck OS. Tab still opens the PC menu.
            bool handCombo = ctrlHeld && altHeld;
            if (!typing && handCombo && !handComboHeld) handOnScreen = !handOnScreen;
            handComboHeld = handCombo;
            bool deckCombo = shiftHeld && ctrlHeld;
            if (!typing && deckCombo && !deckComboHeld) deck.SetOpen(!deck.Open, onScreen: true);
            deckComboHeld = deckCombo;

            bool vrHand = Inputs.MenuHandSecondary;
            hand.Tick(vrHand || handOnScreen, onScreen: handOnScreen && !vrHand);

            if (deckButton.Down(Inputs.PointerSecondary)) deck.SetOpen(!deck.Open, onScreen: false);
            deck.Tick();
            MenuNet.Tick(hand, deck);
            FlowAccount.Tick();
            PlayerTracker.Tick();
            FlowConsole.Tick();
            Loudspeaker.Tick();
            ConsoleCore.Managers.VoiceManager.SyncRecorder();   // mic goes back to the game's recorder when no Flow sound is sent
            FlowNotice.Tick();
            SocialMenu.Tick();
            BotManager.Tick();
            SocialMenu.ConsoleTick(true);

            if (desktop.Open || handOnScreen || (deck.Open && deck.PcMode))
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            else
            {
                // PC gun aim uses the visible mouse pointer, so keep it free outside menus.
                Cursor.visible = true;
                if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
            }

            desktop.LateUpdate();
            MenuRegistry.UpdateEnabled();
            GunWheel.Tick();
            FlowAimLine.Tick();
            Visuals.Tick();
        }

        private void OnGUI()
        {
            var e = Event.current;
            if (e != null) { guiShift = e.shift; guiCtrl = e.control; guiAlt = e.alt; }
            if (wasAllowed) desktop?.OnGUI();
        }

        private void OnDestroy()
        {
            hand?.Destroy();
            deck?.Destroy();
            desktop?.Destroy();
            PlayerViews.Destroy();
            MenuNet.Clear();
        }
    }
}
