using System.Collections.Generic;
using UnityEngine;

namespace ColonyCrew
{
    public class Node
    {
        public int Id; public NodeKind Kind; public Vector3 Pos; public float Yaw, Height; public int Zone; public int Tag = -1;
        public GameObject Go; public bool Alive = true; public int Hp; public float Radius = 1f; public bool Dynamic;
        public NodeDef D => Def.Nodes[(int)Kind];
    }

    /// <summary>Put on any collider the player can aim at: a node, building, portal or vehicle.</summary>
    public class Hit : MonoBehaviour
    {
        public enum T { Node, Building, Portal, Rover, Player, Creature }
        public T Type; public int Id;
    }

    /// <summary>Deterministic world: every client builds the same terrain, forest and mines from one seed, so only changes travel over the network.</summary>
    public partial class World : MonoBehaviour
    {
        public static World I;
        public const int Seed = 7331;
        public const float Size = 640f, MaxH = 80f, WaterY = 5f;
        public static readonly Vector3 LanderXZ = new Vector3(320, 0, 330);
        static readonly Vector2 LakeC = new Vector2(330, 160), CraterC = new Vector2(520, 205);
        public Terrain Terrain;
        public readonly List<Node> Nodes = new List<Node>();
        public readonly Dictionary<string, Vector3> Marks = new Dictionary<string, Vector3>();
        public int StaticNodeCount;
        public Transform NodeRoot, DecoRoot;
        System.Random rng;
        readonly Dictionary<long, List<Vector4>> grid = new Dictionary<long, List<Vector4>>();
        readonly List<(Vector2 c, float r, float fall, float h)> flats = new List<(Vector2, float, float, float)>();
        GameObject riftRubble, riftGlow;

        public static World Build()
        {
            var g = new GameObject("World");
            I = g.AddComponent<World>();
            I.Generate();
            return I;
        }

        // ------------------------------------------------------------------ noise
        static float Fbm(float x, float z, int oct)
        {
            float s = 0, a = 0.5f, f = 1, n = 0;
            for (int i = 0; i < oct; i++) { s += Mathf.PerlinNoise(x * f, z * f) * a; n += a; a *= 0.5f; f *= 2.03f; }
            return s / n;
        }
        static float Sm(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        float RawH(float x, float z)
        {
            float n = Fbm(x * 0.0045f + 11.3f, z * 0.0045f + 7.1f, 4);
            float h = 10f + (n - 0.5f) * 14f;
            h += (Fbm(x * 0.03f + 5f, z * 0.03f + 1f, 2) - 0.5f) * 1.6f;
            float west = Mathf.Clamp01((230f - x) / 150f);
            h += west * west * (10f + 16f * Fbm(x * 0.012f + 3, z * 0.012f + 9, 3));
            float north = Mathf.Clamp01((z - 470f) / 90f);
            h += north * north * 26f * (0.6f + 0.4f * Fbm(x * 0.02f, z * 0.02f + 50, 2));
            float d = Mathf.Min(Mathf.Min(x, Size - x), Mathf.Min(z, Size - z));
            if (d < 80) h += Mathf.Pow((80 - d) / 80f, 1.6f) * 42f * (0.7f + 0.6f * Fbm(x * 0.02f + 90, z * 0.02f + 20, 2));
            float ld = Vector2.Distance(new Vector2(x, z), LakeC);
            float lk = Sm(1f - (ld - 34f) / 40f);
            h = Mathf.Lerp(h, WaterY - 4f + ld * 0.05f, lk);
            float cd = Vector2.Distance(new Vector2(x, z), CraterC);
            if (cd < 55f) { float bowl = cd < 38f ? -7f * (1f - (cd / 38f) * (cd / 38f)) : 3f * Mathf.Sin((cd - 38f) / 17f * Mathf.PI); h += bowl; }
            return h;
        }

        public float H(float x, float z)
        {
            float h = RawH(x, z);
            foreach (var f in flats)
            {
                float dd = Vector2.Distance(new Vector2(x, z), f.c);
                float k = Sm(1f - (dd - f.r) / f.fall);
                h = Mathf.Lerp(h, f.h, k);
            }
            return Mathf.Clamp(h, 0.5f, MaxH - 1f);
        }

        void Flat(Vector2 c, float r, float fall, float extra = 0f) => flats.Add((c, r, fall, RawH(c.x, c.y) + extra));

        public float Forest(float x, float z)
        {
            float f = Fbm(x * 0.011f + 40, z * 0.011f + 40, 3);
            float east = Mathf.Clamp01((x - 370f) / 90f);
            float grove = 1f - Mathf.Clamp01((Vector2.Distance(new Vector2(x, z), new Vector2(240, 470)) - 35f) / 45f);
            float v = Mathf.Clamp01((f - 0.45f) * 3f + east * 0.85f - 0.2f + grove * 0.9f);
            float dl = Vector2.Distance(new Vector2(x, z), new Vector2(LanderXZ.x, LanderXZ.z));
            v *= Mathf.Clamp01((dl - 55f) / 30f);
            v *= Mathf.Clamp01((Vector2.Distance(new Vector2(x, z), LakeC) - 60f) / 20f);
            v *= Mathf.Clamp01((Vector2.Distance(new Vector2(x, z), CraterC) - 50f) / 15f);
            return v;
        }

        public float Rocky(float x, float z) => Mathf.Clamp01((230f - x) / 110f) * 0.8f + Mathf.Clamp01((z - 480f) / 60f) * 0.6f;

        public float Ground(float x, float z)
        {
            if (x > 1500f) return MineGround(x, z);
            if (Terrain != null) return Terrain.SampleHeight(new Vector3(x, 0, z));
            return H(x, z);
        }
        public float Ground(Vector3 p) => Ground(p.x, p.z);
        public Vector3 OnGround(float x, float z) => new Vector3(x, Ground(x, z), z);

        public static int ZoneOf(Vector3 p) => p.x < 1500f ? 0 : 1 + Mathf.Clamp(Mathf.RoundToInt((p.x - MineX0) / MineStep), 0, 2);

        // ------------------------------------------------------------------ build
        void Generate()
        {
            rng = new System.Random(Seed);
            NodeRoot = new GameObject("Nodes").transform; NodeRoot.SetParent(transform);
            DecoRoot = new GameObject("Deco").transform; DecoRoot.SetParent(transform);

            Marks["lander"] = LanderXZ;
            Marks["mine0"] = new Vector3(118, 0, 352);
            Marks["mine1"] = new Vector3(318, 0, 548);
            Marks["mine2"] = new Vector3(128, 0, 132);
            Marks["wreck"] = new Vector3(515, 0, 478);
            Marks["monolith"] = new Vector3(CraterC.x, 0, CraterC.y);
            Marks["lake"] = new Vector3(LakeC.x + 52, 0, LakeC.y + 20);
            Marks["forest"] = new Vector3(452, 0, 360);

            Flat(new Vector2(LanderXZ.x, LanderXZ.z), 58, 30);
            Flat(new Vector2(118, 352), 9, 10, -1f);
            Flat(new Vector2(318, 548), 9, 12, -2f);
            Flat(new Vector2(128, 132), 10, 10, -1f);
            Flat(new Vector2(515, 478), 16, 12);
            Flat(new Vector2(LakeC.x + 52, LakeC.y + 20), 5, 6);

            BuildTerrain();
            foreach (var k in new List<string>(Marks.Keys)) { var m = Marks[k]; m.y = Ground(m.x, m.z); Marks[k] = m; }
            BuildWater();
            Landmarks();
            Scatter();
            BuildMines();
            StaticNodeCount = Nodes.Count;
            Debug.Log("[World] built: " + Nodes.Count + " nodes, deco " + DecoRoot.childCount);
        }

        void BuildTerrain()
        {
            const int res = 513;
            var td = new TerrainData { heightmapResolution = res };
            td.size = new Vector3(Size, MaxH, Size);
            var h = new float[res, res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    h[z, x] = H(x * Size / (res - 1), z * Size / (res - 1)) / MaxH;
            td.SetHeights(0, 0, h);

            var texs = new[]
            {
                GroundTex(new Color(0.50f,0.68f,0.60f), new Color(0.43f,0.60f,0.55f), new Color(0.58f,0.76f,0.64f), 11),
                GroundTex(new Color(0.50f,0.44f,0.66f), new Color(0.43f,0.38f,0.58f), new Color(0.58f,0.50f,0.74f), 12),
                GroundTex(new Color(0.60f,0.61f,0.68f), new Color(0.50f,0.51f,0.58f), new Color(0.70f,0.71f,0.77f), 13),
                GroundTex(new Color(0.86f,0.79f,0.68f), new Color(0.78f,0.70f,0.60f), new Color(0.93f,0.88f,0.78f), 14),
                GroundTex(new Color(0.32f,0.27f,0.36f), new Color(0.25f,0.20f,0.29f), new Color(0.45f,0.30f,0.44f), 15),
            };
            float[] tiles = { 7f, 6f, 9f, 6f, 6f };
            const int ar = 512;
            var a = new float[ar, ar, 5];
            for (int z = 0; z < ar; z++)
                for (int x = 0; x < ar; x++)
                {
                    float wx = (x + 0.5f) * Size / ar, wz = (z + 0.5f) * Size / ar;
                    int gx = Mathf.Clamp(Mathf.RoundToInt(wx / Size * (res - 1)), 1, res - 2), gz = Mathf.Clamp(Mathf.RoundToInt(wz / Size * (res - 1)), 1, res - 2);
                    float ht = h[gz, gx] * MaxH;
                    float step = Size / (res - 1);
                    float hx = (h[gz, gx + 1] - h[gz, gx - 1]) * MaxH, hz = (h[gz + 1, gx] - h[gz - 1, gx]) * MaxH;
                    float slope = Mathf.Atan(Mathf.Sqrt(hx * hx + hz * hz) / (2f * step)) * Mathf.Rad2Deg;
                    float turf = 1f;
                    float moss = Forest(wx, wz) * 1.8f;
                    float rock = Sm((slope - 18f) / 14f) * 4f + Rocky(wx, wz) * (Fbm(wx * 0.05f, wz * 0.05f, 2) > 0.5f ? 1f : 0.25f);
                    float sand = (ht < WaterY + 1.6f ? 3f : 0f) + PathW(wx, wz) * 2.5f;
                    float cd = Vector2.Distance(new Vector2(wx, wz), CraterC);
                    float ash = cd < 50f ? (1f - cd / 50f) * 4f : 0f;
                    ash += Mathf.Clamp01(1f - Vector2.Distance(new Vector2(wx, wz), new Vector2(128, 132)) / 30f) * 3f;
                    float dl = Vector2.Distance(new Vector2(wx, wz), new Vector2(LanderXZ.x, LanderXZ.z));
                    sand += dl < 16f ? 1.5f : 0f;
                    // soft patches of moss and pale grass break up the meadows
                    float patch = Fbm(wx * 0.02f + 70f, wz * 0.02f + 30f, 2);
                    moss += Mathf.Clamp01((patch - 0.58f) * 4f) * 0.8f;
                    float sum = turf + moss + rock + sand + ash;
                    a[z, x, 0] = turf / sum; a[z, x, 1] = moss / sum; a[z, x, 2] = rock / sum; a[z, x, 3] = sand / sum; a[z, x, 4] = ash / sum;
                }
            var tgo = Terrain.CreateTerrainGameObject(td);
            tgo.name = "Terrain"; tgo.transform.SetParent(transform);
            Terrain = tgo.GetComponent<Terrain>();
            // the terrain only provides height queries and the collider; the visible ground is our own painted mesh
            Terrain.drawHeightmap = false; Terrain.drawTreesAndFoliage = false;
            GroundMesh(h, res, a, ar, texs, tiles);

            // invisible walls at the map edge
            for (int i = 0; i < 4; i++)
            {
                var w = new GameObject("edge"); w.transform.SetParent(transform);
                var bc = w.AddComponent<BoxCollider>();
                bool xs = i < 2; float off = (i % 2 == 0) ? 12f : Size - 12f;
                w.transform.position = xs ? new Vector3(off, 60, Size / 2) : new Vector3(Size / 2, 60, off);
                bc.size = xs ? new Vector3(2, 200, Size) : new Vector3(Size, 200, 2);
            }
        }

        /// <summary>Photoreal ground: 8x8 mesh chunks from the heightmap, HDRP LayeredLit with four scanned layers
        /// (rocky ground, alien turf, forest floor, sand) blended by a biome mask baked here.</summary>
        void GroundMesh(float[,] h, int res, float[,,] a, int ar, Texture2D[] texs, float[] tiles)
        {
            const int N = 1024;
            var pix = new Color32[N * N];
            for (int y = 0; y < N; y++)
            {
                float fz = (y + 0.5f) / N * ar - 0.5f; int z0 = Mathf.Clamp((int)fz, 0, ar - 2); float tz = Mathf.Clamp01(fz - z0);
                for (int x = 0; x < N; x++)
                {
                    float fx = (x + 0.5f) / N * ar - 0.5f; int x0 = Mathf.Clamp((int)fx, 0, ar - 2); float tx = Mathf.Clamp01(fx - x0);
                    float W(int k) => Mathf.Lerp(Mathf.Lerp(a[z0, x0, k], a[z0, x0 + 1, k], tx), Mathf.Lerp(a[z0 + 1, x0, k], a[z0 + 1, x0 + 1, k], tx), tz);
                    // layer 1 turf, 2 forest floor, 3 sand; whatever is left shows the base rock layer (rock + ash)
                    float turf = W(0), moss = W(1), sand = W(3);
                    // high ground and steep slopes are bare rock
                    int hx = Mathf.Clamp(x * (res - 1) / N, 0, res - 1), hz = Mathf.Clamp(y * (res - 1) / N, 0, res - 1);
                    float alt = Mathf.Clamp01((h[hz, hx] * MaxH - 21f) / 9f);
                    turf *= 1f - alt; moss *= 1f - alt * 0.8f;
                    float n = Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.25f - 0.12f;
                    pix[y * N + x] = new Color32((byte)(Mathf.Clamp01(turf * 1.25f + n) * 255), (byte)(Mathf.Clamp01(moss * 1.4f) * 255), (byte)(Mathf.Clamp01(sand * 1.3f) * 255), 255);
                }
            }
            var mask = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            mask.SetPixels32(pix); mask.Apply(true, true);
            var tmpl = Resources.Load<Material>("Mat/GroundLayered");
            var mat = new Material(tmpl);
            mat.SetTexture("_LayerMaskMap", mask);
            var root = new GameObject("Ground"); root.transform.SetParent(transform);
            float step = Size / (res - 1);
            const int chunks = 8; int per = (res - 1) / chunks;
            for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    int n1 = per + 1;
                    var v = new Vector3[n1 * n1]; var nrm = new Vector3[n1 * n1]; var uv = new Vector2[n1 * n1]; var tan = new Vector4[n1 * n1]; var tri = new int[per * per * 6];
                    for (int j = 0; j < n1; j++)
                        for (int i = 0; i < n1; i++)
                        {
                            int gx = cx * per + i, gz = cz * per + j;
                            float y = h[gz, gx] * MaxH;
                            v[j * n1 + i] = new Vector3(gx * step, y, gz * step);
                            float hl = h[gz, Mathf.Max(0, gx - 1)] * MaxH, hr = h[gz, Mathf.Min(res - 1, gx + 1)] * MaxH;
                            float hd = h[Mathf.Max(0, gz - 1), gx] * MaxH, hu = h[Mathf.Min(res - 1, gz + 1), gx] * MaxH;
                            var nn = new Vector3(hl - hr, 2f * step, hd - hu).normalized;
                            nrm[j * n1 + i] = nn;
                            var t = Vector3.Cross(nn, Vector3.forward).normalized; tan[j * n1 + i] = new Vector4(-t.x, -t.y, -t.z, -1f);
                            uv[j * n1 + i] = new Vector2(gx / (float)(res - 1), gz / (float)(res - 1));
                        }
                    int ti = 0;
                    for (int j = 0; j < per; j++)
                        for (int i = 0; i < per; i++)
                        {
                            int q = j * n1 + i;
                            tri[ti++] = q; tri[ti++] = q + n1; tri[ti++] = q + 1;
                            tri[ti++] = q + 1; tri[ti++] = q + n1; tri[ti++] = q + n1 + 1;
                        }
                    var m = new Mesh(); m.vertices = v; m.normals = nrm; m.uv = uv; m.triangles = tri; m.RecalculateTangents(); m.RecalculateBounds();
                    var g = new GameObject("chunk"); g.transform.SetParent(root.transform);
                    g.AddComponent<MeshFilter>().sharedMesh = m;
                    var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
        }

        float PathW(float x, float z)
        {
            var c = new Vector2(LanderXZ.x, LanderXZ.z);
            float w = 0f;
            foreach (var k in new[] { new Vector2(118, 352), new Vector2(LakeC.x + 40, LakeC.y + 30), new Vector2(430, 380), new Vector2(318, 540) })
            {
                var p = new Vector2(x, z); var ab = k - c; float t = Mathf.Clamp01(Vector2.Dot(p - c, ab) / ab.sqrMagnitude);
                var q = c + ab * t;
                // gentle wiggle
                float d = Vector2.Distance(p, q) + Mathf.Sin(t * 14f) * 1.5f;
                w = Mathf.Max(w, Mathf.Clamp01(1f - Mathf.Abs(d) / 2.6f) * (t > 0.08f ? 1f : 0f));
            }
            return w;
        }

        static TerrainLayer Layer(Texture2D t, float tile)
        {
            var l = new TerrainLayer { diffuseTexture = t, tileSize = new Vector2(tile, tile), smoothness = 0.05f, metallic = 0f };
            return l;
        }

        /// <summary>Tileable painterly ground texture: soft blotches, speckles and a few strokes.</summary>
        static Texture2D GroundTex(Color mid, Color dark, Color light, int seed)
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var px = new Color[n * n];
            var r = new System.Random(seed);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float b = TileNoise(u, v, 4, seed) * 0.6f + TileNoise(u, v, 12, seed + 1) * 0.3f + TileNoise(u, v, 32, seed + 2) * 0.1f;
                    var c = b < 0.5f ? Color.Lerp(dark, mid, Sm(b * 2f)) : Color.Lerp(mid, light, Sm((b - 0.5f) * 2f) * 0.6f);
                    px[y * n + x] = c;
                }
            for (int i = 0; i < 900; i++)
            {
                int x = r.Next(n), y = r.Next(n); var c = r.NextDouble() < 0.5 ? light : dark; float s = (float)r.NextDouble();
                for (int k = 0; k < 3; k++) { int xx = (x + k) % n; px[y * n + xx] = Color.Lerp(px[y * n + xx], c, 0.35f * s); }
            }
            t.SetPixels(px); t.Apply(true);
            return t;
        }

        static float TileNoise(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            float a = Hash(x0 % period, y0 % period, seed), b = Hash((x0 + 1) % period, y0 % period, seed);
            float c = Hash(x0 % period, (y0 + 1) % period, seed), d = Hash((x0 + 1) % period, (y0 + 1) % period, seed);
            fx = Sm(fx); fy = Sm(fy);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }
        static float Hash(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653); h = (h ^ (h >> 13)) * 1274126177u; return (h & 0xffffff) / (float)0xffffff; } }

        GameObject water;
        void BuildWater()
        {
            water = new GameObject("Lake");
            water.transform.SetParent(transform);
            water.transform.position = new Vector3(LakeC.x, WaterY, LakeC.y);
            var ws = water.AddComponent<UnityEngine.Rendering.HighDefinition.WaterSurface>();
            ws.surfaceType = UnityEngine.Rendering.HighDefinition.WaterSurfaceType.Pool;
            ws.geometryType = UnityEngine.Rendering.HighDefinition.WaterGeometryType.Quad;
            water.transform.localScale = new Vector3(170f, 1f, 170f);
            ws.refractionColor = new Color(0.05f, 0.42f, 0.5f);
            ws.scatteringColor = new Color(0.02f, 0.25f, 0.3f);
            ws.absorptionDistance = 6f;
            ws.ripplesWindSpeed = 6f;
            ws.caustics = true;
        }

        // ------------------------------------------------------------------ placement helpers
        float R01() => (float)rng.NextDouble();
        float Rr(float a, float b) => a + (b - a) * R01();
        T Pick<T>(T[] arr) => arr[rng.Next(arr.Length)];

        bool Free(Vector3 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x / 8f), cz = Mathf.FloorToInt(p.z / 8f);
            for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                {
                    long k = ((long)(cx + dx) << 32) ^ (uint)(cz + dz);
                    if (!grid.TryGetValue(k, out var l)) continue;
                    foreach (var q in l) if ((new Vector2(q.x - p.x, q.z - p.z)).sqrMagnitude < (q.w + r) * (q.w + r)) return false;
                }
            return true;
        }

        void Reserve(Vector3 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x / 8f), cz = Mathf.FloorToInt(p.z / 8f);
            long k = ((long)cx << 32) ^ (uint)cz;
            if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Vector4>();
            l.Add(new Vector4(p.x, p.y, p.z, r));
        }

        bool SurfaceOk(Vector3 p, float slopeMax = 30f)
        {
            if (p.x < 30 || p.z < 30 || p.x > Size - 30 || p.z > Size - 30) return false;
            if (p.y < WaterY + 0.6f) return false;
            float hx = Ground(p.x + 1, p.z) - Ground(p.x - 1, p.z), hz = Ground(p.x, p.z + 1) - Ground(p.x, p.z - 1);
            float slope = Mathf.Atan(Mathf.Sqrt(hx * hx + hz * hz) / 2f) * Mathf.Rad2Deg;
            if (slope > slopeMax) return false;
            foreach (var kv in Marks)
            {
                float keep = kv.Key == "lander" ? 30f : kv.Key == "forest" || kv.Key == "lake" ? 0f : 14f;
                if (keep > 0 && (new Vector2(kv.Value.x - p.x, kv.Value.z - p.z)).magnitude < keep) return false;
            }
            return true;
        }

        public Node AddNode(NodeKind k, Vector3 p, int zone, float height = 0f, int tag = -1, bool dynamic = false, float yaw = -1f)
        {
            var n = new Node { Id = Nodes.Count, Kind = k, Pos = p, Zone = zone, Tag = tag, Dynamic = dynamic };
            n.Yaw = yaw >= 0 ? yaw : Rr(0, 360);
            n.Height = height;
            n.Hp = n.D.Hp;
            Nodes.Add(n);
            NodeVisual(n);
            return n;
        }

        static readonly string[] PhTrees = { "PH/quiver_tree_01@A", "PH/quiver_tree_01@B", "PH/quiver_tree_02@A", "PH/quiver_tree_02@B", "PH/searsia_lucida@A", "PH/searsia_lucida@B" };
        static readonly string[] PhRocks = { "PH/boulder_01", "PH/namaqualand_boulder_02", "PH/namaqualand_boulder_03", "PH/namaqualand_boulder_05", "PH/rock_moss_set_01", "PH/rock_moss_set_02", "PH/moon_rock_05", "PH/rock_09", "PH/stone_01" };
        static readonly string[] AlienTrees = { "S/TreeBlob", "S/TreeBlob-j0byyoIGOv", "S/TreeBlob-QHYRrAnKzW", "S/TreeSpiral", "S/TreeSpiral-kBomlgZ5xu", "S/TreeSwirl", "S/TreeSwirl-iLxXSXIx2t", "S/TreeFloating", "S/TreeFloating-sdtjU7iczl", "S/TreeLight", "S/TreeLight-om4BJAL82T", "S/TreeSpikes-a6Vo1seJw9" };
        static readonly Color[] LeafTints = { new Color(0.75f, 0.55f, 1f), new Color(0.45f, 0.95f, 0.95f), new Color(1f, 0.6f, 0.85f), new Color(0.6f, 0.8f, 1f) };

        void NodeVisual(Node n)
        {
            GameObject g = null;
            float h = n.Height;
            var r = new System.Random(n.Id * 7919 + 17);
            float rf() => (float)r.NextDouble();
            switch (n.Kind)
            {
                case NodeKind.Tree:
                {
                    string m = PhTrees[r.Next(PhTrees.Length)];
                    if (h <= 0) h = m.Contains("searsia") ? 4f + rf() * 2.5f : 5.5f + rf() * 3.5f;
                    var lt = m.EndsWith("@A") ? new Color(0.15f, 0.9f, 0.8f) : new Color(0.65f, 0.3f, 1f);
                    g = Art.Spawn(m, h, Color.white, lt * 0.07f, null, true, h * 1.3f);
                    Col(g, n, 0.45f, h, false);
                    n.Radius = 1.4f;
                    break;
                }
                case NodeKind.BigTree:
                {
                    if (h <= 0) h = 12f + rf() * 5f;
                    bool a = r.Next(2) == 0;
                    g = Art.Spawn("PH/island_tree_02@" + (a ? "A" : "B"), h, Color.white, (a ? new Color(0.15f, 0.9f, 0.8f) : new Color(0.65f, 0.3f, 1f)) * 0.07f, null, true, 15f);
                    Col(g, n, 1.2f, h, false);
                    n.Radius = 2.6f;
                    break;
                }
                case NodeKind.Rock:
                {
                    if (h <= 0) h = 1.5f + rf() * 1.6f;
                    g = Art.Spawn(PhRocks[r.Next(PhRocks.Length)], h, new Color(0.92f, 0.9f, 1f), default, null, false, h * 1.8f);
                    Col(g, n, h * 0.55f, h, false, true);
                    n.Radius = h * 0.7f;
                    break;
                }
                case NodeKind.Plant:
                {
                    string[] pl = { "PH/shrub_01@A", "PH/shrub_02@B", "PH/shrub_03@A", "PH/shrub_04@B", "PH/nettle_plant@A", "PH/wild_rooibos_bush@B", "PH/othonna_cerarioides@A", "PH/fern_02@B" };
                    if (h <= 0) h = 0.9f + rf() * 0.8f;
                    string pm = pl[r.Next(pl.Length)];
                    var c = pm.EndsWith("@A") ? new Color(0.15f, 0.9f, 0.8f) : new Color(0.65f, 0.3f, 1f);
                    g = Art.Spawn(pm, h, Color.white, c * 0.08f, null, true, h * 2.2f);
                    Col(g, n, 0.6f, h, true);
                    n.Radius = 0.9f;
                    break;
                }
                case NodeKind.Fruit:
                {
                    if (h <= 0) h = 1.3f + rf() * 0.5f;
                    if (h > 1.1f) h = 0.7f + rf() * 0.5f;
                    g = Art.Spawn(r.Next(2) == 0 ? "PH/periwinkle_plant" : "PH/flower_gazania", h, new Color(1f, 0.9f, 1f), new Color(1f, 0.35f, 0.8f) * 0.35f, null, true, h * 2.5f);
                    Col(g, n, 0.7f, h, true);
                    n.Radius = 1f;
                    break;
                }
                case NodeKind.Iron:
                case NodeKind.Copper:
                case NodeKind.Meteorite:
                {
                    if (h <= 0) h = 1.4f + rf() * 0.8f;
                    Color tint = n.Kind == NodeKind.Iron ? new Color(0.85f, 0.5f, 0.38f) : n.Kind == NodeKind.Copper ? new Color(0.35f, 0.85f, 0.75f) : new Color(0.35f, 0.3f, 0.32f);
                    Color gl = n.Kind == NodeKind.Iron ? new Color(1f, 0.35f, 0.1f) * 0.25f : n.Kind == NodeKind.Copper ? new Color(0.1f, 0.9f, 0.7f) * 0.3f : new Color(1f, 0.45f, 0.05f) * 1.2f;
                    string[] ore = { "PH/moon_rock_01", "PH/rock_07", "PH/namaqualand_boulder_04", "PH/rock_09" };
                    g = Art.Spawn(ore[r.Next(ore.Length)], h, Color.Lerp(Color.white, tint, 0.55f), default, null, false, h * 1.9f);
                    // glinting ore crystals pushing out of the rock
                    for (int i = 0; i < 4; i++)
                    {
                        var nug = Crystal.Make(g.transform, n.Id + i, 0.35f + rf() * 0.4f, tint * 1.1f, gl * 2.5f, false);
                        float a = rf() * Mathf.PI * 2; nug.transform.localPosition = new Vector3(Mathf.Cos(a) * h * 0.55f, h * (0.15f + rf() * 0.3f), Mathf.Sin(a) * h * 0.55f);
                        nug.transform.localRotation = Quaternion.Euler(rf() * 60f - 30f, rf() * 360f, rf() * 60f - 30f);
                    }
                    Col(g, n, h * 0.6f, h, false, true);
                    n.Radius = h * 0.8f;
                    break;
                }
                case NodeKind.Crystal:
                case NodeKind.Xenite:
                {
                    if (h <= 0) h = 1.6f + rf() * 1f;
                    bool x = n.Kind == NodeKind.Xenite;
                    var tint = x ? new Color(1f, 0.4f, 0.9f) : new Color(0.5f, 0.9f, 1f);
                    g = new GameObject("crystalNode");
                    Crystal.Make(g.transform, n.Id, h, tint, tint * (x ? 1.4f : 0.9f));
                    Col(g, n, h * 0.45f, h, false, true);
                    n.Radius = h * 0.6f;
                    break;
                }
                case NodeKind.Relic:
                {
                    g = new GameObject("relic");
                    var ped = Art.Spawn("X/Platform_Round1", 0.35f, new Color(0.6f, 0.55f, 0.5f), default, g.transform, false, 2.4f);
                    var orb = Art.Spawn("S/PickupThunder", 0.8f, new Color(1f, 0.85f, 0.4f), new Color(1f, 0.75f, 0.2f) * 2.2f, g.transform);
                    orb.transform.localPosition = Vector3.up * 1.2f;
                    orb.AddComponent<Spin>().Speed = 60f;
                    Col(g, n, 0.9f, 2.2f, false);
                    n.Radius = 1.2f;
                    break;
                }
                case NodeKind.Terminal:
                {
                    g = Art.Spawn("X/Prop_Computer", 1.6f, new Color(0.8f, 0.85f, 0.9f), new Color(0.2f, 1f, 0.6f) * 0.5f);
                    var l = new GameObject("screen").AddComponent<Light>(); l.transform.SetParent(g.transform, false); l.transform.localPosition = new Vector3(0, 1.3f, 0.8f);
                    l.type = LightType.Point; l.color = new Color(0.3f, 1f, 0.6f); l.range = 6f; l.intensity = (1.5f) * Art.LM; l.shadows = LightShadows.None; Art.HD(l); Art.HD(l);
                    Col(g, n, 0.8f, 1.6f, false, true);
                    n.Radius = 1f;
                    break;
                }
                default:
                {
                    if (h <= 0) h = 2.5f;
                    g = Art.Spawn("PH/namaqualand_boulder_03", h, new Color(0.6f, 0.55f, 0.6f));
                    Col(g, n, h, h, false, true);
                    n.Radius = h;
                    break;
                }
            }
            g.name = n.Kind + "_" + n.Id;
            g.transform.SetParent(NodeRoot, true);
            g.transform.position = n.Pos;
            g.transform.rotation = Quaternion.Euler(0, n.Yaw, 0);
            n.Go = g;
        }

        void Col(GameObject g, Node n, float radius, float height, bool trigger, bool sphere = false)
        {
            Collider c;
            if (sphere) { var s = g.AddComponent<SphereCollider>(); s.radius = radius; s.center = Vector3.up * radius * 0.6f; c = s; }
            else { var cc = g.AddComponent<CapsuleCollider>(); cc.radius = radius; cc.height = Mathf.Max(height * 0.7f, radius * 2f); cc.center = Vector3.up * cc.height * 0.5f; c = cc; }
            c.isTrigger = trigger;
            var hit = g.AddComponent<Hit>(); hit.Type = Hit.T.Node; hit.Id = n.Id;
        }

        public void SetNodeAlive(int id, bool alive)
        {
            if (id < 0 || id >= Nodes.Count) return;
            var n = Nodes[id];
            n.Alive = alive;
            if (alive) n.Hp = n.D.Hp;
            if (n.Go != null) n.Go.SetActive(alive);
        }

        // ------------------------------------------------------------------ decoration
        void Deco(string model, Vector3 p, float h, Color tint, Color glow = default, bool night = false)
        {
            var g = Art.Spawn(model, h, tint, glow, DecoRoot, night, h * 3f);
            g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, Rr(0, 360), 0);
            if (h < 1.2f) Art.NoShadows(g);
            Cull(g, h < 0.6f ? 0.012f : 0.006f);
        }

        /// <summary>Small things vanish when they are only a few pixels tall (the photoscans are dense).</summary>
        public static void Cull(GameObject g, float screen)
        {
            var lg = g.AddComponent<LODGroup>();
            lg.SetLODs(new[] { new LOD(screen, g.GetComponentsInChildren<Renderer>()) });
            lg.RecalculateBounds();
        }

        void Scatter()
        {
            // forest + meadow trees
            int placed = 0, tries = 0;
            while (placed < 430 && tries < 30000)
            {
                tries++;
                var p = OnGround(Rr(30, Size - 30), Rr(30, Size - 30));
                float f = Forest(p.x, p.z);
                if (R01() > f * 0.95f + 0.025f) continue;
                if (!SurfaceOk(p, 26f) || !Free(p, 3.2f)) continue;
                Reserve(p, 2.6f);
                AddNode(NodeKind.Tree, p, 0);
                placed++;
            }
            placed = 0; tries = 0;
            while (placed < 46 && tries < 20000)
            {
                tries++;
                var p = OnGround(Rr(30, Size - 30), Rr(30, Size - 30));
                if (Forest(p.x, p.z) < 0.6f || !SurfaceOk(p, 22f) || !Free(p, 6.5f)) continue;
                Reserve(p, 5f);
                AddNode(NodeKind.BigTree, p, 0);
                placed++;
            }
            placed = 0; tries = 0;
            while (placed < 130 && tries < 20000)
            {
                tries++;
                var p = OnGround(Rr(30, Size - 30), Rr(30, Size - 30));
                float rk = Rocky(p.x, p.z) + 0.12f;
                if (R01() > rk) continue;
                if (!SurfaceOk(p, 34f) || !Free(p, 3f)) continue;
                Reserve(p, 2.4f);
                AddNode(NodeKind.Rock, p, 0);
                placed++;
            }
            // some boulders near the lander so the first minutes are easy
            for (int i = 0; i < 10; i++)
            {
                float a = i * 0.63f + 0.4f; var p = OnGround(LanderXZ.x + Mathf.Cos(a) * Rr(36, 60), LanderXZ.z + Mathf.Sin(a) * Rr(36, 60));
                if (!Free(p, 3f)) continue; Reserve(p, 2.4f); AddNode(NodeKind.Rock, p, 0);
            }
            placed = 0; tries = 0;
            while (placed < 190 && tries < 20000)
            {
                tries++;
                var p = OnGround(Rr(30, Size - 30), Rr(30, Size - 30));
                if (!SurfaceOk(p, 30f) || !Free(p, 1.8f)) continue;
                if (R01() > 0.25f + Forest(p.x, p.z) * 0.6f) continue;
                Reserve(p, 1.2f);
                AddNode(NodeKind.Plant, p, 0);
                placed++;
            }
            placed = 0; tries = 0;
            while (placed < 55 && tries < 20000)
            {
                tries++;
                var p = OnGround(Rr(60, Size - 60), Rr(60, Size - 60));
                if (Forest(p.x, p.z) > 0.4f || Rocky(p.x, p.z) > 0.3f || !SurfaceOk(p, 22f) || !Free(p, 2.2f)) continue;
                Reserve(p, 1.4f);
                AddNode(NodeKind.Fruit, p, 0);
                placed++;
            }
            // surface ore outcrops in the western highlands
            placed = 0; tries = 0;
            while (placed < 18 && tries < 20000)
            {
                tries++;
                var p = OnGround(Rr(50, 260), Rr(60, Size - 60));
                if (!SurfaceOk(p, 30f) || !Free(p, 4f)) continue;
                Reserve(p, 3f);
                AddNode(placed % 2 == 0 ? NodeKind.Copper : NodeKind.Iron, p, 0);
                placed++;
            }

            // ground cover: scanned grasses, ferns, succulents, flowers, stones, hue-shifted to Veyra's palette
            string[] grass = { "PH/grass_medium_02@A", "PH/grass_bermuda_01@A", "PH/grass_medium_01@B", "PH/moss_01@A" };
            string[] flowers = { "PH/flower_ursinia", "PH/flower_heliophila", "PH/flower_empodium", "PH/celandine_01", "PH/dandelion_01" };
            int deco = 0; tries = 0;
            while (deco < 2600 && tries < 50000)
            {
                tries++;
                var p = OnGround(Rr(25, Size - 25), Rr(25, Size - 25));
                if (p.y < WaterY + 0.3f) continue;
                float f = Forest(p.x, p.z), rk = Rocky(p.x, p.z);
                float dl = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(LanderXZ.x, LanderXZ.z));
                if (dl < 24f) continue;
                float roll = R01();
                if (f > 0.4f)
                {
                    if (roll < 0.3f) Deco("PH/fern_02@B", p, Rr(0.6f, 1.2f), Color.white, new Color(0.5f, 0.25f, 1f) * 0.18f, true);
                    else if (roll < 0.42f) Deco("PH/crystalline_iceplant", p, Rr(0.25f, 0.5f), new Color(0.8f, 0.95f, 1f), new Color(0.2f, 0.9f, 1f) * 0.5f, true);
                    else if (roll < 0.52f) Deco(R01() < 0.5f ? "N/Mushroom_Laetiporus" : "N/Mushroom_Common", p, Rr(0.3f, 0.6f), new Color(0.8f, 0.9f, 1f), new Color(0.2f, 0.8f, 1f) * 0.8f, true);
                    else if (roll < 0.6f) Deco("PH/tree_stump_01", p, Rr(0.4f, 0.8f), new Color(0.8f, 0.75f, 0.9f));
                    else Deco(grass[rng.Next(grass.Length)], p, Rr(0.35f, 0.8f), Color.white);
                }
                else if (rk > 0.4f)
                {
                    if (roll < 0.4f) Deco(R01() < 0.5f ? "PH/stone_01" : "PH/moon_rock_03", p, Rr(0.2f, 0.6f), new Color(0.9f, 0.9f, 1f));
                    else if (roll < 0.6f) Deco("PH/cheiridopsis_succulent", p, Rr(0.2f, 0.4f), Color.white, new Color(1f, 0.4f, 0.8f) * 0.25f, true);
                    else Deco("PH/grass_bermuda_01@A", p, Rr(0.25f, 0.5f), Color.white);
                }
                else
                {
                    if (roll < 0.62f) Deco(grass[rng.Next(grass.Length)], p, Rr(0.35f, 0.8f), Color.white);
                    else if (roll < 0.82f) Deco(flowers[rng.Next(flowers.Length)], p, Rr(0.25f, 0.5f), Color.white, new Color(0.7f, 0.3f, 1f) * 0.15f, true);
                    else if (roll < 0.92f) Deco("PH/weed_plant_02@A", p, Rr(0.3f, 0.6f), Color.white);
                    else Deco(R01() < 0.5f ? "PH/stone_01" : "PH/moon_rock_03", p, Rr(0.15f, 0.4f), new Color(0.9f, 0.9f, 1f));
                }
                deco++;
            }
            // scanned cliffs and giant boulders on the highlands, cliffs and map edge
            for (int i = 0; i < 60; i++)
            {
                var p = OnGround(Rr(30, Size - 30), Rr(30, Size - 30));
                if (Rocky(p.x, p.z) < 0.35f && Mathf.Min(Mathf.Min(p.x, Size - p.x), Mathf.Min(p.z, Size - p.z)) > 90f) continue;
                if (!Free(p, 7f) || p.y < WaterY + 1f) continue;
                Reserve(p, 6f);
                string[] big = { "PH/namaqualand_cliff_01", "PH/namaqualand_cliff_02", "PH/mountainside", "PH/rock_face_01", "PH/namaqualand_boulder_02", "PH/boulder_01", "PH/coastal_cliff_01" };
                var g = Art.Spawn(big[rng.Next(big.Length)], Rr(6f, 14f), new Color(0.92f, 0.9f, 1f), default, DecoRoot, false, 22f);
                g.transform.position = p - Vector3.up * 1.2f; g.transform.rotation = Quaternion.Euler(0, Rr(0, 360), 0);
                var mc = g.AddComponent<SphereCollider>(); mc.radius = 3.5f; mc.center = Vector3.up * 2.5f;
            }
        }

        // ------------------------------------------------------------------ landmarks
        void Landmarks()
        {
            // ARK-1 wreck: an older Earth ship, crashed and overgrown
            var w = Marks["wreck"];
            var ship = Art.Spawn("S/Spaceship", 6f, new Color(0.7f, 0.68f, 0.66f), default, transform, false, 22f);
            ship.transform.position = w + new Vector3(0, -1.2f, 0); ship.transform.rotation = Quaternion.Euler(9f, 35f, -14f);
            var sc = ship.AddComponent<BoxCollider>(); sc.size = new Vector3(14, 4, 16); sc.center = Vector3.up * 2f;
            Reserve(w, 13f);
            for (int i = 0; i < 6; i++)
            {
                var p = OnGround(w.x + Rr(-14, 14), w.z + Rr(-14, 14));
                string[] junk = { "PH/Barrel_01", "PH/cardboard_box_01", "PH/plastic_crate_03", "PH/propane_tank", "PH/ammo_box", "PH/ladder_sectioned_01" };
                var c = Art.Spawn(junk[i % junk.Length], Rr(0.6f, 1.1f), new Color(0.8f, 0.78f, 0.76f), default, transform);
                c.transform.position = p + Vector3.up * 0.4f; c.transform.rotation = Quaternion.Euler(Rr(-20, 20), Rr(0, 360), Rr(-30, 30));
                Phys.Prop(c, 40f);
            }
            for (int i = 0; i < 4; i++)
            {
                var p = OnGround(w.x + Rr(-20, 20), w.z + Rr(-20, 20));
                var d = Art.Spawn(i % 2 == 0 ? "PH/dead_tree_trunk" : "PH/dead_quiver_trunk", Rr(5, 9), new Color(0.8f, 0.75f, 0.85f), default, transform);
                d.transform.position = p; d.transform.rotation = Quaternion.Euler(0, Rr(0, 360), 0);
            }
            var flag = new GameObject("beaconLight").AddComponent<Light>(); flag.transform.SetParent(transform); flag.transform.position = w + new Vector3(2, 5, 2);
            flag.type = LightType.Point; flag.color = new Color(1f, 0.25f, 0.2f); flag.range = 18f; flag.intensity = (3f) * Art.LM; flag.gameObject.AddComponent<Blink>(); Art.HD(flag); Art.HD(flag);
            AddNode(NodeKind.Terminal, OnGround(w.x + 7, w.z - 6), 0, 0, 0);

            // lake log: an ARK-1 supply pod on the shore
            var lk = Marks["lake"];
            var pod = Art.Spawn("S/HouseSingleSupport", 1f, new Color(0.7f, 0.7f, 0.7f), default, transform);
            pod.transform.position = lk + new Vector3(2.5f, 0, 0);
            var crate = Art.Spawn("PH/metal_tool_chest", 1.1f, new Color(0.85f, 0.85f, 0.8f), default, transform);
            crate.transform.position = lk + new Vector3(-2.5f, 0.3f, 1f);
            Phys.Prop(crate, 60f);
            AddNode(NodeKind.Terminal, lk, 0, 0, 3, false, 200f);

            // monolith crater
            var mo = Marks["monolith"];
            var spire = Crystal.Make(transform, 3, 17f, new Color(0.42f, 0.28f, 0.62f), new Color(1f, 0.45f, 0.15f) * 0.12f);
            spire.transform.position = mo - Vector3.up * 1.5f;
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f + 0.3f;
                var sm = Crystal.Make(transform, 10 + i, Rr(2.5f, 4.5f), new Color(0.42f, 0.28f, 0.62f), new Color(1f, 0.45f, 0.15f) * 0.12f);
                sm.transform.position = OnGround(mo.x + Mathf.Cos(a) * 6f, mo.z + Mathf.Sin(a) * 6f) - Vector3.up * 0.3f; sm.transform.rotation = Quaternion.Euler(0, Rr(0, 360), 0);
            }
            var cc = spire.AddComponent<CapsuleCollider>(); cc.radius = 3f; cc.height = 15f; cc.center = Vector3.up * 7.5f;
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f;
                var p = OnGround(mo.x + Mathf.Cos(a) * 15f, mo.z + Mathf.Sin(a) * 15f);
                var st = Art.Spawn("PH/rock_09", Rr(4.5f, 7.5f), new Color(0.6f, 0.5f, 0.65f), default, transform, false, 3f);
                st.transform.position = p - Vector3.up * 0.6f; st.transform.rotation = Quaternion.Euler(Rr(-6, 6), a * Mathf.Rad2Deg, Rr(-6, 6));
                var sc2 = st.AddComponent<CapsuleCollider>(); sc2.radius = 1f; sc2.height = 6f; sc2.center = Vector3.up * 3f;
            }
            var ml = new GameObject("monolithLight").AddComponent<Light>(); ml.transform.SetParent(transform); ml.transform.position = mo + Vector3.up * 9f;
            ml.type = LightType.Point; ml.color = new Color(1f, 0.6f, 0.25f); ml.range = 35f; ml.intensity = (2.5f) * Art.LM; ml.shadows = LightShadows.None; Art.HD(ml); Art.HD(ml);
            Reserve(mo, 16f);
            AddNode(NodeKind.Terminal, OnGround(mo.x + 5, mo.z - 5), 0, 0, 5, false, 315f);

            // cave mouths
            for (int i = 0; i < 3; i++) CaveMouth(i);
        }

        void CaveMouth(int i)
        {
            var p = Marks["mine" + i];
            var root = new GameObject("CaveMouth" + i); root.transform.SetParent(transform); root.transform.position = p;
            var toLander = (LanderXZ - p); toLander.y = 0; float yaw = Mathf.Atan2(toLander.x, toLander.z) * Mathf.Rad2Deg;
            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Color rock = i == 0 ? new Color(1f, 0.88f, 0.8f) : i == 1 ? new Color(0.85f, 0.9f, 1f) : new Color(0.8f, 0.65f, 0.85f);
            void R(string m, Vector3 lp, float h, float yw)
            {
                var g = Art.Spawn(m, h, rock, default, root.transform, false, h * 1.4f);
                g.transform.localPosition = lp; g.transform.localRotation = Quaternion.Euler(0, yw, 0);
            }
            R("PH/namaqualand_cliff_02", new Vector3(-4.6f, -0.8f, -1f), 9f, 20);
            R("PH/namaqualand_cliff_01", new Vector3(4.8f, -0.8f, -1.2f), 9.5f, 200);
            R("PH/rock_face_01", new Vector3(0, 5.0f, -2.2f), 3.4f, 90);
            R("PH/mountainside", new Vector3(0, -0.8f, -7f), 11f, 120);
            // dark mouth
            var hole = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(hole.GetComponent<Collider>());
            hole.transform.SetParent(root.transform, false); hole.transform.localPosition = new Vector3(0, 2.4f, -1.6f); hole.transform.localScale = new Vector3(4.8f, 5f, 1f);
            hole.transform.localRotation = Quaternion.Euler(0, 180, 0);
            hole.GetComponent<Renderer>().sharedMaterial = Art.Void(new Color(0.01f, 0.01f, 0.015f));
            // floodlights from Earth's survey drones
            for (int s = -1; s <= 1; s += 2)
            {
                var lamp = Art.Spawn("PH/security_light", 1.4f, Color.white, new Color(1f, 0.9f, 0.6f) * 2f, root.transform);
                lamp.transform.localPosition = new Vector3(s * 3f, 0, 2.5f);
                var l = new GameObject("l").AddComponent<Light>(); l.transform.SetParent(lamp.transform, false); l.transform.localPosition = Vector3.up * 1.5f;
                l.type = LightType.Point; l.range = 9f; l.intensity = (1.6f) * Art.LM; l.color = i == 2 ? new Color(1f, 0.4f, 0.8f) : new Color(1f, 0.85f, 0.6f); l.shadows = LightShadows.None; Art.HD(l); Art.HD(l);
            }
            var trig = new GameObject("portal"); trig.transform.SetParent(root.transform, false); trig.transform.localPosition = new Vector3(0, 2f, -0.5f);
            var bc = trig.AddComponent<BoxCollider>(); bc.size = new Vector3(4f, 4f, 2f);
            var h = trig.AddComponent<Hit>(); h.Type = Hit.T.Portal; h.Id = i;
            Reserve(p, 8f);
            if (i == 2)
            {
                riftRubble = new GameObject("rubble"); riftRubble.transform.SetParent(root.transform, false);
                for (int k = 0; k < 5; k++)
                {
                    var g = Art.Spawn("PH/namaqualand_boulder_04", Rr(1.8f, 3f), rock * 0.9f, default, riftRubble.transform);
                    g.transform.localPosition = new Vector3(Rr(-2.2f, 2.2f), Rr(0, 1.5f), Rr(-1f, 0.5f)); g.transform.localRotation = Quaternion.Euler(Rr(0, 360), Rr(0, 360), 0);
                }
                riftGlow = new GameObject("glow"); riftGlow.transform.SetParent(root.transform, false); riftGlow.transform.localPosition = new Vector3(0, 2f, 0f);
                var gl = riftGlow.AddComponent<Light>(); gl.type = LightType.Point; gl.range = 14f; gl.intensity = (4f) * Art.LM; gl.color = new Color(0.9f, 0.2f, 1f); Art.HD(gl); Art.HD(gl);
                riftGlow.SetActive(false);
            }
        }

        /// <summary>Wind: nearby trees and plants sway, harder in storms.</summary>
        void Update()
        {
            var cam = Game.Cam; if (cam == null) return;
            float t = Time.time, wind = Sky.I != null ? Sky.I.Wind : 0.35f;
            var cp = cam.transform.position;
            foreach (var n in Nodes)
            {
                if (!n.Alive || n.Go == null || n.Zone != 0) continue;
                if (n.Kind != NodeKind.Tree && n.Kind != NodeKind.BigTree && n.Kind != NodeKind.Plant && n.Kind != NodeKind.Fruit) continue;
                if ((n.Pos - cp).sqrMagnitude > 70f * 70f) continue;
                float k = n.Kind == NodeKind.Plant || n.Kind == NodeKind.Fruit ? 4f : n.Kind == NodeKind.BigTree ? 0.8f : 1.6f;
                float sw = (Mathf.Sin(t * 1.1f + n.Pos.x * 0.21f) + Mathf.Sin(t * 2.3f + n.Pos.z * 0.17f) * 0.35f) * wind * k;
                n.Go.transform.rotation = Quaternion.Euler(sw, n.Yaw, sw * 0.5f);
            }
        }

        public void SetRiftOpen(bool open)
        {
            if (riftRubble != null) riftRubble.SetActive(!open);
            if (riftGlow != null) riftGlow.SetActive(open);
        }
    }

    public class Spin : MonoBehaviour { public float Speed = 45f; void Update() { transform.Rotate(0, Speed * Time.deltaTime, 0, Space.World); transform.localPosition += Vector3.up * Mathf.Sin(Time.time * 2f) * 0.002f; } }
    public class Blink : MonoBehaviour { Light l; float b; void Start() { l = GetComponent<Light>(); b = l.intensity; } void Update() { l.intensity = ((b / Art.LM) * (Mathf.Sin(Time.time * 4f) > 0.2f ? 1f : 0.1f)) * Art.LM; } }
}
