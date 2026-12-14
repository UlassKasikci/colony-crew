using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ColonyCrew
{
    public class Cr
    {
        public ushort Id; public byte Type; public Vector3 Pos, Home, Target; public float Yaw; public byte St; public int Hp, MaxHp;
        public float T, AtkCd, Aggro, DeadT, Flee, Life = -1f; public int Zone; public PlayerNet Prey; public int PreyB = -1; public bool Night; public int Node = -1; public int Dock = -1;
        public int[] Loot; public float Scale = 1f;
        public CDef D => Def.Creatures[Type];
    }

    public partial class Colony
    {
        public const byte S_Idle = 0, S_Walk = 1, S_Run = 2, S_Attack = 3, S_Hit = 4, S_Dead = 5, S_Work = 6;
        readonly List<Cr> crs = new List<Cr>();
        readonly Dictionary<int, float> popRespawn = new Dictionary<int, float>();
        ushort nextCr = 1;
        float snapT, popT;
        public IReadOnlyList<Cr> ServerCreatures => crs;

        // ================================================================== server
        void SpawnInitialCreatures()
        {
            for (int t = 0; t < Def.Creatures.Length; t++)
            {
                var d = Def.Creatures[t];
                if (d.Pop <= 0) continue;
                if (t == Def.C_Leviathan && (Flags.Value & F_LevDead) != 0) continue;
                for (int i = 0; i < d.Pop; i++) SpawnAt(t, HabitatPoint(d.H));
            }
        }

        void SpawnRiftBosses()
        {
            bool lev = false; foreach (var c in crs) if (c.Type == Def.C_Leviathan && c.St != S_Dead) lev = true;
            if (!lev && (Flags.Value & F_LevDead) == 0) SpawnAt(Def.C_Leviathan, HabitatPoint(Habitat.Rift));
        }

        Vector3 HabitatPoint(Habitat h)
        {
            var w = World.I;
            for (int tries = 0; tries < 200; tries++)
            {
                switch (h)
                {
                    case Habitat.IronMine: return w.RandomMineFloor(0, srng);
                    case Habitat.Grotto: return w.RandomMineFloor(1, srng);
                    case Habitat.Rift:
                    {
                        var m = w.Mines[2]; var p = m.Boss + new Vector3((float)srng.NextDouble() * 16 - 8, 0, (float)srng.NextDouble() * 16 - 8);
                        if (m.IsOpen(p.x, p.z)) { p.y = w.Ground(p.x, p.z); return p; }
                        continue;
                    }
                }
                float x = 40 + (float)srng.NextDouble() * (World.Size - 80), z = 40 + (float)srng.NextDouble() * (World.Size - 80);
                float y = w.Ground(x, z);
                if (y < World.WaterY + 0.5f) continue;
                float f = w.Forest(x, z), rk = w.Rocky(x, z);
                float dl = new Vector2(x - World.LanderXZ.x, z - World.LanderXZ.z).magnitude;
                bool ok = h switch
                {
                    Habitat.Forest => f > 0.55f,
                    Habitat.Meadow => f < 0.25f && rk < 0.3f && dl > 50f,
                    Habitat.Lake => y < World.WaterY + 3f,
                    Habitat.Rocks => rk > 0.45f,
                    Habitat.Sky => rk > 0.4f || z > 480f,
                    Habitat.Night => dl > 85f && dl < 140f,
                    _ => true
                };
                if (ok) return new Vector3(x, y, z);
            }
            return World.LanderXZ + new Vector3(60, 0, 60);
        }

        Cr SpawnAt(int type, Vector3 p)
        {
            var d = Def.Creatures[type];
            var c = new Cr { Id = nextCr++, Type = (byte)type, Pos = p, Home = p, Target = p, Hp = d.Hp, MaxHp = d.Hp, Yaw = (float)srng.NextDouble() * 360f };
            if (nextCr == 0) nextCr = 1;
            c.Zone = World.ZoneOf(p);
            if (d.Fly) c.Pos.y = World.I.Ground(p) + d.FlyHeight;
            crs.Add(c);
            return c;
        }

        void NightWave(bool blood)
        {
            int players = Mathf.Max(1, PlayerNet.All.Count);
            int n = Mathf.Min(28, 3 + Day + players * 2);
            if (blood) n = Mathf.Min(40, n * 2 + 6);
            for (int i = 0; i < n; i++)
            {
                int t = srng.NextDouble() < 0.6 ? Def.C_Stalker : Def.C_Skitter;
                var c = SpawnAt(t, HabitatPoint(Habitat.Night));
                c.Night = true;
                c.T = (float)srng.NextDouble() * 20f; // staggered arrival
            }
            if (blood) { var big = SpawnAt(Def.C_Rockjaw, HabitatPoint(Habitat.Night)); big.Night = true; big.Hp = big.MaxHp = 260; }
        }

        void DawnRetreat()
        {
            foreach (var c in crs) if (c.Night && c.St != S_Dead) { c.St = S_Dead; c.DeadT = 2f; c.Hp = 0; }
        }

        void Heist()
        {
            if (!IsNight || (Friends.Value & 1) != 0) return;
            for (int i = 0; i < 3; i++)
            {
                var c = SpawnAt(Def.C_Glimmer, HabitatPoint(Habitat.Night));
                c.Night = true; c.Loot = new int[Def.ResCount]; c.Life = 120f;
            }
            ToastRpc("Something is sneaking toward the colony storage...", new Color(0.5f, 1f, 0.95f), 2);
        }

        readonly Dictionary<int, ushort> bots = new Dictionary<int, ushort>();
        void EnsureBot(BState b)
        {
            if (bots.TryGetValue(b.Id, out var id) && crs.Exists(c => c.Id == id)) return;
            var c = SpawnAt(Def.C_Bot, b.Pos + new Vector3(2, 0, 0));
            c.Dock = b.Id; bots[b.Id] = c.Id;
        }
        void RemoveBot(int dock)
        {
            if (bots.TryGetValue(dock, out var id)) { crs.RemoveAll(c => c.Id == id); bots.Remove(dock); }
        }

        void AngerNear(Vector3 p, int type, float r)
        {
            foreach (var c in crs) if (c.Type == type && c.St != S_Dead && (c.Pos - p).magnitude < r) c.Aggro = 12f;
        }

        PlayerNet NearestPlayer(Vector3 p, float range, int zone)
        {
            PlayerNet best = null; float bd = range * range;
            foreach (var pn in PlayerNet.All)
            {
                if (pn.Down.Value || pn.Sleeping.Value || pn.Driving) continue;
                var q = pn.transform.position;
                if (World.ZoneOf(q) != zone) continue;
                float d = (q - p).sqrMagnitude; if (d < bd) { bd = d; best = pn; }
            }
            return best;
        }

        bool NearLight(Vector3 p, float r)
        {
            if (Efficiency < 0.3f) return false;
            foreach (var b in Builds) if (b.Type == Def.B_Light && !b.Broken && (b.Pos - p).sqrMagnitude < r * r) return true;
            return false;
        }

        void CreatureTick(float dt)
        {
            var w = World.I;
            for (int i = crs.Count - 1; i >= 0; i--)
            {
                var c = crs[i]; var d = c.D;
                if (c.St == S_Dead)
                {
                    c.DeadT -= dt;
                    if (c.DeadT <= 0f)
                    {
                        crs.RemoveAt(i);
                        if (d.Pop > 0 && !c.Night && c.Type != Def.C_Leviathan) popRespawn[c.Type] = popRespawn.TryGetValue(c.Type, out var k) ? k + 1 : 1;
                    }
                    continue;
                }
                if (c.Life > 0f) { c.Life -= dt; if (c.Life <= 0f) { c.St = S_Dead; c.DeadT = 0.1f; continue; } }
                c.T -= dt; c.AtkCd -= dt; c.Aggro -= dt; c.Flee -= dt;
                float speed = d.Speed;
                Vector3 goal = c.Target; bool moving = true; bool run = false;

                switch (d.B)
                {
                    case Behav.Worker: WorkerAI(c, dt, ref goal, ref moving); break;
                    case Behav.Static:
                    case Behav.Boss:
                        if (c.Type == Def.C_Hive) { HiveAI(c, dt); moving = false; break; }
                        goto case Behav.Hostile;
                    case Behav.Hostile:
                    {
                        if (c.Night && c.T > 0f && c.Type != Def.C_Glimmer) { moving = false; break; }
                        if (c.Type == Def.C_Glimmer && c.Loot != null) { ThiefAI(c, ref goal, ref run); break; }
                        float sense = c.Type == Def.C_Leviathan ? 26f : c.Night ? 40f : 18f;
                        var prey = NearestPlayer(c.Pos, sense, c.Zone);
                        if (c.Night && NearLight(c.Pos, 13f)) { c.Flee = 2.5f; c.Hp -= 1; }
                        if (c.Flee > 0f)
                        {
                            var away = c.Pos - LanderPos; away.y = 0; goal = c.Pos + away.normalized * 10f; run = true; break;
                        }
                        if (prey != null)
                        {
                            goal = prey.transform.position; run = true;
                            if ((goal - c.Pos).magnitude < 2.2f + d.Height * 0.3f) { moving = false; Attack(c, prey, -1); }
                        }
                        else if (c.Night)
                        {
                            // go for the nearest building
                            if (c.PreyB < 0 || !FindBuild(c.PreyB, out _)) c.PreyB = NearestBuilding(c.Pos);
                            if (c.PreyB >= 0 && FindBuild(c.PreyB, out var b))
                            {
                                goal = b.Pos; run = true;
                                if (new Vector2(b.X - c.Pos.x, b.Z - c.Pos.z).magnitude < Def.Builds[b.Type].Radius + 1.6f) { moving = false; Attack(c, null, b.Id); }
                            }
                        }
                        else if (c.Type == Def.C_Leviathan) { goal = c.Home; if ((goal - c.Pos).magnitude < 3f) moving = false; }
                        else Wander(c, ref goal, ref moving, 12f);
                        break;
                    }
                    case Behav.Territorial:
                    case Behav.Neutral:
                    {
                        float terr = d.B == Behav.Territorial ? 9f : 0f;
                        var prey = NearestPlayer(c.Pos, c.Aggro > 0 ? 25f : terr, c.Zone);
                        if (prey != null && (c.Aggro > 0 || terr > 0))
                        {
                            if (c.Aggro <= 0) c.Aggro = 6f;
                            goal = prey.transform.position; run = true;
                            if ((goal - c.Pos).magnitude < 2f + d.Height * 0.3f) { moving = false; Attack(c, prey, -1); }
                        }
                        else Wander(c, ref goal, ref moving, 14f);
                        break;
                    }
                    case Behav.Skittish:
                    {
                        bool friend = (Friends.Value & (1u << c.Type)) != 0;
                        var near = NearestPlayer(c.Pos, friend ? 0f : 7f, c.Zone);
                        if (near != null || c.Flee > 0f)
                        {
                            if (near != null) c.Flee = 2f;
                            var from = near != null ? near.transform.position : c.Pos - (c.Target - c.Pos);
                            var away = c.Pos - from; away.y = 0; goal = c.Pos + away.normalized * 8f; run = true;
                        }
                        else if (friend)
                        {
                            var pal = NearestPlayer(c.Pos, 20f, c.Zone);
                            if (pal != null && (pal.transform.position - c.Pos).magnitude > 4f) { goal = pal.transform.position; } else Wander(c, ref goal, ref moving, 10f);
                        }
                        else Wander(c, ref goal, ref moving, 16f);
                        break;
                    }
                    default: Wander(c, ref goal, ref moving, 12f); break;
                }

                // move
                if (moving && speed > 0f)
                {
                    var to = goal - c.Pos; to.y = 0;
                    if (to.magnitude > 0.4f)
                    {
                        float sp = speed * (run ? 1.5f : 1f) * (c.Aggro > 0 || c.Night ? 1.1f : 1f);
                        var step = to.normalized * Mathf.Min(sp * dt, to.magnitude);
                        var np = c.Pos + step;
                        if (!w.Walkable(np) || (!d.Fly && c.Zone == 0 && w.Ground(np) < World.WaterY - 0.3f && c.Type != Def.C_Shell)) { c.T = 0f; c.Target = c.Home; }
                        else c.Pos = np;
                        float yawT = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                        c.Yaw = Mathf.MoveTowardsAngle(c.Yaw, yawT, 360f * dt);
                        if (c.St != S_Attack || c.AtkCd < 0.4f) c.St = run ? S_Run : S_Walk;
                    }
                    else if (c.St != S_Attack || c.AtkCd < 0.4f) c.St = S_Idle;
                }
                else if (c.St != S_Attack || c.AtkCd < 0.4f) c.St = c.St == S_Work ? S_Work : S_Idle;
                float gy = w.Ground(c.Pos);
                c.Pos.y = d.Fly ? Mathf.Lerp(c.Pos.y, gy + d.FlyHeight + Mathf.Sin(Time.time * 1.3f + c.Id) * 0.4f, dt * 2f) : gy;
                if (c.Type == Def.C_Oculite || c.Type == Def.C_Cyclo) c.Pos.y = gy + (c.Type == Def.C_Oculite ? 1.4f + Mathf.Sin(Time.time + c.Id) * 0.3f : 0.6f);
            }

            // keep wild populations topped up
            popT += dt;
            if (popT > 30f)
            {
                popT = 0;
                foreach (var t in new List<int>(popRespawn.Keys))
                {
                    if (popRespawn[t] <= 0) continue;
                    popRespawn[t]--;
                    SpawnAt(t, HabitatPoint(Def.Creatures[t].H));
                }
            }

            snapT += dt;
            if (snapT >= 0.1f) { snapT = 0; Snapshot(); }
        }

        void Wander(Cr c, ref Vector3 goal, ref bool moving, float radius)
        {
            if (c.T <= 0f || (c.Target - c.Pos).sqrMagnitude < 1f)
            {
                c.T = 3f + (float)srng.NextDouble() * 6f;
                if (srng.NextDouble() < 0.4) { c.Target = c.Pos; }
                else
                {
                    var t = c.Home + new Vector3((float)srng.NextDouble() * 2 - 1, 0, (float)srng.NextDouble() * 2 - 1) * radius;
                    if (World.I.Walkable(t)) c.Target = t;
                }
            }
            goal = c.Target;
            if ((goal - c.Pos).sqrMagnitude < 1f) moving = false;
        }

        int NearestBuilding(Vector3 p)
        {
            int best = -1; float bd = float.MaxValue;
            foreach (var b in Builds) { if (b.Broken && b.Type != Def.B_Lander) continue; float d = (b.Pos - p).sqrMagnitude; if (d < bd) { bd = d; best = b.Id; } }
            return best;
        }

        void Attack(Cr c, PlayerNet prey, int buildingId)
        {
            if (c.AtkCd > 0f) return;
            c.AtkCd = c.Type == Def.C_Leviathan ? 2f : 1.3f;
            c.St = S_Attack;
            if (prey != null)
            {
                var to = prey.transform.position - c.Pos; c.Yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                prey.HurtRpc(c.D.Dmg, c.Pos);
            }
            else if (buildingId >= 0) DamageBuilding(buildingId, c.D.Dmg);
        }

        void ThiefAI(Cr c, ref Vector3 goal, ref bool run)
        {
            int carried = 0; foreach (var v in c.Loot) carried += v;
            var lp = LanderPos;
            if (carried == 0)
            {
                goal = lp; run = true;
                if (new Vector2(lp.x - c.Pos.x, lp.z - c.Pos.z).magnitude < 7f)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        int r = srng.Next(6); int take = Mathf.Min(Res[r], 4);
                        if (take > 0) { Res[r] -= take; c.Loot[r] += take; }
                    }
                    ToastRpc("A Glimmerkin stole from the colony storage! Catch it before it reaches the forest!", new Color(0.5f, 1f, 0.95f), 2);
                }
            }
            else
            {
                var away = c.Pos - lp; away.y = 0; goal = c.Pos + away.normalized * 12f; run = true;
                if (new Vector2(lp.x - c.Pos.x, lp.z - c.Pos.z).magnitude > 120f) { c.St = S_Dead; c.DeadT = 0.1f; c.Loot = null; }
            }
        }

        void HiveAI(Cr c, float dt)
        {
            c.St = S_Idle;
            var near = NearestPlayer(c.Pos, 45f, c.Zone);
            if (near == null) return;
            c.Yaw = Mathf.MoveTowardsAngle(c.Yaw, Mathf.Atan2(near.transform.position.x - c.Pos.x, near.transform.position.z - c.Pos.z) * Mathf.Rad2Deg, 30f * dt);
            if (c.T <= 0f)
            {
                c.T = 14f;
                int alive = 0; foreach (var o in crs) if (o.Night && o.Zone == c.Zone && o.St != S_Dead) alive++;
                if (alive < 6) for (int i = 0; i < 2; i++) { var s = SpawnAt(Def.C_Stalker, c.Pos + new Vector3((float)srng.NextDouble() * 6 - 3, 0, -4f)); s.Night = false; s.Aggro = 30f; }
                c.St = S_Attack;
            }
            if ((near.transform.position - c.Pos).magnitude < 8f && c.AtkCd <= 0f) { c.AtkCd = 1.5f; near.HurtRpc(c.D.Dmg, c.Pos); }
        }

        void WorkerAI(Cr c, float dt, ref Vector3 goal, ref bool moving)
        {
            if (!FindBuild(c.Dock, out var dock) || dock.Broken || Efficiency < 0.5f) { goal = dock.Pos; if ((goal - c.Pos).magnitude < 3f) moving = false; return; }
            var w = World.I;
            if (c.Node < 0 || !w.Nodes[c.Node].Alive)
            {
                c.Node = -1; float bd = 50f * 50f;
                foreach (var n in w.Nodes)
                {
                    if (!n.Alive || n.Zone != 0 || (n.Kind != NodeKind.Tree && n.Kind != NodeKind.Rock && n.Kind != NodeKind.Plant)) continue;
                    float d = (n.Pos - dock.Pos).sqrMagnitude; if (d < bd) { bd = d; c.Node = n.Id; }
                }
                if (c.Node < 0) { goal = dock.Pos; moving = (goal - c.Pos).magnitude > 3f; return; }
            }
            var node = w.Nodes[c.Node];
            goal = node.Pos;
            if ((new Vector2(node.Pos.x - c.Pos.x, node.Pos.z - c.Pos.z)).magnitude < node.Radius + 1.2f)
            {
                moving = false; c.St = S_Work;
                var to = node.Pos - c.Pos; c.Yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                if (c.AtkCd <= 0f)
                {
                    c.AtkCd = 1.4f;
                    node.Hp -= 1;
                    NodeFxRpc(node.Id, node.Hp <= 0, node.Hp <= 0 ? c.Pos : node.Pos + Vector3.up);
                    if (node.Hp <= 0) Break(node, null, 0);
                }
            }
        }

        void ServerHitCreature(ushort id, int dmg, ulong sender)
        {
            var c = crs.Find(x => x.Id == id);
            if (c == null || c.St == S_Dead || c.D.B == Behav.Worker) return;
            c.Hp -= dmg;
            c.Aggro = 15f;
            if (c.D.B == Behav.Skittish) c.Flee = 4f;
            if (c.St != S_Attack) c.St = S_Hit;
            if (c.Type == Def.C_Spore) { foreach (var p in PlayerNet.All) if ((p.transform.position - c.Pos).magnitude < 5f) p.SporedRpc(); }
            if (c.Hp > 0) return;
            c.St = S_Dead; c.DeadT = 3f;
            var pn = PlayerNet.ByClient(sender);
            if (c.Loot != null)
            {
                int back = 0; for (int r = 0; r < c.Loot.Length; r++) { back += Give((R)r, c.Loot[r]); }
                c.Loot = null;
                ToastRpc("Stolen goods recovered (" + back + ")! The thief scampers off.", new Color(0.5f, 1f, 0.95f), 1);
            }
            if (c.Type == Def.C_Leviathan)
            {
                Flags.Value |= F_LevDead;
                ToastRpc("THE RIFT LEVIATHAN HAS FALLEN", new Color(1f, 0.5f, 1f), 3);
                RadioRpc("VEYRA", "...", "The Hive Mother stops calling. For a moment the whole Rift hums one long, low note. It sounds like grief. Or relief.");
            }
            else if (c.Type == Def.C_Hive)
            {
                ToastRpc("The Hive Mother goes dark... the night raids will be weaker.", new Color(1f, 0.6f, 0.4f), 3);
            }
            if (c.Night && pn != null && srng.NextDouble() < 0.35) pn.AddPack(R.Crystal, 1);
        }

        void ServerFeed(ushort id, ulong sender)
        {
            var c = crs.Find(x => x.Id == id);
            var pn = PlayerNet.ByClient(sender);
            if (c == null || c.St == S_Dead) return;
            if (!c.D.Friend) { pn?.TellRpc(c.D.Name + " is not interested in food.", 1); return; }
            if (!Has(5)) { pn?.TellRpc("Research Xenobiology to learn how to befriend creatures", 1); return; }
            if ((Friends.Value & (1u << c.Type)) != 0) { pn?.TellRpc(c.D.Name + "s are already friends of the colony", 3); return; }
            if (Res[(int)R.Food] < 1) { pn?.TellRpc("Needs 1 Food (grow it in a Greenhouse or pick glowfruit)", 1); return; }
            Res[(int)R.Food] -= 1;
            feedCount[c.Type] = (feedCount.TryGetValue(c.Type, out var k) ? k : 0) + 1;
            c.Flee = 0f; c.Aggro = 0f;
            if (feedCount[c.Type] >= 3)
            {
                Friends.Value |= 1u << c.Type;
                ToastRpc("The " + c.D.Name + "s now trust the colony! They will bring gifts" + (c.Type == 0 ? " and stop raiding your storage." : "."), new Color(0.5f, 1f, 0.8f), 3);
            }
            else ToastRpc("The " + c.D.Name + " nibbles the food... (" + feedCount[c.Type] + "/3)", new Color(0.5f, 1f, 0.8f), 1);
        }

        bool TurretFire(BState t)
        {
            Cr best = null; float bd = 24f * 24f;
            foreach (var c in crs)
            {
                if (c.St == S_Dead || c.Zone != 0) continue;
                if (c.D.B != Behav.Hostile && !(c.Night) && c.Aggro <= 0) continue;
                if (c.D.B == Behav.Worker) continue;
                float d = (c.Pos - t.Pos).sqrMagnitude; if (d < bd) { bd = d; best = c; }
            }
            if (best == null) return false;
            TurretRpc(t.Id, best.Pos + Vector3.up * best.D.Height * 0.5f);
            ServerHitCreature(best.Id, 14, NetworkManager.ServerClientId);
            return true;
        }

        // ------------------------------------------------------------------ snapshot
        readonly List<byte> snapBuf = new List<byte>(2048);
        void Snapshot()
        {
            snapBuf.Clear();
            int count = 0;
            foreach (var c in crs)
            {
                ushort x = (ushort)Mathf.Clamp(Mathf.RoundToInt(c.Pos.x * 18f), 0, 65535);
                ushort z = (ushort)Mathf.Clamp(Mathf.RoundToInt((c.Pos.z + 500f) * 18f), 0, 65535);
                short y = (short)Mathf.Clamp(Mathf.RoundToInt(c.Pos.y * 20f), -32000, 32000);
                snapBuf.Add((byte)(c.Id & 255)); snapBuf.Add((byte)(c.Id >> 8));
                snapBuf.Add(c.Type);
                snapBuf.Add((byte)(x & 255)); snapBuf.Add((byte)(x >> 8));
                snapBuf.Add((byte)(z & 255)); snapBuf.Add((byte)(z >> 8));
                snapBuf.Add((byte)(y & 255)); snapBuf.Add((byte)((y >> 8) & 255));
                snapBuf.Add((byte)Mathf.RoundToInt(Mathf.Repeat(c.Yaw, 360f) / 360f * 255f));
                snapBuf.Add(c.St);
                snapBuf.Add((byte)Mathf.Clamp(Mathf.RoundToInt(255f * c.Hp / Mathf.Max(1, c.MaxHp)), 0, 255));
                snapBuf.Add((byte)((c.Loot != null ? 1 : 0) | ((Friends.Value & (1u << c.Type)) != 0 ? 2 : 0)));
                count++;
                if (count == 90) { Send(); count = 0; }
            }
            Send(true);
        }
        const int Rec = 13;
        uint snapSeq;
        void Send(bool last = false)
        {
            var arr = snapBuf.ToArray(); snapBuf.Clear();
            snapSeq++;
            ApplySnapshot(arr, last);
            if (NetworkManager.ConnectedClientsIds.Count > 1) CreaturesRpc(arr, last);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        void CreaturesRpc(byte[] data, bool last) => ApplySnapshot(data, last);

        // ================================================================== client views
        readonly Dictionary<ushort, CreatureView> cviews = new Dictionary<ushort, CreatureView>();
        readonly HashSet<ushort> frameSeen = new HashSet<ushort>();
        public IReadOnlyDictionary<ushort, CreatureView> CViews => cviews;

        void ApplySnapshot(byte[] d, bool last)
        {
            for (int o = 0; o + Rec <= d.Length; o += Rec)
            {
                ushort id = (ushort)(d[o] | (d[o + 1] << 8));
                byte type = d[o + 2];
                float x = (ushort)(d[o + 3] | (d[o + 4] << 8)) / 18f;
                float z = (ushort)(d[o + 5] | (d[o + 6] << 8)) / 18f - 500f;
                float y = (short)(d[o + 7] | (d[o + 8] << 8)) / 20f;
                float yaw = d[o + 9] / 255f * 360f;
                byte st = d[o + 10]; float hp = d[o + 11] / 255f; byte fl = d[o + 12];
                frameSeen.Add(id);
                if (!cviews.TryGetValue(id, out var v) || v == null)
                {
                    if (type >= Def.Creatures.Length) continue;
                    v = CreatureView.Create(id, type, new Vector3(x, y, z), yaw);
                    cviews[id] = v;
                }
                v.Net(new Vector3(x, y, z), yaw, st, hp, fl);
            }
            if (!last) return;
            List<ushort> gone = null;
            foreach (var kv in cviews) if (!frameSeen.Contains(kv.Key)) (gone ??= new List<ushort>()).Add(kv.Key);
            if (gone != null) foreach (var id in gone) { if (cviews[id] != null) cviews[id].Vanish(); cviews.Remove(id); }
            frameSeen.Clear();
        }

        void ClientCreatures() { }

        void ClearCreatureViews()
        {
            foreach (var v in cviews.Values) if (v != null) Destroy(v.gameObject);
            cviews.Clear();
        }
    }

    /// <summary>A creature as seen by one client: model, animation, interpolation, glow, health bar.</summary>
    public class CreatureView : MonoBehaviour
    {
        public ushort Id; public byte Type; public float Hp = 1f; public byte St; public bool Thief, Friend;
        Vector3 netPos; float netYaw; Anim anim; GameObject model; float hitFlash; float chirpT;
        public CDef D => Def.Creatures[Type];

        public static CreatureView Create(ushort id, byte type, Vector3 p, float yaw)
        {
            var d = Def.Creatures[type];
            var g = new GameObject(d.Name + "_" + id);
            var v = g.AddComponent<CreatureView>(); v.Id = id; v.Type = type;
            g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
            v.netPos = p; v.netYaw = yaw;
            v.model = Art.Spawn(d.Model, d.Height, d.Tint, d.Glow, g.transform, false, d.Height * 2.4f);
            v.anim = new Anim(v.model);
            v.anim.Loop(d.Idle);
            var col = g.AddComponent<CapsuleCollider>(); col.radius = Mathf.Max(0.4f, d.Height * 0.35f); col.height = d.Height; col.center = Vector3.up * d.Height * 0.5f; col.isTrigger = true;
            var h = g.AddComponent<Hit>(); h.Type = Hit.T.Creature; h.Id = id;
            if (d.Glow.maxColorComponent > 0.2f && (type == Def.C_Luma || type == Def.C_Glimmer || type == Def.C_Hive || type == Def.C_Leviathan || type == Def.C_Skyray))
            {
                var l = new GameObject("glow").AddComponent<Light>(); l.transform.SetParent(g.transform, false); l.transform.localPosition = Vector3.up * d.Height * 0.8f;
                l.type = LightType.Point; l.range = type == Def.C_Hive || type == Def.C_Leviathan ? 16f : 4f; l.intensity = (1.2f) * Art.LM; l.color = Art.Norm(d.Glow); l.shadows = LightShadows.None; Art.HD(l);
            }
            if (type == Def.C_Bot)
            {
                var cargo = Art.Spawn("K/Prop_Crate", 0.5f, Color.white, default, v.model.transform); cargo.transform.localPosition = new Vector3(0, d.Height * 0.55f, -0.5f);
            }
            return v;
        }

        public void Net(Vector3 p, float yaw, byte st, float hp, byte flags)
        {
            if (hp < Hp - 0.001f) hitFlash = 0.2f;
            netPos = p; netYaw = yaw; Hp = hp; Thief = (flags & 1) != 0; Friend = (flags & 2) != 0;
            if (st != St)
            {
                var d = D;
                switch (st)
                {
                    case Colony.S_Idle: anim.Loop(d.Idle); break;
                    case Colony.S_Walk: anim.Loop(d.Walk, 0.2f, 1f); break;
                    case Colony.S_Run: anim.Loop(anim.Has("Run") ? "Run" : d.Walk, 0.15f, anim.Has("Run") ? 1f : 1.6f); break;
                    case Colony.S_Attack: anim.Once(d.Attack); Sfx.At(Type == Def.C_Leviathan || Type == Def.C_Rockjaw || Type == Def.C_Stalker ? "growl" : "chirp", transform.position, 0.8f); break;
                    case Colony.S_Hit: anim.Once(d.Hit); break;
                    case Colony.S_Dead: anim.Hold(d.Death); Fx.Burst(transform.position + Vector3.up * D.Height * 0.5f, D.Glow.maxColorComponent > 0 ? Art.Norm(D.Glow) : D.Tint, 18, 3f, 0.25f, 0.3f, 1f, true); break;
                    case Colony.S_Work: anim.Loop(anim.Has("Kick") ? "Kick" : d.Attack); break;
                }
                St = st;
            }
        }

        public void Vanish()
        {
            Fx.Burst(transform.position + Vector3.up * D.Height * 0.4f, new Color(0.6f, 0.5f, 0.9f), 12, 2f, 0.3f, -0.2f, 1.2f, true);
            Destroy(gameObject);
        }

        void Update()
        {
            float k = 1f - Mathf.Exp(-Time.deltaTime * 10f);
            var p = Vector3.Lerp(transform.position, netPos, k);
            if ((netPos - transform.position).sqrMagnitude > 400f) p = netPos;
            transform.position = p;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, netYaw, 0), k);
            if (St == Colony.S_Dead && model != null) model.transform.localScale = Vector3.Lerp(model.transform.localScale, Vector3.one * 0.01f, Time.deltaTime * 1.2f);
            if (hitFlash > 0f && model != null) { hitFlash -= Time.deltaTime; model.transform.localScale = Vector3.one * (1f + hitFlash * 0.6f); if (hitFlash <= 0f) model.transform.localScale = Vector3.one; }
            chirpT -= Time.deltaTime;
            if (chirpT < 0f) { chirpT = UnityEngine.Random.Range(6f, 16f); if (St != Colony.S_Dead && PlayerNet.Local != null && (PlayerNet.Local.transform.position - transform.position).sqrMagnitude < 900f) Sfx.At(Type == Def.C_Bot ? "click" : (Type == Def.C_Stalker || Type == Def.C_Leviathan) ? "growl" : "chirp", transform.position, 0.5f, Type == Def.C_Leviathan ? 0.5f : UnityEngine.Random.Range(0.8f, 1.4f)); }
        }
    }
}
