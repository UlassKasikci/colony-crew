using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ColonyCrew
{
    /// <summary>All UI, built in code with uGUI: menu, HUD, panels, toasts, radio, scan cards, ending.</summary>
    public partial class Ui : MonoBehaviour
    {
        public enum Panel { None, Menu, Pause, Build, Craft, Research, Uplink, Colony, Ending }
        public static Ui I;
        public static Panel Current = Panel.Menu;
        public static bool Blocking => Current != Panel.None || (I != null && I.endingOpen);
        static Font font; static Sprite round, roundSmall;
        Canvas canvas; RectTransform root, hud, panelRoot, toastRoot, popRoot, markRoot, plateRoot;
        Text dayText, eventText, powerText, questFrom, questTitle, questText, questProg, targetText, promptText, packText, hpText, o2Text, crewText, codeText, bannerTitle, bannerSub;
        Image hpFill, o2Fill, jetFill, targetHp, targetHpBg, holdFill, scanFill, hurt, fade, crosshair;
        RectTransform radioBox; Text radioFrom, radioTitle, radioText; string radioFull = ""; float radioT, radioHide;
        RectTransform scanBox; Text scanTitle, scanText; float scanHide;
        CanvasGroup bannerGroup; float bannerT;
        readonly Text[] resTexts = new Text[Def.ResCount];
        readonly Image[] slotImgs = new Image[3]; readonly Text[] slotTexts = new Text[3];
        Text markText; RectTransform markIcon;
        readonly List<(Text t, float until)> toasts = new List<(Text, float)>();
        readonly List<(Text t, float t0)> pops = new List<(Text, float)>();
        readonly Dictionary<ulong, Text> plates = new Dictionary<ulong, Text>();
        float refreshT; bool endingOpen; int colonyTab;
        public static readonly Color Ink = new Color(0.92f, 0.96f, 1f), Dim = new Color(0.6f, 0.68f, 0.78f), Accent = new Color(0.35f, 0.9f, 1f), Warn = new Color(1f, 0.55f, 0.4f), Good = new Color(0.55f, 1f, 0.65f), Gold = new Color(1f, 0.82f, 0.35f);
        public static readonly Color PanelBg = new Color(0.05f, 0.08f, 0.13f, 0.88f), CardBg = new Color(0.12f, 0.17f, 0.25f, 0.92f);

        public static void Build()
        {
            var g = new GameObject("UI"); DontDestroyOnLoad(g);
            I = g.AddComponent<Ui>();
            I.Make();
        }

        // ------------------------------------------------------------------ toolkit
        static Sprite RoundSprite(int size, int radius)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius))), dy = Mathf.Max(0, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01(radius - d + 0.5f));
            }
            t.SetPixels(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        public static RectTransform R(string n, Transform p, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var g = new GameObject(n, typeof(RectTransform)); g.transform.SetParent(p, false);
            var r = (RectTransform)g.transform; r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }

        public static Image Box(Transform p, Color c, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, bool small = false)
        {
            var r = R("box", p, aMin, aMax, pivot, pos, size);
            var i = r.gameObject.AddComponent<Image>(); i.sprite = small ? roundSmall : round; i.type = Image.Type.Sliced; i.color = c; i.raycastTarget = false;
            return i;
        }

        public static Text Label(Transform p, string s, int size, Color c, TextAnchor a, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 sz, FontStyle st = FontStyle.Normal)
        {
            var r = R("txt", p, aMin, aMax, pivot, pos, sz);
            var t = r.gameObject.AddComponent<Text>(); t.font = font; t.text = s; t.fontSize = size; t.color = c; t.alignment = a; t.fontStyle = st; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.supportRichText = true;
            var sh = r.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        public static Button Btn(Transform p, string s, Action onClick, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, Color? bg = null, int fs = 24)
        {
            var img = Box(p, bg ?? new Color(0.2f, 0.45f, 0.6f, 0.95f), aMin, aMax, pivot, pos, size);
            img.raycastTarget = true;
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f); cb.colorMultiplier = 1.2f; b.colors = cb;
            b.onClick.AddListener(() => { Sfx.Ui("click"); onClick?.Invoke(); });
            Label(img.transform, s, fs, Ink, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, FontStyle.Bold);
            return b;
        }

        static Image Bar(Transform p, Color c, Vector2 pos, Vector2 size, out Image fill)
        {
            var bg = Box(p, new Color(0, 0, 0, 0.55f), Vector2.zero, Vector2.zero, Vector2.zero, pos, size, true);
            fill = Box(bg.transform, c, Vector2.zero, new Vector2(1, 1), Vector2.zero, Vector2.zero, Vector2.zero, true);
            fill.type = Image.Type.Sliced;
            var fr = fill.rectTransform; fr.anchorMin = new Vector2(0, 0); fr.anchorMax = new Vector2(1, 1); fr.offsetMin = new Vector2(2, 2); fr.offsetMax = new Vector2(-2, -2);
            return bg;
        }

        static void SetFill(Image fill, float k)
        {
            var r = fill.rectTransform; r.anchorMax = new Vector2(Mathf.Clamp01(k), 1);
        }

        void Make()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            round = RoundSprite(64, 18); roundSmall = RoundSprite(32, 7);
            if (FindAnyObjectByType<EventSystem>() == null) { var es = new GameObject("EventSystem"); es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>(); DontDestroyOnLoad(es); }
            canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var sc = gameObject.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink; // the whole 1920x1080 layout always fits, on 16:10 Macs too
            gameObject.AddComponent<GraphicRaycaster>();
            root = (RectTransform)transform;
            plateRoot = R("plates", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero);
            markRoot = R("marks", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero);
            hud = R("hud", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero);
            MakeHud();
            toastRoot = R("toasts", root, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-24, -40), new Vector2(620, 400));
            popRoot = R("pops", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 400));
            hurt = Box(root, new Color(0.8f, 0f, 0f, 0f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero); hurt.sprite = null;
            fade = Box(root, new Color(0, 0, 0, 0), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero); fade.sprite = null;
            panelRoot = R("panel", root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Vector2.zero);
            Open(Panel.Menu);
        }

        void MakeHud()
        {
            // top-left: clock, event, power
            var tl = Box(hud, PanelBg, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -20), new Vector2(360, 120));
            dayText = Label(tl.transform, "", 30, Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(18, -10), new Vector2(-30, -10), FontStyle.Bold);
            powerText = Label(tl.transform, "", 21, Dim, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(18, -50), new Vector2(-30, -50));
            eventText = Label(hud, "", 26, Warn, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -150), new Vector2(560, 40), FontStyle.Bold);

            // top-centre: directive
            var q = Box(hud, PanelBg, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(720, 112));
            questFrom = Label(q.transform, "", 17, Accent, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(22, -8), new Vector2(-40, -10), FontStyle.Bold);
            questTitle = Label(q.transform, "", 27, Gold, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(22, -28), new Vector2(-180, -30), FontStyle.Bold);
            questProg = Label(q.transform, "", 24, Good, TextAnchor.UpperRight, Vector2.zero, Vector2.one, new Vector2(1, 1), new Vector2(-22, -30), new Vector2(-40, -30), FontStyle.Bold);
            questText = Label(q.transform, "", 18, Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(22, -64), new Vector2(-44, -64));

            // right: colony storage
            var rs = Box(hud, PanelBg, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -20), new Vector2(250, 40 + Def.ResCount * 27));
            Label(rs.transform, "COLONY STORAGE", 16, Accent, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(16, -8), new Vector2(-20, -10), FontStyle.Bold);
            for (int i = 0; i < Def.ResCount; i++)
            {
                var dot = Box(rs.transform, Def.RColor[i], new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -38 - i * 27), new Vector2(14, 14), true);
                resTexts[i] = Label(rs.transform, "", 19, Ink, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(38, -33 - i * 27), new Vector2(-50, 26));
            }
            crewText = Label(hud, "", 18, Ink, TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-22, -(70 + Def.ResCount * 27)), new Vector2(360, 300));
            codeText = Label(hud, "", 18, Gold, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-22, 20), new Vector2(500, 30), FontStyle.Bold);

            // bottom-left: vitals
            var bl = Box(hud, PanelBg, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(20, 20), new Vector2(400, 150));
            Label(bl.transform, "HEALTH", 15, Dim, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(18, 112), new Vector2(120, 22), FontStyle.Bold);
            Bar(bl.transform, Good, new Vector2(18, 92), new Vector2(300, 20), out hpFill);
            hpText = Label(bl.transform, "", 17, Ink, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(326, 92), new Vector2(70, 20));
            Label(bl.transform, "OXYGEN", 15, Dim, TextAnchor.UpperLeft, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(18, 64), new Vector2(200, 22), FontStyle.Bold);
            Bar(bl.transform, Accent, new Vector2(18, 44), new Vector2(300, 20), out o2Fill);
            o2Text = Label(bl.transform, "", 17, Ink, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(326, 44), new Vector2(70, 20));
            Bar(bl.transform, new Color(0.6f, 0.8f, 1f), new Vector2(18, 26), new Vector2(300, 8), out jetFill);
            packText = Label(bl.transform, "", 18, Ink, TextAnchor.LowerLeft, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(18, 0), new Vector2(380, 26));

            // bottom-centre: hotbar
            string[] slotName = { "1  MULTITOOL", "2  BLASTER", "3  MEDKIT" };
            for (int i = 0; i < 3; i++)
            {
                slotImgs[i] = Box(hud, CardBg, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2((i - 1) * 190, 20), new Vector2(180, 56));
                slotTexts[i] = Label(slotImgs[i].transform, slotName[i], 19, Ink, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, FontStyle.Bold);
            }
            Label(hud, "F / click use   ·   Q scan   ·   E interact   ·   B build   ·   TAB colony   ·   arrows look   ·   V camera   ·   L lamp", 16, Dim, TextAnchor.LowerCenter, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 82), new Vector2(1000, 24));

            // centre
            crosshair = Box(hud, new Color(1, 1, 1, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8, 8), true);
            targetText = Label(hud, "", 22, Ink, TextAnchor.LowerCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(800, 30), FontStyle.Bold);
            targetHpBg = Bar(hud, Warn, new Vector2(0, 0), new Vector2(160, 8), out targetHp);
            var tr = targetHpBg.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0.5f); tr.pivot = new Vector2(0.5f, 0); tr.anchoredPosition = new Vector2(0, 28);
            promptText = Label(hud, "", 21, Gold, TextAnchor.UpperCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(1000, 60), FontStyle.Bold);
            var hb = Bar(hud, Gold, Vector2.zero, new Vector2(200, 10), out holdFill); var hbr = hb.rectTransform; hbr.anchorMin = hbr.anchorMax = new Vector2(0.5f, 0.5f); hbr.pivot = new Vector2(0.5f, 1); hbr.anchoredPosition = new Vector2(0, -60);
            var sb = Bar(hud, Accent, Vector2.zero, new Vector2(240, 12), out scanFill); var sbr = sb.rectTransform; sbr.anchorMin = sbr.anchorMax = new Vector2(0.5f, 0.5f); sbr.pivot = new Vector2(0.5f, 1); sbr.anchoredPosition = new Vector2(0, -80);

            // radio message
            radioBox = Box(hud, new Color(0.04f, 0.1f, 0.12f, 0.92f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(20, 40), new Vector2(480, 230)).rectTransform;
            radioFrom = Label(radioBox, "", 17, Accent, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(20, -12), new Vector2(-40, -12), FontStyle.Bold);
            radioTitle = Label(radioBox, "", 25, Gold, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(20, -34), new Vector2(-40, -34), FontStyle.Bold);
            radioText = Label(radioBox, "", 19, Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(20, -70), new Vector2(-40, -80));
            radioBox.gameObject.SetActive(false);

            // scan card
            scanBox = Box(hud, new Color(0.03f, 0.12f, 0.14f, 0.94f), new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-20, 70), new Vector2(460, 230)).rectTransform;
            scanTitle = Label(scanBox, "", 26, Good, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(20, -14), new Vector2(-40, -14), FontStyle.Bold);
            scanText = Label(scanBox, "", 18, Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0, 1), new Vector2(20, -76), new Vector2(-40, -80));
            scanBox.gameObject.SetActive(false);

            // banner
            var bg = R("banner", hud, new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200, 140));
            bannerGroup = bg.gameObject.AddComponent<CanvasGroup>(); bannerGroup.alpha = 0;
            bannerTitle = Label(bg, "", 64, Ink, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(0, -60), FontStyle.Bold);
            bannerSub = Label(bg, "", 24, Accent, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(0, -90));

            // objective marker
            markIcon = Box(markRoot, Gold, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18), true).rectTransform;
            markIcon.localRotation = Quaternion.Euler(0, 0, 45);
            markText = Label(markRoot, "", 17, Gold, TextAnchor.UpperCenter, Vector2.zero, Vector2.zero, new Vector2(0.5f, 1), Vector2.zero, new Vector2(240, 40), FontStyle.Bold);
            hud.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ static API
        public static void Toast(string s, Color c)
        {
            if (I == null) return;
            var t = Label(I.toastRoot, s, 21, c, TextAnchor.MiddleRight, new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 30), FontStyle.Bold);
            I.toasts.Add((t, Time.time + 6f));
            if (I.toasts.Count > 9) { Destroy(I.toasts[0].t.gameObject); I.toasts.RemoveAt(0); }
        }

        public static void Pop(string s, Color c)
        {
            if (I == null) return;
            var t = Label(I.popRoot, s, 26, c, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(UnityEngine.Random.Range(-40, 40), 60), new Vector2(400, 34), FontStyle.Bold);
            I.pops.Add((t, Time.time));
        }

        public static void Radio(string from, string title, string text)
        {
            if (I == null) return;
            I.radioBox.gameObject.SetActive(true);
            I.radioFrom.text = "◉ INCOMING TRANSMISSION · " + from; I.radioTitle.text = title; I.radioFull = text; I.radioT = 0; I.radioHide = Time.time + 9f + text.Length * 0.035f;
            float h = 110 + Mathf.Ceil(text.Length / 46f) * 24; I.radioBox.sizeDelta = new Vector2(480, h);
        }

        public static void ScanCard(int type)
        {
            if (I == null) return;
            var d = Def.Creatures[type];
            I.scanBox.gameObject.SetActive(true);
            I.scanTitle.text = d.Name.ToUpper() + "\n<size=17><i>" + d.Latin + "</i></size>";
            I.scanText.text = d.Lore + "\n<color=#8fd8ff>" + (d.B == Behav.Hostile || d.B == Behav.Boss ? "DANGER: hostile" : d.B == Behav.Territorial ? "Territorial: keep your distance" : d.B == Behav.Neutral ? "Neutral: attacks if provoked" : "Harmless") + (d.Friend ? " · can be befriended with Food" : "") + "</color>";
            I.scanBox.sizeDelta = new Vector2(460, 120 + Mathf.Ceil(d.Lore.Length / 44f) * 23);
            I.scanHide = Time.time + 10f;
        }

        public static void Banner(string title, string sub)
        {
            if (I == null) return;
            I.bannerTitle.text = title; I.bannerSub.text = sub; I.bannerT = 4.5f;
        }

        public static void OnLocalSpawn()
        {
            if (I == null) return;
            Close();
            I.hud.gameObject.SetActive(true);
            Banner("VEYRA", "Day " + (Colony.I != null ? Colony.I.Day : 1) + " · " + (Game.Code != "" ? "Invite code: " + Game.Code : "Colony online"));
        }

        public static void Ending(int choice, string who)
        {
            if (I == null) return;
            I.ShowEnding(choice, who);
        }

        public static int OpenedFrame;
        public static void Open(Panel p)
        {
            if (I == null) return;
            OpenedFrame = Time.frameCount;
            if (PlayerNet.Local != null && p != Panel.None && p != Panel.Menu) PlayerNet.Local.CancelBuild();
            Current = p;
            I.Rebuild();
        }

        public static void Close() { Open(Panel.None); }

        // ------------------------------------------------------------------ frame
        void Update()
        {
            bool cursor = Blocking;
            Cursor.lockState = cursor ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = cursor;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (endingOpen) { }
                else if ((PlayerNet.Local != null && PlayerNet.Local.BuildType >= 0) || PlayerNet.BuildCancelFrame == Time.frameCount || OpenedFrame == Time.frameCount) { }
                else if (Current == Panel.None && Game.InGame) Open(Panel.Pause);
                else if (Current != Panel.Menu && Current != Panel.None) Close();
            }
            if (OpenedFrame != Time.frameCount)
            {
                if (Current == Panel.Colony && Input.GetKeyDown(KeyCode.Tab)) Close();
                else if (Current == Panel.Build && Input.GetKeyDown(KeyCode.B)) Close();
                else if (Current != Panel.None && Current != Panel.Menu && Current != Panel.Pause && Current != Panel.Ending && Input.GetKeyDown(KeyCode.E)) Close();
            }
            HudUpdate();
            refreshT -= Time.unscaledDeltaTime;
            if (refreshT <= 0f && Current != Panel.None && Current != Panel.Menu && !Input.GetMouseButton(0)) { refreshT = 1.5f; Rebuild(); }

            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                var (t, until) = toasts[i];
                float left = until - Time.time;
                if (left <= 0) { Destroy(t.gameObject); toasts.RemoveAt(i); continue; }
                var c = t.color; c.a = Mathf.Clamp01(left); t.color = c;
                t.rectTransform.anchoredPosition = Vector2.Lerp(t.rectTransform.anchoredPosition, new Vector2(0, (toasts.Count - 1 - i) * 34), Time.deltaTime * 10f);
            }
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var (t, t0) = pops[i]; float a = Time.time - t0;
                if (a > 1.4f) { Destroy(t.gameObject); pops.RemoveAt(i); continue; }
                t.rectTransform.anchoredPosition += Vector2.up * Time.deltaTime * 60f;
                var c = t.color; c.a = Mathf.Clamp01(1.4f - a); t.color = c;
            }
            if (radioBox.gameObject.activeSelf)
            {
                radioT += Time.deltaTime * 55f;
                radioText.text = radioFull.Substring(0, Mathf.Min(radioFull.Length, (int)radioT));
                if (Time.time > radioHide) radioBox.gameObject.SetActive(false);
            }
            if (scanBox.gameObject.activeSelf && Time.time > scanHide) scanBox.gameObject.SetActive(false);
            if (bannerT > 0) { bannerT -= Time.deltaTime; bannerGroup.alpha = Mathf.Clamp01(bannerT) * Mathf.Clamp01((4.5f - bannerT) * 2f); }
        }

        void HudUpdate()
        {
            var me = PlayerNet.Local; var c = Colony.I;
            bool show = me != null && c != null && Game.InGame;
            hud.gameObject.SetActive(show && !Blocking); // panels get the whole screen
            markRoot.gameObject.SetActive(show);
            plateRoot.gameObject.SetActive(show);
            float sleepFade = me != null && (me.Sleeping.Value || me.Down.Value) ? 0.55f : 0f;
            fade.color = new Color(0, 0, 0, Mathf.MoveTowards(fade.color.a, Current == Panel.Menu ? 0f : sleepFade, Time.deltaTime));
            if (!show) return;
            var g = me.GearV.Value;
            dayText.text = "DAY " + c.Day + "  ·  " + c.ClockText + (c.IsNight ? "  <color=#8aa0ff>☾</color>" : "  <color=#ffd877>☀</color>");
            int gen = c.PowerGen.Value, use = c.PowerUse.Value;
            powerText.text = "Power <color=" + (gen >= use ? "#8fff9f" : "#ff8a70") + ">" + gen + " / " + use + "</color>   <color=#ffd25a>" + c.Credits.Value + " CR</color>   <color=#7fe0ff>" + c.Data.Value + " DATA</color>";
            string ev = c.Event switch
            {
                Ev.Meteor => "☄ METEOR SHOWER " + Mathf.Max(0, Mathf.CeilToInt(c.EventLeft)) + "s",
                Ev.Spores => "✺ SPORE STORM " + Mathf.Max(0, Mathf.CeilToInt(c.EventLeft)) + "s — O2 drains x2",
                Ev.BloodMoon => "● BLOOD MOON — defend the colony!",
                Ev.Quake => "EARTHQUAKE!",
                _ => ""
            };
            if (me.Zone > 0) ev = (ev.Length > 0 ? ev + "\n" : "") + "<color=#b0c4ff>Underground: " + World.MineNames[me.Zone - 1] + "</color>";
            eventText.text = ev;

            var q = Def.Quests[Mathf.Clamp(c.Quest.Value, 0, Def.Quests.Length - 1)];
            questFrom.text = q.From + "  ·  DIRECTIVE " + (c.Quest.Value + 1) + "/" + (Def.Quests.Length - 1);
            questTitle.text = q.Title;
            questText.text = ShortGoal(q, c);
            questProg.text = QuestProgress(q, c);

            for (int i = 0; i < Def.ResCount; i++)
            {
                int cap = i == (int)ColonyCrew.R.Relic ? 0 : c.Cap;
                int v = c.Res[i];
                resTexts[i].text = Def.RName[i] + "  <b>" + v + "</b>" + (cap > 0 ? "<color=#7d8aa0>/" + cap + "</color>" : "");
            }
            var sbCrew = new System.Text.StringBuilder();
            foreach (var p in PlayerNet.All)
            {
                if (p == me) continue;
                sbCrew.Append(p.Down.Value ? "<color=#ff7a6a>✖ " : "<color=#cfe6ff>● ").Append(p.Name).Append("</color>  <color=#8fff9f>").Append(p.HpV.Value).Append("♥</color> <color=#7fe0ff>").Append(p.O2V.Value).Append("% O2</color>\n");
            }
            crewText.text = sbCrew.ToString();
            codeText.text = Game.Code != "" ? "INVITE CODE: " + Game.Code : "";

            float o2max = g.O2Max;
            SetFill(hpFill, me.hp / 100f); hpText.text = Mathf.CeilToInt(me.hp).ToString();
            SetFill(o2Fill, me.o2 / o2max); o2Text.text = Mathf.CeilToInt(me.o2 / o2max * 100f) + "%";
            o2Fill.color = me.o2 / o2max < 0.25f ? Color.Lerp(Warn, Accent, Mathf.PingPong(Time.time * 2, 1)) : Accent;
            SetFill(jetFill, g.Jet > 0 ? me.jetFuel / 2.6f : 0f);
            packText.text = "Backpack <b>" + me.PackUsed + "/" + g.PackCap + "</b>" + (me.InBubble ? "   <color=#7fe0ff>● in O2 bubble</color>" : "") + (g.Medkits > 0 ? "   ✚" + g.Medkits : "");
            for (int i = 0; i < 3; i++)
            {
                bool sel = me.Slot == i;
                slotImgs[i].color = sel ? new Color(0.2f, 0.55f, 0.75f, 0.95f) : CardBg;
                bool have = i != 1 || g.Blaster > 0;
                slotTexts[i].color = have ? Ink : new Color(0.5f, 0.55f, 0.6f);
            }
            slotTexts[2].text = "3  MEDKIT x" + g.Medkits;
            slotTexts[1].text = g.Blaster > 0 ? "2  BLASTER" + (g.Blaster >= 2 ? " II" : "") : "2  (no blaster)";

            targetText.text = me.TargetInfo;
            targetHpBg.gameObject.SetActive(me.TargetHp >= 0 && me.TargetHp < 0.999f);
            if (me.TargetHp >= 0) SetFill(targetHp, me.TargetHp);
            promptText.text = me.Prompt;
            holdFill.transform.parent.gameObject.SetActive(me.HoldProgress > 0.01f); SetFill(holdFill, me.HoldProgress);
            scanFill.transform.parent.gameObject.SetActive(me.ScanProgress > 0.01f); SetFill(scanFill, me.ScanProgress);
            crosshair.color = me.Prompt.StartsWith("[") ? Gold : new Color(1, 1, 1, 0.8f);

            Marker(q, c, me);
            Plates(me);
        }

        string ShortGoal(QDef q, Colony c)
        {
            string s = q.G switch
            {
                Goal.HaveRes => "Get " + q.N + " " + Def.RName[q.A] + " into colony storage",
                Goal.Build => "Build " + (q.N > 1 ? q.N + "x " : "a ") + Def.Builds[q.A].Name + "  (B)",
                Goal.Scan => "Scan " + q.N + " different species (hold Q on a creature)",
                Goal.Research => "Research " + Def.Tech[q.A].Name + " at the Research Lab",
                Goal.Visit => "Find the source of the signal (north-east forest)",
                Goal.SurviveNight => q.Title == "Blood Moon" ? "Survive the Blood Moon" : "Build Solar Arrays + a Floodlight, then survive the night",
                Goal.Transmit => "Build an Earth Uplink and transmit a report",
                Goal.Defeat => "Defeat the Rift Leviathan in the Deep Rift",
                Goal.Relics => "Bring " + q.N + " Relic Shards to storage (Deep Rift)",
                Goal.Beacon => c.Count(Def.B_Beacon, false) > 0 ? "Choose the beacon's message" : "Build the Deep Space Beacon",
                _ => q.Text
            };
            if (q.N == 99) s = "Fill the Xenodex (" + c.DexCount + " species) and grow the colony";
            return s;
        }

        string QuestProgress(QDef q, Colony c)
        {
            switch (q.G)
            {
                case Goal.HaveRes: case Goal.Build: case Goal.Scan: case Goal.Relics: return Mathf.Min(c.QuestProg.Value, q.N) + " / " + q.N;
                default: return "";
            }
        }

        void Marker(QDef q, Colony c, PlayerNet me)
        {
            Vector3? target = null; string label = "";
            if (!string.IsNullOrEmpty(q.Marker) && World.I.Marks.TryGetValue(q.Marker, out var m)) { target = m; label = q.Marker.StartsWith("mine") ? World.MineNames[q.Marker[4] - '0'] : q.Marker == "wreck" ? "Signal" : q.Marker == "forest" ? "Glow Forest" : q.Marker; }
            if (me.PackFree <= 0 || (me.o2 / me.GearV.Value.O2Max < 0.3f && !me.InBubble)) { target = c.LanderPos; label = me.PackFree <= 0 ? "Deposit at Lander" : "Oxygen!"; }
            if (me.Zone > 0)
            {
                var mine = World.I.Mines[me.Zone - 1];
                if (me.PackFree <= 0 || me.o2 / me.GearV.Value.O2Max < 0.35f) { target = mine.Exit; label = "Exit lift"; }
                else if (q.Marker != null && q.Marker.StartsWith("mine")) { target = null; }
            }
            if (target == null || (target.Value - me.transform.position).magnitude < 12f) { markIcon.gameObject.SetActive(false); markText.gameObject.SetActive(false); return; }
            if (World.ZoneOf(target.Value) != me.Zone) { markIcon.gameObject.SetActive(false); markText.gameObject.SetActive(false); return; }
            markIcon.gameObject.SetActive(true); markText.gameObject.SetActive(true);
            var cam = Game.Cam;
            var wp = target.Value + Vector3.up * 4f;
            var sp = cam.WorldToScreenPoint(wp);
            var scale = canvas.scaleFactor;
            Vector2 p = new Vector2(sp.x, sp.y) / scale;
            Vector2 size = new Vector2(Screen.width, Screen.height) / scale;
            if (sp.z < 0) { p = size - p; p.y = 40; }
            p.x = Mathf.Clamp(p.x, 40, size.x - 40); p.y = Mathf.Clamp(p.y, 60, size.y - 140);
            markIcon.anchoredPosition = p;
            markText.rectTransform.anchoredPosition = p + new Vector2(0, -14);
            markText.text = label + "\n" + Mathf.RoundToInt((target.Value - me.transform.position).magnitude) + " m";
        }

        void Plates(PlayerNet me)
        {
            var cam = Game.Cam; var scale = canvas.scaleFactor;
            var alive = new HashSet<ulong>();
            foreach (var p in PlayerNet.All)
            {
                if (p == me) continue;
                alive.Add(p.OwnerClientId);
                if (!plates.TryGetValue(p.OwnerClientId, out var t) || t == null)
                {
                    t = Label(plateRoot, "", 18, Ink, TextAnchor.LowerCenter, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0), Vector2.zero, new Vector2(300, 40), FontStyle.Bold);
                    plates[p.OwnerClientId] = t;
                }
                var sp = cam.WorldToScreenPoint(p.transform.position + Vector3.up * 2.2f);
                bool vis = sp.z > 0 && sp.z < 150f && World.ZoneOf(p.transform.position) == me.Zone;
                t.gameObject.SetActive(vis);
                if (!vis) continue;
                t.rectTransform.anchoredPosition = new Vector2(sp.x, sp.y) / scale;
                var col = Def.Suits[p.Suit.Value % Def.Suits.Length];
                t.text = "<color=#" + ColorUtility.ToHtmlStringRGB(col) + ">" + p.Name + "</color>" + (p.Down.Value ? "\n<color=#ff6a5a>DOWN — hold E to revive</color>" : p.Sleeping.Value ? " zzz" : "");
            }
            var dead = new List<ulong>();
            foreach (var kv in plates) if (!alive.Contains(kv.Key)) { if (kv.Value != null) Destroy(kv.Value.gameObject); dead.Add(kv.Key); }
            foreach (var d in dead) plates.Remove(d);
        }
    }
}
