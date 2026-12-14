using System.Collections.Generic;
using UnityEngine;

namespace ColonyCrew
{
    public class Mine
    {
        public int Idx; public string Name; public Vector3 O; public const int N = 46; public const float Cell = 4f;
        public bool[,] Open = new bool[N, N]; public float[,] Hgt = new float[N + 1, N + 1];
        public Vector3 Spawn, Exit, Boss; public readonly List<Vector3> Floor = new List<Vector3>();
        public Color Fog, Ambient, Rock; public GameObject Root; public readonly List<Light> Lights = new List<Light>();
        public bool IsOpen(float x, float z)
        {
            int cx = Mathf.FloorToInt((x - O.x) / Cell), cz = Mathf.FloorToInt((z - O.z) / Cell);
            return cx >= 0 && cz >= 0 && cx < N && cz < N && Open[cx, cz];
        }
    }

    public partial class World
    {
        public const float MineX0 = 2000f, MineStep = 600f;
        public Mine[] Mines;
        public static readonly string[] MineNames = { "Iron Hollow", "Crystal Grotto", "Deep Rift" };

        public float MineGround(float x, float z)
        {
            int zi = Mathf.Clamp(Mathf.RoundToInt((x - MineX0) / MineStep), 0, 2);
            if (Mines == null || Mines[zi] == null) return 0f;
            var m = Mines[zi];
            float fx = Mathf.Clamp((x - m.O.x) / Mine.Cell, 0, Mine.N - 0.001f), fz = Mathf.Clamp((z - m.O.z) / Mine.Cell, 0, Mine.N - 0.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            float a = Mathf.Lerp(m.Hgt[ix, iz], m.Hgt[ix + 1, iz], tx), b = Mathf.Lerp(m.Hgt[ix, iz + 1], m.Hgt[ix + 1, iz + 1], tx);
            return m.O.y + Mathf.Lerp(a, b, tz);
        }

        public bool Walkable(Vector3 p)
        {
            if (p.x > 1500f)
            {
                int zi = ZoneOf(p) - 1; return Mines[zi].IsOpen(p.x, p.z);
            }
            if (p.x < 26 || p.z < 26 || p.x > Size - 26 || p.z > Size - 26) return false;
            return true;
        }

        void BuildMines()
        {
            Mines = new Mine[3];
            for (int i = 0; i < 3; i++) Mines[i] = BuildMine(i);
        }

        Mine BuildMine(int idx)
        {
            var m = new Mine { Idx = idx, Name = MineNames[idx], O = new Vector3(MineX0 + idx * MineStep - Mine.N * Mine.Cell * 0.5f, 0, -Mine.N * Mine.Cell * 0.5f) };
            var r = new System.Random(Seed + 101 * (idx + 1));
            float rf() => (float)r.NextDouble();
            int N = Mine.N;
            m.Rock = idx == 0 ? new Color(1f, 0.82f, 0.7f) : idx == 1 ? new Color(0.72f, 0.82f, 1f) : new Color(0.82f, 0.58f, 0.8f);
            m.Fog = idx == 0 ? new Color(0.17f, 0.12f, 0.1f) : idx == 1 ? new Color(0.06f, 0.11f, 0.22f) : new Color(0.16f, 0.05f, 0.14f);
            m.Ambient = idx == 0 ? new Color(0.62f, 0.5f, 0.44f) : idx == 1 ? new Color(0.36f, 0.46f, 0.72f) : new Color(0.55f, 0.28f, 0.5f);

            // cellular-automaton cave
            var open = m.Open;
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++) open[x, z] = x > 1 && z > 1 && x < N - 2 && z < N - 2 && rf() < 0.56f;
            for (int it = 0; it < 5; it++)
            {
                var nx = new bool[N, N];
                for (int x = 1; x < N - 1; x++) for (int z = 1; z < N - 1; z++)
                {
                    int walls = 0;
                    for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (!open[x + dx, z + dz]) walls++;
                    nx[x, z] = walls < 5 && x > 1 && z > 1 && x < N - 2 && z < N - 2;
                }
                System.Array.Copy(nx, open, nx.Length);
            }
            // a winding main tunnel from the entrance (west) to the deepest chamber (east)
            int sx = 3, sz = N / 2; int cx = sx, cz = sz;
            int ex = N - 7, ez = 6 + r.Next(N - 12);
            while (cx < ex || Mathf.Abs(cz - ez) > 1)
            {
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) Carve(open, cx + dx, cz + dz);
                if (rf() < 0.6f && cx < ex) cx++; else cz += cz < ez ? 1 : cz > ez ? -1 : (rf() < 0.5f ? 1 : -1);
                cz = Mathf.Clamp(cz, 3, N - 4);
            }
            for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) Carve(open, sx + dx, sz + dz);
            int bossR = idx == 2 ? 5 : 3;
            for (int dx = -bossR; dx <= bossR; dx++) for (int dz = -bossR; dz <= bossR; dz++) if (dx * dx + dz * dz <= bossR * bossR) Carve(open, ex + dx, ez + dz);
            // keep only cells reachable from the entrance
            var seen = new bool[N, N]; var q = new Queue<Vector2Int>(); q.Enqueue(new Vector2Int(sx, sz)); seen[sx, sz] = true;
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                {
                    var n = c + d;
                    if (n.x < 0 || n.y < 0 || n.x >= N || n.y >= N || seen[n.x, n.y] || !open[n.x, n.y]) continue;
                    seen[n.x, n.y] = true; q.Enqueue(n);
                }
            }
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++) open[x, z] = seen[x, z];

            // floor heights
            for (int x = 0; x <= N; x++)
                for (int z = 0; z <= N; z++)
                {
                    bool o = false, wall = false;
                    for (int dx = -1; dx <= 0; dx++) for (int dz = -1; dz <= 0; dz++)
                    {
                        int ax = x + dx, az = z + dz;
                        if (ax < 0 || az < 0 || ax >= N || az >= N || !open[ax, az]) wall = true; else o = true;
                    }
                    float baseH = Mathf.PerlinNoise(x * 0.18f + idx * 9f, z * 0.18f) * 1.4f;
                    m.Hgt[x, z] = o && !wall ? baseH : o ? baseH + 0.8f : baseH + 3.5f;
                }

            m.Root = new GameObject("Mine_" + m.Name); m.Root.transform.SetParent(transform);
            FloorMesh(m);
            Vector3 CellP(int x, int z) => new Vector3(m.O.x + (x + 0.5f) * Mine.Cell, 0, m.O.z + (z + 0.5f) * Mine.Cell);

            // walls: one big rock per edge cell, plus invisible boxes
            string[] wallRocks = { "PH/rock_07", "PH/rock_09", "PH/moon_rock_05", "PH/moon_rock_01", "PH/namaqualand_boulder_04" };
            for (int x = 0; x < N; x++)
                for (int z = 0; z < N; z++)
                {
                    if (open[x, z]) continue;
                    bool edge = false;
                    for (int dx = -1; dx <= 1 && !edge; dx++) for (int dz = -1; dz <= 1; dz++)
                    {
                        int ax = x + dx, az = z + dz;
                        if (ax >= 0 && az >= 0 && ax < N && az < N && open[ax, az]) { edge = true; break; }
                    }
                    if (!edge) continue;
                    var p = CellP(x, z);
                    var box = new GameObject("w"); box.transform.SetParent(m.Root.transform); box.transform.position = p + Vector3.up * 6f;
                    box.AddComponent<BoxCollider>().size = new Vector3(Mine.Cell, 16f, Mine.Cell);
                    if (r.NextDouble() < 0.82)
                    {
                        float h = 5f + rf() * 6f;
                        var g = Art.Spawn(wallRocks[r.Next(wallRocks.Length)], h, m.Rock * (0.8f + rf() * 0.3f), default, m.Root.transform, false, 7.5f);
                        g.transform.position = p + new Vector3(rf() - 0.5f, -0.5f, rf() - 0.5f);
                        g.transform.rotation = Quaternion.Euler(rf() * 20 - 10, rf() * 360, rf() * 20 - 10);
                    }
                }
            // ceiling + stalactites
            var ceil = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(ceil.GetComponent<Collider>());
            ceil.transform.SetParent(m.Root.transform); ceil.transform.position = m.O + new Vector3(N * Mine.Cell * 0.5f, 13f, N * Mine.Cell * 0.5f);
            ceil.transform.rotation = Quaternion.Euler(-90, 0, 0); ceil.transform.localScale = Vector3.one * N * Mine.Cell;
            ceil.GetComponent<Renderer>().sharedMaterial = Art.Solid(m.Rock * 0.25f, 0f);

            var cells = new List<Vector2Int>();
            for (int x = 0; x < N; x++) for (int z = 0; z < N; z++) if (open[x, z] && Mathf.Abs(x - sx) + Mathf.Abs(z - sz) > 4) cells.Add(new Vector2Int(x, z));
            for (int i = 0; i < 40; i++)
            {
                var c = cells[r.Next(cells.Count)]; var p = CellP(c.x, c.y);
                var g = Art.Spawn("PH/rock_07", 2.5f + rf() * 3f, m.Rock * 0.8f, default, m.Root.transform, false, 3f);
                g.transform.position = p + Vector3.up * 13.2f; g.transform.rotation = Quaternion.Euler(180, rf() * 360, 0);
                Art.NoShadows(g);
            }

            m.Spawn = CellP(sx, sz); m.Spawn.y = MineGroundRaw(m, m.Spawn);
            m.Exit = CellP(sx - 1, sz); m.Exit.y = MineGroundRaw(m, m.Exit);
            m.Boss = CellP(ex, ez); m.Boss.y = MineGroundRaw(m, m.Boss);
            foreach (var c in cells) { var p = CellP(c.x, c.y); p.y = MineGroundRaw(m, p); m.Floor.Add(p); }

            // exit elevator
            var lift = Art.Spawn("X/Platform_Round1", 0.5f, new Color(0.8f, 0.85f, 0.9f), new Color(0.3f, 0.8f, 1f) * 0.5f, m.Root.transform, false, 3.5f);
            lift.transform.position = m.Exit;
            var trig = new GameObject("exit"); trig.transform.SetParent(lift.transform, false); trig.transform.localPosition = Vector3.up * 1.2f;
            trig.AddComponent<BoxCollider>().size = new Vector3(3f, 2.4f, 3f);
            var hh = trig.AddComponent<Hit>(); hh.Type = Hit.T.Portal; hh.Id = 10 + idx;
            AddMineLight(m, m.Exit + Vector3.up * 3f, new Color(0.6f, 0.85f, 1f), 14f, 3f, true);
            var pillar = Art.Spawn("X/Column_Pipes", 12f, new Color(0.8f, 0.8f, 0.85f), new Color(0.3f, 0.8f, 1f) * 0.3f, m.Root.transform);
            pillar.transform.position = m.Exit + new Vector3(-2.2f, 0, 0);

            // contents
            int Placed(NodeKind k, int count, float minDistFromSpawn = 10f, float h = 0f)
            {
                int done = 0, tries = 0;
                while (done < count && tries < 4000)
                {
                    tries++;
                    var c = cells[r.Next(cells.Count)];
                    var p = CellP(c.x, c.y) + new Vector3((rf() - 0.5f) * 2f, 0, (rf() - 0.5f) * 2f);
                    if ((p - m.Spawn).magnitude < minDistFromSpawn) continue;
                    if (!NearWall(open, c.x, c.y) && rf() < 0.6f) continue;
                    p.y = MineGroundRaw(m, p);
                    if (!Free(p, 2.2f)) continue;
                    Reserve(p, 1.8f);
                    var n = AddNode(k, p, idx + 1, h);
                    if (k == NodeKind.Crystal || k == NodeKind.Xenite || k == NodeKind.Relic)
                        if (m.Lights.Count < 22 && rf() < 0.7f) AddMineLight(m, p + Vector3.up * 1.5f, k == NodeKind.Xenite ? new Color(1f, 0.3f, 0.9f) : k == NodeKind.Relic ? new Color(1f, 0.8f, 0.3f) : new Color(0.4f, 0.85f, 1f), 9f, 2.2f, false);
                    done++;
                }
                return done;
            }
            if (idx == 0) { Placed(NodeKind.Iron, 26); Placed(NodeKind.Copper, 18); Placed(NodeKind.Rock, 10); Placed(NodeKind.Crystal, 3, 60f); }
            if (idx == 1) { Placed(NodeKind.Crystal, 28); Placed(NodeKind.Copper, 8); Placed(NodeKind.Iron, 8); }
            if (idx == 2) { Placed(NodeKind.Xenite, 16, 25f); Placed(NodeKind.Crystal, 10); Placed(NodeKind.Iron, 6); Placed(NodeKind.Relic, 4, 50f); AddNode(NodeKind.Relic, m.Boss + new Vector3(4f, 0, 0), 3); }
            // log terminals deep inside
            var far = m.Floor[0]; float best = 0;
            foreach (var p in m.Floor) { float d = (p - m.Spawn).magnitude + (p - m.Boss).magnitude * 0.3f; if (d > best && Free(p, 2f)) { best = d; far = p; } }
            if (idx == 2) far = m.Boss + new Vector3(-6f, 0, 3f);
            Reserve(far, 2f);
            AddNode(NodeKind.Terminal, new Vector3(far.x, MineGroundRaw(m, far), far.z), idx + 1, 0, idx == 0 ? 1 : idx == 1 ? 2 : 4);

            // glowing mushrooms + small crystals for atmosphere
            for (int i = 0; i < 160; i++)
            {
                var c = cells[r.Next(cells.Count)];
                var p = CellP(c.x, c.y) + new Vector3((rf() - 0.5f) * 3.6f, 0, (rf() - 0.5f) * 3.6f); p.y = MineGroundRaw(m, p);
                GameObject g;
                if (idx == 0) g = Art.Spawn(rf() < 0.5f ? "N/Mushroom_Common" : "N/Mushroom_Laetiporus", 0.3f + rf() * 0.5f, new Color(0.9f, 0.8f, 0.6f), new Color(1f, 0.6f, 0.2f) * 0.8f, m.Root.transform);
                else if (idx == 1) g = Crystal.Make(m.Root.transform, i, 0.4f + rf() * 0.9f, new Color(0.5f, 0.8f, 1f), new Color(0.2f, 0.6f, 1f) * 1.1f, false);
                else g = Art.Spawn(rf() < 0.5f ? "S/TreeLava" : "N/Mushroom_Common", 0.4f + rf() * 0.8f, new Color(0.8f, 0.4f, 0.7f), new Color(1f, 0.15f, 0.6f) * 1f, m.Root.transform);
                g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, rf() * 360, 0);
                Art.NoShadows(g);
            }
            if (idx == 2) AddMineLight(m, m.Boss + Vector3.up * 6f, new Color(1f, 0.3f, 0.6f), 26f, 4f, true);
            // survey lamps left by Earth's drones along the cave, spaced out
            var lamps = new List<Vector3>();
            foreach (var p in m.Floor)
            {
                bool okSpot = (p - m.Spawn).magnitude > 10f;
                foreach (var lq in lamps) if ((lq - p).magnitude < 22f) { okSpot = false; break; }
                if (!okSpot || r.NextDouble() < 0.5) continue;
                lamps.Add(p);
                var lamp = Art.Spawn("PH/industrial_pipe_lamp", 1.1f, Color.white, new Color(1f, 0.85f, 0.55f) * 2.5f, m.Root.transform, false, 1f);
                lamp.transform.position = p; lamp.transform.rotation = Quaternion.Euler(0, (float)r.NextDouble() * 360f, 0);
                AddMineLight(m, p + Vector3.up * 2.2f, idx == 1 ? new Color(0.7f, 0.85f, 1f) : new Color(1f, 0.82f, 0.6f), 16f, 2.6f, true);
                if (lamps.Count >= 12) break;
            }
            SetMineLights(m, false);
            return m;
        }

        static void Carve(bool[,] o, int x, int z)
        {
            if (x > 1 && z > 1 && x < Mine.N - 2 && z < Mine.N - 2) o[x, z] = true;
        }

        static bool NearWall(bool[,] o, int x, int z)
        {
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (!o[x + dx, z + dz]) return true;
            return false;
        }

        float MineGroundRaw(Mine m, Vector3 p)
        {
            float fx = Mathf.Clamp((p.x - m.O.x) / Mine.Cell, 0, Mine.N - 0.001f), fz = Mathf.Clamp((p.z - m.O.z) / Mine.Cell, 0, Mine.N - 0.001f);
            int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz;
            float a = Mathf.Lerp(m.Hgt[ix, iz], m.Hgt[ix + 1, iz], tx), b = Mathf.Lerp(m.Hgt[ix, iz + 1], m.Hgt[ix + 1, iz + 1], tx);
            return m.O.y + Mathf.Lerp(a, b, tz);
        }

        void FloorMesh(Mine m)
        {
            int N = Mine.N;
            var g = new GameObject("floor"); g.transform.SetParent(m.Root.transform); g.transform.position = m.O;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); var col = new List<Color>();
            for (int z = 0; z <= N; z++) for (int x = 0; x <= N; x++)
            {
                v.Add(new Vector3(x * Mine.Cell, m.Hgt[x, z], z * Mine.Cell)); uv.Add(new Vector2(x, z) * 0.6f);
            }
            for (int z = 0; z < N; z++) for (int x = 0; x < N; x++) { int i = z * (N + 1) + x; tri.AddRange(new[] { i, i + N + 1, i + 1, i + 1, i + N + 1, i + N + 2 }); }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mat = new Material(Resources.Load<Material>("Mat/G_dark_rock"));
            mat.SetColor("_BaseColor", Color.Lerp(Color.white, m.Rock, 0.5f));
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            g.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        void AddMineLight(Mine m, Vector3 p, Color c, float range, float intensity, bool always)
        {
            var l = new GameObject("light").AddComponent<Light>();
            l.transform.SetParent(m.Root.transform); l.transform.position = p;
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity * Art.LM; l.shadows = LightShadows.None; Art.HD(l, true);
            m.Lights.Add(l);
        }

        public void SetMineLights(Mine m, bool on) { foreach (var l in m.Lights) if (l != null) l.enabled = on; }

        public Vector3 RandomMineFloor(int mine, System.Random r)
        {
            var f = Mines[mine].Floor; return f[r.Next(f.Count)];
        }
    }
}
