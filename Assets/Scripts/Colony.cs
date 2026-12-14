using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ColonyCrew
{
    public struct BState : INetworkSerializeByMemcpy, IEquatable<BState>
    {
        public int Id; public byte Type; public float X, Y, Z, Yaw; public short Hp; public byte Flags;
        public bool Broken => (Flags & 1) != 0;
        public Vector3 Pos => new Vector3(X, Y, Z);
        public bool Equals(BState o) => Id == o.Id && Type == o.Type && X == o.X && Y == o.Y && Z == o.Z && Yaw == o.Yaw && Hp == o.Hp && Flags == o.Flags;
    }

    public struct DynNode : INetworkSerializeByMemcpy, IEquatable<DynNode>
    {
        public int Id; public byte Kind; public float X, Y, Z;
        public bool Equals(DynNode o) => Id == o.Id && Kind == o.Kind && X == o.X && Y == o.Y && Z == o.Z;
    }

    /// <summary>The shared colony. The host owns all state; clients send requests and render what comes back.</summary>
    public partial class Colony : NetworkBehaviour
    {
        public static Colony I;
        public static float DayLen = 600f;
        public const int F_Rift = 1, F_Gold = 2, F_Harmony = 4, F_Extract = 8, F_BloodDone = 16, F_LevDead = 32, F_Beacon = 64;

        public NetworkList<int> Res;
        public NetworkList<BState> Builds;
        public NetworkList<int> Gone;
        public NetworkList<DynNode> Dyn;
        public readonly NetworkVariable<int> Data = new NetworkVariable<int>(5);
        public readonly NetworkVariable<int> Credits = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Quest = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Flags = new NetworkVariable<int>(0);
        public readonly NetworkVariable<ulong> Tech = new NetworkVariable<ulong>(1UL);
        public readonly NetworkVariable<uint> Dex = new NetworkVariable<uint>(0);
        public readonly NetworkVariable<uint> Logs = new NetworkVariable<uint>(0);
        public readonly NetworkVariable<uint> Sent = new NetworkVariable<uint>(0);
        public readonly NetworkVariable<uint> Friends = new NetworkVariable<uint>(0);
        public readonly NetworkVariable<double> Clock0 = new NetworkVariable<double>(0);
        public readonly NetworkVariable<byte> EvType = new NetworkVariable<byte>(0);
        public readonly NetworkVariable<double> EvEnd = new NetworkVariable<double>(0);
        public readonly NetworkVariable<int> PowerGen = new NetworkVariable<int>(4);
        public readonly NetworkVariable<int> PowerUse = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> QuestProg = new NetworkVariable<int>(0);

        readonly Dictionary<int, BuildView> views = new Dictionary<int, BuildView>();
        public IReadOnlyDictionary<int, BuildView> Views => views;

        void Awake()
        {
            Res = new NetworkList<int>();
            Builds = new NetworkList<BState>();
            Gone = new NetworkList<int>();
            Dyn = new NetworkList<DynNode>();
        }

        public override void OnNetworkSpawn()
        {
            I = this;
            if (IsServer) ServerInit();
            Gone.OnListChanged += OnGone;
            Dyn.OnListChanged += OnDyn;
            Builds.OnListChanged += _ => Reconcile();
            Flags.OnValueChanged += (a, b) => { if (World.I != null) World.I.SetRiftOpen((b & F_Rift) != 0); };
            // late join: apply what already happened
            foreach (var d in Dyn) SpawnDyn(d);
            foreach (var id in Gone) World.I.SetNodeAlive(id, false);
            World.I.SetRiftOpen((Flags.Value & F_Rift) != 0);
            Reconcile();
        }

        public override void OnNetworkDespawn()
        {
            if (I == this) I = null;
            foreach (var v in views.Values) if (v != null) Destroy(v.gameObject);
            views.Clear();
            ClearCreatureViews();
        }

        // ------------------------------------------------------------------ clock
        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        public double Elapsed => Now - Clock0.Value;
        public float T01 => (float)((Elapsed / DayLen) % 1.0 + 1.0) % 1f;
        public int Day => (int)Math.Floor(Elapsed / DayLen) + 1;
        public bool IsNight => T01 > 0.62f;
        public string ClockText { get { float h = (6f + T01 * 24f) % 24f; return ((int)h).ToString("00") + ":" + ((int)((h % 1f) * 60f)).ToString("00"); } }
        public Ev Event => (Ev)EvType.Value;
        public float EventLeft => (float)(EvEnd.Value - Now);

        // ------------------------------------------------------------------ helpers (all clients)
        public bool Has(int tech) => tech < 0 || (Tech.Value & (1UL << tech)) != 0;
        public int Cap => 150 + 150 * Count(Def.B_Silo);
        public int Count(int type, bool workingOnly = true)
        {
            int n = 0; foreach (var b in Builds) if (b.Type == type && (!workingOnly || !b.Broken)) n++; return n;
        }
        public bool CanAfford(int[] cost) { for (int i = 0; i < cost.Length; i++) if (cost[i] > 0 && Res[i] < cost[i]) return false; return true; }
        public float Efficiency => PowerUse.Value <= 0 ? 1f : Mathf.Clamp01(PowerGen.Value / (float)PowerUse.Value);
        public int DexCount { get { int n = 0; uint d = Dex.Value; while (d != 0) { n += (int)(d & 1); d >>= 1; } return n; } }

        public float O2At(Vector3 p, out bool inBubble)
        {
            inBubble = false;
            float best = 0f;
            foreach (var b in Builds)
            {
                float r = 0f;
                if (b.Type == Def.B_Lander) r = 14f;
                else if (b.Type == Def.B_O2 && !b.Broken) r = 28f * Efficiency;
                else if (b.Type == Def.B_Hab && !b.Broken) r = 7f;
                else if (b.Type == Def.B_Green && !b.Broken) r = 9f * Efficiency;
                if (r <= 0) continue;
                float d = new Vector2(p.x - b.X, p.z - b.Z).magnitude;
                if (d < r && World.ZoneOf(p) == 0) { inBubble = true; best = Mathf.Max(best, r); }
            }
            return best;
        }

        public bool FindBuild(int id, out BState s)
        {
            foreach (var b in Builds) if (b.Id == id) { s = b; return true; }
            s = default; return false;
        }

        public Vector3 LanderPos { get { foreach (var b in Builds) if (b.Type == Def.B_Lander) return b.Pos; return World.LanderXZ; } }

        // ------------------------------------------------------------------ node sync
        void OnGone(NetworkListEvent<int> e)
        {
            if (e.Type == NetworkListEvent<int>.EventType.Add)
            {
                var n = World.I.Nodes[e.Value];
                if (n.Go != null && n.Go.activeSelf && !IsServer) Fx.Burst(n.Pos + Vector3.up, Def.RColor[(int)n.D.Res], 16, 4f, 0.25f);
                World.I.SetNodeAlive(e.Value, false);
            }
            else if (e.Type == NetworkListEvent<int>.EventType.Remove || e.Type == NetworkListEvent<int>.EventType.RemoveAt)
                World.I.SetNodeAlive(e.Value, true);
            else if (e.Type == NetworkListEvent<int>.EventType.Clear || e.Type == NetworkListEvent<int>.EventType.Full)
            {
                var set = new HashSet<int>(); foreach (var id in Gone) set.Add(id);
                foreach (var n in World.I.Nodes) World.I.SetNodeAlive(n.Id, !set.Contains(n.Id));
            }
        }

        void OnDyn(NetworkListEvent<DynNode> e)
        {
            if (e.Type == NetworkListEvent<DynNode>.EventType.Add) SpawnDyn(e.Value);
        }

        void SpawnDyn(DynNode d)
        {
            while (World.I.Nodes.Count < d.Id) World.I.AddNode(NodeKind.Rubble, new Vector3(-999, -999, -999), 0, 0.1f, -1, true).Go.SetActive(false);
            if (World.I.Nodes.Count > d.Id) return; // already have it (host)
            var p = new Vector3(d.X, d.Y, d.Z);
            World.I.AddNode((NodeKind)d.Kind, p, World.ZoneOf(p), 0f, -1, true);
        }

        // ------------------------------------------------------------------ building views
        void Reconcile()
        {
            var seen = new HashSet<int>();
            foreach (var b in Builds)
            {
                seen.Add(b.Id);
                if (!views.TryGetValue(b.Id, out var v) || v == null)
                {
                    v = BuildView.Create(b);
                    views[b.Id] = v;
                }
                v.Sync(b);
            }
            var dead = new List<int>();
            foreach (var kv in views) if (!seen.Contains(kv.Key)) { if (kv.Value != null) Destroy(kv.Value.gameObject); dead.Add(kv.Key); }
            foreach (var d in dead) views.Remove(d);
        }

        // ------------------------------------------------------------------ requests from players
        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void HitNodeRpc(int id, int power, int tier, RpcParams p = default) => ServerHitNode(id, power, tier, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void PlaceRpc(byte type, Vector3 pos, float yaw, RpcParams p = default) => ServerPlace(type, pos, yaw, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void ResearchRpc(int id, RpcParams p = default) => ServerResearch(id, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void ScanRpc(int creatureType, RpcParams p = default) => ServerScan(creatureType, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void ReadLogRpc(int log, RpcParams p = default) => ServerReadLog(log, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void HitCreatureRpc(ushort id, int dmg, RpcParams p = default) => ServerHitCreature(id, dmg, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void FeedRpc(ushort id, RpcParams p = default) => ServerFeed(id, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void RepairRpc(int id, RpcParams p = default) => ServerRepair(id, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void RecycleRpc(int id, RpcParams p = default) => ServerRecycle(id, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void TransmitRpc(RpcParams p = default) => ServerTransmit(p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void BuyRpc(int item, RpcParams p = default) => ServerBuy(item, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void EndingRpc(int choice, RpcParams p = default) => ServerEnding(choice, p.Receive.SenderClientId);

        [Rpc(SendTo.Server, RequireOwnership = false)]
        public void SleepCheckRpc(RpcParams p = default) => ServerSleepCheck();

        // ------------------------------------------------------------------ broadcasts
        [Rpc(SendTo.ClientsAndHost)]
        public void ToastRpc(string text, Color c, byte sound = 0)
        {
            Ui.Toast(text, c);
            if (sound == 1) Sfx.Ui("pickup"); else if (sound == 2) Sfx.Ui("alarm", 0.8f); else if (sound == 3) Sfx.Ui("quest"); else if (sound == 4) Sfx.Ui("build"); else if (sound == 5) Sfx.Ui("scandone");
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void RadioRpc(string from, string title, string text)
        {
            Ui.Radio(from, title, text);
            Sfx.Ui("radio");
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void NodeFxRpc(int id, bool broke, Vector3 at)
        {
            if (id < 0 || id >= World.I.Nodes.Count) return;
            var n = World.I.Nodes[id];
            var c = Def.RColor[(int)n.D.Res];
            if (broke)
            {
                Phys.Break(n, at);
                Fx.Burst(n.Pos + Vector3.up * 1.2f, c, 22, 5f, 0.3f, 1f, 1.2f);
                Fx.Burst(n.Pos + Vector3.up * 1.2f, c, 12, 3f, 0.25f, 0.2f, 1f, true);
                Sfx.At("crack", n.Pos, 1f);
            }
            else Fx.Burst(at, c, 5, 3f, 0.15f, 1f, 0.6f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void MeteorRpc(Vector3 at, byte kind)
        {
            MeteorFx.Launch(at, kind);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void TurretRpc(int buildId, Vector3 target)
        {
            if (!views.TryGetValue(buildId, out var v) || v == null) return;
            var from = v.transform.position + Vector3.up * 2.2f;
            Fx.Beam(from, target, new Color(1f, 0.5f, 0.2f) * 3f, 0.12f, 0.12f);
            Fx.Burst(target, new Color(1f, 0.6f, 0.2f), 6, 3f, 0.15f, 0.5f, 0.4f, true);
            Sfx.At("laser", from, 0.6f, 0.8f);
            v.Recoil();
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void EndingShowRpc(int choice, string who)
        {
            Ui.Ending(choice, who);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void ShakeRpc(float amount, float time)
        {
            PlayerNet.Shake(amount, time);
        }
    }

    /// <summary>Client-side look of one building: model, glow, damage smoke, power hum.</summary>
    public class BuildView : MonoBehaviour
    {
        public int Id; public int Type; public bool Broken; public float HpFrac = 1f;
        GameObject model; ParticleSystem smoke; Light lamp; float recoil; Transform head;

        public static BuildView Create(BState b)
        {
            var d = Def.Builds[b.Type];
            var g = new GameObject("B_" + d.Name);
            var v = g.AddComponent<BuildView>(); v.Id = b.Id; v.Type = b.Type;
            g.transform.position = b.Pos; g.transform.rotation = Quaternion.Euler(0, b.Yaw, 0);
            v.model = Look(b.Type, g.transform);
            var col = g.AddComponent<CapsuleCollider>(); col.radius = Mathf.Max(0.6f, d.Radius * 0.75f); col.height = Mathf.Max(d.Height, col.radius * 2f); col.center = Vector3.up * col.height * 0.5f;
            if (b.Type == Def.B_Lander) { col.radius = 3.4f; col.height = 6f; col.center = Vector3.up * 3f; }
            if (b.Type == Def.B_Light) col.isTrigger = true;
            var h = g.AddComponent<Hit>(); h.Type = Hit.T.Building; h.Id = b.Id;
            if (b.Type == Def.B_Light || b.Type == Def.B_Lander || b.Type == Def.B_Beacon || b.Type == Def.B_Green)
            {
                v.lamp = new GameObject("lamp").AddComponent<Light>(); v.lamp.transform.SetParent(g.transform, false);
                v.lamp.type = LightType.Point; v.lamp.shadows = LightShadows.None;
                v.lamp.transform.localPosition = Vector3.up * (b.Type == Def.B_Light ? 2.5f : b.Type == Def.B_Beacon ? 13f : 4f);
                v.lamp.range = b.Type == Def.B_Light ? 24f : b.Type == Def.B_Beacon ? 40f : 12f;
                v.lamp.intensity = (b.Type == Def.B_Light ? 4f : 2f) * Art.LM; Art.HD(v.lamp, b.Type == Def.B_Light);
                v.lamp.color = b.Type == Def.B_Light ? new Color(1f, 0.95f, 0.8f) : b.Type == Def.B_Beacon ? new Color(0.6f, 0.8f, 1f) : b.Type == Def.B_Green ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.85f, 0.6f);
            }
            if (b.Type == Def.B_O2 || b.Type == Def.B_Lander) O2Dome(g.transform, b.Type == Def.B_O2 ? 28f : 14f);
            Dress(b.Type, g.transform, d);
            Fx.Burst(b.Pos + Vector3.up, new Color(0.7f, 0.9f, 1f), 30, 5f, 0.3f, 0.4f, 1.2f, true);
            Sfx.At("build", b.Pos, 1f);
            return v;
        }

        /// <summary>Concrete pad and scanned equipment around each building so the base feels used and real.</summary>
        static void Dress(int type, Transform t, BDef d)
        {
            if (type != Def.B_Light && type != Def.B_Battery)
            {
                var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder); UnityEngine.Object.Destroy(pad.GetComponent<Collider>());
                pad.name = "pad"; pad.transform.SetParent(t, false);
                float r = d.Radius * 2.3f + 1f; pad.transform.localScale = new Vector3(r, 0.06f, r); pad.transform.localPosition = Vector3.up * 0.02f;
                var pm = new Material(Resources.Load<Material>("Mat/G_concrete_floor_02")); pm.SetTextureScale("_BaseColorMap", Vector2.one * Mathf.Max(1f, r / 3f));
                pad.GetComponent<Renderer>().sharedMaterial = pm;
            }
            string[] props = type switch
            {
                Def.B_Lander => new[] { "PH/Barrel_01", "PH/propane_tank", "PH/cardboard_box_01", "PH/plastic_crate_03", "PH/Lantern_01" },
                Def.B_Bench => new[] { "PH/metal_tool_chest", "PH/metal_toolbox", "PH/portable_welding_cart" },
                Def.B_Lab => new[] { "PH/industrial_storage_cart", "PH/ammo_box" },
                Def.B_O2 => new[] { "PH/propane_tank", "PH/propane_tank" },
                Def.B_Smelter => new[] { "PH/old_military_compressor", "PH/barrel_03" },
                Def.B_BioGen => new[] { "PH/portable_generator" },
                Def.B_Uplink => new[] { "PH/exterior_aircon_unit", "PH/power_box_01" },
                Def.B_Garage => new[] { "PH/hand_truck", "PH/industrial_storage_cart", "PH/Barrel_01" },
                Def.B_Silo => new[] { "PH/plastic_crate_03", "PH/cardboard_box_01", "PH/cardboard_box_01" },
                Def.B_Hab => new[] { "PH/Lantern_01", "PH/plastic_crate_03" },
                Def.B_Turret => new[] { "PH/ammo_box" },
                Def.B_Solar => new[] { "PH/power_box_01" },
                _ => new string[0]
            };
            var r0 = new System.Random(type * 31 + (int)(t.position.x * 7) + (int)(t.position.z * 13));
            for (int i = 0; i < props.Length; i++)
            {
                float a = (float)(r0.NextDouble() * Mathf.PI * 2); float rad = d.Radius + 0.9f + (float)r0.NextDouble() * 0.8f;
                var p = t.position + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rad; p.y = World.I.Ground(p.x, p.z);
                bool big = props[i].Contains("compressor") || props[i].Contains("aircon") || props[i].Contains("cart") || props[i].Contains("generator");
                var g = Art.Spawn(props[i], big ? 1.1f : props[i].Contains("propane") ? 1.3f : 0.7f, Color.white, default, null, false, big ? 2f : 1.2f);
                g.transform.SetPositionAndRotation(p + Vector3.up * 0.05f, Quaternion.Euler(0, (float)r0.NextDouble() * 360f, 0));
                g.transform.SetParent(t, true);
                if (!big) Phys.Prop(g, props[i].Contains("Lantern") || props[i].Contains("toolbox") ? 6f : 35f);
            }
        }

        static void O2Dome(Transform t, float r)
        {
            var ring = new GameObject("o2ring"); ring.transform.SetParent(t, false);
            var lr = ring.AddComponent<LineRenderer>(); lr.loop = true; lr.positionCount = 64; lr.useWorldSpace = true;
            lr.widthMultiplier = 0.12f; lr.sharedMaterial = Art.Particle; lr.startColor = lr.endColor = new Color(0.3f, 0.9f, 1f, 0.5f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.AddComponent<O2Ring>().R = r;
        }

        static GameObject Look(int type, Transform t)
        {
            var d = Def.Builds[type];
            GameObject g;
            switch (type)
            {
                case Def.B_Lander:
                {
                    g = new GameObject("lander"); g.transform.SetParent(t, false);
                    var ship = Art.Spawn(d.Model, d.Height, Color.white, default, g.transform, false, 9f);
                    var legs = Art.Spawn("S/HouseSingleSupport", 0.8f, new Color(0.8f, 0.8f, 0.85f), default, g.transform, false, 6f);
                    legs.transform.localPosition = Vector3.zero; ship.transform.localPosition = Vector3.up * 0.6f;
                    var c1 = Art.Spawn("K/Prop_Crate_Large", 1.3f, Color.white, default, g.transform); c1.transform.localPosition = new Vector3(4.2f, 0, 1.5f);
                    var c2 = Art.Spawn("K/Prop_Crate", 0.9f, Color.white, default, g.transform); c2.transform.localPosition = new Vector3(4.6f, 0, -0.2f); c2.transform.localRotation = Quaternion.Euler(0, 25, 0);
                    var flag = Art.Spawn("S/RoofRadar", 2.6f, Color.white, default, g.transform); flag.transform.localPosition = new Vector3(-4f, 0, 2f);
                    break;
                }
                case Def.B_Bench:
                {
                    g = new GameObject("bench"); g.transform.SetParent(t, false);
                    Art.Spawn("K/Prop_Desk_L", 1.1f, Color.white, default, g.transform, false, 3f);
                    var tool = Art.Spawn("K/Gun_Rifle", 0.25f, Color.white, default, g.transform); tool.transform.localPosition = new Vector3(0.2f, 1.1f, 0); tool.transform.localRotation = Quaternion.Euler(0, 60, 90);
                    var box = Art.Spawn("K/Prop_Crate", 0.7f, Color.white, default, g.transform); box.transform.localPosition = new Vector3(-1.6f, 0, 0.8f);
                    break;
                }
                case Def.B_Lab:
                {
                    g = new GameObject("lab"); g.transform.SetParent(t, false);
                    Art.Spawn(d.Model, d.Height, new Color(0.8f, 0.95f, 1f), default, g.transform, false, 4.2f);
                    var pc = Art.Spawn("X/Prop_Computer", 1.5f, Color.white, new Color(0.2f, 0.8f, 1f) * 0.6f, g.transform); pc.transform.localPosition = new Vector3(2.4f, 0, 0.6f);
                    var desk = Art.Spawn("K/Prop_Desk_Medium", 1f, Color.white, default, g.transform, false, 2f); desk.transform.localPosition = new Vector3(-2.6f, 0, 0.4f);
                    var jar = Art.Spawn("S/PickupJar", 0.7f, new Color(0.6f, 1f, 0.8f), new Color(0.2f, 1f, 0.6f) * 0.8f, g.transform); jar.transform.localPosition = new Vector3(-2.6f, 1.05f, 0.4f);
                    break;
                }
                case Def.B_O2:
                {
                    g = new GameObject("o2"); g.transform.SetParent(t, false);
                    var tank = Art.Spawn("X/Prop_Barrel_Large", 2f, new Color(0.7f, 0.9f, 1f), new Color(0.2f, 0.7f, 1f) * 0.4f, g.transform);
                    var ant = Art.Spawn(d.Model, 3.5f, Color.white, default, g.transform); ant.transform.localPosition = Vector3.up * 1.4f;
                    var fan = Art.Spawn("X/Prop_Fan_Small", 0.8f, Color.white, default, g.transform); fan.transform.localPosition = new Vector3(1.2f, 0.2f, 0); fan.AddComponent<Spin>().Speed = 220f;
                    break;
                }
                case Def.B_Turret:
                {
                    g = new GameObject("turret"); g.transform.SetParent(t, false);
                    var mech = Art.Spawn(d.Model, d.Height, new Color(1f, 0.85f, 0.75f), default, g.transform);
                    var a = new Anim(mech); a.Loop("Idle");
                    break;
                }
                case Def.B_Beacon:
                {
                    g = new GameObject("beacon"); g.transform.SetParent(t, false);
                    Art.Spawn("S/HouseSingleSupport", 0.9f, new Color(0.85f, 0.9f, 1f), default, g.transform, false, 6.5f);
                    var tower = Art.Spawn("S/RoofRadar", 11f, new Color(0.9f, 0.95f, 1f), new Color(0.3f, 0.6f, 1f) * 0.6f, g.transform, false, 4f);
                    tower.transform.localPosition = Vector3.up * 0.8f;
                    for (int i = 0; i < 5; i++)
                    {
                        var x = Crystal.Make(g.transform, i, 1.6f + i * 0.25f, new Color(1f, 0.45f, 0.9f), new Color(1f, 0.3f, 0.9f) * 1.4f);
                        float a = i / 5f * Mathf.PI * 2; x.transform.localPosition = new Vector3(Mathf.Cos(a), 0.6f, Mathf.Sin(a)) * 2.4f;
                    }
                    break;
                }
                case Def.B_BotDock:
                {
                    g = new GameObject("dock"); g.transform.SetParent(t, false);
                    Art.Spawn("X/Platform_Round1", 0.4f, Color.white, new Color(0.3f, 0.8f, 1f) * 0.4f, g.transform, false, 4.2f);
                    var arm = Art.Spawn("X/Prop_AccessPoint", 2f, Color.white, default, g.transform); arm.transform.localPosition = new Vector3(1.6f, 0, 0);
                    break;
                }
                case Def.B_Garage:
                {
                    g = new GameObject("garage"); g.transform.SetParent(t, false);
                    Art.Spawn("S/HouseSingleSupport", 0.7f, new Color(0.8f, 0.82f, 0.85f), default, g.transform, false, 6.5f);
                    var post = Art.Spawn("X/Prop_Light_Floor", 1.2f, Color.white, new Color(1f, 0.8f, 0.4f), g.transform, false, 1f); post.transform.localPosition = new Vector3(3f, 0, 3f);
                    var tools = Art.Spawn("K/Prop_Crate_Tarp_Large", 1.2f, Color.white, default, g.transform, false, 2f); tools.transform.localPosition = new Vector3(-3.2f, 0, 2f);
                    break;
                }
                case Def.B_Battery:
                {
                    g = new GameObject("battery"); g.transform.SetParent(t, false);
                    for (int i = 0; i < 3; i++) { var l = Art.Spawn(d.Model, d.Height, new Color(0.9f, 0.95f, 1f), new Color(0.2f, 1f, 0.4f) * 0.25f, g.transform); l.transform.localPosition = new Vector3((i - 1) * 0.75f, 0, 0); }
                    break;
                }
                case Def.B_BioGen:
                {
                    g = new GameObject("biogen"); g.transform.SetParent(t, false);
                    Art.Spawn(d.Model, d.Height, new Color(0.7f, 1f, 0.75f), new Color(0.2f, 1f, 0.3f) * 0.35f, g.transform, false, 2.4f);
                    var v = Art.Spawn("K/Prop_Barrel2_Closed", 1f, new Color(0.7f, 1f, 0.75f), default, g.transform, false, 0.9f); v.transform.localPosition = new Vector3(1.4f, 0, 0.3f);
                    break;
                }
                case Def.B_Light:
                {
                    g = new GameObject("light"); g.transform.SetParent(t, false);
                    var pole = Art.Spawn("X/Column_Pipes", 3.2f, new Color(0.85f, 0.88f, 0.92f), default, g.transform, false, 0.8f);
                    var head = Art.Spawn("X/Prop_Light_Floor", 0.8f, Color.white, new Color(1f, 0.92f, 0.7f) * 3f, g.transform, false, 1.2f); head.transform.localPosition = Vector3.up * 3.1f;
                    break;
                }
                default:
                    g = Art.Spawn(d.Model, d.Height, type == Def.B_Hab ? new Color(1f, 0.92f, 0.8f) : Color.white, type == Def.B_Green ? new Color(0.2f, 0.8f, 0.4f) * 0.2f : default, t, false, d.Radius * 2.2f);
                    break;
            }
            return g;
        }

        public void Sync(BState b)
        {
            bool was = Broken;
            Broken = b.Broken;
            HpFrac = Mathf.Clamp01(b.Hp / (float)Def.Builds[b.Type].Hp);
            if (Broken && smoke == null)
            {
                var g = new GameObject("smoke"); g.transform.SetParent(transform, false); g.transform.localPosition = Vector3.up * Def.Builds[Type].Height * 0.8f;
                smoke = g.AddComponent<ParticleSystem>();
                var m = smoke.main; m.startLifetime = 2f; m.startSpeed = 1.5f; m.startSize = 1.2f; m.startColor = new Color(0.15f, 0.15f, 0.18f, 0.6f); m.simulationSpace = ParticleSystemSimulationSpace.World;
                var e = smoke.emission; e.rateOverTime = 10f;
                var s = smoke.shape; s.radius = 0.5f;
                g.GetComponent<ParticleSystemRenderer>().sharedMaterial = Art.ParticleAlpha;
            }
            if (smoke != null) smoke.gameObject.SetActive(Broken);
            if (!was && Broken) { Fx.Burst(transform.position + Vector3.up * 2, new Color(1f, 0.5f, 0.2f), 20, 5f, 0.2f, 1f, 0.8f, true); Sfx.At("boom", transform.position, 0.6f, 1.4f); }
        }

        public void Recoil() { recoil = 1f; }

        void Update()
        {
            var c = Colony.I;
            if (c == null) return;
            if (lamp != null)
            {
                float want = Broken ? 0f : (Type == Def.B_Light ? 4.5f : 2f) * (Type == Def.B_Light ? c.Efficiency : 1f) * (Sky.I != null ? Mathf.Lerp(0.2f, 1f, Sky.I.Night) : 1f);
                if (Type == Def.B_Beacon) want = (c.Flags.Value & (Colony.F_Harmony | Colony.F_Extract)) != 0 ? 6f + Mathf.Sin(Time.time * 3f) * 3f : 2f;
                lamp.intensity = Mathf.Lerp(lamp.intensity, want * Art.LM, Time.deltaTime * 3f);
            }
            if (recoil > 0f) { recoil = Mathf.Max(0, recoil - Time.deltaTime * 6f); if (model != null) model.transform.localPosition = -Vector3.forward * recoil * 0.15f; }
        }
    }

    public class O2Ring : MonoBehaviour
    {
        public float R; LineRenderer lr; float shown;
        void Start() { lr = GetComponent<LineRenderer>(); }
        void Update()
        {
            var c = Colony.I; if (c == null || lr == null) return;
            var bv = GetComponentInParent<BuildView>();
            float target = bv != null && bv.Type == Def.B_O2 ? (bv.Broken ? 0f : R * c.Efficiency) : R;
            shown = Mathf.Lerp(shown, target, Time.deltaTime * 2f);
            var p0 = transform.position;
            for (int i = 0; i < 64; i++)
            {
                float a = i / 64f * Mathf.PI * 2f;
                var p = p0 + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * shown;
                p.y = World.I.Ground(p.x, p.z) + 0.25f;
                lr.SetPosition(i, p);
            }
            float pulse = 0.35f + 0.15f * Mathf.Sin(Time.time * 2f);
            lr.startColor = lr.endColor = new Color(0.3f, 0.9f, 1f, shown > 1f ? pulse : 0f);
        }
    }

    /// <summary>Falling meteor / supply pod streak with impact flash, heard by everyone.</summary>
    public class MeteorFx : MonoBehaviour
    {
        Vector3 from, to; float t; byte kind; LineRenderer trail; GameObject rock;
        public static void Launch(Vector3 at, byte kind)
        {
            var g = new GameObject("meteor"); var m = g.AddComponent<MeteorFx>();
            m.kind = kind; m.to = at;
            m.from = at + new Vector3(UnityEngine.Random.Range(-80f, 80f), 220f, UnityEngine.Random.Range(-80f, 80f));
            m.rock = kind == 1 ? Art.Spawn("S/PickupCrate", 2f, Color.white, new Color(0.3f, 0.7f, 1f) * 0.6f, g.transform) : Art.Spawn("S/Rock", 1.6f, new Color(0.4f, 0.3f, 0.3f), new Color(1f, 0.4f, 0.05f) * 2f, g.transform);
            m.trail = g.AddComponent<LineRenderer>(); m.trail.positionCount = 2; m.trail.sharedMaterial = Art.Particle;
            m.trail.startWidth = 1.6f; m.trail.endWidth = 0.1f; m.trail.startColor = kind == 1 ? new Color(0.4f, 0.8f, 1f) : new Color(1f, 0.6f, 0.2f); m.trail.endColor = new Color(1f, 0.3f, 0.1f, 0f);
            Sfx.At("whoosh", at, 1f);
        }
        void Update()
        {
            t += Time.deltaTime / 2f;
            var p = Vector3.Lerp(from, to, t * t);
            transform.position = p;
            if (rock != null) rock.transform.Rotate(200 * Time.deltaTime, 90 * Time.deltaTime, 0);
            trail.SetPosition(0, p); trail.SetPosition(1, p + (from - to).normalized * 30f);
            if (t >= 1f)
            {
                Fx.Burst(to + Vector3.up, kind == 1 ? new Color(0.5f, 0.8f, 1f) : new Color(1f, 0.55f, 0.15f), 50, 10f, 0.5f, 1f, 1.4f, true);
                Fx.Smoke(to + Vector3.up, new Color(0.25f, 0.22f, 0.25f, 0.6f), 14, 3f, 2f);
                Fx.Flash(to + Vector3.up * 3f, kind == 1 ? new Color(0.5f, 0.8f, 1f) : new Color(1f, 0.5f, 0.2f), 40f, 12f, 1f);
                Phys.Explode(to, kind == 1 ? 8f : 20f, kind == 1 ? 3f : 10f);
                if (kind == 0) Phys.Shatter(to + Vector3.up, 1.6f, NodeKind.Meteorite);
                Sfx.At("boom", to, 1.2f);
                if (PlayerNet.Local != null && (PlayerNet.Local.transform.position - to).magnitude < 60f) PlayerNet.Shake(0.4f, 0.5f);
                Destroy(gameObject);
            }
        }
    }
}
