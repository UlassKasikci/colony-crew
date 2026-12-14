using System.Collections.Generic;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>All sound is synthesised at start-up: tool buzz, chops, blips, alarms, creature chirps and an ambient pad.</summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx I;
        const int Rate = 44100;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        AudioSource ui, padDay, padNight, wind, loop;
        readonly List<AudioSource> pool = new List<AudioSource>();
        public static float Volume = 0.8f;
        System.Random rng = new System.Random(5);

        public static void Init()
        {
            if (I != null) return;
            var g = new GameObject("Sfx"); DontDestroyOnLoad(g);
            I = g.AddComponent<Sfx>();
            I.Build();
        }

        float Rnd() => (float)rng.NextDouble() * 2f - 1f;

        AudioClip Make(string name, float len, System.Func<float, float, float> f)
        {
            int n = Mathf.Max(1, (int)(len * Rate));
            var d = new float[n];
            for (int i = 0; i < n; i++) { float t = i / (float)Rate; d[i] = Mathf.Clamp(f(t, t / len), -1f, 1f); }
            var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(d, 0); clips[name] = c; return c;
        }

        static float Env(float k, float a, float r) => k < a ? k / a : Mathf.Pow(Mathf.Clamp01(1f - (k - a) / Mathf.Max(0.0001f, 1f - a)), r);
        static float Sin(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);

        void Build()
        {
            float lp = 0f;
            Make("chop", 0.22f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.25f); return (lp * 0.9f + Sin(110 - 60 * k, t) * 0.6f) * Env(k, 0.02f, 3f) * 0.8f; });
            Make("drill", 0.25f, (t, k) => { float saw = ((t * 180f) % 1f) * 2f - 1f; return (saw * 0.35f + Rnd() * 0.25f) * Env(k, 0.05f, 1.5f) * (0.7f + 0.3f * Sin(30, t)); });
            Make("crack", 0.6f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.15f); return (lp + Sin(70 - 30 * k, t) * 0.8f) * Env(k, 0.01f, 2.5f); });
            Make("pickup", 0.28f, (t, k) => { float hz = k < 0.33f ? 660 : k < 0.66f ? 880 : 1320; return Sin(hz, t) * 0.35f * Env(k, 0.02f, 1.2f); });
            Make("deposit", 0.5f, (t, k) => { float hz = 440 * Mathf.Pow(2f, Mathf.Floor(k * 5f) * 2f / 12f); return (Sin(hz, t) * 0.3f + Sin(hz * 2, t) * 0.1f) * Env(k, 0.02f, 1f); });
            Make("click", 0.06f, (t, k) => Sin(1200, t) * 0.3f * Env(k, 0.01f, 3f));
            Make("build", 0.9f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.2f); float hz = 220 + 440 * k; return (Sin(hz, t) * 0.25f + lp * 0.25f * (1 - k)) * Env(k, 0.05f, 1.5f); });
            Make("scan", 1f, (t, k) => (Sin(500 + 900 * k, t) * 0.18f + Sin(1000 + 1800 * k, t) * 0.06f) * (0.6f + 0.4f * Sin(14, t)));
            Make("scandone", 0.7f, (t, k) => { float hz = k < 0.25f ? 784 : k < 0.5f ? 988 : 1175; return (Sin(hz, t) * 0.3f + Sin(hz * 1.5f, t) * 0.1f) * Env(k, 0.02f, 1.2f); });
            Make("laser", 0.22f, (t, k) => Sin(1400 * Mathf.Pow(0.25f, k), t) * 0.35f * Env(k, 0.01f, 1.8f));
            Make("hurt", 0.35f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.3f); return (Sin(160 - 80 * k, t) * 0.6f + lp * 0.4f) * Env(k, 0.01f, 2f); });
            Make("alarm", 1.6f, (t, k) => Sin(((int)(t * 4) % 2 == 0) ? 880 : 660, t) * 0.25f * Env(k, 0.02f, 0.5f));
            Make("boom", 1.6f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.06f); return (lp * 1.6f + Sin(45 * (1 - k * 0.5f), t) * 0.7f) * Env(k, 0.005f, 2.2f); });
            Make("whoosh", 1.2f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.05f + 0.25f * k); return lp * Env(k, 0.6f, 1f) * 0.9f; });
            Make("chirp", 0.3f, (t, k) => Sin(900 + 600 * Sin(9, t), t) * 0.25f * Env(k, 0.05f, 1.2f));
            Make("growl", 0.8f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.1f); return (Sin(70 + 15 * Sin(6, t), t) * 0.6f + lp * 0.5f) * Env(k, 0.1f, 1.2f) * 0.8f; });
            Make("step", 0.08f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.35f); return lp * Env(k, 0.02f, 3f) * 0.3f; });
            Make("jet", 1f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.3f); return lp * 0.35f; });
            Make("engine", 1f, (t, k) => { float saw = ((t * 55f) % 1f) * 2f - 1f; return saw * 0.18f + Sin(110, t) * 0.12f; });
            Make("quest", 1.4f, (t, k) => { int step = Mathf.Min(3, (int)(k * 4)); float hz = new[] { 523f, 659f, 784f, 1047f }[step]; return (Sin(hz, t) * 0.25f + Sin(hz * 2, t) * 0.08f) * Env(k, 0.01f, 0.8f); });
            Make("radio", 0.5f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.6f); return (lp * 0.2f + Sin(1000, t) * 0.08f * ((int)(t * 30) % 2)) * Env(k, 0.02f, 1f); });
            // ambient pads: slow detuned chords, one bright (day) one dark (night)
            Make("padDay", 16f, (t, k) =>
            {
                float s = 0; float[] ch = { 220f, 277.18f, 329.63f, 440f, 554.37f };
                for (int i = 0; i < ch.Length; i++) s += Sin(ch[i] * (1 + 0.002f * i), t) * (0.5f + 0.5f * Sin(0.0625f * (i + 1), t + i));
                return s * 0.035f * Mathf.Min(1f, Mathf.Min(t, 16f - t) * 2f);
            });
            Make("padNight", 16f, (t, k) =>
            {
                float s = 0; float[] ch = { 110f, 130.81f, 164.81f, 196f, 246.94f };
                for (int i = 0; i < ch.Length; i++) s += Sin(ch[i] * (1 + 0.003f * i), t) * (0.5f + 0.5f * Sin(0.0625f * (i + 1), t * 1.3f + i));
                s += Sin(1975f + 30 * Sin(0.25f, t), t) * 0.08f * Mathf.Max(0, Sin(0.125f, t));
                return s * 0.04f * Mathf.Min(1f, Mathf.Min(t, 16f - t) * 2f);
            });
            Make("wind", 8f, (t, k) => { lp = Mathf.Lerp(lp, Rnd(), 0.02f); return lp * 0.5f * (0.6f + 0.4f * Sin(0.25f, t)) * Mathf.Min(1f, Mathf.Min(t, 8f - t)); });

            ui = gameObject.AddComponent<AudioSource>(); ui.spatialBlend = 0f;
            padDay = Loop("padDay"); padNight = Loop("padNight"); wind = Loop("wind");
            loop = gameObject.AddComponent<AudioSource>(); loop.loop = true; loop.spatialBlend = 0f; loop.volume = 0f;
            for (int i = 0; i < 24; i++)
            {
                var g = new GameObject("sfx"); g.transform.SetParent(transform);
                var s = g.AddComponent<AudioSource>(); s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 3f; s.maxDistance = 60f; s.dopplerLevel = 0f;
                pool.Add(s);
            }
        }

        AudioSource Loop(string n)
        {
            var s = gameObject.AddComponent<AudioSource>(); s.clip = clips[n]; s.loop = true; s.spatialBlend = 0f; s.volume = 0f; s.Play(); return s;
        }

        public static void Ui(string n, float vol = 1f, float pitch = 1f)
        {
            if (I == null || !I.clips.TryGetValue(n, out var c)) return;
            I.ui.pitch = pitch; I.ui.PlayOneShot(c, vol * Volume);
        }

        public static void At(string n, Vector3 p, float vol = 1f, float pitch = 1f)
        {
            if (I == null || !I.clips.TryGetValue(n, out var c)) return;
            AudioSource best = null;
            foreach (var s in I.pool) if (!s.isPlaying) { best = s; break; }
            if (best == null) best = I.pool[Random.Range(0, I.pool.Count)];
            best.transform.position = p; best.clip = c; best.pitch = pitch * Random.Range(0.94f, 1.06f); best.volume = vol * Volume; best.Play();
        }

        /// <summary>One continuous loop for the local player (tool buzz, jetpack, rover engine).</summary>
        public static void SetLoop(string n, float vol, float pitch = 1f)
        {
            if (I == null) return;
            if (string.IsNullOrEmpty(n) || vol <= 0.001f) { I.loop.volume = Mathf.MoveTowards(I.loop.volume, 0f, Time.deltaTime * 4f); return; }
            if (I.loop.clip != I.clips[n]) { I.loop.clip = I.clips[n]; I.loop.Play(); }
            if (!I.loop.isPlaying) I.loop.Play();
            I.loop.volume = Mathf.MoveTowards(I.loop.volume, vol * Volume, Time.deltaTime * 6f); I.loop.pitch = pitch;
        }

        public static void Ambience(float night, float windAmt, bool inMine)
        {
            if (I == null) return;
            float dt = Time.deltaTime;
            float m = inMine ? 0.35f : 1f;
            I.padDay.volume = Mathf.MoveTowards(I.padDay.volume, (1 - night) * 0.9f * Volume * m, dt * 0.3f);
            I.padNight.volume = Mathf.MoveTowards(I.padNight.volume, (inMine ? 1f : night) * 0.9f * Volume, dt * 0.3f);
            I.wind.volume = Mathf.MoveTowards(I.wind.volume, (inMine ? 0.05f : windAmt) * 0.6f * Volume, dt * 0.5f);
        }
    }
}
