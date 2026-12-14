using System.Collections.Generic;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>Shared particle emitters (chips, sparks, glow motes, smoke) and short-lived beams/lights.</summary>
    public class Fx : MonoBehaviour
    {
        public static Fx I;
        ParticleSystem add, alpha, smoke;
        readonly List<(LineRenderer lr, float until)> beams = new List<(LineRenderer, float)>();
        readonly List<(Light l, float until, float start)> flashes = new List<(Light, float, float)>();

        public static void Init()
        {
            if (I != null) return;
            var g = new GameObject("Fx"); DontDestroyOnLoad(g);
            I = g.AddComponent<Fx>();
            var dot = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
                float a = Mathf.Clamp01(1f - d); a = a * a * (3 - 2 * a);
                dot.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            dot.Apply();
            Art.Particle.SetTexture("_MainTex", dot); Art.ParticleAlpha.SetTexture("_MainTex", dot);
            I.add = I.Make("add", Art.Particle);
            I.alpha = I.Make("alpha", Art.ParticleAlpha);
            I.smoke = I.Make("smoke", Art.ParticleAlpha);
        }

        ParticleSystem Make(string n, Material m)
        {
            var g = new GameObject(n); g.transform.SetParent(transform);
            var ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = false; main.playOnAwake = false; main.maxParticles = 4000; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1f; main.gravityModifier = 0f;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, n == "smoke" ? 2.5f : 0.2f));
            var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        public static void Burst(Vector3 p, Color c, int count, float speed, float size, float gravity = 0.6f, float life = 0.9f, bool glow = false)
        {
            if (I == null) return;
            var ps = glow ? I.add : I.alpha;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position = p + Random.insideUnitSphere * 0.2f;
                var v = Random.insideUnitSphere * speed; v.y = Mathf.Abs(v.y) * 1.2f + speed * 0.3f;
                ep.velocity = v - Vector3.up * 0f;
                ep.startColor = c * Random.Range(0.8f, 1.15f);
                ep.startSize = size * Random.Range(0.6f, 1.3f);
                ep.startLifetime = life * Random.Range(0.6f, 1.2f);
                ep.rotation3D = Random.insideUnitSphere * 180f;
                ps.Emit(ep, 1);
            }
            var main = ps.main; main.gravityModifier = gravity;
        }

        public static void Smoke(Vector3 p, Color c, int count, float size, float rise = 1f)
        {
            if (I == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position = p + Random.insideUnitSphere * size * 0.5f;
                ep.velocity = Random.insideUnitSphere * 0.8f + Vector3.up * rise;
                ep.startColor = c; ep.startSize = size * Random.Range(0.7f, 1.3f); ep.startLifetime = Random.Range(1.2f, 2.4f);
                I.smoke.Emit(ep, 1);
            }
        }

        public static void Beam(Vector3 a, Vector3 b, Color c, float width, float time)
        {
            if (I == null) return;
            var g = new GameObject("beam"); g.transform.SetParent(I.transform);
            var lr = g.AddComponent<LineRenderer>();
            lr.sharedMaterial = Art.Particle; lr.positionCount = 2; lr.SetPosition(0, a); lr.SetPosition(1, b);
            lr.startWidth = width; lr.endWidth = width * 0.6f; lr.startColor = c; lr.endColor = c; lr.numCapVertices = 2;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            I.beams.Add((lr, Time.time + time));
        }

        public static void Flash(Vector3 p, Color c, float range, float intensity, float time)
        {
            if (I == null) return;
            var g = new GameObject("flash"); g.transform.SetParent(I.transform); g.transform.position = p;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
            Art.HD(l); l.intensity = intensity * Art.LM; I.flashes.Add((l, Time.time + time, intensity * Art.LM));
        }

        void Update()
        {
            for (int i = beams.Count - 1; i >= 0; i--)
            {
                var (lr, until) = beams[i];
                if (lr == null || Time.time > until) { if (lr != null) Destroy(lr.gameObject); beams.RemoveAt(i); continue; }
                var c = lr.startColor; c.a = Mathf.Clamp01((until - Time.time) * 8f); lr.startColor = c; lr.endColor = c;
            }
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                var (l, until, start) = flashes[i];
                if (l == null || Time.time > until) { if (l != null) Destroy(l.gameObject); flashes.RemoveAt(i); continue; }
                l.intensity = Mathf.Max(0f, l.intensity - start * Time.deltaTime * 3f);
            }
        }
    }
}
