using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GorillaLocomotion;
using GTagMenu.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GTagMenu.Core.Splash
{
    /// <summary>
    /// Don't Splash: cross the hall without staying in the water. Seven rounds, less time in each.
    /// Round 1 the platforms hold. From round 2 every pad takes three taps before it is under water, and pipes swing harder with every tap.
    /// </summary>
    public class DontSplash : MonoBehaviour, IMiniGame
    {
        // ---- the rules, all in one place
        const int Rounds = 7;
        static readonly float[] Seconds = { 100, 90, 80, 70, 60, 52, 45 };
        const float SlowShark = 24, FastShark = 41;                         // metres per second in round 1 and round 7
        const float BiteReach = 1.15f, EatTime = 2.9f, DeadlyFall = -14;
        static readonly Vector3 Where = new Vector3(-10, 700, -44);

        enum Phase { Ready, Running, Eaten, Over, Cleared }
        public static DontSplash Current { get; private set; }
        public string Group => "Don't Splash"; public string Title => map; public bool Playing { get; private set; }
        public string Status => loading ? "Loading..." : Playing ? $"R{Round}  {Clock}" : "";
        public int Round { get; private set; } = 1;
        internal bool InWater { get; private set; } internal Shark Mako; internal List<Platform> Platforms = new List<Platform>(); internal GameObject Level; internal string PhaseName => phase.ToString();

        string map; bool loading, sky, deep, wasInWater, feetDry; readonly bool[] handDry = new bool[2]; Phase phase; float left, phaseStart, surface, grounded = -9, inAir, lastHandTouch = -9; int counted; Platform standing;
        readonly Dictionary<Collider, Platform> owners = new Dictionary<Collider, Platform>(); readonly Collider[] touching = new Collider[2]; readonly Vector3[] handWas = new Vector3[2];
        Transform spawn, goal, water; GameObject kit, screen; Words board, board2, endBoard, message; Material screenMat; Dictionary<string, AudioSource> sound; Color screenNow; Vector3 lastVelocity;

        string Clock => $"{Mathf.CeilToInt(Mathf.Max(0, left)) / 60}:{Mathf.CeilToInt(Mathf.Max(0, left)) % 60:00}";
        float Depth => deep ? 9 : 1.6f; float BaseY => Where.y; float Since => Time.time - phaseStart;
        static GTPlayer P => GTPlayer.Instance; static Rigidbody Body => P.playerRigidBody; static Vector3 Head => Game.Head.position;

        internal void Setup(string name) { map = name; sky = name == "Skyrise"; deep = name == "Deep Water"; Game.All.Add(this); }
        public void Play() { if (!Playing && !loading) StartCoroutine(Enter()); }

        IEnumerator Enter()
        {
            loading = true; yield return Stage.Load("splash.bundle"); loading = false;
            GameObject level = Stage.Get("splash.bundle", map), mako = Stage.Get("splash.bundle", "Mako"), parts = Stage.Get("splash.bundle", "Kit"); if (level == null || mako == null || parts == null || !Stage.CanStart()) yield break;
            try { Open(level, mako, parts); } catch (Exception e) { Plugin.Log.LogError(e); Close(false); ExtraKit.Notice("Don't Splash could not be opened."); }
        }
        void Open(GameObject prefab, GameObject mako, GameObject parts)
        {
            Level = Stage.Open(this, prefab, Where, sky ? "metal" : "rock"); var t = Level.transform; spawn = t.Find("Spawn"); goal = t.Find("Goal"); water = t.Find("Water");
            if (GorillaTagScripts.MovingSurfaceManager.instance == null) gameObject.AddComponent<GorillaTagScripts.MovingSurfaceManager>();   // platforms sign up with this; it is missing in some maps
            Platforms.Clear(); owners.Clear(); int id = 910000; foreach (Transform c in t.Find("Platforms")) { var p = new Platform(c, sky, ref id); Platforms.Add(p); foreach (var k in c.GetComponentsInChildren<Collider>()) owners[k] = p; }
            Mako = Instantiate(mako, t).AddComponent<Shark>(); Mako.Setup(t.Find("Lair")); Mako.Bit = Bitten;
            kit = Instantiate(parts, t); sound = kit.GetComponentsInChildren<AudioSource>().ToDictionary(a => a.name); Material M(string n) { var r = kit.transform.Find(n).GetComponent<Renderer>(); r.gameObject.SetActive(false); return r.sharedMaterial; }
            Material letters = M("Letters"), front = M("Front letters"), sign = M("Sign");
            Words Board(string at, float w, float h, float size) { var a = t.Find(at); var q = Instantiate(kit.transform.Find("Sign").gameObject, a, false); q.SetActive(true); q.GetComponent<Renderer>().sharedMaterial = sign; q.transform.localPosition = Vector3.zero; q.transform.localRotation = Quaternion.Euler(0, 180, 0); q.transform.localScale = new Vector3(w / 2, h / 2, 1); var b = Words.Make(a, letters, size); b.transform.localPosition = Vector3.forward * .03f; b.transform.localRotation = Quaternion.Euler(0, 180, 0); return b; }
            board = Board("Board", 7.6f, 2.9f, .85f); board2 = Board("Board 2", 7.6f, 2.9f, .85f); Mako.AddWake(letters); endBoard = Board("End board", 2.2f, .75f, .6f); endBoard.Set("EXIT", new Color(.5f, 1, .7f));
            var head = Game.Head; screen = kit.transform.Find("Screen").gameObject; screenMat = new Material(screen.GetComponent<Renderer>().sharedMaterial) { mainTexture = Texture2D.whiteTexture }; screen.GetComponent<Renderer>().sharedMaterial = screenMat; screen.transform.SetParent(head, false); screen.transform.localPosition = Vector3.forward * .25f; screen.transform.localRotation = Quaternion.identity; screen.transform.localScale = Vector3.one; screen.SetActive(false);
            message = Words.Make(t, front, .1f); Playing = true; Current = this; sound[sky ? "wind" : "pool"].Play(); StartRound(1);
        }
        public void Leave() { if (Playing) Close(true); }
        void Close(bool goHome)
        {
            Playing = false; if (Current == this) Current = null; if (P != null) P.disableMovement = false; if (screen != null) Destroy(screen); if (screenMat != null) Destroy(screenMat);
            Platforms.Clear(); owners.Clear(); Level = null; Mako = null; standing = null; Stage.Close(goHome);
        }

        // ------------------------------------------------------------------ rounds
        void Go(Phase p) { phase = p; phaseStart = Time.time; }
        internal void StartRound(int n)
        {
            Round = n; left = Seconds[n - 1]; counted = 4; surface = BaseY; InWater = wasInWater = false; standing = null; P.disableMovement = false; screenNow = new Color(0, 0, 0, 1);
            foreach (var p in Platforms) p.Reset(); Mako.TopSpeed = Mathf.Lerp(SlowShark, FastShark, (n - 1f) / (Rounds - 1)); Mako.Reset(); sound["chase"].Stop(); Stage.Teleport(spawn); Go(Phase.Ready);
        }
#if SELFTEST
        internal void TestTime(float t) => left = t;
#endif
        void Say(string s, Color c) => message.Set(s, c);
        static readonly Color Pale = new Color(.93f, .98f, 1), Red = new Color(1, .3f, .22f), Lime = new Color(.55f, 1, .7f), Amber = new Color(1, .8f, .3f);

        void Rules()
        {
            switch (phase)
            {
                case Phase.Ready:
                    int n = 3 - Mathf.FloorToInt(Since - 1); if (n < counted && n <= 3) { counted = n; if (n > 0) sound["beep"].Play(); }
                    Say($"ROUND {Round}\n{(Round == 1 ? "GET TO THE EXIT" : sky ? "THE PIPES SWING MORE" : "3 TAPS EACH")}\n{(n > 3 ? "" : Mathf.Max(1, n).ToString())}", Pale); if (n <= 0) { sound["go"].Play(); Go(Phase.Running); } break;
                case Phase.Running:
                    float was = left; left -= Time.deltaTime; if (left < 10 && Mathf.CeilToInt(left) != Mathf.CeilToInt(was) && left > 0) sound["beep"].Play();
                    if (left <= 0 && was > 0) { sound["roar"].transform.position = Head; sound["roar"].Play(); foreach (var p in Platforms) p.Snap(); }
                    if (left <= 0 && !sky) surface = Mathf.MoveTowards(surface, BaseY + 2.4f, .6f * Time.deltaTime);
                    if (left <= 0) Say(sky ? "TIME'S UP\nTHE CABLES SNAP" : "TIME'S UP\nTHE WATER RISES", Red); else if (InWater) Say("GET OUT!", Red); else Say(Since < .8f ? "GO!" : "", Lime);
                    var h = Head; bool across = h.z > goal.position.z + .2f && h.y > BaseY + .5f && !InWater; if (across && left > 0) { sound["win"].Play(); Mako.GiveUp(); Go(Phase.Cleared); break; }
                    if (h.y < BaseY + DeadlyFall || sky && left < -9) Die("YOU FELL"); break;
                case Phase.Cleared:
                    Say(Round == Rounds ? "YOU SURVIVED\nALL 7 ROUNDS" : $"ROUND {Round} CLEAR", Lime); if (Since > (Round == Rounds ? 5 : 2)) { if (Round == Rounds) { Leave(); ExtraKit.Notice($"You beat Don't Splash: {map}!"); } else StartRound(Round + 1); } break;
                case Phase.Eaten: Say("", Red); if (Since > EatTime) Die("THE MAKO GOT YOU"); break;
                case Phase.Over: Say($"{reason}\nROUND {Round}", Red); if (Since > 3) StartRound(1); break;
            }
        }
        string reason;
        void Die(string why) { reason = why; sound["lose"].Play(); sound["chase"].Stop(); Stage.Teleport(spawn); P.disableMovement = true; Mako.Reset(); foreach (var p in Platforms) p.Reset(); surface = BaseY; InWater = false; Go(Phase.Over); }
        void Bitten() { sound["chomp"].Play(); GorillaTagger.Instance.StartVibration(true, 1, .15f); GorillaTagger.Instance.StartVibration(false, 1, .15f); screenNow = new Color(.45f, 0, 0, .75f); }

        void Update()
        {
            if (!Playing) return; if (!Game.Ready || Level == null) { Close(false); return; }
            if (!Game.Allowed) { Leave(); ExtraKit.Notice("You joined a public room, so Don't Splash closed."); return; }
            var h = Head - Where; if (h.x < -9 || h.x > 29 || h.z < -9 || h.z > 97 || h.y > 25 || h.y < -60) { Close(false); return; }   // the game moved you somewhere else
            Hands(); Rules(); if (!Playing) return;
            if (water != null) { var w = water.position; w.y = surface; water.position = w; }
            bool show = phase == Phase.Running || phase == Phase.Cleared; if (board.transform.parent.gameObject.activeSelf != show) { board.transform.parent.gameObject.SetActive(show); board2.transform.parent.gameObject.SetActive(show); }
            foreach (var b in new[] { board, board2 }) b.Set($"ROUND {Round} OF {Rounds}\nTIME {Clock}\n{(Round == 1 ? "PLATFORMS HOLD" : sky ? "PIPES SWING" : "3 TAPS EACH")}", left < 10 ? Red : Amber);
        }
        void LateUpdate()
        {
            if (!Playing || message == null) return; var head = Game.Head; var flat = head.forward; float k = 1 - Mathf.Exp(-9 * Time.deltaTime); var at = head.position + flat * 1.6f + head.up * .1f;
            message.transform.position = (message.transform.position - at).magnitude > 3 ? at : Vector3.Lerp(message.transform.position, at, Mathf.Max(k, .3f)); message.transform.rotation = Quaternion.LookRotation(message.transform.position - head.position);
            bool under = !sky && head.position.y < surface; float a = phase == Phase.Eaten ? Mathf.InverseLerp(EatTime - .7f, EatTime - .1f, Since) : 0;
            var want = phase == Phase.Eaten ? Color.Lerp(new Color(.25f, .02f, .03f, .45f), new Color(0, 0, 0, 1), a) : phase == Phase.Over ? new Color(0, 0, 0, Since < 2.6f ? .93f : 1) : under ? (deep ? new Color(.0f, .09f, .14f, .62f) : new Color(.04f, .4f, .46f, .42f)) : new Color(screenNow.r, screenNow.g, screenNow.b, 0);
            screenNow = Color.Lerp(screenNow, want, 1 - Mathf.Exp(-(under ? 25 : 6) * Time.deltaTime)); screenMat.SetColor("_Color", screenNow); bool on = screenNow.a > .01f; if (screen.activeSelf != on) screen.SetActive(on);
        }

        // ------------------------------------------------------------------ taps
        Platform Owner(Collider c) => c != null && owners.TryGetValue(c, out var p) ? p : null;
        void Hands()
        {
            for (int i = 0; i < 2; i++)
            {
                P.GetHandTapData(i == 0, StiltID.None, out bool touch, out _, out _, out _, out RaycastHit hit, out _, out _); var now = touch ? hit.collider : null; handDry[i] = now != null && hit.point.y > surface - .02f;
                if (now != null && Owner(now) != null) lastHandTouch = Time.time; if (now != null && Owner(now) != Owner(touching[i])) Hit(Owner(now)); else if (now != null && touching[i] == null) Hit(Owner(now)); touching[i] = now;
            }
        }
        internal void Hit(Platform p)
        {
            if (p == null || phase != Phase.Running || !p.Tap(Round, lastVelocity)) return; Play3D(p.Hangs ? "creak" : p.Gone ? "sink" : "tap", Head + Vector3.down * .5f, Round > 1 ? 1 : .5f);
        }
        void Play3D(string n, Vector3 at, float volume) { var a = sound[n]; a.transform.position = at; a.PlayOneShot(a.clip, volume); }

        // ------------------------------------------------------------------ water, walking and the shark
        void FixedUpdate()
        {
            if (!Playing || !Game.Ready || Level == null) return; float dt = Time.fixedDeltaTime; var head = Head; bool alive = phase == Phase.Ready || phase == Phase.Running || phase == Phase.Cleared;
            foreach (var p in Platforms) p.Step(dt);
            // crouching on a pad that has sunk a bit is still dry
            InWater = !sky && alive && head.y - surface < (feetDry || handDry[0] || handDry[1] ? .15f : .42f); if (InWater && !wasInWater) { sound["splash"].pitch = UnityEngine.Random.Range(.9f, 1.1f); sound["splash"].Play(); } wasInWater = InWater;
            if (phase == Phase.Running && InWater) { if (Mako.State == Shark.Mood.Waiting) { Play3D("roar", Mako.transform.position, 1); } if (!sound["chase"].isPlaying) sound["chase"].Play(); Mako.Hunt(); }
            else if (Mako.State == Shark.Mood.Chasing) { Mako.GiveUp(); sound["chase"].Stop(); }
            Mako.Step(dt, head, surface, Depth, Game.Head.forward);
            if (Mako.State == Shark.Mood.Chasing && InWater && (Mako.Mouth - head).magnitude < BiteReach) { Mako.Eat(); P.disableMovement = true; sound["chase"].Stop(); sound["roar"].transform.position = head; sound["roar"].Play(); Go(Phase.Eaten); }
            if (phase == Phase.Eaten) Held(dt); else if (phase == Phase.Over) Body.linearVelocity = Vector3.zero; else { bool walked = Walk(dt, head); if (InWater && !Fly.Instance.On) Swim(dt, head, walked); }
            lastVelocity = Body.linearVelocity;
        }
        /// Dragged under and shaken. Your body follows the jaws.
        void Held(float dt)
        {
            float s = Since; float y = surface + Mathf.Lerp(.35f, -Mathf.Min(Depth - .75f, 2.2f), Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, 1.5f, s))); var side = Vector3.ProjectOnPlane(Game.Head.right, Vector3.up).normalized; float shake = Mathf.Sin(s * 13) * Mathf.InverseLerp(.35f, .8f, s) * 1.6f;
            Body.linearVelocity = Vector3.ClampMagnitude(new Vector3(side.x * shake, (y - Head.y) * 7, side.z * shake), 9);
        }
        void Swim(float dt, Vector3 head, bool walked)
        {
            var v = Body.linearVelocity; bool holding = touching[0] != null || touching[1] != null;
            if (!holding) { v -= Physics.gravity * dt; float up = Mathf.Clamp((surface + .12f - head.y) * 3.2f, -1.5f, 2.6f); if (v.y < 3) v.y = Mathf.Lerp(v.y, up, 1 - Mathf.Exp(-5 * dt)); if (!walked) { float drag = Mathf.Exp(-1.3f * dt); v.x *= drag; v.z *= drag; } }
            // pulling your hands through the water pushes you the other way
            for (int i = 0; i < 2; i++)
            {
                var hand = (i == 0 ? P.LeftHand : P.RightHand).controllerTransform; if (hand == null) continue; var rel = P.transform.InverseTransformPoint(hand.position) - P.transform.InverseTransformPoint(head); var pull = P.transform.TransformVector(rel - handWas[i]) / dt; handWas[i] = rel;
                if (!holding && pull.magnitude > .8f && pull.magnitude < 12 && hand.position.y < surface + .1f) v -= pull * (2.6f * dt);
            }
            if (v.magnitude > 6.5f) v = v.normalized * 6.5f; Body.linearVelocity = v;
        }
        /// PC without a headset: walk and jump with the keyboard. Landing counts as a tap.
        bool Walk(float dt, Vector3 head)
        {
            bool ground = Physics.SphereCast(head, .14f, Vector3.down, out var hit, .72f, P.locomotionEnabledLayers, QueryTriggerInteraction.Ignore); var on = ground ? Owner(hit.collider) : null; feetDry = ground && hit.point.y > surface - .02f;
            if (ground) { if ((inAir > .12f || on != standing) && Time.time - lastHandTouch > .6f) Hit(on); inAir = 0; grounded = Time.time; } else inAir += dt; standing = on;
            var k = Input.Keys; if (Fly.Instance.On || k == null || !Input.Focused) return false; Vector3 f = Vector3.ProjectOnPlane(Game.Head.forward, Vector3.up).normalized, r = Vector3.Cross(Vector3.up, f), go = Vector3.zero;
            if (k.wKey.isPressed) go += f; if (k.sKey.isPressed) go -= f; if (k.dKey.isPressed) go += r; if (k.aKey.isPressed) go -= r; bool jump = k.spaceKey.isPressed; if (go == Vector3.zero && !jump) return false;
            var v = Body.linearVelocity; var carry = on != null ? on.Velocity : Vector3.zero; if (go != Vector3.zero) { var w = go.normalized * (InWater ? 3.2f : 5) + new Vector3(carry.x, 0, carry.z); float a = 1 - Mathf.Exp(-(ground ? 14 : 5) * dt); v.x = Mathf.Lerp(v.x, w.x, a); v.z = Mathf.Lerp(v.z, w.z, a); }
            if (jump && v.y < 1.5f && (Time.time - grounded < .1f && inAir < .1f || InWater && head.y > surface - .3f)) { v.y = 5.2f; grounded = -9; inAir = .13f; }
            Body.linearVelocity = v; return go != Vector3.zero;
        }
    }
}
