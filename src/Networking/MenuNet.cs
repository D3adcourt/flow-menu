using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using GTagMenu.UI;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace GTagMenu.Core
{
    /// <summary>What a menu is showing right now, small enough to send over the network.</summary>
    public class MenuSnapshot
    {
        public string Title = "";
        public int Category = -1;          // Deck OS: which sidebar item is selected
        public string Theme = "flow";      // hand menu theme id
        public readonly List<string> Text = new List<string>();
        public readonly List<string> Small = new List<string>();
        public readonly List<bool> On = new List<bool>();
        /// <summary>Which page of the list you're on, e.g. "2/5" ("" = only one page).</summary>
        public string Page = "";
        /// <summary>Flow Sidebar: "L" or "R" plus the gap in mm, e.g. "L8" ("" = no sidebar).</summary>
        public string Side = "";
        /// <summary>Side column of categories (Flow Sidebar, or a theme like Juul), and which one is open (-1 = none).</summary>
        public readonly List<string> Cats = new List<string>();
        public int CatOn = -1;

        public void Clear() { Title = ""; Theme = "flow"; Category = -1; Text.Clear(); Small.Clear(); On.Clear(); Page = ""; Side = ""; Cats.Clear(); CatOn = -1; }

        public void Add(string text, string small, bool on)
        {
            if (Text.Count >= 12) return;   // never more than one screen's worth
            Text.Add(Cut(text, 40)); Small.Add(Cut(small, 50)); On.Add(on);
        }

        private static string Cut(string s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length > n ? s.Substring(0, n) : s;

        public int Hash()
        {
            unchecked
            {
                int h = ((Title ?? "").GetHashCode() * 31 + Category) * 31 + (Theme ?? "").GetHashCode();
                for (int i = 0; i < Text.Count; i++) h = h * 31 + Text[i].GetHashCode() * 7 + Small[i].GetHashCode() + (On[i] ? 1 : 0);
                h = (h * 31 + (Page ?? "").GetHashCode()) * 31 + (Side ?? "").GetHashCode();
                foreach (var c in Cats) h = h * 31 + c.GetHashCode();
                h = h * 31 + CatOn;
                return h;
            }
        }
    }

    /// <summary>
    /// Lets everyone in a private room who also has Flow see your hand menu and Deck OS.
    /// It goes over Gorilla Tag's own Photon room (no outside server): about 10 times a second it
    /// sends where your menus are, and when the page changes it sends what the page shows.
    /// Each player's game then rebuilds the menu locally. Nothing is sent outside private rooms.
    /// </summary>
    public static class MenuNet
    {
        private const byte EventCode = 112;
        public const string Magic = "FLOW1";
        private const float PoseInterval = 0.1f;      // 10 times a second
        private const float ContentMinGap = 0.3f;     // page changes: at most ~3 a second
        private const float ContentRefresh = 4f;      // re-send so people who just joined see it

        private enum Anchor : byte { World = 0, LeftHand = 1, RightHand = 2 }
        private enum Kind : byte { Hand = 1, Deck = 2 }

        private static bool hooked;
        private static float nextPose, nextContent;
        private static readonly int[] lastHash = new int[3];
        private static readonly float[] lastSent = new float[3];
        private static bool sentAnything;

        private static readonly Dictionary<int, RemoteMenus> remotes = new Dictionary<int, RemoteMenus>();

        /// <summary>Test only: rebuild your own menus here too (shifted to the side), even offline.</summary>
        public static bool Echo;
        private static readonly Vector3 EchoShift = Vector3.zero;   // the test hides the real menus instead

        public static void Tick(HandMenu hand, DeckOS deck)
        {
            if (!Echo && !PhotonNetwork.InRoom)
            {
                if (remotes.Count > 0) Clear();
                sentAnything = false;
                return;
            }
            Hook();

            try { Send(hand, deck); }
            catch (Exception e) { Plugin.Log.LogWarning("MenuNet send: " + e.Message); nextPose = Time.time + 2f; }

            // Draw everyone else's menus; drop ones we haven't heard from in a while.
            List<int> gone = null;
            foreach (var kv in remotes)
                if (!kv.Value.Update()) (gone ??= new List<int>()).Add(kv.Key);
            if (gone != null) foreach (var a in gone) { remotes[a].Destroy(); remotes.Remove(a); }
        }

        // ---------------- sending ----------------

        private static void Send(HandMenu hand, DeckOS deck)
        {
            float now = Time.time;
            bool handOpen = hand != null && hand.Shown;
            bool deckOpen = deck != null && deck.Open;

            if (now >= nextPose)
            {
                nextPose = now + PoseInterval;
                if (handOpen || deckOpen || sentAnything)
                {
                    var data = new object[] { Magic, "P", handOpen ? HandPose(hand) : null, deckOpen ? DeckPose(deck) : null };
                    Raise(data, false);
                    sentAnything = handOpen || deckOpen;
                }
            }

            if (now < nextContent) return;
            if (handOpen) SendContent(Kind.Hand, hand.Snapshot, now);
            if (deckOpen) SendContent(Kind.Deck, deck.Snapshot, now);
        }

        private static void SendContent(Kind kind, MenuSnapshot s, float now)
        {
            int h = s.Hash();
            int k = (int)kind;
            if (h == lastHash[k] && now - lastSent[k] < ContentRefresh) return;
            lastHash[k] = h;
            lastSent[k] = now;
            nextContent = now + ContentMinGap;
            var data = new object[] { Magic, "C", (byte)kind, s.Title ?? "", s.Category, s.Text.ToArray(), s.Small.ToArray(), s.On.ToArray(), s.Theme ?? "flow",
                                    s.Page ?? "", s.Side ?? "", s.Cats.ToArray(), s.CatOn };
            Raise(data, true);
        }

        /// <summary>Flow accounts: who uses Flow ("I") and signed console commands ("K").</summary>
        public static void SendExtra(object[] data, bool reliable) { if (Game.InRoom || Echo) Raise(data, reliable); }

        private static void Raise(object[] data, bool reliable)
        {
            if (Echo) { Receive(-1, data); return; }
            PhotonNetwork.RaiseEvent(EventCode, data, new RaiseEventOptions { Receivers = ReceiverGroup.Others },
                reliable ? SendOptions.SendReliable : SendOptions.SendUnreliable);
        }

        /// <summary>The hand menu, relative to the hand that holds it (so others see it glued to your hand).</summary>
        private static object[] HandPose(HandMenu hand)
        {
            var root = hand.Root;
            if (!hand.PcMode)
            {
                bool right = MenuSettings.MenuOnRightHand;
                var anchor = Game.RigHand(-1, right);
                if (anchor != null)
                {
                    var lp = anchor.InverseTransformPoint(root.position);
                    var lr = Quaternion.Inverse(anchor.rotation) * root.rotation;
                    return new object[] { (byte)(right ? Anchor.RightHand : Anchor.LeftHand), lp, lr, root.lossyScale.x / Mathf.Max(0.0001f, anchor.lossyScale.x) };
                }
            }
            return new object[] { (byte)Anchor.World, root.position, root.rotation, root.lossyScale.x };
        }

        private static object[] DeckPose(DeckOS deck)
        {
            var root = deck.Root;
            return new object[] { (byte)Anchor.World, root.position, root.rotation, root.lossyScale.x };
        }

        // ---------------- receiving ----------------

        private static void Hook()
        {
            if (hooked || PhotonNetwork.NetworkingClient == null) return;
            PhotonNetwork.NetworkingClient.EventReceived += OnEvent;
            hooked = true;
        }

        private static void OnEvent(EventData ev)
        {
            if (ev.Code != EventCode) return;
            if (!Game.InRoom) return;
            if (ev.CustomData is object[] d) Receive(ev.Sender, d);
        }

        private static void Receive(int actor, object[] d)
        {
            try
            {
                if (d.Length < 2 || !(d[0] is string m) || m != Magic) return;
                if (d[1] as string == "I" || d[1] as string == "K") { FlowConsole.Receive(actor, d); return; }
                if (d[1] as string == "L" && d.Length >= 4) { Loudspeaker.Receive(actor, d); return; }
                if (!remotes.TryGetValue(actor, out var r)) remotes[actor] = r = new RemoteMenus(actor);

                if (d[1] as string == "P" && d.Length >= 4)
                {
                    r.SetPose(Kind.Hand, d[2] as object[]);
                    r.SetPose(Kind.Deck, d[3] as object[]);
                }
                else if (d[1] as string == "C" && d.Length >= 8)
                {
                    var s = new MenuSnapshot { Title = d[3] as string ?? "", Category = d[4] is int c ? c : -1 };
                    if (d.Length >= 9 && d[8] is string th) s.Theme = th;
                    // Newer senders also say the page, the sidebar and the category column.
                    if (d.Length >= 13)
                    {
                        s.Page = d[9] as string ?? ""; s.Side = d[10] as string ?? "";
                        if (d[11] is string[] cats) for (int i = 0; i < cats.Length && i < 16; i++) s.Cats.Add(cats[i] ?? "");
                        s.CatOn = d[12] is int co ? co : -1;
                    }
                    var text = d[5] as string[]; var small = d[6] as string[]; var on = d[7] as bool[];
                    if (text != null)
                        for (int i = 0; i < text.Length && i < 12; i++)
                            s.Add(text[i], small != null && i < small.Length ? small[i] : "", on != null && i < on.Length && on[i]);
                    r.SetContent((Kind)(byte)d[2], s);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("MenuNet receive: " + e.Message); }
        }

        /// <summary>Draws a read-only hand menu showing a snapshot, in the snapshot's theme (also used by the theme preview).</summary>
        public static void DrawHandCopy(Panel panel, MenuSnapshot content) => Side.DrawHandCopy(panel, content);

        public static void Clear()
        {
            foreach (var r in remotes.Values) r.Destroy();
            remotes.Clear();
        }

        // ---------------- one player's menus, rebuilt here ----------------

        private class RemoteMenus
        {
            private readonly int actor;
            private readonly Side hand = new Side(Kind.Hand), deck = new Side(Kind.Deck);
            private float lastHeard;

            public RemoteMenus(int actor) { this.actor = actor; lastHeard = Time.time; }

            public void SetPose(Kind k, object[] p)
            {
                lastHeard = Time.time;
                var side = k == Kind.Hand ? hand : deck;
                if (p == null || p.Length < 4) { side.Visible = false; return; }
                side.Anchor = (Anchor)(byte)p[0];
                side.Pos = (Vector3)p[1];
                side.Rot = (Quaternion)p[2];
                side.Scale = Convert.ToSingle(p[3]);
                if (!side.Visible) side.Snap = true;
                side.Visible = true;
            }

            public void SetContent(Kind k, MenuSnapshot s)
            {
                lastHeard = Time.time;
                (k == Kind.Hand ? hand : deck).SetContent(s);
            }

            /// <returns>false once this player has gone quiet (left, or closed everything).</returns>
            public bool Update()
            {
                bool alive = Time.time - lastHeard < 2f && Game.RigOf(actor) != null;
                hand.Update(alive ? actor : (int?)null);
                deck.Update(alive ? actor : (int?)null);
                return alive;
            }

            public void Destroy() { hand.Destroy(); deck.Destroy(); }
        }

        private class Side
        {
            private readonly Kind kind;
            private Panel panel;
            private MenuSnapshot content = new MenuSnapshot();
            private bool dirty = true;
            public bool Visible, Snap;
            public Anchor Anchor;
            public Vector3 Pos;
            public Quaternion Rot = Quaternion.identity;
            public float Scale = 1f;

            public Side(Kind kind) { this.kind = kind; }

            public void SetContent(MenuSnapshot s) { content = s; dirty = true; }

            public void Update(int? actor)
            {
                if (!actor.HasValue || !Visible) { if (panel != null) panel.SetVisible(false); return; }

                // Where it should be, in this game's world.
                Vector3 pos = Pos; Quaternion rot = Rot; float scale = Scale;
                if (Echo) pos += EchoShift;
                if (Anchor != Anchor.World)
                {
                    var h = Game.RigHand(actor.Value, Anchor == Anchor.RightHand);
                    if (h == null) { if (panel != null) panel.SetVisible(false); return; }
                    pos = h.TransformPoint(Pos) + (Echo ? EchoShift : Vector3.zero);
                    rot = h.rotation * Rot;
                    scale = Scale * h.lossyScale.x;
                }

                if (panel == null) panel = new Panel(kind == Kind.Hand ? "GTagMenu RemoteHand" : "GTagMenu RemoteDeck", 0.016f);
                panel.SetVisible(true);
                var t = panel.Root;
                if (Snap || Anchor != Anchor.World)
                {
                    // Glued to a hand: the hand itself is already smooth, so follow it exactly.
                    t.SetPositionAndRotation(pos, rot);
                    Snap = false;
                }
                else
                {
                    // World poses arrive ~10 times a second: glide between them so it never looks jumpy.
                    float k = 1f - Mathf.Exp(-Time.deltaTime * 14f);
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, pos, k), Quaternion.Slerp(t.rotation, rot, k));
                }
                t.localScale = Vector3.one * scale;

                if (dirty) { dirty = false; if (kind == Kind.Hand) DrawHand(); else DrawDeck(); }
            }

            // Simplified copies of the real menus: same look, but nothing to press.

            private void DrawHand() => DrawHandCopy(panel, content);

            /// <summary>Draws a read-only hand menu showing a snapshot, in the snapshot's theme.</summary>
            public static void DrawHandCopy(Panel panel, MenuSnapshot content)
            {
                // Same sizes as the real hand menu, drawn in the sender's theme.
                const float W = 0.20f, H = 0.28f, Edge = 0.010f, Sq = 0.028f, Gap = 0.0045f;
                var th = HandTheme.Find(content.Theme);
                panel.Clear();
                var file = th.File;
                if (file != null)
                {
                    var view = new UI.Themes.ThemeView { Title = content.Title, Version = "v" + Plugin.Version, Home = content.Title == Plugin.Name };
                    for (int i = 0; i < content.Text.Count; i++) view.Rows.Add(new UI.Themes.ThemeRow { Text = content.Text[i], On = content.On[i] });
                    for (int i = 0; i < content.Cats.Count; i++) view.Categories.Add(new UI.Themes.ThemeRow { Text = content.Cats[i], On = i == content.CatOn });
                    UI.Themes.ThemeRenderer.Draw(panel, file, view, pressable: false);
                    return;
                }
                th.DrawBody(panel, W, H);
                float f = th.ButtonFront(panel), z = panel.Front;
                float topY = H / 2f - Edge - Sq / 2f - 0.004f;
                float right = W / 2f - Edge - 0.002f;
                var icons = new[] { IconKind.Home, IconKind.Search, IconKind.Players };
                for (int i = 0; i < 3; i++)
                {
                    float ix = right - Sq / 2f - i * (Sq + Gap);
                    th.Btn(panel, ix, topY, Sq, Sq, null, null);
                    panel.Icon(icons[i], ix, topY, f, Sq * 0.5f, th.Text);
                }
                float discRight = right - 3 * (Sq + Gap) + Gap - Gap, discLeft = -W / 2f + Edge + 0.002f;
                th.Btn(panel, (discLeft + discRight) / 2f, topY, discRight - discLeft, Sq, "Disconnect", null, th.Danger);

                float innerW = W - Edge * 2f;
                float contentTop = topY - Sq / 2f - 0.0032f, titleH = 0.013f;
                panel.Label(content.Title, 0f, contentTop - titleH / 2f, z, innerW, titleH * 0.95f, th.Title, TMPro.TextAlignmentOptions.Left, bold: true);
                float botY = -H / 2f + Edge + Sq / 2f + 0.004f;
                float listTop = contentTop - titleH - 0.0028f, listBottom = botY + Sq / 2f + 0.007f;
                int per = Mathf.Max(MenuSettings.MinButtonsPerPage, content.Text.Count);
                float bh = (listTop - listBottom - (per - 1) * Gap) / per;
                var align = TMPro.TextAlignmentOptions.Left;
                for (int i = 0; i < content.Text.Count; i++)
                {
                    float y = listTop - bh / 2f - i * (bh + Gap);
                    th.Btn(panel, 0f, y, innerW, bh, null, null, content.On[i] ? th.ButtonOn : th.Button);
                    bool two = !string.IsNullOrEmpty(content.Small[i]);
                    panel.Label(content.Text[i], 0f, two ? y + bh * 0.15f : y, f, innerW - 0.02f, Mathf.Min(bh * (two ? 0.32f : 0.36f), 0.015f), th.Text, align, bold: true);
                    if (two) panel.Label(content.Small[i], 0f, y - bh * 0.2f, f, innerW - 0.02f, Mathf.Min(bh * 0.25f, 0.0108f), th.SubText, align);
                }
                float lx = -W / 2f + Edge + 0.002f + Sq / 2f, rx = W / 2f - Edge - 0.002f - Sq / 2f;
                th.Btn(panel, lx, botY, Sq, Sq, null, null);
                panel.Icon(IconKind.ChevronLeft, lx, botY, f, Sq * 0.5f, th.Text);
                th.Btn(panel, rx, botY, Sq, Sq, null, null);
                panel.Icon(IconKind.ChevronRight, rx, botY, f, Sq * 0.5f, th.Text);
                th.Btn(panel, 0f, botY, rx - lx - Sq - Gap * 2f, Sq, content.Title == "Home" ? "Home" : "Back", null);
                if (!string.IsNullOrEmpty(content.Page))
                    panel.Label(content.Page, W / 2f - Edge - 0.022f, contentTop - titleH / 2f, z, 0.04f, 0.011f, th.SubText, TMPro.TextAlignmentOptions.Right);

                // Flow Sidebar: the category column, on the sender's side and at their gap.
                if (content.Side.Length > 0 && content.Cats.Count > 0)
                {
                    const float colW = 0.088f;
                    float sideSign = content.Side[0] == 'R' ? 1f : -1f;
                    int.TryParse(content.Side.Substring(1), out int gapMm);
                    float cx = sideSign * (W / 2f + gapMm / 1000f + colW / 2f);
                    panel.Slab(cx, 0f, 0f, colW, H, 0.016f, 0.014f, th.BodyTop, th.BodyBottom, Panel.QBody);
                    float cw = colW - Edge * 2f, cbh = (H - Edge * 2f - Sq - Gap - 5 * Gap) / 6f;
                    for (int i = 0; i < content.Cats.Count && i < 6; i++)
                    {
                        float cy = H / 2f - Edge - cbh / 2f - i * (cbh + Gap);
                        th.Btn(panel, cx, cy, cw, cbh, null, null, i == content.CatOn ? th.ButtonOn : th.Button);
                        panel.Label(content.Cats[i], cx, cy, f, cw - 0.008f, Mathf.Min(cbh * 0.42f, 0.0135f), th.Text, TMPro.TextAlignmentOptions.Center, bold: true);
                    }
                }
                panel.Hits.Clear();   // nothing on someone else's menu is pressable
            }

            private void DrawDeck()
            {
                const float W = 1.0f, H = 0.6f, SideW = 0.215f, Pad = 0.022f, Gap = 0.011f;
                panel.Clear();
                panel.GlassBody(W, H, 0.026f);
                float z = panel.Front - 0.002f;
                float top = H / 2f - Pad, x0 = -W / 2f + 0.012f;

                panel.Label(Plugin.Name, x0 + 0.02f + 0.08f, top - 0.02f, z, 0.16f, 0.028f, Theme.Text, TMPro.TextAlignmentOptions.Left, bold: true);
                panel.Shape(-W / 2f + SideW, 0f, z, 0.0012f, H - 0.08f, 0.0006f, new Color(1f, 1f, 1f, 0.08f));
                float y = top - 0.1f;
                var cats = MenuRegistry.Categories;
                for (int i = 0; i < cats.Count; i++)
                {
                    if (i == content.Category) panel.Shape(x0 + (SideW - 0.012f) / 2f, y, z, SideW - 0.036f, 0.05f, 0.009f, new Color(1f, 1f, 1f, 0.1f));
                    panel.Icon(cats[i].Icon, x0 + 0.038f, y, z - 0.001f, 0.022f);
                    panel.Label(cats[i].Name, x0 + 0.066f + 0.06f, y, z - 0.001f, 0.12f, 0.022f, Theme.Text, TMPro.TextAlignmentOptions.Left, bold: true);
                    y -= 0.058f;
                }

                float left = -W / 2f + SideW + Pad, right = W / 2f - Pad;
                panel.Label(content.Title, left + 0.2f, top - 0.022f, z, 0.4f, 0.042f, Theme.Text, TMPro.TextAlignmentOptions.Left, bold: true);
                const int cols = 3;
                float cw = (right - left - (cols - 1) * Gap) / cols, ch = 0.1f, gy = top - 0.13f;
                for (int i = 0; i < content.Text.Count && i < 12; i++)
                {
                    float cx = left + cw / 2f + (i % cols) * (cw + Gap), cy = gy - ch / 2f - (i / cols) * (ch + Gap);
                    if (cy - ch / 2f < -H / 2f + Pad) break;
                    panel.Shape(cx, cy, z, cw, ch, 0.009f, content.On[i] ? Theme.ButtonOn : new Color(0.17f, 0.19f, 0.25f, 0.92f));
                    panel.Label(content.Text[i], cx, cy + ch * 0.17f, z - 0.001f, cw - 0.036f, ch * 0.27f, Theme.Text, TMPro.TextAlignmentOptions.Left, bold: true);
                    if (!string.IsNullOrEmpty(content.Small[i]))
                        panel.Label(content.Small[i], cx, cy - ch * 0.17f, z - 0.001f, cw - 0.036f, ch * 0.38f, Theme.SubText, TMPro.TextAlignmentOptions.TopLeft, wrap: true).fontSizeMax = ch * 0.19f * 12f;
                }
            }

            public void Destroy()
            {
                if (panel != null && panel.Root != null) UnityEngine.Object.Destroy(panel.Root.gameObject);
                panel = null;
            }
        }
    }
}
