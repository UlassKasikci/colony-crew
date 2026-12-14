using System;
using UnityEngine;
using UnityEngine.UI;

namespace ColonyCrew
{
    public partial class Ui
    {
        RectTransform endingBox;
        static string joinCode = "", joinIp = "127.0.0.1";
        public static string Status = "";
        Text statusText;

        static readonly Vector2 C = new Vector2(0.5f, 0.5f), TL = new Vector2(0, 1), TR = new Vector2(1, 1), BL = Vector2.zero;

        InputField Field(Transform p, string value, string placeholder, Vector2 pos, Vector2 size, Action<string> changed, int limit = 24)
        {
            var bg = Box(p, new Color(0.02f, 0.04f, 0.07f, 0.95f), TL, TL, TL, pos, size);
            bg.raycastTarget = true;
            var f = bg.gameObject.AddComponent<InputField>();
            var txt = Label(bg.transform, value, 26, Ink, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, C, Vector2.zero, new Vector2(-28, 0));
            txt.supportRichText = false; txt.raycastTarget = false;
            var ph = Label(bg.transform, placeholder, 26, new Color(0.5f, 0.55f, 0.6f), TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, C, Vector2.zero, new Vector2(-28, 0), FontStyle.Italic);
            f.textComponent = txt; f.placeholder = ph; f.text = value; f.characterLimit = limit;
            f.onValueChanged.AddListener(s => changed(s));
            return f;
        }

        void Rebuild()
        {
            foreach (Transform t in panelRoot) Destroy(t.gameObject);
            statusText = null;
            switch (Current)
            {
                case Panel.Menu: MenuPanel(); break;
                case Panel.Pause: PausePanel(); break;
                case Panel.Build: BuildPanel(); break;
                case Panel.Craft: CraftPanel(); break;
                case Panel.Research: ResearchPanel(); break;
                case Panel.Uplink: UplinkPanel(); break;
                case Panel.Colony: ColonyPanel(); break;
                case Panel.Ending: EndingChoice(); break;
            }
        }

        RectTransform Frame(string title, Vector2 size, string sub = "")
        {
            var dim = Box(panelRoot, new Color(0, 0, 0, 0.45f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero); dim.sprite = null; dim.raycastTarget = true;
            var f = Box(panelRoot, PanelBg, C, C, C, Vector2.zero, size).rectTransform;
            f.GetComponent<Image>().raycastTarget = true;
            Label(f, title, 38, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(30, -20), new Vector2(size.x - 200, 50), FontStyle.Bold);
            if (sub != "") Label(f, sub, 20, Accent, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(32, -68), new Vector2(size.x - 220, 30));
            Btn(f, "✕", Close, TR, TR, TR, new Vector2(-16, -16), new Vector2(56, 56), new Color(0.5f, 0.2f, 0.2f, 0.9f), 28);
            return f;
        }

        // ------------------------------------------------------------------ main menu
        void MenuPanel()
        {
            var f = R("menu", panelRoot, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero);
            var shade = Box(f, new Color(0.01f, 0.03f, 0.06f, 0.35f), Vector2.zero, new Vector2(0.48f, 1), Vector2.zero, Vector2.zero, Vector2.zero); shade.sprite = null;
            Label(f, "COLONY CREW", 104, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(80, -70), new Vector2(1000, 120), FontStyle.Bold);
            Label(f, "FIRST LIGHT ON VEYRA", 32, Accent, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(86, -185), new Vector2(900, 40), FontStyle.Bold);
            Label(f, "Earth sent you to build humanity's first colony on an alien world.\nChop, mine, build, research, meet the locals... and find out what happened to ARK-1.\nUp to 8 friends.", 21, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(86, -232), new Vector2(820, 100));

            Label(f, "YOUR NAME", 18, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(86, -350), new Vector2(300, 24), FontStyle.Bold);
            Field(f, Game.PlayerName, "Astronaut", new Vector2(80, -376), new Vector2(380, 56), s => { Game.PlayerName = string.IsNullOrWhiteSpace(s) ? "Astronaut" : s; Game.SavePrefs(); }, 16);
            Label(f, "SUIT", 18, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(486, -350), new Vector2(300, 24), FontStyle.Bold);
            for (int i = 0; i < Def.Suits.Length; i++)
            {
                int k = i;
                var b = Btn(f, Game.SuitIdx == i ? "●" : "", () => { Game.SuitIdx = k; Game.SavePrefs(); Rebuild(); }, TL, TL, TL, new Vector2(480 + (i % 4) * 58, -376 - (i / 4) * 58), new Vector2(50, 50), Def.Suits[i], 26);
            }

            bool hasSave = System.IO.File.Exists(Colony.SavePath);
            float y = -520;
            Label(f, "PLAY WITH FRIENDS (online)", 20, Gold, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(86, y + 30), new Vector2(600, 26), FontStyle.Bold);
            Btn(f, hasSave ? "HOST · CONTINUE COLONY" : "HOST ONLINE GAME", () => Game.HostOnline(hasSave), TL, TL, TL, new Vector2(80, y - 4), new Vector2(380, 64), new Color(0.15f, 0.55f, 0.45f, 0.95f), 24);
            if (hasSave) Btn(f, "HOST · NEW COLONY", () => Game.HostOnline(false), TL, TL, TL, new Vector2(470, y - 4), new Vector2(290, 64), new Color(0.2f, 0.35f, 0.45f, 0.95f), 22);
            y -= 80;
            Field(f, joinCode, "INVITE CODE", new Vector2(80, y), new Vector2(240, 64), s => joinCode = s.Trim().ToUpper(), 12);
            Btn(f, "JOIN", () => Game.JoinOnline(joinCode), TL, TL, TL, new Vector2(330, y), new Vector2(130, 64), new Color(0.2f, 0.45f, 0.7f, 0.95f), 24);
            y -= 96;
            Label(f, "SOLO / SAME NETWORK", 20, Gold, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(86, y + 30), new Vector2(600, 26), FontStyle.Bold);
            Btn(f, hasSave ? "SOLO · CONTINUE" : "PLAY SOLO", () => Game.HostLocal(hasSave, false), TL, TL, TL, new Vector2(80, y - 4), new Vector2(240, 60), new Color(0.3f, 0.35f, 0.55f, 0.95f), 22);
            Btn(f, "LAN HOST", () => Game.HostLocal(hasSave, true), TL, TL, TL, new Vector2(330, y - 4), new Vector2(170, 60), new Color(0.3f, 0.35f, 0.55f, 0.95f), 22);
            y -= 74;
            Field(f, joinIp, "IP address", new Vector2(80, y), new Vector2(240, 60), s => joinIp = s.Trim(), 40);
            Btn(f, "LAN JOIN", () => Game.JoinIp(joinIp), TL, TL, TL, new Vector2(330, y), new Vector2(170, 60), new Color(0.3f, 0.35f, 0.55f, 0.95f), 22);
            Btn(f, "QUIT", Application.Quit, BL, BL, BL, new Vector2(80, 40), new Vector2(160, 54), new Color(0.45f, 0.2f, 0.2f, 0.95f), 22);
            statusText = Label(f, Status, 22, Warn, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(86, y - 76), new Vector2(820, 90));

            var help = Box(f, new Color(0.03f, 0.06f, 0.1f, 0.75f), TR, TR, TR, new Vector2(-60, -330), new Vector2(560, 460)).rectTransform;
            Label(help, "HOW TO PLAY", 24, Gold, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(24, -18), new Vector2(500, 30), FontStyle.Bold);
            Label(help,
                "WASD move · SHIFT sprint · SPACE jump (hold: jetpack)\n" +
                "Look: trackpad/mouse or ARROW KEYS\n" +
                "hold F (or click): cut / drill / shoot\n" +
                "hold Q (or right-click): scan creatures\n" +
                "E interact · B build · TAB colony · 1-3 tools\n" +
                "V 3rd person · L headlamp · G wave · ESC pause\n\n" +
                "<color=#7fe0ff>Oxygen</color> only refills inside the blue bubble.\n" +
                "Carry resources back to the <b>Lander</b> to deposit.\n" +
                "Scan creatures and samples for <color=#7fe0ff>DATA</color> → research.\n" +
                "Nights bring Nightstalkers. Light and turrets keep them away.\n" +
                "Downed? A crewmate can revive you.\n\n" +
                "<color=#ffd25a>Online play:</color> the host shares the invite code.\n" +
                "(One-time setup: see README for Unity Cloud link.)",
                19, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(24, -60), new Vector2(512, 400));

            Label(f, "Settings", 18, Dim, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 104), new Vector2(400, 24), FontStyle.Bold);
            SettingButtons(f, new Vector2(1, 0), new Vector2(-60, 40));
        }

        void SettingButtons(Transform f, Vector2 anchor, Vector2 pos)
        {
            Btn(f, "Mouse " + Game.Sens.ToString("0.0") + "  −", () => { Game.Sens = Mathf.Max(0.3f, Game.Sens - 0.2f); Game.SavePrefs(); Rebuild(); }, anchor, anchor, anchor, pos + new Vector2(-330, 0), new Vector2(190, 50), CardBg, 19);
            Btn(f, "+", () => { Game.Sens = Mathf.Min(6f, Game.Sens + 0.2f); Game.SavePrefs(); Rebuild(); }, anchor, anchor, anchor, pos + new Vector2(-270, 0), new Vector2(50, 50), CardBg, 22);
            Btn(f, "Volume " + Mathf.RoundToInt(Sfx.Volume * 100) + "%", () => { Sfx.Volume = Sfx.Volume >= 1f ? 0f : Sfx.Volume + 0.2f; Game.SavePrefs(); Rebuild(); }, anchor, anchor, anchor, pos, new Vector2(200, 50), CardBg, 19);
        }

        void LateUpdate() { if (statusText != null) statusText.text = Status; }

        // ------------------------------------------------------------------ pause
        void PausePanel()
        {
            var f = Frame("PAUSED", new Vector2(760, 620), Game.Code != "" ? "Invite code: " + Game.Code + "   (friends: JOIN with this code)" : Game.IsHost ? "Hosting on this machine" : "Connected");
            float y = -130;
            Btn(f, "RESUME", Close, TL, TL, TL, new Vector2(40, y), new Vector2(680, 64), new Color(0.15f, 0.55f, 0.45f, 0.95f)); y -= 80;
            if (Game.Code != "") { Btn(f, "COPY INVITE CODE", () => { GUIUtility.systemCopyBuffer = Game.Code; Toast("Code copied: " + Game.Code, Gold); }, TL, TL, TL, new Vector2(40, y), new Vector2(680, 60), CardBg); y -= 76; }
            if (Game.IsHost) { Btn(f, "SAVE COLONY", () => { Colony.I?.Save(); Toast("Colony saved", Good); }, TL, TL, TL, new Vector2(40, y), new Vector2(680, 60), CardBg); y -= 76; }
            Btn(f, "LEAVE TO MENU" + (Game.IsHost ? " (saves)" : ""), Game.Leave, TL, TL, TL, new Vector2(40, y), new Vector2(680, 60), new Color(0.45f, 0.25f, 0.2f, 0.95f)); y -= 76;
            Btn(f, "QUIT GAME", () => { Colony.I?.Save(); Application.Quit(); }, TL, TL, TL, new Vector2(40, y), new Vector2(680, 60), new Color(0.5f, 0.2f, 0.2f, 0.95f));
            SettingButtons(f, new Vector2(1, 0), new Vector2(-40, 30));
        }

        // ------------------------------------------------------------------ build
        void BuildPanel()
        {
            var c = Colony.I; if (c == null) return;
            var f = Frame("BUILD", new Vector2(1500, 860), "Costs come out of colony storage. Power: " + c.PowerGen.Value + " made / " + c.PowerUse.Value + " used");
            int col = 0, row = 0;
            for (int t = 1; t < Def.Builds.Length; t++)
            {
                var d = Def.Builds[t];
                bool unlocked = c.Has(d.Research);
                bool afford = c.CanAfford(d.Cost);
                var pos = new Vector2(30 + col * 362, -110 - row * 182);
                var card = Box(f, unlocked ? CardBg : new Color(0.08f, 0.1f, 0.13f, 0.9f), TL, TL, TL, pos, new Vector2(350, 170));
                Label(card.transform, d.Name, 23, unlocked ? Ink : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(14, -10), new Vector2(330, 30), FontStyle.Bold);
                Label(card.transform, d.Desc, 16, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(14, -40), new Vector2(322, 60));
                string pw = d.Power > 0 ? "<color=#8fff9f>+" + d.Power + " pw</color>" : d.Power < 0 ? "<color=#ffb070>" + d.Power + " pw</color>" : "";
                Label(card.transform, unlocked ? CostRich(d.Cost, c) + "  " + pw : "<color=#ff9a80>Locked: " + Def.Tech[d.Research].Name + "</color>", 16, Ink, TextAnchor.LowerLeft, TL, TL, TL, new Vector2(14, -98), new Vector2(230, 64));
                if (unlocked)
                {
                    int k = t;
                    Btn(card.transform, "PLACE", () => { Close(); PlayerNet.Local?.StartBuild(k); }, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-10, 10), new Vector2(100, 46), afford ? new Color(0.15f, 0.55f, 0.45f, 0.95f) : new Color(0.3f, 0.3f, 0.35f, 0.9f), 20);
                }
                col++; if (col == 4) { col = 0; row++; }
            }
        }

        static string CostRich(int[] cost, Colony c)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < cost.Length; i++)
            {
                if (cost[i] <= 0) continue;
                bool ok = c.Res[i] >= cost[i];
                sb.Append(ok ? "<color=#cfe6ff>" : "<color=#ff8a70>").Append(cost[i]).Append(' ').Append(Def.RName[i]).Append("</color>  ");
            }
            return sb.Length == 0 ? "free" : sb.ToString();
        }

        // ------------------------------------------------------------------ craft
        void CraftPanel()
        {
            var c = Colony.I; var me = PlayerNet.Local; if (c == null || me == null) return;
            var g = me.GearV.Value;
            var f = Frame("CRAFTING BENCH", new Vector2(1400, 860), "Your gear: Cutter " + Roman(g.Cutter) + " · Drill " + Roman(g.Drill) + " · O2 Tank " + Roman(g.Tank) + " · Backpack " + Roman(g.Pack) + " · Blaster " + Roman(g.Blaster) + (g.Jet > 0 ? " · Jetpack" : "") + " · Lamp " + Roman(g.Lamp) + " · Scanner " + Roman(g.Scanner));
            int col = 0, row = 0;
            for (int i = 0; i < Def.Gear.Length; i++)
            {
                var d = Def.Gear[i];
                bool unlocked = c.Has(d.Research);
                bool owned = d.Slot != Def.G_Medkit && g.Get(d.Slot) >= d.Tier;
                bool prev = d.Slot == Def.G_Medkit || d.Tier <= 1 || g.Get(d.Slot) >= d.Tier - 1;
                var pos = new Vector2(30 + col * 452, -110 - row * 140);
                var card = Box(f, owned ? new Color(0.1f, 0.25f, 0.18f, 0.92f) : unlocked ? CardBg : new Color(0.08f, 0.1f, 0.13f, 0.9f), TL, TL, TL, pos, new Vector2(440, 128));
                Label(card.transform, d.Name + (owned ? "  <color=#8fff9f>✔</color>" : ""), 22, unlocked ? Ink : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(14, -8), new Vector2(420, 30), FontStyle.Bold);
                Label(card.transform, d.Desc, 16, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(14, -36), new Vector2(412, 40));
                Label(card.transform, unlocked ? CostRich(d.Cost, c) : "<color=#ff9a80>Locked: " + Def.Tech[d.Research].Name + "</color>", 16, Ink, TextAnchor.LowerLeft, TL, TL, TL, new Vector2(14, -86), new Vector2(300, 36));
                if (unlocked && !owned && prev)
                {
                    int k = i;
                    Btn(card.transform, "CRAFT", () => { me.CraftRpc(k); refreshT = 0.35f; }, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-10, 10), new Vector2(110, 44), c.CanAfford(d.Cost) ? new Color(0.6f, 0.45f, 0.15f, 0.95f) : new Color(0.3f, 0.3f, 0.35f, 0.9f), 20);
                }
                col++; if (col == 3) { col = 0; row++; }
            }
        }

        static string Roman(int t) => t switch { 0 => "—", 1 => "I", 2 => "II", 3 => "III", _ => t.ToString() };

        // ------------------------------------------------------------------ research
        void ResearchPanel()
        {
            var c = Colony.I; if (c == null) return;
            var f = Frame("RESEARCH LAB", new Vector2(1700, 820), "DATA available: " + c.Data.Value + "   ·   get DATA by scanning creatures (hold Q), analysing new samples, reading ARK-1 logs and completing Earth directives");
            for (int i = 0; i < Def.Tech.Length; i++)
            {
                var t = Def.Tech[i];
                bool done = c.Has(i);
                bool ready = true; foreach (var n in t.Need) if (!c.Has(n)) ready = false;
                var pos = new Vector2(30 + t.Col * 276, -120 - t.Row * 160);
                var card = Box(f, done ? new Color(0.1f, 0.3f, 0.35f, 0.95f) : ready ? CardBg : new Color(0.08f, 0.1f, 0.13f, 0.9f), TL, TL, TL, pos, new Vector2(262, 148));
                Label(card.transform, t.Name + (done ? " <color=#8fff9f>✔</color>" : ""), 20, ready || done ? Ink : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(12, -8), new Vector2(244, 28), FontStyle.Bold);
                Label(card.transform, t.Desc, 15, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(12, -36), new Vector2(240, 60));
                if (!done)
                {
                    string req = ready ? "<color=" + (c.Data.Value >= t.Data ? "#7fe0ff" : "#ff8a70") + ">" + t.Data + " DATA</color>" + (t.Relics > 0 ? "  <color=#ffd25a>" + t.Relics + " Relics</color>" : "") : "<color=#ff9a80>needs " + Def.Tech[t.Need[0]].Name + (t.Need.Length > 1 ? " +" : "") + "</color>";
                    Label(card.transform, req, 16, Ink, TextAnchor.LowerLeft, TL, TL, TL, new Vector2(12, -100), new Vector2(160, 40));
                    if (ready) { int k = i; Btn(card.transform, "RESEARCH", () => { c.ResearchRpc(k); refreshT = 0.35f; }, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-8, 8), new Vector2(118, 40), c.Data.Value >= t.Data ? new Color(0.15f, 0.45f, 0.65f, 0.95f) : new Color(0.3f, 0.3f, 0.35f, 0.9f), 17); }
                }
            }
        }

        // ------------------------------------------------------------------ uplink
        void UplinkPanel()
        {
            var c = Colony.I; if (c == null) return;
            var f = Frame("EARTH UPLINK", new Vector2(1200, 800), "Credits: " + c.Credits.Value + "   ·   Earth pays for every new discovery you transmit");
            uint pending = c.Dex.Value & ~c.Sent.Value;
            int sp = 0, sa = 0; for (int i = 0; i < 16; i++) if ((pending & (1u << i)) != 0) sp++; for (int i = 16; i < 32; i++) if ((pending & (1u << i)) != 0) sa++;
            var tx = Box(f, CardBg, TL, TL, TL, new Vector2(30, -110), new Vector2(1140, 120));
            Label(tx.transform, "TRANSMIT REPORT", 26, Gold, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(20, -12), new Vector2(600, 34), FontStyle.Bold);
            Label(tx.transform, "Untransmitted: " + sp + " species, " + sa + " material samples  →  ≈" + (sp * 8 + sa * 3 + 5) + " credits", 20, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(20, -54), new Vector2(800, 30));
            Btn(tx.transform, "TRANSMIT", () => { c.TransmitRpc(); refreshT = 0.4f; }, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(220, 70), new Color(0.15f, 0.45f, 0.7f, 0.95f), 24);
            Label(f, "SUPPLY DROPS FROM ORBIT", 22, Accent, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(34, -248), new Vector2(600, 30), FontStyle.Bold);
            for (int i = 0; i < Def.Shop.Length; i++)
            {
                var s = Def.Shop[i];
                var pos = new Vector2(30 + (i % 2) * 575, -290 - (i / 2) * 150);
                var card = Box(f, CardBg, TL, TL, TL, pos, new Vector2(560, 138));
                Label(card.transform, s.Name, 23, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(16, -10), new Vector2(400, 30), FontStyle.Bold);
                Label(card.transform, s.Desc, 17, Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(16, -44), new Vector2(380, 60));
                int k = i;
                Btn(card.transform, s.Price + " CR", () => { c.BuyRpc(k); refreshT = 0.4f; }, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(140, 60), c.Credits.Value >= s.Price ? new Color(0.6f, 0.45f, 0.15f, 0.95f) : new Color(0.3f, 0.3f, 0.35f, 0.9f), 22);
            }
        }

        // ------------------------------------------------------------------ colony / xenodex / logs
        void ColonyPanel()
        {
            var c = Colony.I; if (c == null) return;
            var f = Frame("COLONY", new Vector2(1600, 880), "Day " + c.Day + " · " + c.DexCount + " species known · " + CountLogs(c) + "/6 ARK-1 logs · " + c.Builds.Count + " structures");
            string[] tabs = { "XENODEX", "ARK-1 LOGS", "CONTROLS" };
            for (int i = 0; i < tabs.Length; i++) { int k = i; Btn(f, tabs[i], () => { colonyTab = k; Rebuild(); }, TL, TL, TL, new Vector2(30 + i * 210, -108), new Vector2(200, 50), colonyTab == i ? new Color(0.2f, 0.5f, 0.7f, 0.95f) : CardBg, 20); }
            if (colonyTab == 0)
            {
                int col = 0, row = 0;
                for (int t = 0; t < Def.Creatures.Length; t++)
                {
                    if (t == Def.C_Bot) continue;
                    var d = Def.Creatures[t];
                    bool known = (c.Dex.Value & (1u << t)) != 0;
                    bool friend = (c.Friends.Value & (1u << t)) != 0;
                    var card = Box(f, known ? CardBg : new Color(0.07f, 0.09f, 0.12f, 0.9f), TL, TL, TL, new Vector2(30 + col * 385, -176 - row * 172), new Vector2(375, 162));
                    Label(card.transform, known ? d.Name + (friend ? "  <color=#8fff9f>♥ friend</color>" : "") : "???", 21, known ? Good : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(12, -8), new Vector2(350, 28), FontStyle.Bold);
                    Label(card.transform, known ? "<i>" + d.Latin + "</i>\n" + d.Lore : "Unknown. Seen near: " + Hab(d.H), 14, known ? Ink : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(12, -36), new Vector2(352, 120));
                    col++; if (col == 4) { col = 0; row++; }
                }
            }
            else if (colonyTab == 1)
            {
                for (int i = 0; i < Def.Logs.Length; i++)
                {
                    var l = Def.Logs[i]; bool got = (c.Logs.Value & (1u << i)) != 0;
                    var card = Box(f, got ? CardBg : new Color(0.07f, 0.09f, 0.12f, 0.9f), TL, TL, TL, new Vector2(30 + (i % 2) * 775, -176 - (i / 2) * 220), new Vector2(760, 206));
                    Label(card.transform, got ? l.Title : "LOG " + (i + 1) + " — not found", 21, got ? Gold : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(14, -10), new Vector2(730, 28), FontStyle.Bold);
                    Label(card.transform, got ? l.Text : "Hint: " + LogHint(l.Where), 17, got ? Ink : Dim, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(14, -44), new Vector2(730, 150));
                }
            }
            else
            {
                Label(f,
                    "<b>MOVE</b>  WASD · SHIFT sprint · SPACE jump · hold SPACE in the air with a Jetpack to fly\n" +
                    "<b>LOOK</b>  move the trackpad / mouse, or use the ARROW KEYS (sensitivity in ESC menu)\n" +
                    "<b>USE TOOL</b>  hold F (or click) · 1 Multitool (cuts trees, drills rock) · 2 Stun Blaster · 3 Medkit\n" +
                    "<b>SCAN</b>  hold Q (or right-click) on any creature to log it in the Xenodex (+DATA)\n" +
                    "<b>USE</b>  E — deposit at the Lander, open benches, enter caves, feed creatures, revive crew (hold)\n" +
                    "<b>REPAIR</b>  hold E on a damaged building · <b>RECYCLE</b> hold X (50% refund)\n" +
                    "<b>BUILD</b>  B — pick a building, aim, R to rotate, F (or click) to place, Q to cancel\n" +
                    "<b>OTHER</b>  TAB colony · V first/third person · L headlamp · G wave · ESC pause/invite code\n\n" +
                    "<color=#7fe0ff>Survival tips</color>\n" +
                    "• Oxygen refills only inside the blue ring around the Lander and Oxygen Generators.\n" +
                    "• Night power: solar stops at night. Battery Banks and Bio Generators keep the lights on.\n" +
                    "• Nightstalkers flee from powered Floodlights. Turrets shoot anything hostile.\n" +
                    "• If every crew member sleeps in a Habitat Pod, the night is skipped.\n" +
                    "• Feed Glimmerkin 3 times (after Xenobiology) and they stop stealing — and bring gifts.",
                    21, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(40, -180), new Vector2(1500, 640));
            }
        }

        static int CountLogs(Colony c) { int n = 0; for (int i = 0; i < 6; i++) if ((c.Logs.Value & (1u << i)) != 0) n++; return n; }
        static string Hab(Habitat h) => h switch { Habitat.Forest => "the glowing forest", Habitat.Meadow => "the open meadows", Habitat.Lake => "the lake shore", Habitat.Rocks => "the western boulders", Habitat.IronMine => "Iron Hollow", Habitat.Grotto => "the Crystal Grotto", Habitat.Rift => "the Deep Rift", Habitat.Night => "the colony, at night", Habitat.Sky => "the sky above the highlands", _ => "?" };
        static string LogHint(string w) => w switch { "wreck" => "the crashed ship north-east", "mine0" => "deep in Iron Hollow", "mine1" => "deep in the Crystal Grotto", "lake" => "a supply pod on the lake shore", "mine2" => "beside the Hive Mother", "monolith" => "the monolith crater east", _ => "?" };

        // ------------------------------------------------------------------ ending
        void EndingChoice()
        {
            var c = Colony.I; if (c == null) return;
            var f = Frame("THE DEEP SPACE BEACON", new Vector2(1300, 640), "One message. Earth will hear it in eleven years. Choose for the whole crew.");
            var a = Box(f, new Color(0.08f, 0.25f, 0.22f, 0.95f), TL, TL, TL, new Vector2(30, -120), new Vector2(605, 480));
            Label(a.transform, "HARMONY", 34, Good, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(24, -18), new Vector2(560, 40), FontStyle.Bold);
            Label(a.transform, "\"Veyra is alive and it is not ours. Do not send the fleet.\"\n\nThe colony stays small and lives with the planet. Every creature becomes a friend of the colony.", 21, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(24, -74), new Vector2(560, 260));
            Btn(a.transform, "SEND: HARMONY", () => { c.EndingRpc(0); Close(); }, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(400, 70), new Color(0.15f, 0.55f, 0.45f, 0.95f), 24);
            var b = Box(f, new Color(0.28f, 0.14f, 0.08f, 0.95f), TL, TL, TL, new Vector2(665, -120), new Vector2(605, 480));
            Label(b.transform, "EXTRACTION", 34, Gold, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(24, -18), new Vector2(560, 40), FontStyle.Bold);
            Label(b.transform, "\"Xenite confirmed. Directive Nine accepted. Send the fleet.\"\n\nEarth gets its fuel. Your crew gets rich. Veyra... will remember.", 21, Ink, TextAnchor.UpperLeft, TL, TL, TL, new Vector2(24, -74), new Vector2(560, 260));
            Btn(b.transform, "SEND: EXTRACTION", () => { c.EndingRpc(1); Close(); }, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(400, 70), new Color(0.6f, 0.4f, 0.12f, 0.95f), 24);
        }

        void ShowEnding(int choice, string who)
        {
            if (endingBox != null) Destroy(endingBox.gameObject);
            endingOpen = true;
            endingBox = Box(root, new Color(0.01f, 0.02f, 0.04f, 0.94f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero).rectTransform;
            endingBox.GetComponent<Image>().sprite = null; endingBox.GetComponent<Image>().raycastTarget = true;
            var c = Colony.I;
            Label(endingBox, choice == 0 ? "HARMONY" : "EXTRACTION", 96, choice == 0 ? Good : Gold, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.75f), new Vector2(0.5f, 0.75f), C, Vector2.zero, new Vector2(1400, 120), FontStyle.Bold);
            string story = choice == 0
                ? "The beacon sings across the dark. Eleven years later Earth receives one sentence — and the fleet never comes.\nThe Glimmerkin gather around the lander that night, humming an old Earth song Varga used to sing.\nVeyra has a new crew now. It has always had one."
                : "The beacon burns bright. Somewhere far away a fleet of extraction ships powers up.\nThe forest goes quiet. The Glimmerkin stop visiting. The Rift hums one low note, and then nothing.\nYou did your job. Earth will call you heroes.";
            Label(endingBox, story, 26, Ink, TextAnchor.UpperCenter, new Vector2(0.5f, 0.6f), new Vector2(0.5f, 0.6f), new Vector2(0.5f, 1), Vector2.zero, new Vector2(1300, 260));
            Label(endingBox, "Message sent by " + who + " on day " + (c != null ? c.Day : 0) + " · " + (c != null ? c.DexCount : 0) + " species catalogued · " + (c != null ? c.Builds.Count : 0) + " structures built", 22, Dim, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.3f), new Vector2(0.5f, 0.3f), C, Vector2.zero, new Vector2(1300, 40));
            Btn(endingBox, "KEEP PLAYING", () => { endingOpen = false; Destroy(endingBox.gameObject); }, new Vector2(0.5f, 0.18f), new Vector2(0.5f, 0.18f), C, Vector2.zero, new Vector2(360, 72), new Color(0.15f, 0.45f, 0.6f, 0.95f), 26);
            Sfx.Ui("quest");
        }
    }
}
