using System.Collections.Generic;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>Faceted low-poly crystal clusters (none of the CC0 packs ships crystals). Flat-shaded hex prisms with pointed tips.</summary>
    public static class Crystal
    {
        static readonly Dictionary<int, Mesh> cache = new Dictionary<int, Mesh>();

        public static Mesh Cluster(int variant)
        {
            variant = Mathf.Abs(variant) % 8;
            if (cache.TryGetValue(variant, out var m)) return m;
            var r = new System.Random(500 + variant);
            float rf() => (float)r.NextDouble();
            var v = new List<Vector3>(); var t = new List<int>();
            int count = 4 + r.Next(4);
            for (int i = 0; i < count; i++)
            {
                float h = i == 0 ? 1f : 0.35f + rf() * 0.55f;
                float rad = h * (0.16f + rf() * 0.06f);
                var tilt = i == 0 ? Quaternion.Euler(rf() * 8f - 4f, rf() * 360f, rf() * 8f - 4f) : Quaternion.Euler(20f + rf() * 30f, rf() * 360f, 0);
                var basePos = i == 0 ? Vector3.zero : new Vector3(rf() - 0.5f, 0, rf() - 0.5f) * 0.35f;
                Prism(v, t, basePos, tilt, rad, h * 0.78f, h * 0.22f, 6);
            }
            m = new Mesh { name = "crystal" + variant };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            cache[variant] = m;
            return m;
        }

        static void Prism(List<Vector3> v, List<int> t, Vector3 o, Quaternion q, float rad, float body, float tip, int sides)
        {
            var ring0 = new Vector3[sides]; var ring1 = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rad;
                ring0[i] = o + q * (d * 0.85f + Vector3.down * 0.05f);
                ring1[i] = o + q * (d + Vector3.up * body);
            }
            var apex = o + q * (Vector3.up * (body + tip));
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                Quad(v, t, ring0[i], ring1[i], ring1[j], ring0[j]);
                Tri(v, t, ring1[i], apex, ring1[j]);
            }
        }

        static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(v, t, a, b, c); Tri(v, t, a, c, d); }
        static void Tri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c)
        {
            int n = v.Count; v.Add(a); v.Add(b); v.Add(c); t.Add(n); t.Add(n + 1); t.Add(n + 2);
        }

        /// <summary>A crystal cluster GameObject: feet at y=0, given height, glowing.</summary>
        public static GameObject Make(Transform parent, int variant, float height, Color tint, Color glow, bool shadows = true)
        {
            var g = new GameObject("crystal");
            if (parent != null) g.transform.SetParent(parent, false);
            var mf = g.AddComponent<MeshFilter>(); mf.sharedMesh = Cluster(variant);
            var mr = g.AddComponent<MeshRenderer>();
            var mat = Art.Glow(tint, glow);
            mat.SetFloat("_Smoothness", 0.85f); mat.SetFloat("_Metallic", 0.1f);
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            g.transform.localScale = Vector3.one * height;
            return g;
        }
    }
}
