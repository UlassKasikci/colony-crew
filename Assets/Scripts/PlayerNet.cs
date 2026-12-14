using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace ColonyCrew
{
    [Serializable]
    public struct Gear : INetworkSerializeByMemcpy, IEquatable<Gear>
    {
        public byte Cutter, Drill, Tank, Pack, Blaster, Jet, Lamp, Scanner, Medkits;
        public static Gear Start => new Gear { Cutter = 1, Drill = 1, Tank = 1, Pack = 1, Blaster = 0, Jet = 0, Lamp = 1, Scanner = 1, Medkits = 1 };
        public int Get(int slot) => slot switch { 0 => Cutter, 1 => Drill, 2 => Tank, 3 => Pack, 4 => Blaster, 5 => Jet, 6 => Lamp, 7 => Scanner, _ => Medkits };
        public void Set(int slot, int v)
        {
            byte b = (byte)v;
            switch (slot) { case 0: Cutter = b; break; case 1: Drill = b; break; case 2: Tank = b; break; case 3: Pack = b; break; case 4: Blaster = b; break; case 5: Jet = b; break; case 6: Lamp = b; break; case 7: Scanner = b; break; default: Medkits = b; break; }
        }
        public bool Equals(Gear o) => Cutter == o.Cutter && Drill == o.Drill && Tank == o.Tank && Pack == o.Pack && Blaster == o.Blaster && Jet == o.Jet && Lamp == o.Lamp && Scanner == o.Scanner && Medkits == o.Medkits;
        public float O2Max => Tank >= 3 ? 240f : Tank == 2 ? 150f : 90f;
        public int PackCap => Pack >= 3 ? 100 : Pack == 2 ? 60 : 30;
    }

    /// <summary>One crew member. The owner simulates movement, oxygen and tools; everyone else sees an animated astronaut.</summary>
    public partial class PlayerNet : NetworkBehaviour
    {
        public static readonly List<PlayerNet> All = new List<PlayerNet>();
        public static PlayerNet Local;
        public static PlayerNet ByClient(ulong id) { foreach (var p in All) if (p.OwnerClientId == id) return p; return null; }

        public readonly NetworkVariable<Gear> GearV = new NetworkVariable<Gear>(Gear.Start);
        public NetworkList<int> Pack;
        public readonly NetworkVariable<FixedString32Bytes> NameV = new NetworkVariable<FixedString32Bytes>("", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> Suit = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> AnimSt = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> SlotV = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> Down = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> Sleeping = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> LampOn = new NetworkVariable<bool>(true, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> HpV = new NetworkVariable<byte>(100, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> O2V = new NetworkVariable<byte>(100, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> UsingTool = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> AimAt = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public string Name => NameV.Value.ToString();
        public bool Driving;
        public int PackUsed { get { int n = 0; for (int i = 0; i < Pack.Count; i++) n += Pack[i]; return n; } }
        public int PackFree => GearV.Value.PackCap - PackUsed;

        // avatar (everyone)
        GameObject avatar; Anim anim; Light headLamp; Transform toolHold; GameObject avatarTool; int avatarToolSlot = -1; LineRenderer remoteBeam;

        void Awake() { Pack = new NetworkList<int>(); }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer) { for (int i = 0; i < Def.ResCount; i++) Pack.Add(0); }
            BuildAvatar();
            Suit.OnValueChanged += (a, b) => BuildAvatar();
            if (IsOwner)
            {
                Local = this;
                OwnerStart();
            }
            else
            {
                GetComponent<CharacterController>().enabled = false;
                var cap = gameObject.AddComponent<CapsuleCollider>(); cap.isTrigger = true; cap.radius = 0.5f; cap.height = 1.8f; cap.center = Vector3.up * 0.9f;
                var h = gameObject.AddComponent<Hit>(); h.Type = Hit.T.Player; h.Id = (int)OwnerClientId;
            }
            if (IsServer && !IsOwner) Colony.I?.ToastRpc("A crew member is landing...", new Color(0.7f, 0.9f, 1f));
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (Local == this) { Local = null; OwnerStop(); }
        }

        // ------------------------------------------------------------------ server-side API
        public int AddPack(R r, int n)
        {
            if (!IsServer) return 0;
            int add = Mathf.Clamp(PackFree, 0, n);
            if (add > 0) Pack[(int)r] += add;
            if (add > 0) GotRpc((byte)r, add);
            if (add < n) TellRpc("Backpack full!", 1);
            return add;
        }

        [Rpc(SendTo.Owner)]
        void GotRpc(byte r, int n)
        {
            Ui.Pop("+" + n + " " + Def.RName[r], Def.RColor[r]);
            Sfx.Ui("pickup", 0.6f, 1f + UnityEngine.Random.Range(-0.05f, 0.1f));
        }

        [Rpc(SendTo.Owner)]
        public void TellRpc(string text, byte kind)
        {
            var c = kind == 1 ? new Color(1f, 0.55f, 0.4f) : kind == 2 ? new Color(0.6f, 1f, 0.7f) : new Color(0.8f, 0.9f, 1f);
            Ui.Toast(text, c);
            Sfx.Ui(kind == 1 ? "hurt" : kind == 2 ? "deposit" : "click", kind == 1 ? 0.25f : 0.7f, kind == 1 ? 2f : 1f);
        }

        [Rpc(SendTo.Owner)]
        public void HurtRpc(int dmg, Vector3 from) => OwnerHurt(dmg, from);

        [Rpc(SendTo.Owner)]
        public void SporedRpc() { o2 = Mathf.Max(0, o2 - 25f); Ui.Toast("Spores clogged your filters! -25 O2", new Color(0.8f, 0.5f, 1f)); Sky.I?.Hurt(0.5f); }

        [Rpc(SendTo.Owner)]
        public void WakeRpc() { if (Sleeping.Value) WakeUp(); }

        [Rpc(SendTo.Owner)]
        public void ReviveRpc(string by)
        {
            if (!Down.Value) return;
            Down.Value = false; hp = 45f; downT = 0f;
            Ui.Toast(by + " revived you!", new Color(0.6f, 1f, 0.7f));
            Sfx.Ui("quest");
        }

        [Rpc(SendTo.Server)]
        public void HelloRpc(FixedString32Bytes name)
        {
            if (Colony.I != null && Colony.I.TryRestoreGear(name.ToString(), out var g)) { GearV.Value = g; }
            Colony.I?.ToastRpc(name + " joined the colony!", new Color(0.7f, 0.9f, 1f), 3);
        }

        [Rpc(SendTo.Server)]
        public void DepositRpc() { Colony.I?.Deposit(this); }

        [Rpc(SendTo.Server)]
        public void DropPackRpc()
        {
            // relic shards are unique: they always make it back to the colony
            int relics = Pack[(int)R.Relic];
            if (relics > 0 && Colony.I != null) { Colony.I.Give(R.Relic, relics); Colony.I.ToastRpc("The relic shards were recovered by the lander's drone", new Color(1f, 0.85f, 0.4f)); }
            int lost = PackUsed - relics;
            for (int i = 0; i < Pack.Count; i++) Pack[i] = 0;
            if (lost > 0) Colony.I?.ToastRpc(Name + " lost " + lost + " items when their suit failed", new Color(1f, 0.5f, 0.4f));
        }

        [Rpc(SendTo.Server)]
        public void CraftRpc(int item)
        {
            var c = Colony.I; if (c == null || item < 0 || item >= Def.Gear.Length) return;
            var d = Def.Gear[item];
            var g = GearV.Value;
            if (c.Count(Def.B_Bench) == 0) { TellRpc("You need a working Crafting Bench", 1); return; }
            if (!c.Has(d.Research)) { TellRpc("Research " + Def.Tech[d.Research].Name + " first", 1); return; }
            if (d.Slot != Def.G_Medkit && g.Get(d.Slot) >= d.Tier) { TellRpc("You already have that", 3); return; }
            if (d.Slot != Def.G_Medkit && d.Tier > 1 && g.Get(d.Slot) < d.Tier - 1) { TellRpc("Craft the previous tier first", 1); return; }
            if (!c.CanAfford(d.Cost)) { TellRpc("Colony storage lacks: " + Def.CostText(d.Cost), 1); return; }
            for (int i = 0; i < d.Cost.Length; i++) if (d.Cost[i] > 0) c.Res[i] -= d.Cost[i];
            if (d.Slot == Def.G_Medkit) g.Medkits = (byte)Mathf.Min(9, g.Medkits + 2); else g.Set(d.Slot, d.Tier);
            GearV.Value = g;
            c.ToastRpc(Name + " crafted " + d.Name, new Color(1f, 0.85f, 0.5f), 4);
        }

        [Rpc(SendTo.Server)]
        public void UseMedkitRpc()
        {
            var g = GearV.Value; if (g.Medkits == 0) return;
            g.Medkits--; GearV.Value = g; HealRpc(60);
        }

        [Rpc(SendTo.Owner)]
        void HealRpc(int n) { hp = Mathf.Min(100f, hp + n); Sfx.Ui("deposit"); Ui.Toast("+" + n + " health", new Color(0.6f, 1f, 0.6f)); }

        [Rpc(SendTo.Server)]
        public void ReviveOtherRpc(ulong target)
        {
            var t = ByClient(target); if (t != null && t.Down.Value) t.ReviveRpc(Name);
        }

        [Rpc(SendTo.NotMe)]
        public void ShotRpc(Vector3 from, Vector3 to)
        {
            Fx.Beam(from, to, new Color(0.4f, 0.9f, 1f) * 3f, 0.08f, 0.1f);
            Sfx.At("laser", from, 0.6f);
        }

        // ------------------------------------------------------------------ avatar
        void BuildAvatar()
        {
            if (avatar != null) Destroy(avatar);
            string[] variants = { "S/Astronaut", "S/Astronaut-0D54W8yfrA", "S/Astronaut-OgeSH89Nmx" };
            int s = Suit.Value % Def.Suits.Length;
            var tint = Color.Lerp(Color.white, Def.Suits[s], 0.45f);
            avatar = Art.Spawn(variants[s % 3], 1.75f, tint, default, transform);
            anim = new Anim(avatar);
            anim.Loop("Idle");
            // the right hand holds the current tool
            toolHold = null;
            foreach (var t in avatar.GetComponentsInChildren<Transform>()) if (t.name.Contains("Fist") && t.name.Contains("R") || t.name == "Hand.R" || t.name == "Wrist.R" || t.name.EndsWith("HandR")) { toolHold = t; break; }
            headLamp = new GameObject("headlamp").AddComponent<Light>();
            headLamp.transform.SetParent(avatar.transform, false); headLamp.transform.localPosition = new Vector3(0, 1.55f, 0.35f); headLamp.transform.localRotation = Quaternion.Euler(12f, 0, 0);
            headLamp.type = LightType.Spot; headLamp.spotAngle = 70f; headLamp.range = 22f; headLamp.intensity = (3f) * Art.LM; headLamp.color = new Color(1f, 0.95f, 0.85f); headLamp.shadows = LightShadows.None; Art.HD(headLamp, true);
            if (IsOwner) headLamp.enabled = false;
            avatarToolSlot = -1;
            if (IsOwner && !thirdPerson) foreach (var r in avatar.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        void AvatarTool(int slot)
        {
            if (slot == avatarToolSlot || toolHold == null) return;
            avatarToolSlot = slot;
            if (avatarTool != null) Destroy(avatarTool);
            string m = slot == 0 ? "PH/Drill_01" : slot == 1 ? "K/Gun_Pistol" : slot == 2 ? "K/Prop_HealthPack" : "S/PickupKeyCard";
            avatarTool = Art.Spawn(m, slot == 0 ? 0.3f : 0.22f, slot == 0 ? new Color(1f, 0.7f, 0.4f) : Color.white, slot == 3 ? new Color(0.2f, 0.9f, 1f) : default, toolHold);
            avatarTool.transform.localPosition = Vector3.zero; avatarTool.transform.localRotation = Quaternion.Euler(0, 90, 0);
            if (IsOwner && !thirdPerson) foreach (var r in avatarTool.GetComponentsInChildren<Renderer>()) r.enabled = false;
        }

        void AvatarUpdate()
        {
            if (avatar == null) return;
            bool hide = Sleeping.Value || (Driving && false);
            avatar.SetActive(!hide);
            byte st = AnimSt.Value;
            switch (st)
            {
                case 0: anim.Loop(SlotV.Value == 1 ? "Idle_Gun" : "Idle"); break;
                case 1: anim.Loop(SlotV.Value == 1 ? "Walk_Gun" : "Walk"); break;
                case 2: anim.Loop(SlotV.Value == 1 ? "Run_Gun" : "Run"); break;
                case 3: anim.Loop("Jump_Idle"); break;
                case 4: anim.Loop("Punch", 0.1f, 1.4f); break;
                case 5: anim.Loop("Run_Gun_Shoot"); break;
                case 6: anim.Hold("Death"); break;
                case 7: anim.Loop("Idle_Gun"); break;
                case 8: anim.Loop("Wave"); break;
                case 9: anim.Loop("Duck"); break;
            }
            AvatarTool(SlotV.Value);
            if (!IsOwner)
            {
                headLamp.enabled = LampOn.Value && (Sky.I != null && Sky.I.Night > 0.3f || World.ZoneOf(transform.position) > 0);
                headLamp.range = GearV.Value.Lamp >= 2 ? 36f : 22f;
                // laser beam of a teammate's multitool
                if (UsingTool.Value && SlotV.Value == 0)
                {
                    if (remoteBeam == null)
                    {
                        remoteBeam = new GameObject("beam").AddComponent<LineRenderer>(); remoteBeam.transform.SetParent(transform);
                        remoteBeam.sharedMaterial = Art.Particle; remoteBeam.positionCount = 2; remoteBeam.widthMultiplier = 0.06f;
                        remoteBeam.startColor = remoteBeam.endColor = new Color(1f, 0.55f, 0.2f) * 2f;
                    }
                    remoteBeam.enabled = true;
                    remoteBeam.SetPosition(0, (avatarTool != null ? avatarTool.transform.position : transform.position + Vector3.up * 1.2f));
                    remoteBeam.SetPosition(1, AimAt.Value);
                }
                else if (remoteBeam != null) remoteBeam.enabled = false;
            }
        }

        void LateUpdate()
        {
            AvatarUpdate();
            if (IsOwner) OwnerLate();
        }
    }
}
