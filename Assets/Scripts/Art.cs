using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ColonyCrew
{
    /// <summary>
    /// Loads models (Poly Haven photoscans baked to prefabs under M/PH, plus CC0 Quaternius characters), sizes them,
    /// and gives everything HDRP physically based materials. Glow is "pre-exposed" so it reads the same day and night.
    /// </summary>
    public static class Art
    {
        /// <summary>Lumens per old "intensity" unit for point/spot lights.</summary>
        public const float LM = 170f;
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Bounds> boundsCache = new Dictionary<string, Bounds>();
        static readonly Dictionary<string, Material> templates = new Dictionary<string, Material>();
        static Material particle, particleAlpha, clearT;
        public static readonly List<Material> NightGlow = new List<Material>();
        public static readonly List<Color> NightGlowBase = new List<Color>();
        static Texture2D white;

        static Material T(string n)
        {
            if (templates.TryGetValue(n, out var m)) return m;
            m = Resources.Load<Material>("Mat/" + n);
            if (m == null) Debug.LogWarning("[Art] missing template " + n);
            templates[n] = m; return m;
        }

        /// <summary>HDRP Lit template matching the features (each exists as an asset so its shader variant ships).</summary>
        public static Material Template(bool normal, bool mask, bool emisMap, bool cutout) => T("H_n" + (normal ? 1 : 0) + "m" + (mask ? 1 : 0) + "e" + (emisMap ? 1 : 0) + "c" + (cutout ? 1 : 0));
        public static Material Lit => Template(false, false, false, false);
        public static Material Particle => particle != null ? particle : (particle = Resources.Load<Material>("Mat/VC_Add"));
        public static Material ParticleAlpha => particleAlpha != null ? particleAlpha : (particleAlpha = Resources.Load<Material>("Mat/VC_Alpha"));

        public static GameObject Prefab(string path)
        {
            if (prefabs.TryGetValue(path, out var p)) return p;
            p = Resources.Load<GameObject>("M/" + path);
            if (p == null) Debug.LogWarning("[Art] missing model " + path);
            prefabs[path] = p;
            return p;
        }

        /// <summary>Instantiates a model under a clean root: feet on y=0, centred, scaled to <paramref name="height"/> (0 = native).</summary>
        public static GameObject Spawn(string path, float height, Color tint, Color glowCol = default, Transform parent = null, bool nightGlow = false, float widthCap = 0f)
        {
            var root = new GameObject(path);
            if (parent != null) root.transform.SetParent(parent, false);
            var pf = Prefab(path);
            if (pf == null) return root;
            var m = Object.Instantiate(pf, root.transform);
            m.name = "model";
            m.transform.localPosition = Vector3.zero;
            var b = LocalBounds(path, m);
            float s = 1f;
            if (height > 0f && b.size.y > 0.001f) s = height / b.size.y;
            if (widthCap <= 0f && height > 0f) widthCap = height * 5f; // flat props must never balloon
            if (widthCap > 0f) { float w = Mathf.Max(b.size.x, b.size.z) * s; if (w > widthCap) s *= widthCap / w; }
            m.transform.localScale = m.transform.localScale * s;
            m.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
            Paint(m, path, tint, glowCol, nightGlow);
            foreach (var r in m.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) { smr.updateWhenOffscreen = false; smr.localBounds = new Bounds(smr.localBounds.center, smr.localBounds.size * 1.5f); }
            }
            var a = m.GetComponentInChildren<Animation>();
            if (a != null) { a.cullingType = AnimationCullingType.BasedOnRenderers; a.playAutomatically = false; }
            var an = m.GetComponentInChildren<Animator>();
            if (an != null) Object.Destroy(an);
            return root;
        }

        public static GameObject Spawn(string path, float height) => Spawn(path, height, Color.white);

        static Bounds LocalBounds(string path, GameObject m)
        {
            if (boundsCache.TryGetValue(path, out var cached)) return cached;
            var inv = m.transform.parent.worldToLocalMatrix;
            bool first = true; var b = new Bounds();
            foreach (var r in m.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) continue;
                    var mesh = new Mesh(); smr.BakeMesh(mesh, true);
                    var v = mesh.vertices; var mm = inv * smr.transform.localToWorldMatrix;
                    for (int i = 0; i < v.Length; i += 3) { var p = mm.MultiplyPoint3x4(v[i]); if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p); }
                    Object.Destroy(mesh);
                }
                else
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds; var mm = inv * r.transform.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var p = mm.MultiplyPoint3x4(c);
                        if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
                    }
                }
            }
            if (first) b = new Bounds(Vector3.up * 0.5f, Vector3.one);
            boundsCache[path] = b;
            return b;
        }

        public static void Paint(GameObject m, string path, Color tint, Color glowCol, bool nightGlow)
        {
            string model = path.Substring(path.LastIndexOf('/') + 1);
            foreach (var r in m.GetComponentsInChildren<Renderer>())
            {
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++) dst[i] = Convert(src[i], model, tint, glowCol, nightGlow);
                r.sharedMaterials = dst;
            }
        }

        static Texture Tex(Material s, params string[] props)
        {
            if (s == null) return null;
            foreach (var p in props) if (s.HasProperty(p)) { var t = s.GetTexture(p); if (t != null) return t; }
            return null;
        }

        static Color Col(Material s)
        {
            if (s == null) return Color.white;
            foreach (var p in new[] { "_BaseColor", "baseColorFactor", "_Color" })
                if (s.HasProperty(p)) return s.GetColor(p);
            return Color.white;
        }

        public static Material Convert(Material s, string model, Color tint, Color glowCol, bool nightGlow)
        {
            string key = (s != null ? s.GetInstanceID().ToString() : "null") + "|" + model + "|" + tint + "|" + glowCol + "|" + nightGlow;
            if (mats.TryGetValue(key, out var m)) return m;
            bool emissive = glowCol.maxColorComponent > 0.001f;
            bool baked = s != null && s.shader != null && s.shader.name == "HDRP/Lit" && s.name.StartsWith("PH_");
            if (baked)
            {
                if (emissive && !s.name.Contains("_leaf")) { emissive = false; glowCol = default; } // only foliage glows
                // Poly Haven photoscan: already a full PBR material, only tint and (optionally) glow
                if (tint == Color.white && !emissive) { mats[key] = s; return s; }
                m = new Material(s) { name = s.name + "_t" };
                m.SetColor("_BaseColor", s.GetColor("_BaseColor") * tint);
            }
            else
            {
                var tex = Tex(s, "_BaseColorMap", "_BaseMap", "_MainTex", "baseColorTexture");
                if (tex == null) tex = Resources.Load<Texture2D>("M/T/" + model + "_Texture");
                var nrm = Tex(s, "_NormalMap", "_BumpMap", "normalTexture");
                string n = s != null ? s.name.ToLower() : "";
                bool cut = n.Contains("leaves") || n.Contains("leaf") || n.Contains("grass") || n.Contains("flower") || n.Contains("petal")
                           || (s != null && (s.IsKeywordEnabled("_ALPHATEST_ON") || s.renderQueue == 2450));
                m = new Material(Template(nrm != null, false, emissive && tex != null, cut)) { name = (s != null ? s.name : "mat") + "_hd" };
                m.SetTexture("_BaseColorMap", tex);
                m.SetColor("_BaseColor", Col(s) * tint);
                if (nrm != null) m.SetTexture("_NormalMap", nrm);
                float smooth = 0.32f, metal = 0f;
                if (n.Contains("glass") || n.Contains("window") || n.Contains("visor")) smooth = 0.92f;
                if (n.Contains("metal") || n.Contains("gun") || n.Contains("trim")) { smooth = 0.55f; metal = 0.6f; }
                if (n.Contains("leaf") || n.Contains("leaves") || n.Contains("bark") || n.Contains("rock")) smooth = 0.12f;
                if (model.StartsWith("Astronaut") || model.StartsWith("Spaceship") || model.StartsWith("House") || model.StartsWith("Base") || model.StartsWith("Building")) smooth = 0.6f;
                m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
                if (emissive && tex != null) m.SetTexture("_EmissiveColorMap", tex);
            }
            if (emissive)
            {
                m.SetColor("_EmissiveColor", glowCol);
                if (nightGlow) { NightGlow.Add(m); NightGlowBase.Add(glowCol); }
            }
            mats[key] = m;
            return m;
        }

        /// <summary>Plain coloured PBR material (shared per colour).</summary>
        public static Material Solid(Color c, float smooth = 0.3f, float metal = 0f)
        {
            string key = "solid|" + c + "|" + smooth + "|" + metal;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(Lit); m.SetTexture("_BaseColorMap", null);
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            mats[key] = m; return m;
        }

        public static Material Glow(Color baseC, Color emit)
        {
            string key = "glow|" + baseC + "|" + emit;
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(Lit); m.SetTexture("_BaseColorMap", null);
            m.SetColor("_BaseColor", baseC); m.SetColor("_EmissiveColor", emit);
            mats[key] = m; return m;
        }

        /// <summary>Transparent PBR (ghost previews, glass).</summary>
        public static Material Clear(Color c, float smooth = 0.9f)
        {
            if (clearT == null) clearT = Resources.Load<Material>("Mat/H_trans");
            var m = new Material(clearT); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); return m;
        }

        /// <summary>Double-sided dark material (cave mouths and holes).</summary>
        public static Material Void(Color c)
        {
            var m = new Material(Template(false, false, false, true)); m.SetTexture("_BaseColorMap", null); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0f);
            return m;
        }

        public static Texture2D White
        {
            get
            {
                if (white != null) return white;
                white = new Texture2D(2, 2); white.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white }); white.Apply();
                return white;
            }
        }

        /// <summary>Fades every night-glowing material with the night amount (bioluminescent forest).</summary>
        public static void SetNight(float night)
        {
            float k = Mathf.Lerp(0.03f, 1.6f, night * night);
            for (int i = 0; i < NightGlow.Count; i++) if (NightGlow[i] != null) NightGlow[i].SetColor("_EmissiveColor", NightGlowBase[i] * k);
        }

        public static Color Norm(Color c) { float m = Mathf.Max(0.001f, c.maxColorComponent); return new Color(c.r / m, c.g / m, c.b / m, 1f); }

        public static void NoShadows(GameObject g)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public static void Layer(GameObject g, int layer)
        {
            foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        /// <summary>Makes a light HDRP-ready: physical units (lumens for punctual lights), optional volumetric light shafts.</summary>
        public static void HD(Light l, bool volumetric = false)
        {
            float v = l.intensity;
            var hd = l.GetComponent<HDAdditionalLightData>();
            if (hd == null) hd = l.gameObject.AddComponent<HDAdditionalLightData>();
            l.lightUnit = l.type == LightType.Directional ? LightUnit.Lux : LightUnit.Lumen;
            l.intensity = v;
            hd.affectsVolumetric = volumetric;
            hd.volumetricDimmer = volumetric ? 1f : 0f;
        }
    }

    /// <summary>Plays legacy clips by their short name ("Walk" matches "CharacterArmature|Walk").</summary>
    public class Anim
    {
        readonly Animation a;
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        string cur;
        public bool Valid => a != null;

        public Anim(GameObject g)
        {
            a = g.GetComponentInChildren<Animation>();
            if (a == null) return;
            foreach (AnimationState s in a)
            {
                string n = s.name; int bar = n.LastIndexOf('|');
                string shortN = bar >= 0 ? n.Substring(bar + 1) : n;
                if (!names.ContainsKey(shortN)) names[shortN] = n;
                if (!names.ContainsKey(n)) names[n] = n;
            }
        }

        public bool Has(string n) => a != null && names.ContainsKey(n);

        public void Loop(string n, float fade = 0.2f, float speed = 1f)
        {
            if (a == null || !names.TryGetValue(n, out var full)) return;
            var st = a[full]; st.wrapMode = WrapMode.Loop; st.speed = speed;
            if (cur == full && a.IsPlaying(full)) return;
            a.CrossFade(full, fade); cur = full;
        }

        public void Once(string n, float fade = 0.1f, float speed = 1f)
        {
            if (a == null || !names.TryGetValue(n, out var full)) return;
            var st = a[full]; st.wrapMode = WrapMode.Once; st.speed = speed; st.time = 0f;
            a.CrossFade(full, fade); cur = full;
        }

        public void Hold(string n)
        {
            if (a == null || !names.TryGetValue(n, out var full)) return;
            var st = a[full]; st.wrapMode = WrapMode.ClampForever;
            if (cur == full) return;
            a.CrossFade(full, 0.1f); cur = full;
        }

        public bool Playing(string n) => a != null && names.TryGetValue(n, out var full) && a.IsPlaying(full) && a[full].normalizedTime < 1f;
        public string Current => cur;
    }
}
