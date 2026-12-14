using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>Everything only the local player runs: movement, camera, tools, building, survival.</summary>
    public partial class PlayerNet
    {
        public const int SlotTool = 0, SlotBlaster = 1, SlotMed = 2, SlotScan = 3;
        CharacterController cc; NetworkTransform nt;
        float yaw, pitch; Vector3 vel; bool thirdPerson; bool grounded; float stepDist;
        public float hp = 100f, o2 = 90f, jetFuel = 2.5f; float downT; float lowO2Beep;
        public int Slot; public bool InBubble; public int Zone;
        public float ScanProgress; public string Prompt = "", TargetInfo = ""; public float TargetHp = -1f; public float HoldProgress;
        public int BuildType = -1; GameObject ghost; float ghostYaw; public string GhostProblem; Vector3 ghostPos;
        public Rover Car;
        float useT, fireT, holdE, holdX, scanBeep; Hit target; RaycastHit aim; bool hasAim;
        Transform view; GameObject viewModel; int viewSlot = -1; LineRenderer beam; Light lamp; Transform muzzle;
        static float shakeAmt, shakeT; float bob; float hurtFlash; int lastZone = -1;
        const int IgnoreLayer = 2;
        int mask;
        public static bool ForceInput; // bot
        public static Vector2 BotMove; public static bool BotUse, BotScan; public static float BotYaw = float.NaN, BotPitch = float.NaN;

        void OwnerStart()
        {
            cc = GetComponent<CharacterController>();
            nt = GetComponent<NetworkTransform>();
            Art.Layer(gameObject, IgnoreLayer);
            mask = ~(1 << IgnoreLayer);
            NameV.Value = new Unity.Collections.FixedString32Bytes(Game.PlayerName);
            Suit.Value = (byte)Game.SuitIdx;
            HelloRpc(NameV.Value);
            var cam = Game.Cam;
            view = new GameObject("view").transform; view.SetParent(cam.transform, false);
            lamp = new GameObject("lamp").AddComponent<Light>(); lamp.transform.SetParent(cam.transform, false);
            lamp.type = LightType.Spot; lamp.spotAngle = 65f; lamp.range = 24f; lamp.intensity = (3.2f) * Art.LM; lamp.color = new Color(1f, 0.95f, 0.88f); lamp.shadows = LightShadows.None; Art.HD(lamp, false);
            beam = new GameObject("beam").AddComponent<LineRenderer>(); beam.transform.SetParent(transform);
            beam.sharedMaterial = Art.Particle; beam.positionCount = 2; beam.widthMultiplier = 0.05f; beam.enabled = false; beam.gameObject.layer = IgnoreLayer;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var lp = Colony.I != null ? Colony.I.LanderPos : World.LanderXZ;
            float a = Random.Range(0f, Mathf.PI * 2f);
            var p = lp + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 9f; p.y = World.I.Ground(p.x, p.z) + 0.2f;
            yaw = Mathf.Atan2(lp.x - p.x, lp.z - p.z) * Mathf.Rad2Deg + 180f;
            Teleport(p);
            o2 = GearV.Value.O2Max;
            BuildAvatar();
            Ui.OnLocalSpawn();
        }

        void OwnerStop()
        {
            if (view != null) Destroy(view.gameObject);
            if (lamp != null) Destroy(lamp.gameObject);
            if (ghost != null) Destroy(ghost);
        }

        public void Teleport(Vector3 p)
        {
            if (cc != null) cc.enabled = false;
            transform.position = p;
            if (nt != null && IsSpawned) nt.Teleport(p, Quaternion.Euler(0, yaw, 0), transform.localScale);
            if (cc != null) cc.enabled = true;
            vel = Vector3.zero;
        }

        public static void Shake(float amount, float time) { shakeAmt = Mathf.Max(shakeAmt, amount); shakeT = Mathf.Max(shakeT, time); }
        public static void ShakeNear(Vector3 p, float amount, float radius)
        {
            if (Local == null) return;
            float k = 1f - (Local.transform.position - p).magnitude / radius;
            if (k > 0f) Shake(amount * k, 0.35f);
        }
        /// <summary>Shockwaves push the astronaut (owner side).</summary>
        public void Knock(Vector3 impulse) { if (IsOwner && !Down.Value) vel += impulse; }

        // walking into loose props shoves them (they keep their own physics)
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!IsOwner) return;
            var rb = hit.collider.attachedRigidbody;
            if (rb == null || rb.isKinematic || hit.moveDirection.y < -0.3f) return;
            var push = new Vector3(hit.moveDirection.x, 0.1f, hit.moveDirection.z);
            rb.AddForceAtPosition(push * Mathf.Clamp(new Vector3(vel.x, 0, vel.z).magnitude, 1f, 9f) * 40f, hit.point, ForceMode.Force);
        }

        bool Key(KeyCode k) => !Ui.Blocking && Input.GetKey(k);
        bool KeyDown(KeyCode k) => !Ui.Blocking && Input.GetKeyDown(k);

        void Update()
        {
            if (!IsOwner || !IsSpawned) return;
            var c = Colony.I; if (c == null) return;
            float dt = Time.deltaTime;
            Zone = World.ZoneOf(transform.position);
            if (Zone != lastZone) ZoneChanged();
            if (Down.Value) DownUpdate(dt);
            else if (Sleeping.Value) { if (KeyDown(KeyCode.W) || KeyDown(KeyCode.Space) || KeyDown(KeyCode.Escape)) WakeUp(); }
            else if (Car != null) { Look(dt); }
            else
            {
                Look(dt);
                Move(dt);
                Aim();
                if (BuildType >= 0) BuildMode(); else Tools(dt);
                Hotkeys();
            }
            Survival(dt);
            byte hpB = (byte)Mathf.Clamp(Mathf.RoundToInt(hp), 0, 100); if (HpV.Value != hpB) HpV.Value = hpB;
            byte o2B = (byte)Mathf.Clamp(Mathf.RoundToInt(o2 / GearV.Value.O2Max * 100f), 0, 100); if (O2V.Value != o2B) O2V.Value = o2B;
            if (Sky.I != null) Sky.I.Hurt(Mathf.Max(hurtFlash, hp < 30 ? 0.35f + Mathf.Sin(Time.time * 4f) * 0.15f : 0f));
            hurtFlash = Mathf.Max(0, hurtFlash - dt * 2f);
        }

        void ZoneChanged()
        {
            if (lastZone > 0) World.I.SetMineLights(World.I.Mines[lastZone - 1], false);
            if (Zone > 0) World.I.SetMineLights(World.I.Mines[Zone - 1], true);
            lastZone = Zone;
        }

        // ------------------------------------------------------------------ movement
        void Look(float dt)
        {
            if (!float.IsNaN(BotYaw)) { yaw = BotYaw; pitch = float.IsNaN(BotPitch) ? pitch : BotPitch; }
            if (Ui.Blocking) return;
            // arrow keys look around (no mouse needed)
            float kx = (Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            float ky = (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            yaw += kx * 130f * Game.Sens * 0.5f * dt;
            pitch = Mathf.Clamp(pitch - ky * 90f * Game.Sens * 0.5f * dt, -85f, 85f);
            float s = Game.Sens;
            yaw += Input.GetAxisRaw("Mouse X") * s;
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * s, -85f, 85f);
        }

        void Move(float dt)
        {
            if (cc == null || !cc.enabled) return;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector2 mv = new Vector2((Key(KeyCode.D) ? 1 : 0) - (Key(KeyCode.A) ? 1 : 0), (Key(KeyCode.W) ? 1 : 0) - (Key(KeyCode.S) ? 1 : 0));
            if (ForceInput) mv = BotMove;
            bool sprint = Key(KeyCode.LeftShift) && mv.y > 0;
            var wish = (transform.forward * mv.y + transform.right * mv.x);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            float speed = sprint ? 8.6f : 5.2f;
            bool water = transform.position.y < World.WaterY - 0.9f && Zone == 0;
            if (water) speed *= 0.55f;
            var hv = new Vector3(vel.x, 0, vel.z);
            hv = Vector3.Lerp(hv, wish * speed, dt * (grounded ? 12f : 2.5f));
            grounded = cc.isGrounded;
            var g = GearV.Value;
            if (grounded)
            {
                if (vel.y < -0.5f) vel.y = -1.5f;
                jetFuel = Mathf.Min(2.6f, jetFuel + dt * 1.2f);
                if (KeyDown(KeyCode.Space)) { vel.y = 6.4f; grounded = false; Sfx.At("step", transform.position, 0.6f, 0.7f); }
            }
            else
            {
                vel.y -= Phys.Gravity * 1.3f * dt;
                if (g.Jet > 0 && Key(KeyCode.Space) && jetFuel > 0f && vel.y < 4f)
                {
                    vel.y += 26f * dt; vel.y = Mathf.Min(vel.y, 6.5f); jetFuel -= dt;
                    Fx.Burst(transform.position + Vector3.up * 0.9f - transform.forward * 0.35f, new Color(0.5f, 0.85f, 1f), 2, 1.5f, 0.18f, -0.5f, 0.35f, true);
                    Sfx.SetLoop("jet", 0.5f, 1.2f);
                }
                else Sfx.SetLoop(null, 0f);
            }
            if (water) vel.y = Mathf.Max(vel.y, -1f) + (Key(KeyCode.Space) ? 8f * dt : 2f * dt);
            vel.x = hv.x; vel.z = hv.z;
            float fallSpeed = vel.y; bool wasGrounded = grounded;
            cc.Move(vel * dt);
            // a hard landing hurts, even in low gravity
            if (!wasGrounded && cc.isGrounded && fallSpeed < -13f)
            {
                int dmg = Mathf.RoundToInt((-fallSpeed - 13f) * 6f);
                OwnerHurt(dmg, transform.position + Vector3.down);
                Fx.Smoke(transform.position, new Color(0.6f, 0.6f, 0.65f, 0.5f), 10, 0.8f, 0.4f);
            }
            else if (!wasGrounded && cc.isGrounded && fallSpeed < -6f) Fx.Smoke(transform.position, new Color(0.65f, 0.65f, 0.7f, 0.35f), 5, 0.6f, 0.3f);
            // footsteps + anim
            float flat = hv.magnitude;
            if (grounded && flat > 0.5f) { stepDist += flat * dt; if (stepDist > (sprint ? 2.6f : 2f)) { stepDist = 0; Sfx.At("step", transform.position, 0.5f, Random.Range(0.8f, 1.2f)); } }
            bob += flat * dt * 1.6f;
            byte st = !grounded ? (byte)3 : flat > 6f ? (byte)2 : flat > 0.5f ? (byte)1 : (byte)0;
            if (UsingTool.Value && Slot == SlotTool) st = flat > 0.5f ? st : (byte)4;
            if (Input.GetKey(KeyCode.G) && !Ui.Blocking && flat < 0.5f) st = 8;
            if (AnimSt.Value != st) AnimSt.Value = st;
            // safety: fell through the world
            float gy = World.I.Ground(transform.position);
            if (transform.position.y < gy - 4f) Teleport(new Vector3(transform.position.x, gy + 1f, transform.position.z));
        }

        void Hotkeys()
        {
            var g = GearV.Value;
            if (KeyDown(KeyCode.Alpha1)) Slot = SlotTool;
            if (KeyDown(KeyCode.Alpha2)) { if (g.Blaster > 0) Slot = SlotBlaster; else Ui.Toast("Craft a Stun Blaster at the Crafting Bench", new Color(1f, 0.7f, 0.5f)); }
            if (KeyDown(KeyCode.Alpha3)) Slot = SlotMed;
            float sc = Ui.Blocking ? 0 : Input.mouseScrollDelta.y;
            if (sc != 0) { Slot = (Slot + (sc < 0 ? 1 : 2)) % 3; if (Slot == SlotBlaster && g.Blaster == 0) Slot = (Slot + (sc < 0 ? 1 : 2)) % 3; }
            if (KeyDown(KeyCode.V)) { thirdPerson = !thirdPerson; BuildAvatar(); }
            if (KeyDown(KeyCode.L)) LampOn.Value = !LampOn.Value;
            if (KeyDown(KeyCode.B)) Ui.Open(Ui.Panel.Build);
            if (KeyDown(KeyCode.Tab)) Ui.Open(Ui.Panel.Colony);
            byte showSlot = ScanProgress > 0f ? (byte)SlotScan : (byte)Slot;
            if (SlotV.Value != showSlot) SlotV.Value = showSlot;
        }

        // ------------------------------------------------------------------ aiming + tools
        void Aim()
        {
            var cam = Game.Cam;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (thirdPerson) ray.origin += ray.direction * 4.2f;
            hasAim = Physics.Raycast(ray, out aim, 120f, mask, QueryTriggerInteraction.Collide);
            target = hasAim ? aim.collider.GetComponentInParent<Hit>() : null;
            Prompt = ""; TargetInfo = ""; TargetHp = -1f;
            if (target == null) return;
            var c = Colony.I; float dist = aim.distance;
            switch (target.Type)
            {
                case Hit.T.Node:
                {
                    var n = World.I.Nodes[target.Id];
                    if (!n.Alive || dist > 30f) { target = null; return; }
                    TargetInfo = n.D.Name; TargetHp = n.Hp / (float)n.D.Hp;
                    if (n.Kind == NodeKind.Terminal) { TargetHp = -1; Prompt = dist < 5f ? "[E] Read ARK-1 log" : ""; break; }
                    int tier = n.D.Tool == 0 ? GearV.Value.Cutter : GearV.Value.Drill;
                    if (tier < n.D.Tier) Prompt = "Needs " + (n.D.Tool == 0 ? "Plasma Cutter" : "Drill") + " Mk " + (n.D.Tier == 2 ? "II" : "III") + " (craft it at the bench)";
                    else if (dist < 6.5f) Prompt = Slot == SlotTool ? "[hold F / click] " + (n.D.Tool == 0 ? "Cut" : "Drill") + "  ·  " + n.D.Amount + " " + Def.RName[(int)n.D.Res] : "[1] Equip Multitool";
                    break;
                }
                case Hit.T.Building:
                {
                    if (!c.FindBuild(target.Id, out var b)) break;
                    var d = Def.Builds[b.Type];
                    TargetInfo = d.Name + (b.Broken ? "  (WRECKED)" : ""); TargetHp = b.Hp / (float)d.Hp;
                    if (dist > 9f) break;
                    if (b.Broken) Prompt = "[hold E] Repair (2 Stone, 2 Iron)";
                    else Prompt = b.Type switch
                    {
                        Def.B_Lander => "[E] Deposit backpack (" + PackUsed + "/" + GearV.Value.PackCap + ")",
                        Def.B_Silo => "[E] Deposit backpack (" + PackUsed + "/" + GearV.Value.PackCap + ")",
                        Def.B_Bench => "[E] Craft gear",
                        Def.B_Lab => "[E] Research",
                        Def.B_Uplink => "[E] Earth Uplink: transmit & order supplies",
                        Def.B_Hab => c.IsNight ? "[E] Sleep until morning" : "Habitat (sleep here at night)",
                        Def.B_Beacon => (c.Flags.Value & (Colony.F_Harmony | Colony.F_Extract)) == 0 ? "[E] Choose the message" : "The beacon is transmitting",
                        _ => d.Desc
                    };
                    if (!b.Broken && b.Hp < d.Hp) Prompt += "   [hold E] Repair";
                    if (b.Type != Def.B_Lander && b.Type != Def.B_Beacon) Prompt += "   [hold X] Recycle";
                    break;
                }
                case Hit.T.Portal:
                {
                    if (dist > 7f) break;
                    int id = target.Id;
                    if (id < 10)
                    {
                        TargetInfo = World.MineNames[id];
                        Prompt = id == 2 && (c.Flags.Value & Colony.F_Rift) == 0 ? "Sealed by rubble. Something deep below is sleeping..." : "[E] Descend into " + World.MineNames[id];
                    }
                    else { TargetInfo = "Surface lift"; Prompt = "[E] Return to the surface"; }
                    break;
                }
                case Hit.T.Creature:
                {
                    if (!c.CViews.TryGetValue((ushort)target.Id, out var cv) || cv == null) break;
                    bool known = (c.Dex.Value & (1u << cv.Type)) != 0;
                    TargetInfo = cv.Type == Def.C_Bot ? "Worker Bot" : known ? cv.D.Name + (cv.Thief ? " (THIEF!)" : cv.Friend ? " (friend)" : "") : "Unknown lifeform";
                    TargetHp = cv.Hp;
                    if (cv.Type == Def.C_Bot) break;
                    Prompt = known ? "" : "[hold Q] Scan";
                    if (cv.D.Friend && !cv.Friend && dist < 6f) Prompt += (Prompt.Length > 0 ? "   " : "") + "[E] Offer food";
                    break;
                }
                case Hit.T.Player:
                {
                    var p = ByClient((ulong)target.Id);
                    if (p == null) break;
                    TargetInfo = p.Name; TargetHp = p.HpV.Value / 100f;
                    if (p.Down.Value && dist < 4f) Prompt = "[hold E] Revive " + p.Name;
                    break;
                }
                case Hit.T.Rover:
                    TargetInfo = "Rover"; if (dist < 6f) Prompt = "[E] Drive";
                    break;
            }
        }

        void Tools(float dt)
        {
            var c = Colony.I; var g = GearV.Value;
            bool lmb = !Ui.Blocking && (Input.GetMouseButton(0) || Input.GetKey(KeyCode.F) || (ForceInput && BotUse));
            bool rmb = !Ui.Blocking && (Input.GetMouseButton(1) || Input.GetKey(KeyCode.Q) || (ForceInput && BotScan));
            bool using_ = false;
            useT -= dt; fireT -= dt;

            // scanner (right mouse, any slot)
            if (rmb && target != null && target.Type == Hit.T.Creature && c.CViews.TryGetValue((ushort)target.Id, out var cv) && cv != null && cv.Type != Def.C_Bot)
            {
                float range = g.Scanner >= 2 ? 45f : 24f;
                if (aim.distance < range)
                {
                    ScanProgress += dt / (g.Scanner >= 2 ? 1f : 2f);
                    scanBeep -= dt; if (scanBeep <= 0) { scanBeep = 1f; Sfx.Ui("scan", 0.4f); }
                    Fx.Beam(muzzle != null ? muzzle.position : Game.Cam.transform.position, aim.point, new Color(0.3f, 0.9f, 1f, 0.7f), 0.03f, 0.05f);
                    if (ScanProgress >= 1f) { ScanProgress = 0f; c.ScanRpc(cv.Type); Ui.ScanCard(cv.Type); Sfx.Ui("scandone"); }
                }
                else { Prompt = "Too far to scan"; ScanProgress = Mathf.Max(0, ScanProgress - dt); }
            }
            else ScanProgress = Mathf.Max(0, ScanProgress - dt * 2f);

            if (Slot == SlotTool && lmb && hasAim && target != null)
            {
                if (target.Type == Hit.T.Node && aim.distance < 6.5f)
                {
                    var n = World.I.Nodes[target.Id];
                    int tier = n.D.Tool == 0 ? g.Cutter : g.Drill;
                    if (n.Alive && n.Kind != NodeKind.Terminal && tier >= n.D.Tier)
                    {
                        using_ = true;
                        if (useT <= 0f)
                        {
                            useT = tier >= 3 ? 0.22f : tier == 2 ? 0.32f : 0.48f;
                            if (PackFree <= 0) { Ui.Toast("Backpack full! Deposit at the Lander (E)", new Color(1f, 0.6f, 0.4f)); useT = 1.2f; }
                            else c.HitNodeRpc(n.Id, 1, tier);
                            Sfx.At(n.D.Tool == 0 ? "chop" : "drill", aim.point, 0.7f);
                            Fx.Burst(aim.point, Def.RColor[(int)n.D.Res], 4, 3f, 0.12f, 1f, 0.5f);
                        }
                    }
                }
                else if (target.Type == Hit.T.Creature && aim.distance < 4f && useT <= 0f)
                {
                    useT = 0.6f; using_ = true; c.HitCreatureRpc((ushort)target.Id, 6); Sfx.At("chop", aim.point, 0.6f, 1.3f);
                }
            }
            if (Slot == SlotBlaster && g.Blaster > 0 && lmb && fireT <= 0f)
            {
                fireT = g.Blaster >= 2 ? 0.22f : 0.38f;
                var from = muzzle != null ? muzzle.position : Game.Cam.transform.position;
                var to = hasAim ? aim.point : Game.Cam.transform.position + Game.Cam.transform.forward * 80f;
                Fx.Beam(from, to, new Color(0.4f, 0.9f, 1f) * 3f, 0.08f, 0.1f);
                Fx.Burst(to, new Color(0.4f, 0.9f, 1f), 6, 3f, 0.12f, 0.2f, 0.4f, true);
                Sfx.Ui("laser", 0.6f, Random.Range(0.95f, 1.1f));
                ShotRpc(from, to);
                if (target != null && target.Type == Hit.T.Creature) c.HitCreatureRpc((ushort)target.Id, g.Blaster >= 2 ? 22 : 11);
                kick = 1f;
            }
            if (Slot == SlotMed && (KeyDown(KeyCode.Mouse0) || KeyDown(KeyCode.F)))
            {
                if (g.Medkits == 0) Ui.Toast("No medkits. Craft them (needs Hydroponics).", new Color(1f, 0.6f, 0.4f));
                else if (hp >= 99f) Ui.Toast("Already at full health", new Color(0.8f, 0.9f, 1f));
                else UseMedkitRpc();
            }
            if (UsingTool.Value != using_) UsingTool.Value = using_;
            if (using_) { AimAt.Value = aim.point; }
            beam.enabled = using_;
            if (using_ && muzzle != null)
            {
                beam.SetPosition(0, muzzle.position); beam.SetPosition(1, aim.point);
                var n = target != null && target.Type == Hit.T.Node ? World.I.Nodes[target.Id] : null;
                var col = n != null && n.D.Tool == 1 ? new Color(0.4f, 0.9f, 1f) : new Color(1f, 0.55f, 0.2f);
                beam.startColor = col * 3f; beam.endColor = col * 2f; beam.widthMultiplier = 0.035f + Mathf.Sin(Time.time * 40f) * 0.012f;
                Sfx.SetLoop(n != null && n.D.Tool == 1 ? "drill" : "drill", 0.35f, n != null && n.D.Tool == 1 ? 0.8f : 1.3f);
            }
            else if (!(GearV.Value.Jet > 0 && Key(KeyCode.Space) && !grounded)) Sfx.SetLoop(null, 0f);

            // interaction
            bool e = Key(KeyCode.E) || (ForceInput && BotInteract);
            bool eDown = KeyDown(KeyCode.E) || (ForceInput && BotInteract && !botEPrev);
            botEPrev = ForceInput && BotInteract;
            HoldProgress = 0f;
            if (target != null && hasAim)
            {
                switch (target.Type)
                {
                    case Hit.T.Building:
                        if (aim.distance > 9f || !c.FindBuild(target.Id, out var b)) break;
                        if (eDown && !b.Broken) Use(b);
                        if ((b.Broken || b.Hp < Def.Builds[b.Type].Hp) && e && !Ui.Blocking) { holdE += dt; HoldProgress = Mathf.Clamp01((holdE - 0.3f) / 1.2f); if (holdE > 1.5f) { holdE = 0; c.RepairRpc(b.Id); } }
                        if (Key(KeyCode.X) && b.Type != Def.B_Lander && b.Type != Def.B_Beacon) { holdX += dt; HoldProgress = holdX / 2f; if (holdX > 2f) { holdX = 0; c.RecycleRpc(b.Id); } }
                        else holdX = 0;
                        break;
                    case Hit.T.Portal:
                        if (eDown && aim.distance < 7f) Portal(target.Id);
                        break;
                    case Hit.T.Node:
                        if (eDown && aim.distance < 5f && World.I.Nodes[target.Id].Kind == NodeKind.Terminal) c.HitNodeRpc(target.Id, 1, 9);
                        break;
                    case Hit.T.Creature:
                        if (eDown && aim.distance < 6f) c.FeedRpc((ushort)target.Id);
                        break;
                    case Hit.T.Player:
                    {
                        var p = ByClient((ulong)target.Id);
                        if (p != null && p.Down.Value && e && aim.distance < 4f) { holdE += dt; HoldProgress = holdE / 2f; if (holdE > 2f) { holdE = 0; ReviveOtherRpc(p.OwnerClientId); } }
                        break;
                    }
                    case Hit.T.Rover:
                        if (eDown && aim.distance < 6f) target.GetComponentInParent<Rover>()?.RequestDrive();
                        break;
                }
            }
            if (!e) holdE = 0f;
        }
        public static bool BotInteract; bool botEPrev; float kick; int buildStartFrame; public static int BuildCancelFrame;

        void Use(BState b)
        {
            var c = Colony.I;
            switch (b.Type)
            {
                case Def.B_Lander:
                case Def.B_Silo:
                    if (PackUsed > 0) { DepositRpc(); Sfx.Ui("deposit"); } else Ui.Toast("Backpack is empty. Go gather!", new Color(0.8f, 0.9f, 1f));
                    break;
                case Def.B_Bench: Ui.Open(Ui.Panel.Craft); break;
                case Def.B_Lab: Ui.Open(Ui.Panel.Research); break;
                case Def.B_Uplink: Ui.Open(Ui.Panel.Uplink); break;
                case Def.B_Hab:
                    if (!c.IsNight) { Ui.Toast("You can only sleep at night", new Color(0.8f, 0.9f, 1f)); break; }
                    Sleeping.Value = true; AnimSt.Value = 9; sleepSpot = transform.position;
                    Teleport(b.Pos + Vector3.up * 0.3f);
                    c.SleepCheckRpc();
                    Ui.Toast("Zzz... (everyone must sleep to skip the night. Press W to get up)", new Color(0.7f, 0.7f, 1f));
                    break;
                case Def.B_Beacon:
                    if ((c.Flags.Value & (Colony.F_Harmony | Colony.F_Extract)) == 0) Ui.Open(Ui.Panel.Ending);
                    break;
            }
        }
        Vector3 sleepSpot;

        void WakeUp()
        {
            Sleeping.Value = false; AnimSt.Value = 0;
            Teleport(sleepSpot + Vector3.up * 0.3f);
        }

        public void Portal(int id)
        {
            var c = Colony.I;
            if (id < 10)
            {
                if (id == 2 && (c.Flags.Value & Colony.F_Rift) == 0) { Ui.Toast("The Rift is sealed by rubble.", new Color(1f, 0.7f, 0.5f)); return; }
                var m = World.I.Mines[id];
                Teleport(m.Spawn + new Vector3(4f, 0.4f, 0));
                yaw = 90f;
                Ui.Banner(m.Name.ToUpper(), id == 0 ? "Iron and copper veins. Mind the Cyclopods." : id == 1 ? "Dark, cold, glittering. The Rockjaws guard the crystals." : "The heart of Veyra. Xenite, relics... and the Hive Mother.");
                Sfx.Ui("whoosh", 0.6f, 0.7f);
            }
            else
            {
                int mi = id - 10;
                var mk = World.I.Marks["mine" + mi];
                var dir = (World.LanderXZ - mk); dir.y = 0; dir.Normalize();
                var p = mk + dir * 6f; p.y = World.I.Ground(p.x, p.z) + 0.4f;
                Teleport(p);
                yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                Sfx.Ui("whoosh", 0.6f, 1.2f);
            }
        }

        // ------------------------------------------------------------------ build mode
        public void StartBuild(int type)
        {
            BuildType = type; ghostYaw = yaw + 180f; buildStartFrame = Time.frameCount;
            if (ghost != null) Destroy(ghost);
            ghost = new GameObject("ghost");
            var look = Art.Spawn(Def.Builds[type].Model, Def.Builds[type].Height, Color.white, default, ghost.transform, false, Def.Builds[type].Radius * 2.2f);
            foreach (var r in look.GetComponentsInChildren<Renderer>())
            {
                var ms = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < ms.Length; i++) ms[i] = Art.Clear(new Color(0.3f, 1f, 0.5f, 0.4f), 0.5f);
                r.sharedMaterials = ms; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Art.Layer(ghost, IgnoreLayer);
            var ring = new GameObject("ring").AddComponent<LineRenderer>(); ring.transform.SetParent(ghost.transform, false);
            ring.useWorldSpace = false; ring.loop = true; ring.positionCount = 40; ring.widthMultiplier = 0.08f; ring.sharedMaterial = Art.Particle;
            float rr = Def.Builds[type].Radius;
            for (int i = 0; i < 40; i++) { float a = i / 40f * Mathf.PI * 2; ring.SetPosition(i, new Vector3(Mathf.Cos(a) * rr, 0.15f, Mathf.Sin(a) * rr)); }
        }

        void BuildMode()
        {
            var c = Colony.I;
            if (ghost == null) { BuildType = -1; return; }
            var cam = Game.Cam.transform;
            Vector3 p;
            if (hasAim && aim.distance < 32f) p = aim.point; else p = transform.position + transform.forward * 10f;
            p.y = World.I.Ground(p.x, p.z);
            ghostPos = Vector3.Lerp(ghostPos, p, (ghostPos - p).sqrMagnitude > 25f ? 1f : 0.5f);
            if (KeyDown(KeyCode.R) || (!Ui.Blocking && Input.mouseScrollDelta.y != 0)) ghostYaw += 45f * (Input.mouseScrollDelta.y < 0 ? -1 : 1);
            ghost.transform.position = ghostPos; ghost.transform.rotation = Quaternion.Euler(0, ghostYaw, 0);
            GhostProblem = Colony.PlaceProblem(BuildType, ghostPos, c);
            var col = GhostProblem == null ? new Color(0.3f, 1f, 0.5f, 0.45f) : new Color(1f, 0.3f, 0.3f, 0.45f);
            foreach (var r in ghost.GetComponentsInChildren<Renderer>()) { if (r is LineRenderer lr) { lr.startColor = lr.endColor = col * 2f; continue; } foreach (var m in r.sharedMaterials) m.SetColor("_BaseColor", col); }
            Prompt = GhostProblem == null ? "[F / click] Build " + Def.Builds[BuildType].Name + "   [R] Rotate   [Q / Esc] Cancel" : GhostProblem + "   [Q / Esc] Cancel";
            TargetInfo = Def.Builds[BuildType].Name + "  —  " + Def.CostText(Def.Builds[BuildType].Cost);
            bool place = KeyDown(KeyCode.Mouse0) || KeyDown(KeyCode.F) || KeyDown(KeyCode.Return);
            if (place && Time.frameCount - buildStartFrame > 2)
            {
                if (GhostProblem == null) { c.PlaceRpc((byte)BuildType, ghostPos, ghostYaw); CancelBuild(); }
                else { Sfx.Ui("hurt", 0.3f, 2f); Ui.Toast(GhostProblem, Ui.Warn); }
            }
            else if (KeyDown(KeyCode.Mouse1) || KeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape)) { CancelBuild(); BuildCancelFrame = Time.frameCount; }
        }

        public void CancelBuild() { BuildType = -1; if (ghost != null) Destroy(ghost); ghost = null; }

        // ------------------------------------------------------------------ survival
        void Survival(float dt)
        {
            var c = Colony.I; var g = GearV.Value;
            float max = g.O2Max;
            c.O2At(transform.position, out InBubble);
            if (Car != null || Sleeping.Value) InBubble = true;
            if (Zone > 0 && (World.I.Mines[Zone - 1].Exit - transform.position).magnitude < 7f) InBubble = true; // the lift has an air pocket
            if (Down.Value) return;
            if (InBubble)
            {
                o2 = Mathf.Min(max, o2 + 30f * dt);
                if (hp < 100f) hp = Mathf.Min(100f, hp + 2.5f * dt);
            }
            else
            {
                float drain = 1f * (Key(KeyCode.LeftShift) ? 1.35f : 1f) * (c.Event == Ev.Spores ? 2f : 1f) * (Zone > 0 ? 1.2f : 1f);
                o2 = Mathf.Max(0f, o2 - drain * dt);
            }
            if (o2 <= 0f) { hp -= 8f * dt; hurtFlash = 0.4f; }
            if (o2 / max < 0.25f && !InBubble) { lowO2Beep -= dt; if (lowO2Beep <= 0) { lowO2Beep = o2 <= 0 ? 0.6f : 1.6f; Sfx.Ui("click", 1f, 0.6f); } }
            if (hp <= 0f) GoDown();
        }

        void OwnerHurt(int dmg, Vector3 from)
        {
            if (Down.Value || Sleeping.Value) return;
            hp -= dmg; hurtFlash = 1f;
            Shake(0.25f, 0.25f);
            Sfx.Ui("hurt", 0.8f);
            var push = transform.position - from; push.y = 0; vel += push.normalized * 5f + Vector3.up * 2f;
            if (hp <= 0f) GoDown();
        }

        void GoDown()
        {
            hp = 0f; Down.Value = true; AnimSt.Value = 6; UsingTool.Value = false; beam.enabled = false;
            downT = All.Count > 1 ? 35f : 6f;
            CancelBuild();
            Ui.Toast(All.Count > 1 ? "You are down! A crewmate can revive you (hold E)." : "Your suit failed...", new Color(1f, 0.4f, 0.4f));
            Colony.I.ToastRpc(Name + " is down!" + (All.Count > 1 ? " Revive them!" : ""), new Color(1f, 0.45f, 0.4f), 2);
        }

        void DownUpdate(float dt)
        {
            downT -= dt;
            Prompt = "Respawn in " + Mathf.CeilToInt(downT) + "s" + (All.Count > 1 ? "  (wait for a revive)" : "");
            o2 = Mathf.Max(o2, 10f);
            if (downT > 0f) return;
            DropPackRpc();
            var c = Colony.I; Vector3 spot = c.LanderPos + new Vector3(5f, 0, 5f);
            float best = float.MaxValue;
            foreach (var b in c.Builds) if (b.Type == Def.B_Hab && !b.Broken) { float d = (b.Pos - transform.position).sqrMagnitude; if (d < best) { best = d; spot = b.Pos + new Vector3(3.5f, 0, 0); } }
            spot.y = World.I.Ground(spot.x, spot.z) + 0.3f;
            Teleport(spot);
            hp = 70f; o2 = GearV.Value.O2Max; Down.Value = false; AnimSt.Value = 0;
            Ui.Toast("Emergency respawn. Your backpack was lost.", new Color(1f, 0.7f, 0.5f));
        }

        // ------------------------------------------------------------------ camera + view model
        void OwnerLate()
        {
            var cam = Game.Cam; if (cam == null) return;
            float dt = Time.deltaTime;
            Vector3 shake = Vector3.zero;
            if (shakeT > 0f) { shakeT -= dt; shake = Random.insideUnitSphere * shakeAmt * Mathf.Clamp01(shakeT * 2f); } else shakeAmt = 0;
            if (Car != null)
            {
                var ct = Car.transform;
                var want = ct.position - Quaternion.Euler(0, yaw, 0) * Vector3.forward * 9f + Vector3.up * 4f;
                cam.transform.position = Vector3.Lerp(cam.transform.position, want, dt * 8f) + shake;
                cam.transform.rotation = Quaternion.LookRotation(ct.position + Vector3.up * 1.5f - cam.transform.position);
                if (view != null) view.gameObject.SetActive(false);
                lamp.enabled = false;
                return;
            }
            var head = transform.position + Vector3.up * (Down.Value ? 0.4f : Sleeping.Value ? 1.0f : 1.62f);
            float bobY = grounded ? Mathf.Sin(bob * 2f) * 0.04f : 0f;
            var rot = Quaternion.Euler(pitch, yaw, Down.Value ? 25f : 0f);
            if (thirdPerson)
            {
                var back = rot * Vector3.back * 4.2f + Vector3.up * 0.5f;
                if (Physics.Raycast(head, back.normalized, out var hit, back.magnitude, mask, QueryTriggerInteraction.Ignore)) back = back.normalized * (hit.distance - 0.2f);
                cam.transform.position = head + back + shake;
            }
            else cam.transform.position = head + Vector3.up * bobY + shake;
            cam.transform.rotation = rot;
            // view model
            bool showView = !thirdPerson && !Down.Value && !Sleeping.Value && BuildType < 0;
            view.gameObject.SetActive(showView);
            int vs = ScanProgress > 0 ? SlotScan : Slot;
            if (vs != viewSlot) MakeViewModel(vs);
            if (viewModel != null)
            {
                kick = Mathf.Max(0, kick - dt * 8f);
                float sway = UsingTool.Value ? Mathf.Sin(Time.time * 50f) * 0.004f : 0f;
                view.localPosition = new Vector3(Mathf.Sin(bob) * 0.012f, Mathf.Sin(bob * 2f) * 0.01f + sway, -kick * 0.06f);
                view.localRotation = Quaternion.Euler(-kick * 8f, 0, 0);
            }
            bool dark = (Sky.I != null && Sky.I.Night > 0.25f) || Zone > 0;
            lamp.enabled = LampOn.Value && dark;
            lamp.range = GearV.Value.Lamp >= 2 ? 40f : 24f; lamp.spotAngle = GearV.Value.Lamp >= 2 ? 80f : 62f; lamp.intensity = (GearV.Value.Lamp >= 2 ? 8f : 5f) * Art.LM;
            lamp.transform.localPosition = new Vector3(0.05f, 0.12f, 0.75f); // in front of the held tool so it never floods it
            var ap = Sfx.I != null ? Sfx.I.transform : null;
            Sfx.Ambience(Sky.I != null ? Sky.I.Night : 0f, Sky.I != null ? Sky.I.Wind : 0.3f, Zone > 0);
            if (Game.Listener != null) Game.Listener.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
        }

        void MakeViewModel(int slot)
        {
            viewSlot = slot;
            if (viewModel != null) Destroy(viewModel);
            string m; float size; Vector3 pos; Vector3 rot; Color tint = Color.white; Color glow = default;
            switch (slot)
            {
                case SlotTool: m = "PH/Drill_01"; size = 0.2f; pos = new Vector3(0.24f, -0.25f, 0.5f); rot = new Vector3(0, 180, 0); break;
                case SlotBlaster: m = "K/Gun_Pistol"; size = 0.26f; pos = new Vector3(0.22f, -0.2f, 0.4f); rot = new Vector3(0, -90, 0); tint = new Color(0.8f, 0.95f, 1f); glow = new Color(0.2f, 0.7f, 1f) * 0.5f; break;
                case SlotMed: m = "K/Prop_HealthPack"; size = 0.22f; pos = new Vector3(0.22f, -0.22f, 0.45f); rot = new Vector3(-10, 20, 0); break;
                default: m = "S/PickupKeyCard"; size = 0.2f; pos = new Vector3(0.2f, -0.18f, 0.42f); rot = new Vector3(-20, 180, 0); glow = new Color(0.2f, 0.9f, 1f) * 1.2f; break;
            }
            var holder = new GameObject("vm"); holder.transform.SetParent(view, false); holder.transform.localPosition = pos; holder.transform.localRotation = Quaternion.Euler(rot);
            var model = Art.Spawn(m, 0f, tint, glow, holder.transform);
            // scale by longest side
            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (longest > 0.0001f) model.transform.localScale *= size / longest;
            }
            foreach (var r in model.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            Art.Layer(holder, IgnoreLayer);
            viewModel = holder;
            muzzle = new GameObject("muzzle").transform; muzzle.SetParent(view, false);
            muzzle.localPosition = pos + new Vector3(-0.03f, 0.04f, size * 0.5f);
        }

        // ------------------------------------------------------------------ vehicle
        public void EnterCar(Rover r) { Car = r; if (cc != null) cc.enabled = false; CancelBuild(); beam.enabled = false; UsingTool.Value = false; AnimSt.Value = 7; Driving = true; }
        public void ExitCar(Vector3 at) { Car = null; Driving = false; Teleport(at); AnimSt.Value = 0; }
        public float Yaw => yaw;
    }
}
