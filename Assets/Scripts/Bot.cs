using System.Collections;
using System.IO;
using Unity.Netcode;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>Automated play-test: -autoplay (host runs every system and takes screenshots), -autojoin IP (a client that reports what it sees).</summary>
    [DefaultExecutionOrder(1000)]
    public class Bot : MonoBehaviour
    {
        static string shotDir;
        public static bool CamOverride; public static Vector3 CamPos, CamLook;
        int shot;

        public static void MaybeStart()
        {
            bool auto = Game.Arg("-autoplay") != null, join = Game.Arg("-autojoin") != null, gallery = Game.Arg("-gallery") != null, online = Game.Arg("-onlinetest") != null, uit = Game.Arg("-uitest") != null;
            if (!auto && !join && !gallery && !online && !uit) return;
            shotDir = Game.Arg("-shotdir", Path.Combine(Application.persistentDataPath, "shots"));
            Directory.CreateDirectory(shotDir);
            var b = new GameObject("Bot").AddComponent<Bot>();
            if (float.TryParse(Game.Arg("-autotime", "0"), out var t) && t > 0) b.Invoke(nameof(Quit), t);
            if (uit) b.StartCoroutine(b.UiTest());
            else if (online) b.StartCoroutine(b.Online());
            else if (gallery) b.StartCoroutine(b.Gallery());
            else if (auto) b.StartCoroutine(b.Host());
            else b.StartCoroutine(b.Client(Game.Arg("-autojoin")));
        }

        void Quit() { Log("quit"); Colony.I?.Save(); Application.Quit(); }
        static void Log(string s) => Debug.Log("[Bot] " + s);

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var p = Path.Combine(shotDir, (shot++).ToString("00") + "_" + name + ".png");
            ScreenCapture.CaptureScreenshot(p);
            Log("shot " + p);
            yield return new WaitForSeconds(0.4f);
        }

        void LateUpdate()
        {
            if (!CamOverride || Game.Cam == null) return;
            Game.Cam.transform.position = CamPos; Game.Cam.transform.LookAt(CamLook);
        }

        static void Look(Vector3 target)
        {
            var me = PlayerNet.Local; var eye = me.transform.position + Vector3.up * 1.62f;
            var d = target - eye;
            PlayerNet.BotYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            PlayerNet.BotPitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        }

        static void State(string tag)
        {
            var c = Colony.I; var me = PlayerNet.Local;
            if (c == null) { Log("STATE " + tag + " no colony"); return; }
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Def.ResCount; i++) sb.Append(Def.RName[i].Substring(0, 3)).Append('=').Append(c.Res[i]).Append(' ');
            Log("STATE " + tag + " day=" + c.Day + " t=" + c.T01.ToString("F2") + " quest=" + c.Quest.Value + " data=" + c.Data.Value + " cr=" + c.Credits.Value + " builds=" + c.Builds.Count + " gone=" + c.Gone.Count + " creaturesSeen=" + c.CViews.Count + " dex=" + c.DexCount + " power=" + c.PowerGen.Value + "/" + c.PowerUse.Value + " ev=" + c.Event + (me != null ? " hp=" + me.hp.ToString("F0") + " o2=" + me.o2.ToString("F0") + " pack=" + me.PackUsed + " zone=" + me.Zone : "") + " | " + sb + " fps=" + (1f / Time.smoothDeltaTime).ToString("F0") + " players=" + PlayerNet.All.Count);
        }

        IEnumerator Host()
        {
            yield return new WaitForSeconds(3f);
            yield return Shot("menu");
            Game.HostLocal(false, Game.Arg("-lan") != null);
            while (PlayerNet.Local == null || Colony.I == null) yield return null;
            yield return new WaitForSeconds(4f);
            var c = Colony.I; var me = PlayerNet.Local;
            State("spawn");
            Look(c.LanderPos + Vector3.up * 2f);
            yield return new WaitForSeconds(0.5f);
            yield return Shot("spawn_lander");

            // ---- gather a tree for real through the network path
            Node tree = null; float bd = float.MaxValue;
            foreach (var n in World.I.Nodes) if (n.Kind == NodeKind.Tree && n.Alive) { float d = (n.Pos - me.transform.position).sqrMagnitude; if (d < bd) { bd = d; tree = n; } }
            var stand = tree.Pos + (me.transform.position - tree.Pos).normalized * 3f; stand.y = World.I.Ground(stand) + 0.3f;
            me.Teleport(stand);
            yield return new WaitForSeconds(0.5f);
            Look(tree.Pos + Vector3.up * 1.2f);
            PlayerNet.ForceInput = true; PlayerNet.BotUse = true;
            yield return new WaitForSeconds(1.2f);
            yield return Shot("cutting_tree");
            yield return new WaitForSeconds(3f);
            PlayerNet.BotUse = false;
            Log("tree alive=" + tree.Alive + " pack=" + me.PackUsed);
            State("after_tree");
            // and a rock
            Node rock = null; bd = float.MaxValue;
            foreach (var n in World.I.Nodes) if (n.Kind == NodeKind.Rock && n.Alive && n.Zone == 0) { float d = (n.Pos - me.transform.position).sqrMagnitude; if (d < bd) { bd = d; rock = n; } }
            stand = rock.Pos + Vector3.right * (rock.Radius + 2f); stand.y = World.I.Ground(stand) + 0.3f; me.Teleport(stand);
            yield return new WaitForSeconds(0.4f); Look(rock.Pos + Vector3.up * 0.8f); PlayerNet.BotUse = true;
            yield return new WaitForSeconds(1.2f); yield return Shot("drilling_rock"); yield return new WaitForSeconds(3f); PlayerNet.BotUse = false;
            Log("rock alive=" + rock.Alive + " pack=" + me.PackUsed);
            me.Teleport(c.LanderPos + new Vector3(6, 0.5f, 0)); yield return new WaitForSeconds(0.3f);
            me.DepositRpc(); yield return new WaitForSeconds(0.5f);
            State("deposit");

            // ---- scan a creature
            CreatureView cv = null; bd = float.MaxValue;
            foreach (var kv in c.CViews) if (kv.Value != null && kv.Value.Type != Def.C_Bot && World.ZoneOf(kv.Value.transform.position) == 0 && kv.Value.Type != Def.C_Skyray) { float d = (kv.Value.transform.position - me.transform.position).sqrMagnitude; if (d < bd) { bd = d; cv = kv.Value; } }
            if (cv != null)
            {
                for (int i = 0; i < 40; i++)
                {
                    var tp = cv.transform.position; var st = tp + (me.transform.position - tp).normalized * 6f; st.y = World.I.Ground(st) + 0.3f;
                    if (i % 10 == 0) me.Teleport(st);
                    Look(tp + Vector3.up * cv.D.Height * 0.5f); PlayerNet.BotScan = true;
                    if (i == 12) yield return Shot("scanning_" + cv.D.Name);
                    yield return new WaitForSeconds(0.1f);
                }
                PlayerNet.BotScan = false;
                Log("scan target " + cv.D.Name + " dex=" + c.DexCount);
            }
            PlayerNet.ForceInput = false;

            // ---- cheat in resources and build a colony
            for (int i = 0; i < Def.ResCount; i++) c.Give((R)i, 140);
            c.Data.Value += 500; c.Tech.Value = ulong.MaxValue;
            int[] plan = { Def.B_Bench, Def.B_Lab, Def.B_O2, Def.B_Solar, Def.B_Solar, Def.B_Hab, Def.B_Light, Def.B_Light, Def.B_Turret, Def.B_Turret, Def.B_Smelter, Def.B_Green, Def.B_Silo, Def.B_Uplink, Def.B_Battery, Def.B_BioGen, Def.B_Garage, Def.B_BotDock };
            var lp = c.LanderPos; int placed = 0;
            for (int i = 0; i < plan.Length; i++)
            {
                for (int k = 0; k < 40; k++)
                {
                    float a = i * 0.95f + k * 0.37f; float r = 14f + (i % 3) * 7f + k * 1.2f;
                    var p = lp + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r); p.y = World.I.Ground(p.x, p.z);
                    if (Colony.PlaceProblem(plan[i], p, c) != null) continue;
                    c.PlaceRpc((byte)plan[i], p, a * Mathf.Rad2Deg + 90f); placed++;
                    yield return new WaitForSeconds(0.15f);
                    break;
                }
            }
            Log("placed " + placed + "/" + plan.Length);
            yield return new WaitForSeconds(2f);
            State("built");
            CamOverride = true; CamPos = lp + new Vector3(-38, 22, -30); CamLook = lp + new Vector3(4, 0, 4);
            yield return new WaitForSeconds(1f); yield return Shot("base_day");
            CamPos = lp + new Vector3(30, 6, -22); CamLook = lp + new Vector3(0, 3, 0);
            yield return new WaitForSeconds(0.6f); yield return Shot("base_low");
            CamOverride = false;

            // ---- forest + landmarks by day
            var f = World.I.Marks["forest"]; me.Teleport(f + Vector3.up * 0.5f); PlayerNet.BotYaw = 60f; PlayerNet.BotPitch = -4f;
            yield return new WaitForSeconds(1.2f); yield return Shot("forest_day");
            var w = World.I.Marks["wreck"]; var ws = w + new Vector3(-16, 0, -14); ws.y = World.I.Ground(ws) + 0.5f; me.Teleport(ws); Look(w + Vector3.up * 2f);
            yield return new WaitForSeconds(1.2f); yield return Shot("wreck");
            State("wreck");
            var mo = World.I.Marks["monolith"]; var ms = mo + new Vector3(-22, 0, 10); ms.y = World.I.Ground(ms) + 0.5f; me.Teleport(ms); Look(mo + Vector3.up * 6f);
            yield return new WaitForSeconds(1.2f); yield return Shot("monolith");
            var lk = World.I.Marks["lake"]; var ls = lk + new Vector3(10, 0, 18); ls.y = World.I.Ground(ls) + 0.5f; me.Teleport(ls); Look(new Vector3(330, World.WaterY, 160));
            yield return new WaitForSeconds(1.2f); yield return Shot("lake");
            var m0 = World.I.Marks["mine0"]; var m0s = m0 + (World.LanderXZ - m0).normalized * 12f; m0s.y = World.I.Ground(m0s) + 0.5f; me.Teleport(m0s); Look(m0 + Vector3.up * 2f);
            yield return new WaitForSeconds(1.2f); yield return Shot("cave_mouth");

            // ---- mines
            for (int i = 0; i < 3; i++)
            {
                if (i == 2) c.Flags.Value |= Colony.F_Rift;
                me.Portal(i);
                yield return new WaitForSeconds(1.5f);
                var m = World.I.Mines[i];
                Node best = null; bd = float.MaxValue;
                foreach (var n in World.I.Nodes) if (n.Zone == i + 1 && n.Alive && (n.Kind == NodeKind.Crystal || n.Kind == NodeKind.Iron || n.Kind == NodeKind.Xenite)) { float d = (n.Pos - m.Spawn).sqrMagnitude; if (d < bd) { bd = d; best = n; } }
                if (best != null) { var s2 = best.Pos + (m.Spawn - best.Pos).normalized * 5f; s2.y = World.I.Ground(s2) + 0.4f; me.Teleport(s2); yield return new WaitForSeconds(0.6f); Look(best.Pos + Vector3.up); }
                yield return new WaitForSeconds(1f);
                yield return Shot("mine" + i);
                State("mine" + i);
                if (i == 2)
                {
                    var bs = m.Boss + new Vector3(-14, 0, 0); bs.y = World.I.Ground(bs) + 0.5f; me.Teleport(bs); Look(m.Boss + Vector3.up * 3f);
                    yield return new WaitForSeconds(1.5f); yield return Shot("rift_boss");
                }
            }
            me.Portal(10);
            yield return new WaitForSeconds(1f);

            // ---- night + raid
            me.Teleport(lp + new Vector3(10, 0.5f, -6));
            c.Clock0.Value -= (0.66f - c.T01) * Colony.DayLen;
            yield return new WaitForSeconds(3f);
            Look(lp + Vector3.up * 3f);
            yield return new WaitForSeconds(1f); yield return Shot("night_base");
            CamOverride = true; CamPos = lp + new Vector3(-38, 22, -30); CamLook = lp + new Vector3(4, 0, 4);
            yield return new WaitForSeconds(0.8f); yield return Shot("night_overview");
            CamOverride = false;
            f = World.I.Marks["forest"]; me.Teleport(f + Vector3.up * 0.5f); PlayerNet.BotYaw = 60f; PlayerNet.BotPitch = -4f;
            yield return new WaitForSeconds(1.5f); yield return Shot("forest_night");
            me.Teleport(lp + new Vector3(10, 0.5f, -6));
            yield return new WaitForSeconds(20f);
            State("night_raid");
            int hostile = 0; foreach (var kv in c.CViews) if (kv.Value != null && (kv.Value.Type == Def.C_Stalker || kv.Value.Type == Def.C_Skitter)) hostile++;
            Log("hostiles visible=" + hostile);
            // back to day, events
            c.Clock0.Value -= (1.02f - c.T01) * Colony.DayLen;
            yield return new WaitForSeconds(2f);
            c.StartEvent(Ev.Meteor);
            yield return new WaitForSeconds(24f);
            CamOverride = true; CamPos = lp + new Vector3(-50, 30, -40); CamLook = lp;
            yield return Shot("meteors");
            yield return new WaitForSeconds(6f);
            CamOverride = false;
            State("meteor");
            c.EvType.Value = 0; c.StartEvent(Ev.Spores);
            yield return new WaitForSeconds(8f);
            Look(lp + Vector3.up * 3f);
            yield return Shot("spores");
            c.EvType.Value = 0;

            // ---- rover
            var rover = FindAnyObjectByType<Rover>();
            if (rover != null)
            {
                me.Teleport(rover.transform.position + rover.transform.right * 3f + Vector3.up * 0.3f);
                yield return new WaitForSeconds(0.5f);
                rover.RequestDrive();
                yield return new WaitForSeconds(1.5f);
                Log("driving=" + (me.Car != null));
                yield return Shot("rover");
            }
            State("end");
            c.Save();
            Log("DONE");
        }

        /// <summary>Lines up every building and creature on the landing site and photographs each one.</summary>
        IEnumerator Gallery()
        {
            yield return new WaitForSeconds(2f);
            Game.HostLocal(false, false);
            while (PlayerNet.Local == null || Colony.I == null) yield return null;
            yield return new WaitForSeconds(2f);
            var me = PlayerNet.Local; var c = Colony.I;
            Log("nightglow count=" + Art.NightGlow.Count);
            Ui.I.gameObject.SetActive(false);
            foreach (var r in Game.Cam.GetComponentsInChildren<Renderer>()) r.enabled = false;
            var basePos = c.LanderPos + new Vector3(-30, 0, -20);
            me.Teleport(basePos + new Vector3(0, 0.3f, -40));
            CamOverride = true;
            if (Game.Arg("-quick") == null) for (int t = 1; t < Def.Builds.Length; t++)
            {
                var p = basePos + new Vector3(0, 0, 0); p.y = World.I.Ground(p.x, p.z);
                var v = BuildView.Create(new BState { Id = 9000 + t, Type = (byte)t, X = p.x, Y = p.y, Z = p.z, Yaw = 200f, Hp = 100 });
                float r = Def.Builds[t].Radius * 2.2f + Def.Builds[t].Height * 0.9f + 3f;
                CamPos = p + new Vector3(r * 0.8f, r * 0.45f + 1f, -r * 0.8f); CamLook = p + Vector3.up * Def.Builds[t].Height * 0.4f;
                yield return new WaitForSeconds(0.6f);
                yield return Shot("B_" + Def.Builds[t].Name.Replace(' ', '_'));
                Destroy(v.gameObject);
            }
            if (Game.Arg("-quick") == null) for (int t = 0; t < Def.Creatures.Length; t++)
            {
                var p = basePos; p.y = World.I.Ground(p.x, p.z) + (Def.Creatures[t].Fly ? 1.5f : 0f);
                var v = CreatureView.Create((ushort)(60000 + t), (byte)t, p, 200f);
                v.Net(p, 200f, Colony.S_Walk, 1f, 0);
                float r = Def.Creatures[t].Height * 1.6f + 2.5f;
                CamPos = p + new Vector3(r * 0.9f, r * 0.35f + 0.5f, -r * 0.9f); CamLook = p + Vector3.up * Def.Creatures[t].Height * 0.5f;
                yield return new WaitForSeconds(0.7f);
                yield return Shot("C_" + Def.Creatures[t].Name.Replace(' ', '_'));
                Destroy(v.gameObject);
            }
            // the player avatar from outside
            var ap = me.transform.position;
            CamPos = ap + new Vector3(2.2f, 1.6f, 2.6f); CamLook = ap + Vector3.up * 1f;
            yield return new WaitForSeconds(0.5f); yield return Shot("P_avatar");
            // wide landscape views
            CamPos = c.LanderPos + new Vector3(0, 60, -120); CamLook = c.LanderPos + new Vector3(0, 0, 60);
            yield return new WaitForSeconds(1f); yield return Shot("W_landscape");
            CamPos = World.I.Marks["forest"] + new Vector3(-20, 3, -10); CamLook = World.I.Marks["forest"] + new Vector3(20, 4, 20);
            yield return new WaitForSeconds(1f); yield return Shot("W_forest");
            c.Clock0.Value -= (0.75f - c.T01) * Colony.DayLen;
            yield return new WaitForSeconds(1.5f); yield return Shot("W_forest_night");
            CamPos = c.LanderPos + new Vector3(-40, 25, -32); CamLook = c.LanderPos;
            yield return new WaitForSeconds(0.5f); yield return Shot("W_base_night");
            c.Clock0.Value -= (1.15f - c.T01) * Colony.DayLen;
            CamPos = World.I.Marks["monolith"] + new Vector3(-30, 8, -20); CamLook = World.I.Marks["monolith"] + Vector3.up * 6f;
            yield return new WaitForSeconds(1f); yield return Shot("W_monolith");
            CamPos = World.I.Marks["mine1"] + new Vector3(0, 6, -25) + (World.LanderXZ - World.I.Marks["mine1"]).normalized * 5f; CamLook = World.I.Marks["mine1"] + Vector3.up * 3f;
            yield return new WaitForSeconds(1f); yield return Shot("W_cave");
            CamOverride = false;
            Log("GALLERY DONE");
            Application.Quit();
        }

        /// <summary>Opens every screen and photographs it (checks layout at the current window size).</summary>
        IEnumerator UiTest()
        {
            yield return new WaitForSeconds(2.5f);
            Ui.Status = "Online play isn't switched on yet: the project must be linked to Unity Cloud once (see README).\nUntil then: LAN HOST / LAN JOIN works on the same Wi-Fi (or over a VPN like Tailscale).";
            Ui.Open(Ui.Panel.Menu);
            yield return new WaitForSeconds(0.5f); yield return Shot("ui_menu");
            Ui.Status = "";
            Game.HostLocal(false, false);
            while (PlayerNet.Local == null || Colony.I == null) yield return null;
            yield return new WaitForSeconds(3f);
            var c = Colony.I; var me = PlayerNet.Local;
            yield return Shot("ui_hud");
            c.Give(R.Wood, 40); c.Give(R.Stone, 40); c.Give(R.Iron, 20); c.Data.Value += 30;
            c.Tech.Value |= (1UL << 1) | (1UL << 2) | (1UL << 3);
            foreach (var p in new[] { Ui.Panel.Build, Ui.Panel.Craft, Ui.Panel.Research, Ui.Panel.Uplink, Ui.Panel.Colony, Ui.Panel.Pause, Ui.Panel.Ending })
            {
                Ui.Open(p); yield return new WaitForSeconds(0.4f); yield return Shot("ui_" + p);
            }
            Ui.Close();
            Ui.ScanCard(Def.C_Glimmer); Ui.Radio("EARTH CONTROL", "Ghost Signal", Def.Quests[8].Text);
            yield return new WaitForSeconds(4f); yield return Shot("ui_cards");
            me.StartBuild(Def.B_Bench); yield return new WaitForSeconds(0.5f); yield return Shot("ui_buildghost"); me.CancelBuild();
            Ui.Ending(0, "Tester"); yield return new WaitForSeconds(0.5f); yield return Shot("ui_endingscreen");
            Log("UITEST DONE");
            Application.Quit();
        }

        IEnumerator Online()
        {
            yield return new WaitForSeconds(2f);
            Game.HostOnline(false);
            for (int i = 0; i < 20; i++) { yield return new WaitForSeconds(1f); Log("ONLINE status='" + Ui.Status.Replace("\n", " | ") + "' code='" + Game.Code + "' inGame=" + Game.InGame); if (Game.InGame || (Ui.Status.Length > 0 && !Ui.Status.EndsWith("..."))) break; }
            yield return Shot("online");
            Application.Quit();
        }

        IEnumerator Client(string ip)
        {
            yield return new WaitForSeconds(4f);
            Game.JoinIp(ip);
            float t = 0;
            while ((PlayerNet.Local == null || Colony.I == null) && t < 30f) { t += Time.deltaTime; yield return null; }
            if (PlayerNet.Local == null) { Log("CLIENT failed to connect: " + Ui.Status); yield break; }
            Log("CLIENT connected");
            int n = 0;
            while (true)
            {
                yield return new WaitForSeconds(5f);
                State("client" + n);
                if (n == 2 || n == 8) { var c = Colony.I; Look(c.LanderPos + Vector3.up * 2f); yield return new WaitForSeconds(0.3f); yield return Shot("client_view" + n); }
                n++;
            }
        }
    }
}
