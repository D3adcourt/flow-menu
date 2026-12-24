using System;
using System.Collections.Generic;
using System.Linq;
using GorillaTagScripts;
using UnityEngine;

namespace GTagMenu.Core.Splash
{
    /// <summary>Words in the world, drawn from the lettering picture in the bundle, so they do not depend on the game's fonts.</summary>
    public class Words : MonoBehaviour
    {
        Mesh mesh; string text; float size; Color colour;
        public static Words Make(Transform parent, Material mat, float size)
        { var g = new GameObject("Words"); g.transform.SetParent(parent, false); var w = g.AddComponent<Words>(); w.mesh = new Mesh(); w.size = size; g.AddComponent<MeshFilter>().sharedMesh = w.mesh; g.AddComponent<MeshRenderer>().sharedMaterial = mat; return w; }
        public void Set(string s, Color c)
        {
            if (s == text && c == colour) return; text = s; colour = c; var p = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var t = new List<int>(); var lines = (s ?? "").Split('\n'); float w = size * .5f;
            for (int l = 0; l < lines.Length; l++) for (int i = 0; i < lines[l].Length; i++)
            {
                int k = lines[l][i] - 32; if (k <= 0 || k > 94) continue; float x = (i - lines[l].Length / 2f) * w, y = (lines.Length / 2f - l - 1) * size; int v = p.Count;
                for (int q = 0; q < 4; q++) { float a = q >> 1, b = q == 1 || q == 2 ? 1 : 0; p.Add(new Vector3(x + a * w, y + b * size, 0)); uv.Add(new Vector2((k % 16 + a) / 16f, 1 - (k / 16 + 1 - b) / 6f)); col.Add(c); }
                t.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            }
            mesh.Clear(); mesh.SetVertices(p); mesh.SetUVs(0, uv); mesh.SetColors(col); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
        }
        void OnDestroy() => Destroy(mesh);
    }

    /// <summary>A pad that sinks a little with every tap, or a hanging pipe that swings harder with every tap.</summary>
    public class Platform
    {
        public const int MaxTaps = 3;
        static readonly float[] Drop = { 0, .12f, .24f, 2.4f };          // how far a pad has sunk after 0, 1, 2 and 3 taps
        static readonly float[] Push = { 0, .05f, .08f, .12f };           // how hard a pipe is pushed by tap 1, 2, 3 (radians per second)
        public readonly Transform Body; public readonly bool Hangs; public int Taps { get; private set; }
        public Vector3 Velocity { get; private set; }
        readonly Vector3 home; readonly Renderer[] skin; readonly MaterialPropertyBlock block = new MaterialPropertyBlock(); readonly Color[] paint;
        float sunk, sinkSpeed, wobble, lastTap = -9; bool falling; Vector2 angle, spin; float fallSpeed;

        public Platform(Transform body, bool hangs, ref int id)
        {
            Body = body; Hangs = hangs; home = body.localPosition; skin = body.GetComponentsInChildren<Renderer>(); paint = skin.Select(r => r.sharedMaterial.GetColor("_Color")).ToArray();
            var rb = body.gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            // the game's own marker for things your hands may ride on; every one needs its own number
            foreach (var c in body.GetComponentsInChildren<Collider>()) { var m = c.gameObject.AddComponent<MovingSurface>(); HarmonyLib.AccessTools.Field(typeof(MovingSurface), "uniqueId").SetValue(m, id++); }
        }
        public void Reset() { Taps = 0; sunk = sinkSpeed = wobble = fallSpeed = 0; angle = spin = Vector2.zero; falling = false; lastTap = -9; Velocity = Vector3.zero; Body.localPosition = home; Body.localRotation = Quaternion.identity; Colour(); }

        /// Returns true if this counted as a new tap. Two hands landing together are one tap.
        public bool Tap(int round, Vector3 playerVelocity)
        {
            if (Time.time - lastTap < .18f || falling) return false; lastTap = Time.time; bool counts = round > 1; if (Taps < MaxTaps) Taps++;
            if (Hangs)
            {
                var dir = new Vector2(playerVelocity.x, playerVelocity.z); if (dir.magnitude < .4f) dir = UnityEngine.Random.insideUnitCircle.normalized; else dir = dir.normalized;
                float k = Push[Taps] * (counts ? 1 + .12f * (round - 2) : .22f);   // round 1 barely moves
                dir += UnityEngine.Random.insideUnitCircle * .35f; if (spin.magnitude > .01f) dir = dir * .4f + spin.normalized; spin += dir.normalized * k;   // go with the swing, so a tap never calms it down
            }
            else if (counts) { sinkSpeed = Mathf.Max(sinkSpeed, .5f); wobble = 1; }
            if (counts) Colour(); else Taps = 0;
            return true;
        }
        public bool Gone => !Hangs && Taps >= MaxTaps;
        /// Time is up: the cables snap.
        public void Snap() { if (Hangs) falling = true; }

        void Colour()
        {
            var warn = Taps == 0 ? Color.white : Taps == 1 ? new Color(1, .82f, .45f) : new Color(1, .42f, .3f);
            for (int i = 0; i < skin.Length; i++) { if (Taps == 0) { skin[i].SetPropertyBlock(null); continue; } block.SetColor("_Color", paint[i] * warn); skin[i].SetPropertyBlock(block); }
        }
        public void Step(float dt)
        {
            var before = Body.localToWorldMatrix; Vector3 probe = Hangs ? new Vector3(0, -12.6f, 0) : Vector3.zero;
            if (Hangs)
            {
                if (falling) { fallSpeed += 14 * dt; Body.localPosition += Vector3.down * fallSpeed * dt; }
                spin += (-angle * (9.81f / 12.6f) * 1.6f - spin * .16f) * dt; angle += spin * dt; angle = Vector2.ClampMagnitude(angle, .26f);
                Body.localRotation = Quaternion.Euler(-angle.y * Mathf.Rad2Deg, 0, angle.x * Mathf.Rad2Deg);
            }
            else
            {
                float want = Drop[Taps]; sinkSpeed = Taps >= MaxTaps ? Mathf.Min(sinkSpeed + 1.6f * dt, 1.6f) : .6f; sunk = Mathf.MoveTowards(sunk, want, sinkSpeed * dt); wobble = Mathf.MoveTowards(wobble, 0, dt * .9f);
                Body.localPosition = home + Vector3.down * sunk; Body.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 9) * 2.4f * wobble, 0, Mathf.Cos(Time.time * 7.4f) * 2.4f * wobble);
            }
            Velocity = (Body.TransformPoint(probe) - before.MultiplyPoint3x4(probe)) / dt;
        }
    }

    /// <summary>The Mako. Waits in its tunnel at the far end, comes for anyone in the water, turns back when they get out.</summary>
    public class Shark : MonoBehaviour
    {
        public enum Mood { Waiting, Chasing, GoingHome, Eating }
        public Mood State { get; private set; } public Vector3 Mouth => mouth.position;
        public float TopSpeed = 24; Transform wake; Material wakeMat; Mesh wakeMesh; public float Speed { get; private set; }
        Transform jaw, mouth, lair; Material skin; Renderer[] parts; float phase, bite, since;
        public Action Bit;

        public void Setup(Transform lair)
        {
            this.lair = lair; jaw = transform.Find("Jaw"); mouth = transform.Find("Mouth"); parts = GetComponentsInChildren<Renderer>(); skin = new Material(parts[0].sharedMaterial); foreach (var p in parts) p.sharedMaterial = skin; Reset();
        }
        /// A white V on the water, so you see it coming. It shows with speed.
        public void AddWake(Material mat)
        {
            wakeMat = new Material(mat) { mainTexture = Texture2D.whiteTexture }; var g = new GameObject("Wake"); wake = g.transform; wake.SetParent(transform.parent, false); g.AddComponent<MeshFilter>().sharedMesh = wakeMesh = new Mesh(); g.AddComponent<MeshRenderer>().sharedMaterial = wakeMat;
            var p = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (int s in new[] { -1, 1 }) for (int i = 0; i <= 12; i++)
            { float k = i / 12f, z = 1.6f - k * 11; p.Add(new Vector3(s * (.12f + k * 2.1f), 0, z)); p.Add(new Vector3(s * (.12f + k * 2.1f + .16f + k * .5f), 0, z)); float a = .75f * (1 - k) * (1 - k); c.Add(new Color(1, 1, 1, a)); c.Add(new Color(1, 1, 1, a * .1f)); if (i > 0) { int v = p.Count - 4; t.AddRange(new[] { v, v + 1, v + 3, v, v + 3, v + 2 }); } }
            wakeMesh.SetVertices(p); wakeMesh.SetColors(c); wakeMesh.SetUVs(0, p.Select(_ => Vector2.zero).ToList()); wakeMesh.SetTriangles(t, 0); wakeMesh.RecalculateBounds(); g.SetActive(false);
        }
        void Foam(float surface)
        {
            if (wake == null) return; bool on = (State == Mood.Chasing || State == Mood.GoingHome) && Speed > 3; if (wake.gameObject.activeSelf != on) wake.gameObject.SetActive(on); if (!on) return;
            wake.position = new Vector3(transform.position.x, surface + .03f, transform.position.z); wake.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0); wakeMat.SetColor("_Color", new Color(1, 1, 1, Mathf.InverseLerp(3, 14, Speed)));
        }
        void OnDestroy() { Destroy(skin); Destroy(wakeMat); Destroy(wakeMesh); }
        public void Reset() { State = Mood.Waiting; Speed = 0; if (wake != null) wake.gameObject.SetActive(false); transform.SetPositionAndRotation(lair.position, lair.rotation); foreach (var p in parts) p.enabled = false; }
        public void Hunt() { if (State == Mood.Chasing || State == Mood.Eating) return; State = Mood.Chasing; since = 0; Speed = Mathf.Min(Speed, 6); foreach (var p in parts) p.enabled = true; }
        public void GiveUp() { if (State == Mood.Chasing) State = Mood.GoingHome; }
        public void Eat() { State = Mood.Eating; since = 0; bite = 0; }

        /// Moves the shark. "target" is the player's head, "surface" the height of the water, "view" where the player looks.
        public void Step(float dt, Vector3 target, float surface, float depth, Vector3 view)
        {
            since += dt; float open = 6;
            switch (State)
            {
                case Mood.Waiting: return;
                case Mood.Chasing:
                {
                    Speed = Mathf.MoveTowards(Speed, TopSpeed, TopSpeed * 2.2f * dt); var goal = target - transform.forward * 1.5f; float far = Vector3.Distance(target, transform.position);
                    // only the fin shows until it is close, then its back comes out of the water
                    goal.y = surface - Mathf.Lerp(.42f, Mathf.Min(depth - .75f, .95f), Mathf.InverseLerp(8, 22, far)); Swim(goal, dt, 9); open = Mathf.Lerp(34, 5, Mathf.InverseLerp(4, 14, far)); break;
                }
                case Mood.GoingHome:
                    Speed = Mathf.MoveTowards(Speed, 16, 40 * dt); Swim(new Vector3(lair.position.x, surface - Mathf.Min(depth - .75f, 2.4f), lair.position.z), dt, 5); if (Vector3.Distance(Flat(transform.position), Flat(lair.position)) < 3) { Reset(); return; } break;
                case Mood.Eating:
                {
                    // always in front of your eyes: you should see what has got you
                    view.y = 0; var face = -view.normalized; float shake = Mathf.Sin(since * 13) * Mathf.InverseLerp(.35f, .8f, since) * 24; var want = Quaternion.LookRotation(face) * Quaternion.Euler(-14 * Mathf.Exp(-since * 2) + 10 * Mathf.InverseLerp(.5f, 1.4f, since), shake, shake * .8f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, want, 1 - Mathf.Exp(-12 * dt)); 
                    // face to face first, then a lunge with every bite, and swallowed at the end
                    float lunge = since < .7f ? 0 : Mathf.Pow(Mathf.InverseLerp(.05f, .30f, since % .42f), 2) * .75f, away = Mathf.Lerp(2.3f, 1.75f, Mathf.InverseLerp(0, .7f, since)) - lunge - 1.2f * Mathf.InverseLerp(2.2f, 2.7f, since); var hold = target + view.normalized * away + Vector3.down * .25f; transform.position = Vector3.Lerp(transform.position, hold - (mouth.position - transform.position), 1 - Mathf.Exp(-16 * dt));
                    float beat = since % .42f; open = beat < .24f ? Mathf.Lerp(4, 38, beat / .24f) : Mathf.Lerp(38, 2, (beat - .24f) / .08f); if (since > .1f && beat >= .30f && bite != Mathf.Floor(since / .42f) + 1) { bite = Mathf.Floor(since / .42f) + 1; Bit?.Invoke(); }
                    Speed = 10; break;
                }
            }
            jaw.localRotation = Quaternion.Slerp(jaw.localRotation, Quaternion.Euler(open, 0, 0), 1 - Mathf.Exp(-22 * dt)); Foam(surface); phase += dt * (4 + Speed * .55f); skin.SetFloat("_Flicker", phase);
        }
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
        void Swim(Vector3 goal, float dt, float turn)
        {
            var d = goal - transform.position; float step = Speed * dt; if (d.magnitude > .05f) { var look = Quaternion.LookRotation(new Vector3(d.x, d.y * .5f, d.z)); if (d.magnitude > .6f) transform.rotation = Quaternion.Slerp(transform.rotation, look, 1 - Mathf.Exp(-turn * dt)); }
            transform.position += Vector3.ClampMagnitude(d, step);
        }
    }
}
