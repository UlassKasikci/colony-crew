using System;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using UnityEngine;

namespace ColonyCrew
{
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int[] res; public int data, credits, quest, flags; public ulong tech; public uint dex, logs, sent, friends;
        public double elapsed; public List<SavedBuild> builds = new List<SavedBuild>(); public List<int> gone = new List<int>(); public List<float> goneAt = new List<float>();
        public List<SavedDyn> dyn = new List<SavedDyn>(); public List<SavedGear> gear = new List<SavedGear>(); public int bestDay; public int nextBuildId;
    }
    [Serializable] public class SavedBuild { public int id, type; public float x, y, z, yaw; public int hp, flags; }
    [Serializable] public class SavedDyn { public int id, kind; public float x, y, z; }
    [Serializable] public class SavedGear { public string name; public Gear g; }

    public partial class Colony
    {
        public static SaveData PendingLoad;
        public static string SavePath => Path.Combine(Application.persistentDataPath, "colony.json");

        int nextBuildId = 1;
        readonly Dictionary<int, double> respawnAt = new Dictionary<int, double>();
        readonly Dictionary<int, float> bTimer = new Dictionary<int, float>();
        readonly Dictionary<string, Gear> savedGear = new Dictionary<string, Gear>();
        readonly Dictionary<int, int> feedCount = new Dictionary<int, int>();
        System.Random srng = new System.Random();
        int lastDay = -1; bool wasNight; bool questNightArmed; double evStart; bool evFired; Ev pendingEv; double pendingAt = -1;
        float tick, saveTimer, giftTimer, quakeTimer = -1f;
        int dawnsSurvived;
        bool bloodScheduled;

        void ServerInit()
        {
            for (int i = 0; i < Def.ResCount; i++) Res.Add(0);
            var save = PendingLoad; PendingLoad = null;
            if (save != null) { Load(save); }
            else
            {
                Clock0.Value = Now - DayLen * 0.13f;
                var lp = World.LanderXZ; lp.y = World.I.Ground(lp.x, lp.z);
                Builds.Add(new BState { Id = nextBuildId++, Type = Def.B_Lander, X = lp.x, Y = lp.y, Z = lp.z, Yaw = 200f, Hp = (short)Def.Builds[0].Hp });
                Res[(int)R.Wood] = 10; Res[(int)R.Stone] = 10; Res[(int)R.Fiber] = 6; Res[(int)R.Food] = 4;
                Invoke(nameof(Welcome), 3f);
            }
            lastDay = Day; wasNight = IsNight;
            SpawnInitialCreatures();
        }

        void Welcome()
        {
            var q = Def.Quests[Quest.Value];
            RadioRpc(q.From, q.Title, q.Text);
        }

        void Update()
        {
            if (IsServer && IsSpawned) ServerTick();
            if (IsSpawned) ClientCreatures();
        }

        void ServerTick()
        {
            float dt = Time.deltaTime;
            CreatureTick(dt);
            tick += dt;
            if (tick < 0.25f) return;
            float step = tick; tick = 0f;

            // day / night transitions
            int day = Day; bool night = IsNight;
            if (night && !wasNight) OnDusk();
            if (!night && wasNight) OnDawn();
            if (day != lastDay) { lastDay = day; OnNewDay(day); }
            wasNight = night;

            Respawns();
            Power(step);
            Production(step);
            Events(step);
            QuestCheck();
            Gifts(step);
            saveTimer += step;
            if (saveTimer > 45f) { saveTimer = 0f; Save(); }
        }

        // ------------------------------------------------------------------ power + production
        void Power(float dt)
        {
            float sun = IsNight ? 0f : Mathf.Clamp01(Mathf.Sin(Mathf.PI * T01 / 0.62f) * 2f);
            if (Event == Ev.Spores) sun *= 0.3f;
            int gen = 4, use = 0; int solar = 0;
            foreach (var b in Builds)
            {
                if (b.Broken) continue;
                var d = Def.Builds[b.Type];
                if (b.Type == Def.B_Solar) { gen += Mathf.RoundToInt(5 * sun); solar++; }
                else if (b.Type == Def.B_BioGen) { if (Res[(int)R.Fiber] > 0 || bTimer.ContainsKey(-b.Id)) gen += 6; }
                else if (b.Type == Def.B_Battery) { if (IsNight && solar >= 0) gen += 3; }
                else if (b.Type == Def.B_Lander) { }
                else if (d.Power < 0) use += -d.Power;
            }
            if (PowerGen.Value != gen) PowerGen.Value = gen;
            if (PowerUse.Value != use) PowerUse.Value = use;
        }

        void Production(float dt)
        {
            float eff = Efficiency;
            for (int i = 0; i < Builds.Count; i++)
            {
                var b = Builds[i];
                if (b.Broken) continue;
                bTimer.TryGetValue(b.Id, out float tm);
                tm += dt;
                switch (b.Type)
                {
                    case Def.B_Smelter:
                        if (tm * eff > 12f) { tm = 0; if (Res[(int)R.Iron] >= 2 && Res[(int)R.Copper] >= 1 && Res[(int)R.Alloy] < Cap) { Res[(int)R.Iron] -= 2; Res[(int)R.Copper] -= 1; Res[(int)R.Alloy] += 1; } }
                        break;
                    case Def.B_Green:
                        if (tm * eff > 30f) { tm = 0; if (Res[(int)R.Food] < Cap) Res[(int)R.Food] += 1; if (Res[(int)R.Fiber] < Cap) Res[(int)R.Fiber] += 1; }
                        break;
                    case Def.B_BioGen:
                        if (tm > 20f) { tm = 0; if (Res[(int)R.Fiber] > 0) Res[(int)R.Fiber] -= 1; }
                        break;
                    case Def.B_Turret:
                        if (tm > 0.9f / Mathf.Max(0.2f, eff)) { if (TurretFire(b)) tm = 0; else tm = 0.9f; }
                        break;
                    case Def.B_Garage:
                        if (tm > 3f) { tm = 0; EnsureRover(b); }
                        break;
                    case Def.B_BotDock:
                        if (tm > 2f) { tm = 0; EnsureBot(b); }
                        break;
                }
                bTimer[b.Id] = tm;
            }
        }

        readonly Dictionary<int, NetworkObject> rovers = new Dictionary<int, NetworkObject>();
        void EnsureRover(BState b)
        {
            if (rovers.TryGetValue(b.Id, out var ro) && ro != null && ro.IsSpawned) return;
            var pf = Resources.Load<GameObject>("Net/Rover");
            if (pf == null) return;
            var p = b.Pos + Quaternion.Euler(0, b.Yaw, 0) * new Vector3(0, 0, 0); p.y = World.I.Ground(p.x, p.z) + 0.5f;
            var g = Instantiate(pf, p, Quaternion.Euler(0, b.Yaw, 0));
            var no = g.GetComponent<NetworkObject>(); no.Spawn(true);
            rovers[b.Id] = no;
        }

        void RemoveRover(int buildId)
        {
            if (rovers.TryGetValue(buildId, out var ro) && ro != null && ro.IsSpawned) ro.Despawn(true);
            rovers.Remove(buildId);
        }

        // ------------------------------------------------------------------ resources
        public int Give(R r, int n)
        {
            int i = (int)r; int cap = r == R.Relic ? 999 : Cap;
            int add = Mathf.Clamp(cap - Res[i], 0, n);
            if (add > 0) Res[i] += add;
            return add;
        }

        bool Pay(int[] cost)
        {
            if (!CanAfford(cost)) return false;
            for (int i = 0; i < cost.Length; i++) if (cost[i] > 0) Res[i] -= cost[i];
            return true;
        }

        void ServerHitNode(int id, int power, int tier, ulong sender)
        {
            if (id < 0 || id >= World.I.Nodes.Count) return;
            var n = World.I.Nodes[id];
            if (!n.Alive) return;
            var pn = PlayerNet.ByClient(sender);
            if (n.Kind == NodeKind.Terminal) { if (n.Tag >= 0) ServerReadLog(n.Tag, sender); return; }
            if (tier < n.D.Tier) return;
            if (pn != null && pn.PackFree <= 0) { pn.TellRpc("Backpack full! Deposit at the Lander.", 1); return; }
            n.Hp -= Mathf.Max(1, power);
            if (n.Hp > 0) { NodeFxRpc(id, false, n.Pos + Vector3.up * 1.2f); return; }
            NodeFxRpc(id, true, pn != null ? pn.transform.position : n.Pos);
            Break(n, pn, sender);
        }

        void Break(Node n, PlayerNet pn, ulong sender)
        {
            Gone.Add(n.Id);
            n.Alive = false;
            if (n.D.Respawn > 0) respawnAt[n.Id] = Now + n.D.Respawn * (0.8f + (float)srng.NextDouble() * 0.4f);
            int a1 = n.D.Amount + (n.Kind == NodeKind.Tree && n.Height > 7.5f ? 1 : 0);
            if (pn != null)
            {
                int got = pn.AddPack(n.D.Res, a1);
                if (n.D.Amount2 > 0 && srng.NextDouble() < (n.Kind == NodeKind.BigTree ? 0.6 : 0.5)) pn.AddPack(n.D.Res2, n.D.Amount2);
                if (n.Kind == NodeKind.Relic) { ToastRpc(pn.Name + " recovered a RELIC SHARD!", new Color(1f, 0.85f, 0.3f), 3); }
            }
            else Give(n.D.Res, a1);
            // first sample of a new material gives research data
            int bit = 16 + (int)n.Kind;
            if ((Dex.Value & (1u << bit)) == 0 && bit < 32)
            {
                Dex.Value |= 1u << bit;
                Data.Value += 2;
                ToastRpc("New sample analysed: " + n.D.Name + "  +2 DATA", new Color(0.5f, 0.9f, 1f), 5);
            }
            if (n.Kind == NodeKind.Plant || n.Kind == NodeKind.Fruit) AngerNear(n.Pos, Def.C_Buzz, 14f);
            if (n.Kind == NodeKind.Crystal) AngerNear(n.Pos, Def.C_Rockjaw, 18f);
        }

        void Respawns()
        {
            if (respawnAt.Count == 0) return;
            List<int> done = null;
            foreach (var kv in respawnAt)
            {
                if (Now < kv.Value) continue;
                var n = World.I.Nodes[kv.Key];
                bool blocked = false;
                foreach (var pn in PlayerNet.All) if ((pn.transform.position - n.Pos).sqrMagnitude < 36f) blocked = true;
                if (blocked) continue;
                (done ??= new List<int>()).Add(kv.Key);
            }
            if (done == null) return;
            foreach (var id in done)
            {
                respawnAt.Remove(id);
                int idx = Gone.IndexOf(id);
                if (idx >= 0) Gone.RemoveAt(idx);
                World.I.SetNodeAlive(id, true);
            }
        }

        public void Deposit(PlayerNet pn)
        {
            int moved = 0;
            for (int i = 0; i < Def.ResCount; i++)
            {
                int have = pn.Pack[i]; if (have <= 0) continue;
                int add = Give((R)i, have);
                if (add > 0) { pn.Pack[i] = have - add; moved += add; }
            }
            if (moved > 0) pn.TellRpc("Deposited " + moved + " items into colony storage", 2);
            else if (pn.PackUsed > 0) pn.TellRpc("Colony storage is full! Build a Storage Silo.", 1);
        }

        // ------------------------------------------------------------------ building
        public static string PlaceProblem(int type, Vector3 pos, Colony c)
        {
            var d = Def.Builds[type];
            if (World.ZoneOf(pos) != 0) return "Can't build underground";
            if (!c.Has(d.Research)) return "Needs research: " + Def.Tech[d.Research].Name;
            if (type == Def.B_Beacon && c.Count(Def.B_Beacon, false) > 0) return "Only one Beacon";
            float dl = new Vector2(pos.x - c.LanderPos.x, pos.z - c.LanderPos.z).magnitude;
            if (dl > 120f) return "Too far from the colony";
            if (pos.y < World.WaterY + 0.3f) return "Can't build in water";
            foreach (var b in c.Builds)
            {
                float min = Def.Builds[b.Type].Radius + d.Radius;
                if (new Vector2(pos.x - b.X, pos.z - b.Z).magnitude < min) return "Too close to " + Def.Builds[b.Type].Name;
            }
            float h0 = World.I.Ground(pos.x + d.Radius, pos.z), h1 = World.I.Ground(pos.x - d.Radius, pos.z), h2 = World.I.Ground(pos.x, pos.z + d.Radius), h3 = World.I.Ground(pos.x, pos.z - d.Radius);
            if (Mathf.Max(Mathf.Max(h0, h1), Mathf.Max(h2, h3)) - Mathf.Min(Mathf.Min(h0, h1), Mathf.Min(h2, h3)) > 1.2f + d.Radius * 0.35f) return "Ground too steep";
            foreach (var n in World.I.Nodes)
                if (n.Alive && n.Zone == 0 && n.Kind != NodeKind.Plant && n.Kind != NodeKind.Fruit && (new Vector2(n.Pos.x - pos.x, n.Pos.z - pos.z)).magnitude < d.Radius + n.Radius * 0.6f) return "Blocked by " + n.D.Name;
            if (!c.CanAfford(d.Cost)) return "Not enough resources";
            return null;
        }

        void ServerPlace(byte type, Vector3 pos, float yaw, ulong sender)
        {
            if (type >= Def.Builds.Length || type == Def.B_Lander) return;
            pos.y = World.I.Ground(pos.x, pos.z);
            var pn = PlayerNet.ByClient(sender);
            string why = PlaceProblem(type, pos, this);
            if (why != null) { pn?.TellRpc(why, 1); return; }
            Pay(Def.Builds[type].Cost);
            Builds.Add(new BState { Id = nextBuildId++, Type = type, X = pos.x, Y = pos.y, Z = pos.z, Yaw = yaw, Hp = (short)Def.Builds[type].Hp });
            ToastRpc((pn != null ? pn.Name : "Crew") + " built a " + Def.Builds[type].Name, new Color(0.6f, 1f, 0.7f), 4);
            if (type == Def.B_Beacon) RadioRpc("EARTH CONTROL", "Beacon Online", "The Deep Space Beacon is ready. Walk up to it and choose the message, crew. Earth is... waiting.");
        }

        void ServerRepair(int id, ulong sender)
        {
            for (int i = 0; i < Builds.Count; i++)
            {
                var b = Builds[i]; if (b.Id != id) continue;
                if (!b.Broken && b.Hp >= Def.Builds[b.Type].Hp) return;
                var cost = Def.C((int)R.Stone, 2, (int)R.Iron, 2);
                if (!CanAfford(cost)) { PlayerNet.ByClient(sender)?.TellRpc("Repairs need 2 Stone + 2 Iron", 1); return; }
                Pay(cost);
                b.Hp = (short)Def.Builds[b.Type].Hp; b.Flags = (byte)(b.Flags & ~1);
                Builds[i] = b;
                ToastRpc(Def.Builds[b.Type].Name + " repaired", new Color(0.6f, 1f, 0.7f), 4);
                return;
            }
        }

        void ServerRecycle(int id, ulong sender)
        {
            for (int i = 0; i < Builds.Count; i++)
            {
                var b = Builds[i]; if (b.Id != id) continue;
                if (b.Type == Def.B_Lander || b.Type == Def.B_Beacon) return;
                var c = Def.Builds[b.Type].Cost;
                for (int r = 0; r < c.Length; r++) if (c[r] > 0) Give((R)r, c[r] / 2);
                Builds.RemoveAt(i);
                if (b.Type == Def.B_Garage) RemoveRover(b.Id);
                if (b.Type == Def.B_BotDock) RemoveBot(b.Id);
                ToastRpc(Def.Builds[b.Type].Name + " recycled (50% refunded)", new Color(0.8f, 0.8f, 0.8f));
                return;
            }
        }

        public void DamageBuilding(int id, int dmg)
        {
            for (int i = 0; i < Builds.Count; i++)
            {
                var b = Builds[i]; if (b.Id != id) continue;
                if (b.Type == Def.B_Lander) { b.Hp = (short)Mathf.Max(200, b.Hp - dmg); Builds[i] = b; return; }
                b.Hp = (short)Mathf.Max(0, b.Hp - dmg);
                if (b.Hp == 0 && !b.Broken) { b.Flags |= 1; ToastRpc(Def.Builds[b.Type].Name + " was wrecked! Repair it (look at it, hold E)", new Color(1f, 0.4f, 0.3f), 2); }
                Builds[i] = b;
                return;
            }
        }

        // ------------------------------------------------------------------ science
        void ServerResearch(int id, ulong sender)
        {
            if (id < 0 || id >= Def.Tech.Length || Has(id)) return;
            var t = Def.Tech[id]; var pn = PlayerNet.ByClient(sender);
            foreach (var n in t.Need) if (!Has(n)) { pn?.TellRpc("Research " + Def.Tech[n].Name + " first", 1); return; }
            if (Count(Def.B_Lab) == 0) { pn?.TellRpc("You need a working Research Lab", 1); return; }
            if (Data.Value < t.Data) { pn?.TellRpc("Not enough DATA (scan creatures, samples, logs)", 1); return; }
            if (Res[(int)R.Relic] < t.Relics) { pn?.TellRpc("Needs " + t.Relics + " Relic Shards in storage", 1); return; }
            Data.Value -= t.Data;
            Tech.Value |= 1UL << id;
            ToastRpc("RESEARCH COMPLETE: " + t.Name + " — " + t.Desc, new Color(0.5f, 0.85f, 1f), 3);
            if (id == 15) RadioRpc("???", "The Shards Speak", "The shard-script reads: \"WE WERE SENT. WE STAYED. THE HEART BELOW REMEMBERS US.\" ...Earth Control has gone very quiet.");
        }

        void ServerScan(int type, ulong sender)
        {
            if (type < 0 || type >= Def.Creatures.Length || type == Def.C_Bot) return;
            var pn = PlayerNet.ByClient(sender);
            var d = Def.Creatures[type];
            if ((Dex.Value & (1u << type)) != 0) { Data.Value += 1; pn?.TellRpc(d.Name + " already logged. +1 DATA", 3); return; }
            Dex.Value |= 1u << type;
            Data.Value += d.Data;
            ToastRpc((pn != null ? pn.Name : "Crew") + " discovered a new species: " + d.Name.ToUpper() + "  +" + d.Data + " DATA", new Color(0.5f, 1f, 0.8f), 5);
        }

        void ServerReadLog(int log, ulong sender)
        {
            if (log < 0 || log >= Def.Logs.Length) return;
            var l = Def.Logs[log];
            if ((Logs.Value & (1u << log)) == 0)
            {
                Logs.Value |= 1u << log;
                Data.Value += 5;
                ToastRpc("Lost log recovered (" + CountBits(Logs.Value) + "/6)  +5 DATA", new Color(1f, 0.8f, 0.4f), 5);
            }
            RadioRpc("ARK-1 LOG", l.Title, l.Text);
        }

        static int CountBits(uint v) { int n = 0; while (v != 0) { n += (int)(v & 1); v >>= 1; } return n; }

        void ServerTransmit(ulong sender)
        {
            var pn = PlayerNet.ByClient(sender);
            if (Count(Def.B_Uplink) == 0) { pn?.TellRpc("Build a working Earth Uplink first", 1); return; }
            uint newDex = Dex.Value & ~Sent.Value;
            int species = CountBits(newDex & 0xFFFF), samples = CountBits(newDex >> 16);
            int creds = species * 8 + samples * 3 + 5;
            Sent.Value |= Dex.Value;
            Credits.Value += creds;
            ToastRpc("Report transmitted to Earth: " + species + " species, " + samples + " samples.  +" + creds + " CREDITS", new Color(0.6f, 0.8f, 1f), 3);
            transmitted = true;
            if (Quest.Value >= 10 && Quest.Value < 15 && species > 0)
                RadioRpc("EARTH CONTROL", "Noted", "Data received. Earth thanks you. Remember: the Xenite is the priority. The wildlife is... secondary.");
        }
        bool transmitted;

        void ServerBuy(int item, ulong sender)
        {
            var pn = PlayerNet.ByClient(sender);
            if (item < 0 || item >= Def.Shop.Length) return;
            if (Count(Def.B_Uplink) == 0) { pn?.TellRpc("Build a working Earth Uplink first", 1); return; }
            var s = Def.Shop[item];
            if (Credits.Value < s.Price) { pn?.TellRpc("Not enough Credits — transmit discoveries and finish Earth's directives", 1); return; }
            if (item == 5 && (Flags.Value & F_Gold) != 0) return;
            Credits.Value -= s.Price;
            var drop = LanderPos + new Vector3((float)srng.NextDouble() * 16 - 8, 0, (float)srng.NextDouble() * 16 - 8);
            drop.y = World.I.Ground(drop.x, drop.z);
            MeteorRpc(drop, 1);
            switch (item)
            {
                case 0: for (int i = 0; i < 8; i++) Give((R)srng.Next(5), 5); break;
                case 1: Give(R.Alloy, 12); break;
                case 2: Data.Value += 15; break;
                case 3: Give(R.Xenite, 3); break;
                case 4: foreach (var p in PlayerNet.All) { var g = p.GearV.Value; g.Medkits = (byte)Mathf.Min(9, g.Medkits + 2); p.GearV.Value = g; } break;
                case 5: Flags.Value |= F_Gold; break;
            }
            ToastRpc("Supply drop incoming: " + s.Name + "!", new Color(0.5f, 0.8f, 1f), 1);
        }

        void ServerEnding(int choice, ulong sender)
        {
            if ((Flags.Value & (F_Harmony | F_Extract)) != 0 || Count(Def.B_Beacon) == 0) return;
            var pn = PlayerNet.ByClient(sender);
            Flags.Value |= choice == 0 ? F_Harmony : F_Extract;
            EndingShowRpc(choice, pn != null ? pn.Name : "The crew");
            if (choice == 0) { Friends.Value = 0xFFFF; }
            Save();
        }

        void ServerSleepCheck()
        {
            if (!IsNight) return;
            int asleep = 0, total = 0;
            foreach (var p in PlayerNet.All) { total++; if (p.Sleeping.Value) asleep++; }
            if (total == 0 || asleep < total) { ToastRpc(asleep + "/" + total + " crew asleep. Everyone must sleep to skip the night.", new Color(0.7f, 0.7f, 1f)); return; }
            // jump to dawn
            double toDawn = (1.0 - T01) * DayLen;
            Clock0.Value -= toDawn - 1.0;
            ToastRpc("Everyone slept. Good morning, Veyra!", new Color(1f, 0.9f, 0.6f), 3);
        }

        // ------------------------------------------------------------------ day cycle + events
        void OnDusk()
        {
            questNightArmed = Def.Quests[Quest.Value].G == Goal.SurviveNight;
            bool blood = bloodScheduled;
            if (blood) { bloodScheduled = false; EvType.Value = (byte)Ev.BloodMoon; EvEnd.Value = Now + DayLen * 0.38f; }
            ToastRpc(blood ? "THE BLOOD MOON RISES. Defend the colony!" : "Night falls. Nightstalkers are waking up...", blood ? new Color(1f, 0.25f, 0.25f) : new Color(0.6f, 0.6f, 1f), 2);
            NightWave(blood);
            if ((Friends.Value & 1) == 0 && Day >= 2 && !blood && srng.NextDouble() < 0.6) Invoke(nameof(Heist), DayLen * 0.08f);
        }

        void OnDawn()
        {
            if (Event == Ev.BloodMoon) { EvType.Value = 0; Flags.Value |= F_BloodDone; }
            DawnRetreat();
            if (questNightArmed) { questNightArmed = false; nightSurvived = true; }
            dawnsSurvived++;
            ToastRpc("Dawn. The colony survived night " + (Day - 1) + ".", new Color(1f, 0.85f, 0.5f), 3);
            foreach (var p in PlayerNet.All) if (p.Sleeping.Value) p.WakeRpc();
        }
        bool nightSurvived;

        void OnNewDay(int day)
        {
            if (day < 2) return;
            // schedule one surprise per day
            var options = new List<Ev> { Ev.Meteor, Ev.Malfunction };
            if (day >= 3) options.Add(Ev.Spores);
            if (day >= 3) options.Add(Ev.Meteor);
            pendingEv = options[srng.Next(options.Count)];
            pendingAt = Now + DayLen * (0.12f + (float)srng.NextDouble() * 0.3f);
        }

        void Events(float dt)
        {
            if (pendingAt > 0 && Now >= pendingAt && Event == Ev.None) { StartEvent(pendingEv); pendingAt = -1; }
            if (Event != Ev.None && Event != Ev.BloodMoon && Now >= EvEnd.Value) { if (Event == Ev.Spores) ToastRpc("The spore storm has passed.", new Color(0.8f, 0.7f, 1f)); EvType.Value = 0; }
            if (Event == Ev.Meteor && Now >= evStart)
            {
                meteorTimer -= dt;
                if (meteorTimer <= 0f) { meteorTimer = 1.4f + (float)srng.NextDouble(); Meteor(); }
            }
            if (quakeTimer > 0f)
            {
                quakeTimer -= dt;
                if (quakeTimer <= 0f) { Flags.Value |= F_Rift; EvType.Value = 0; ToastRpc("The quake tore open the DEEP RIFT in the south-west!", new Color(1f, 0.4f, 1f), 3); }
            }
        }
        float meteorTimer;

        public void StartEvent(Ev e)
        {
            switch (e)
            {
                case Ev.Meteor:
                    EvType.Value = (byte)e; evStart = Now + 20; EvEnd.Value = Now + 55;
                    RadioRpc("EARTH CONTROL", "Meteor Shower", "Orbital radar shows debris entering the atmosphere in 20 seconds. Take cover! Fallen meteorites contain rare METEORITE ore.");
                    ToastRpc("METEOR SHOWER INCOMING", new Color(1f, 0.6f, 0.2f), 2);
                    break;
                case Ev.Spores:
                    EvType.Value = (byte)e; EvEnd.Value = Now + 100;
                    RadioRpc("EARTH CONTROL", "Spore Storm", "A spore front is rolling in. Your filters will work double time: oxygen drains twice as fast outside the bubble, and solar output drops.");
                    ToastRpc("SPORE STORM", new Color(0.8f, 0.5f, 1f), 2);
                    break;
                case Ev.Malfunction:
                {
                    var cands = new List<int>();
                    for (int i = 0; i < Builds.Count; i++) { var b = Builds[i]; if (!b.Broken && b.Type != Def.B_Lander && b.Type != Def.B_Beacon && Def.Builds[b.Type].Power != 0) cands.Add(i); }
                    if (cands.Count == 0) return;
                    int k = cands[srng.Next(cands.Count)]; var bb = Builds[k]; bb.Flags |= 1; Builds[k] = bb;
                    ToastRpc("MALFUNCTION: the " + Def.Builds[bb.Type].Name + " shorted out! Look at it and hold E to repair.", new Color(1f, 0.5f, 0.3f), 2);
                    break;
                }
                case Ev.Quake:
                    EvType.Value = (byte)e; EvEnd.Value = Now + 8; quakeTimer = 6f;
                    ShakeRpc(0.8f, 6f);
                    ToastRpc("EARTHQUAKE!", new Color(1f, 0.5f, 0.5f), 2);
                    break;
            }
        }

        void Meteor()
        {
            Vector3 p;
            if (srng.NextDouble() < 0.35) p = LanderPos + new Vector3((float)srng.NextDouble() * 120 - 60, 0, (float)srng.NextDouble() * 120 - 60);
            else p = new Vector3(40 + (float)srng.NextDouble() * (World.Size - 80), 0, 40 + (float)srng.NextDouble() * (World.Size - 80));
            p.y = World.I.Ground(p.x, p.z);
            if (p.y < World.WaterY) return;
            MeteorRpc(p, 0);
            StartCoroutine(Impact(p));
        }

        System.Collections.IEnumerator Impact(Vector3 p)
        {
            yield return new WaitForSeconds(2f);
            for (int i = 0; i < Builds.Count; i++) if ((Builds[i].Pos - p).magnitude < 7f) DamageBuilding(Builds[i].Id, 45);
            foreach (var pn in PlayerNet.All) if ((pn.transform.position - p).magnitude < 6f) pn.HurtRpc(30, p);
            var id = World.I.Nodes.Count;
            var n = World.I.AddNode(NodeKind.Meteorite, p, 0, 0, -1, true);
            Dyn.Add(new DynNode { Id = n.Id, Kind = (byte)NodeKind.Meteorite, X = p.x, Y = p.y, Z = p.z });
        }

        // ------------------------------------------------------------------ quests
        void QuestCheck()
        {
            int qi = Quest.Value;
            if (qi >= Def.Quests.Length - 1) return;
            var q = Def.Quests[qi];
            int prog = 0; bool done = false;
            switch (q.G)
            {
                case Goal.HaveRes: prog = Res[q.A]; done = prog >= q.N; break;
                case Goal.Build: prog = Count(q.A); done = prog >= q.N; break;
                case Goal.Scan: prog = CountBits(Dex.Value & 0xFFFF); done = prog >= q.N; break;
                case Goal.Research: prog = Has(q.A) ? 1 : 0; done = prog >= 1; break;
                case Goal.Visit:
                    foreach (var p in PlayerNet.All) if ((p.transform.position - World.I.Marks["wreck"]).magnitude < 22f) done = true;
                    break;
                case Goal.SurviveNight: done = nightSurvived; break;
                case Goal.Transmit: done = transmitted; break;
                case Goal.Defeat: done = (Flags.Value & F_LevDead) != 0; break;
                case Goal.Relics: prog = Res[(int)R.Relic]; done = prog >= q.N; break;
                case Goal.Beacon: done = (Flags.Value & (F_Harmony | F_Extract)) != 0; break;
            }
            if (QuestProg.Value != prog) QuestProg.Value = prog;
            if (!done) return;
            Credits.Value += q.Credits; Data.Value += q.Data;
            nightSurvived = false; transmitted = false;
            Quest.Value = qi + 1;
            ToastRpc("DIRECTIVE COMPLETE: " + q.Title + "   +" + q.Credits + " CREDITS  +" + q.Data + " DATA", new Color(1f, 0.85f, 0.3f), 3);
            var nq = Def.Quests[qi + 1];
            RadioRpc(nq.From, nq.Title, nq.Text);
            if (qi + 1 == 11) bloodScheduled = true;
            if (qi + 1 == 12 && (Flags.Value & F_Rift) == 0) StartEvent(Ev.Quake);
            if (qi + 1 == 14) SpawnRiftBosses();
            Save();
        }

        void Gifts(float dt)
        {
            giftTimer += dt;
            if (giftTimer < 75f) return;
            giftTimer = 0;
            if ((Friends.Value & (1u << Def.C_Glimmer)) != 0) { Give(R.Crystal, 2); Give(R.Fiber, 3); ToastRpc("The Glimmerkin left gifts at the lander: +2 Crystal, +3 Biofiber", new Color(0.5f, 1f, 0.95f), 1); }
            if ((Friends.Value & (1u << Def.C_Shell)) != 0) { Give(R.Stone, 4); Give(R.Copper, 2); }
            if ((Friends.Value & (1u << Def.C_Luma)) != 0) { Give(R.Fiber, 3); Give(R.Food, 1); }
        }

        // ------------------------------------------------------------------ save / load
        public void Save()
        {
            if (!IsServer) return;
            try
            {
                var s = new SaveData();
                s.res = new int[Def.ResCount]; for (int i = 0; i < Def.ResCount; i++) s.res[i] = Res[i];
                s.data = Data.Value; s.credits = Credits.Value; s.quest = Quest.Value; s.flags = Flags.Value; s.tech = Tech.Value;
                s.dex = Dex.Value; s.logs = Logs.Value; s.sent = Sent.Value; s.friends = Friends.Value; s.elapsed = Elapsed; s.nextBuildId = nextBuildId;
                foreach (var b in Builds) s.builds.Add(new SavedBuild { id = b.Id, type = b.Type, x = b.X, y = b.Y, z = b.Z, yaw = b.Yaw, hp = b.Hp, flags = b.Flags });
                foreach (var d in Dyn) s.dyn.Add(new SavedDyn { id = d.Id, kind = d.Kind, x = d.X, y = d.Y, z = d.Z });
                foreach (var g in Gone) { s.gone.Add(g); s.goneAt.Add(respawnAt.TryGetValue(g, out var at) ? (float)(at - Now) : -1f); }
                foreach (var p in PlayerNet.All) savedGear[p.Name] = p.GearV.Value;
                foreach (var kv in savedGear) s.gear.Add(new SavedGear { name = kv.Key, g = kv.Value });
                File.WriteAllText(SavePath, JsonUtility.ToJson(s));
            }
            catch (Exception e) { Debug.LogWarning("[Save] " + e.Message); }
        }

        void Load(SaveData s)
        {
            for (int i = 0; i < Def.ResCount && i < s.res.Length; i++) Res[i] = s.res[i];
            Data.Value = s.data; Credits.Value = s.credits; Quest.Value = Mathf.Clamp(s.quest, 0, Def.Quests.Length - 1); Flags.Value = s.flags; Tech.Value = s.tech | 1UL;
            Dex.Value = s.dex; Logs.Value = s.logs; Sent.Value = s.sent; Friends.Value = s.friends;
            Clock0.Value = Now - s.elapsed;
            nextBuildId = Mathf.Max(1, s.nextBuildId);
            foreach (var b in s.builds) { Builds.Add(new BState { Id = b.id, Type = (byte)b.type, X = b.x, Y = b.y, Z = b.z, Yaw = b.yaw, Hp = (short)b.hp, Flags = (byte)b.flags }); nextBuildId = Mathf.Max(nextBuildId, b.id + 1); }
            foreach (var d in s.dyn)
            {
                if (d.id != World.I.Nodes.Count) continue;
                var p = new Vector3(d.x, d.y, d.z);
                World.I.AddNode((NodeKind)d.kind, p, World.ZoneOf(p), 0, -1, true);
                Dyn.Add(new DynNode { Id = d.id, Kind = (byte)d.kind, X = d.x, Y = d.y, Z = d.z });
            }
            for (int i = 0; i < s.gone.Count; i++)
            {
                int id = s.gone[i]; if (id < 0 || id >= World.I.Nodes.Count) continue;
                Gone.Add(id); World.I.SetNodeAlive(id, false);
                float left = i < s.goneAt.Count ? s.goneAt[i] : -1f;
                if (left >= 0) respawnAt[id] = Now + left;
            }
            foreach (var g in s.gear) if (!string.IsNullOrEmpty(g.name)) savedGear[g.name] = g.g;
            World.I.SetRiftOpen((Flags.Value & F_Rift) != 0);
            if (Quest.Value == 11 && (Flags.Value & F_BloodDone) == 0) bloodScheduled = true;
            Invoke(nameof(Welcome), 3f);
        }

        public bool TryRestoreGear(string name, out Gear g) => savedGear.TryGetValue(name, out g);

        public override void OnDestroy()
        {
            if (IsServer && IsSpawned) Save();
            base.OnDestroy();
        }
    }
}
