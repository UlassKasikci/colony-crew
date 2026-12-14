using UnityEngine;

namespace ColonyCrew
{
    public enum R { Wood, Stone, Fiber, Iron, Copper, Crystal, Xenite, Meteorite, Alloy, Food, Relic }

    public enum NodeKind : byte { Tree, BigTree, Rock, Plant, Iron, Copper, Crystal, Xenite, Meteorite, Relic, Rubble, Terminal, Fruit }

    public enum Behav : byte { Passive, Skittish, Neutral, Territorial, Hostile, Static, Boss, Worker }

    public enum Habitat : byte { Forest, Meadow, Lake, Rocks, IronMine, Grotto, Rift, Night, Sky, None }

    public enum Goal : byte { HaveRes, Build, Scan, Research, Visit, SurviveNight, Transmit, Defeat, Relics, Beacon, Gear }

    public enum Ev : byte { None, Meteor, Spores, Heist, Malfunction, Quake, BloodMoon }

    public class NodeDef
    {
        public string Name; public int Hp; public int Tool; public int Tier; public R Res; public int Amount; public float Respawn; public R Res2 = R.Wood; public int Amount2;
        public NodeDef(string n, int hp, int tool, int tier, R r, int amt, float respawn) { Name = n; Hp = hp; Tool = tool; Tier = tier; Res = r; Amount = amt; Respawn = respawn; }
    }

    public class BDef
    {
        public string Name, Desc, Model; public float Height, Radius; public int[] Cost; public int Research; public int Power; public int Hp; public float Yaw;
    }

    public class RDef { public string Name, Desc; public int Data; public int[] Need; public int Relics; public int Col; public int Row; }

    public class GDef { public string Name, Desc; public int Slot, Tier; public int[] Cost; public int Research; }

    public class CDef
    {
        public string Name, Latin, Lore, Model; public float Height; public Color Tint = Color.white; public Color Glow = Color.black; public int Hp; public float Speed; public Behav B; public int Dmg; public Habitat H; public bool Fly; public int Data; public bool Friend; public string Idle = "Idle", Walk = "Walk", Attack = "Bite_Front", Death = "Death", Hit = "HitRecieve"; public float FlyHeight = 0f; public int Pop;
    }

    public class QDef { public string From, Title, Text; public Goal G; public int A, N; public int Credits, Data; public string Marker; }

    public class LogDef { public string Title, Text, Where; }

    public class ShopDef { public string Name, Desc; public int Price; }

    /// <summary>All game content in one place: what can be gathered, built, researched, crafted, met and asked for.</summary>
    public static class Def
    {
        public const int ResCount = 11;
        public static readonly string[] RName = { "Xenowood", "Stone", "Biofiber", "Iron", "Copper", "Crystal", "Xenite", "Meteorite", "Alloy", "Food", "Relic Shard" };
        public static readonly Color[] RColor =
        {
            new Color(0.75f,0.45f,0.95f), new Color(0.72f,0.74f,0.8f), new Color(0.45f,0.95f,0.55f), new Color(0.85f,0.5f,0.35f),
            new Color(0.3f,0.9f,0.8f), new Color(0.45f,0.85f,1f), new Color(1f,0.3f,0.85f), new Color(1f,0.6f,0.2f),
            new Color(0.85f,0.9f,1f), new Color(1f,0.85f,0.3f), new Color(1f,0.95f,0.5f)
        };

        public static int[] C(params int[] pairs) // (res, amount) pairs -> full cost array
        {
            var c = new int[ResCount];
            for (int i = 0; i + 1 < pairs.Length; i += 2) c[pairs[i]] += pairs[i + 1];
            return c;
        }
        const int W = 0, S = 1, F = 2, I = 3, Cu = 4, Cr = 5, X = 6, M = 7, A = 8, Fo = 9, Re = 10;

        public static readonly NodeDef[] Nodes =
        {
            new NodeDef("Xenowood Tree", 5, 0, 1, R.Wood, 4, 240) { Res2 = R.Fiber, Amount2 = 1 },
            new NodeDef("Elder Tree", 14, 0, 2, R.Wood, 12, 420) { Res2 = R.Crystal, Amount2 = 1 },
            new NodeDef("Boulder", 6, 1, 1, R.Stone, 5, 300),
            new NodeDef("Biofiber Bush", 2, 0, 1, R.Fiber, 3, 180),
            new NodeDef("Iron Vein", 8, 1, 1, R.Iron, 4, 400) { Res2 = R.Stone, Amount2 = 1 },
            new NodeDef("Copper Vein", 8, 1, 1, R.Copper, 4, 400) { Res2 = R.Stone, Amount2 = 1 },
            new NodeDef("Crystal Cluster", 10, 1, 2, R.Crystal, 3, 600),
            new NodeDef("Xenite Geode", 16, 1, 3, R.Xenite, 2, 900),
            new NodeDef("Meteorite", 10, 1, 2, R.Meteorite, 3, -1) { Res2 = R.Iron, Amount2 = 2 },
            new NodeDef("Relic Shard", 20, 1, 2, R.Relic, 1, -1),
            new NodeDef("Rubble", 30, 1, 2, R.Stone, 8, -1),
            new NodeDef("ARK-1 Terminal", 1, 2, 0, R.Wood, 0, -1),
            new NodeDef("Glowfruit Shrub", 2, 0, 1, R.Food, 2, 200) { Res2 = R.Fiber, Amount2 = 1 },
        };

        // ---------------------------------------------------------------- buildings
        public const int B_Lander = 0, B_Bench = 1, B_Lab = 2, B_Solar = 3, B_O2 = 4, B_Hab = 5, B_Smelter = 6, B_Green = 7, B_Silo = 8,
            B_Uplink = 9, B_Turret = 10, B_Light = 11, B_BotDock = 12, B_Garage = 13, B_Beacon = 14, B_BioGen = 15, B_Battery = 16;

        public static readonly BDef[] Builds =
        {
            new BDef { Name = "Lander", Desc = "Your ride from Earth. Storage, oxygen and respawn.", Model = "S/Spaceship-u105mYHLHU", Height = 5.5f, Radius = 6f, Cost = C(), Research = -1, Power = 4, Hp = 999 },
            new BDef { Name = "Crafting Bench", Desc = "Craft tools, tanks, packs and gadgets.", Model = "K/Prop_Desk_L", Height = 1.2f, Radius = 2.2f, Cost = C(W,15,S,8), Research = 0, Power = 0, Hp = 120 },
            new BDef { Name = "Research Lab", Desc = "Spend DATA to unlock new technology.", Model = "S/HouseOpen", Height = 3.6f, Radius = 3f, Cost = C(W,20,S,10,F,8), Research = 0, Power = -1, Hp = 150 },
            new BDef { Name = "Solar Array", Desc = "+5 power in daylight. Useless at night.", Model = "S/SolarPanelStructure", Height = 2.6f, Radius = 2.4f, Cost = C(S,6,Cu,8,Cr,1), Research = 2, Power = 5, Hp = 80 },
            new BDef { Name = "Oxygen Generator", Desc = "Makes a big breathable bubble. Needs 3 power.", Model = "S/RoofAntenna", Height = 4.2f, Radius = 1.6f, Cost = C(I,10,Cu,6,F,10), Research = 1, Power = -3, Hp = 120 },
            new BDef { Name = "Habitat Pod", Desc = "Respawn point. If every crew member sleeps, night is skipped.", Model = "S/HouseSingle", Height = 3.6f, Radius = 2.8f, Cost = C(W,30,S,20), Research = 0, Power = 0, Hp = 200 },
            new BDef { Name = "Smelter", Desc = "Turns 2 Iron + 1 Copper into Alloy. Needs 3 power.", Model = "S/BuildingL", Height = 3.8f, Radius = 4f, Cost = C(S,25,I,10), Research = 3, Power = -3, Hp = 200 },
            new BDef { Name = "Greenhouse Dome", Desc = "Grows Food slowly. Needs 2 power.", Model = "S/GeodesicDome", Height = 4.6f, Radius = 4.2f, Cost = C(W,20,F,15,Cr,3), Research = 4, Power = -2, Hp = 150 },
            new BDef { Name = "Storage Silo", Desc = "+150 colony storage for every resource.", Model = "S/HouseCylinder", Height = 3.8f, Radius = 3f, Cost = C(W,25,S,25,I,5), Research = 7, Power = 0, Hp = 250 },
            new BDef { Name = "Earth Uplink", Desc = "Transmit discoveries to Earth for Credits. Order supply drops.", Model = "K/Prop_SatelliteDish", Height = 4.5f, Radius = 2.4f, Cost = C(I,15,Cu,15,Cr,5), Research = 6, Power = -1, Hp = 150 },
            new BDef { Name = "Defense Turret", Desc = "Shoots hostile creatures. Needs 2 power.", Model = "S/Mech-o3Ps8z8ByP", Height = 2.6f, Radius = 1.6f, Cost = C(A,6,Cr,4,Cu,4), Research = 8, Power = -2, Hp = 160 },
            new BDef { Name = "Floodlight", Desc = "Night creatures hate light. Needs 1 power.", Model = "X/Prop_Light_Floor", Height = 1.4f, Radius = 1f, Cost = C(Cu,4,Cr,1), Research = 2, Power = -1, Hp = 60 },
            new BDef { Name = "Worker Bot Dock", Desc = "Builds a robot that chops and mines near the base.", Model = "R/Stan", Height = 2.4f, Radius = 2.4f, Cost = C(A,20,X,4,Cu,10), Research = 12, Power = -2, Hp = 160 },
            new BDef { Name = "Rover Garage", Desc = "Deploys a 4x4 Rover. Fast travel, headlights, cargo.", Model = "S/Rover", Height = 2.6f, Radius = 3.5f, Cost = C(A,15,I,20,Cu,10), Research = 13, Power = 0, Hp = 200 },
            new BDef { Name = "Deep Space Beacon", Desc = "The final transmission. Its message decides Veyra's fate.", Model = "X/Column_Astra", Height = 12f, Radius = 3f, Cost = C(X,15,A,30,Re,5,Cr,20), Research = 15, Power = -6, Hp = 999 },
            new BDef { Name = "Bio Generator", Desc = "+6 power day and night. Burns 1 Biofiber every 20 s.", Model = "X/Prop_Barrel_Large", Height = 2.2f, Radius = 1.6f, Cost = C(S,10,I,6,Cu,4), Research = 9, Power = 6, Hp = 100 },
            new BDef { Name = "Battery Bank", Desc = "Stores daylight: +3 power at night per bank.", Model = "K/Prop_Locker", Height = 2.2f, Radius = 1.4f, Cost = C(Cu,10,Cr,4,I,4), Research = 2, Power = 0, Hp = 100 },
        };

        // ---------------------------------------------------------------- research
        public static readonly RDef[] Tech =
        {
            new RDef { Name = "Field Fabrication", Desc = "Crafting Bench, Research Lab, Habitat Pod.", Data = 0, Need = new int[0], Col = 0, Row = 0 },
            new RDef { Name = "Atmospherics", Desc = "Oxygen Generator. O2 Tank Mk II.", Data = 8, Need = new[] { 0 }, Col = 1, Row = 0 },
            new RDef { Name = "Solar Energy", Desc = "Solar Array, Floodlight, Battery Bank.", Data = 8, Need = new[] { 0 }, Col = 1, Row = 1 },
            new RDef { Name = "Metallurgy", Desc = "Smelter. Cutter Mk II, Drill Mk II.", Data = 15, Need = new[] { 1 }, Col = 2, Row = 0 },
            new RDef { Name = "Hydroponics", Desc = "Greenhouse Dome. Medkits.", Data = 12, Need = new[] { 2 }, Col = 2, Row = 1 },
            new RDef { Name = "Xenobiology", Desc = "Befriend creatures with Food. Scanner Mk II.", Data = 18, Need = new[] { 0 }, Col = 1, Row = 2 },
            new RDef { Name = "Long-Range Comms", Desc = "Earth Uplink. Supply drops from orbit.", Data = 15, Need = new[] { 2 }, Col = 2, Row = 2 },
            new RDef { Name = "Logistics", Desc = "Storage Silo. Backpack Mk II.", Data = 10, Need = new[] { 0 }, Col = 1, Row = 3 },
            new RDef { Name = "Defense Systems", Desc = "Defense Turret. Stun Blaster Mk II.", Data = 22, Need = new[] { 3 }, Col = 3, Row = 0 },
            new RDef { Name = "Bio-Energy", Desc = "Bio Generator: power that works at night.", Data = 12, Need = new[] { 4 }, Col = 3, Row = 1 },
            new RDef { Name = "Jet Propulsion", Desc = "Jetpack.", Data = 28, Need = new[] { 3 }, Col = 3, Row = 2 },
            new RDef { Name = "Crystal Optics", Desc = "Headlamp Mk II. Laser Drill Mk III (mines Xenite).", Data = 25, Need = new[] { 3 }, Col = 4, Row = 0 },
            new RDef { Name = "Robotics", Desc = "Worker Bot Dock.", Data = 35, Need = new[] { 8, 11 }, Col = 5, Row = 0 },
            new RDef { Name = "Ground Vehicles", Desc = "Rover Garage.", Data = 30, Need = new[] { 3, 7 }, Col = 4, Row = 2 },
            new RDef { Name = "Xenite Theory", Desc = "Cutter Mk III, O2 Tank Mk III, Backpack Mk III.", Data = 45, Need = new[] { 11 }, Col = 5, Row = 1 },
            new RDef { Name = "Ancient Linguistics", Desc = "Read the Monolith. Deep Space Beacon.", Data = 60, Need = new[] { 14, 5 }, Relics = 3, Col = 5, Row = 2 },
        };

        // ---------------------------------------------------------------- gear
        public const int G_Cutter = 0, G_Drill = 1, G_Tank = 2, G_Pack = 3, G_Blaster = 4, G_Jet = 5, G_Lamp = 6, G_Scanner = 7, G_Medkit = 8;
        public static readonly string[] SlotName = { "Cutter", "Drill", "O2 Tank", "Backpack", "Blaster", "Jetpack", "Headlamp", "Scanner", "Medkit" };

        public static readonly GDef[] Gear =
        {
            new GDef { Name = "Plasma Cutter Mk II", Desc = "Chops twice as fast. Can fell Elder Trees.", Slot = G_Cutter, Tier = 2, Cost = C(I,8,Cu,4), Research = 3 },
            new GDef { Name = "Plasma Cutter Mk III", Desc = "Fells anything in two swipes.", Slot = G_Cutter, Tier = 3, Cost = C(A,8,X,2), Research = 14 },
            new GDef { Name = "Drill Mk II", Desc = "Mines faster. Breaks Crystal, Meteorite, Rubble.", Slot = G_Drill, Tier = 2, Cost = C(I,10,Cu,4,S,5), Research = 3 },
            new GDef { Name = "Laser Drill Mk III", Desc = "Cuts Xenite geodes.", Slot = G_Drill, Tier = 3, Cost = C(A,10,Cr,6), Research = 11 },
            new GDef { Name = "O2 Tank Mk II", Desc = "150 oxygen.", Slot = G_Tank, Tier = 2, Cost = C(I,6,Cu,6,F,4), Research = 1 },
            new GDef { Name = "O2 Tank Mk III", Desc = "240 oxygen.", Slot = G_Tank, Tier = 3, Cost = C(A,6,Cr,4,X,1), Research = 14 },
            new GDef { Name = "Backpack Mk II", Desc = "Carry 60 items.", Slot = G_Pack, Tier = 2, Cost = C(F,15,I,4), Research = 7 },
            new GDef { Name = "Backpack Mk III", Desc = "Carry 100 items.", Slot = G_Pack, Tier = 3, Cost = C(F,20,A,6), Research = 14 },
            new GDef { Name = "Stun Blaster", Desc = "Shoot hostile creatures. Slot 3.", Slot = G_Blaster, Tier = 1, Cost = C(I,6,Cu,6,Cr,2), Research = 0 },
            new GDef { Name = "Stun Blaster Mk II", Desc = "Double damage, faster fire.", Slot = G_Blaster, Tier = 2, Cost = C(A,6,Cr,4), Research = 8 },
            new GDef { Name = "Jetpack", Desc = "Hold SPACE in the air to fly.", Slot = G_Jet, Tier = 1, Cost = C(A,10,Cu,8,M,2), Research = 10 },
            new GDef { Name = "Headlamp Mk II", Desc = "A much brighter, wider beam for the deep mines.", Slot = G_Lamp, Tier = 2, Cost = C(Cu,4,Cr,4), Research = 11 },
            new GDef { Name = "Scanner Mk II", Desc = "Scans twice as fast from twice as far.", Slot = G_Scanner, Tier = 2, Cost = C(Cu,6,Cr,3), Research = 5 },
            new GDef { Name = "Medkit x2", Desc = "Restores 60 health. Slot 4.", Slot = G_Medkit, Tier = 2, Cost = C(F,4,Fo,2), Research = 4 },
        };

        // ---------------------------------------------------------------- creatures
        public const int C_Glimmer = 0, C_Shell = 1, C_Spore = 2, C_Buzz = 3, C_Spike = 4, C_Luma = 5, C_Oculite = 6, C_Cyclo = 7,
            C_Stalker = 8, C_Skitter = 9, C_Rockjaw = 10, C_Hive = 11, C_Leviathan = 12, C_Skyray = 13, C_Bot = 14, C_Yeti = 15;

        public static readonly CDef[] Creatures =
        {
            new CDef { Name = "Glimmerkin", Latin = "Homunculus lucidus", Model = "C/Alien", Height = 1.25f, Tint = new Color(0.55f,1f,0.95f), Glow = new Color(0.1f,0.9f,0.8f)*0.6f, Hp = 30, Speed = 3.2f, B = Behav.Skittish, H = Habitat.Forest, Data = 12, Friend = true, Pop = 6,
                Lore = "Small, curious and clever. They wear scraps of old cloth... and sometimes hum tunes that sound almost human. At night they raid your storage unless you win them over with Food." },
            new CDef { Name = "Shellback", Latin = "Testudo veyrae", Model = "C/Crab", Height = 1.1f, Tint = new Color(1f,0.75f,0.6f), Hp = 60, Speed = 1.6f, B = Behav.Passive, H = Habitat.Lake, Data = 6, Friend = true, Pop = 6,
                Lore = "Slow grazers of the lake shore. Their shells are rich in minerals. Fed regularly, they leave Stone and Copper nuggets near your base." },
            new CDef { Name = "Sporecap", Latin = "Fungimotus vagans", Model = "C/Mushroom", Height = 1.3f, Tint = new Color(0.9f,0.6f,1f), Glow = new Color(0.6f,0.2f,0.9f)*0.5f, Hp = 40, Speed = 1.2f, B = Behav.Neutral, Dmg = 6, H = Habitat.Forest, Data = 8, Pop = 6,
                Lore = "A walking mushroom. When hurt it bursts a cloud of spores that clogs your suit filters. Best left alone... or scanned from a distance." },
            new CDef { Name = "Buzzwing", Latin = "Apis gigantea", Model = "C/Bee", Height = 1.2f, Tint = new Color(1f,0.9f,0.6f), Hp = 25, Speed = 4.5f, B = Behav.Neutral, Dmg = 8, H = Habitat.Meadow, Fly = true, FlyHeight = 2.5f, Data = 8, Pop = 6, Idle = "Flying", Walk = "Flying",
                Lore = "Pollinators the size of a dog. They tend the glowfruit shrubs and defend them in swarms." },
            new CDef { Name = "Spikeback", Latin = "Cactopus irritans", Model = "C/Cactus", Height = 1.3f, Tint = new Color(0.8f,1f,0.7f), Hp = 70, Speed = 3.6f, B = Behav.Territorial, Dmg = 10, H = Habitat.Rocks, Data = 10, Pop = 5,
                Lore = "Lives among the western boulders and charges anything that wanders too close. Stores water in its spines." },
            new CDef { Name = "Lumadeer", Latin = "Cervus noctilucus", Model = "C/Deer", Height = 1.6f, Tint = new Color(0.75f,0.85f,1f), Glow = new Color(0.3f,0.5f,1f)*0.5f, Hp = 45, Speed = 5.5f, B = Behav.Skittish, H = Habitat.Meadow, Data = 8, Friend = true, Pop = 6,
                Lore = "Graceful grazers whose antlers glow at night. Shy, but a friend of the colony will happily follow you around." },
            new CDef { Name = "Oculite", Latin = "Oculus chrysalis", Model = "X/Alien_Oculichrysalis", Height = 1.2f, Glow = new Color(1f,0.5f,0.1f)*0.3f, Hp = 30, Speed = 1.2f, B = Behav.Passive, H = Habitat.Grotto, Fly = true, FlyHeight = 1.8f, Data = 15, Pop = 6, Walk = "Idle", Attack = "Idle", Death = "Idle", Hit = "Idle",
                Lore = "A floating larva that drifts toward light. It feeds on crystal dust and watches everything. Something bigger must lay these." },
            new CDef { Name = "Cyclopod", Latin = "Monoculus fossor", Model = "X/Alien_Cyclop", Height = 1.6f, Hp = 50, Speed = 1.8f, B = Behav.Neutral, Dmg = 8, H = Habitat.IronMine, Data = 12, Pop = 5, Walk = "Idle", Attack = "Idle", Death = "Idle", Hit = "Idle",
                Lore = "A blind tunnel-digger that feels for vibration. The Iron Hollow's tunnels are, mostly, its work. Mostly." },
            new CDef { Name = "Nightstalker", Latin = "Quadrupes umbrae", Model = "K/Enemy_QuadShell", Height = 1.5f, Tint = new Color(0.7f,0.6f,0.9f), Glow = new Color(1f,0.1f,0.3f)*0.8f, Hp = 60, Speed = 4.2f, B = Behav.Hostile, Dmg = 12, H = Habitat.Night, Data = 15, Pop = 0, Idle = "Idle", Walk = "Run", Attack = "Attack", Death = "TurnOff", Hit = "Hit",
                Lore = "Comes out of the ground after sunset and hunts anything warm. It hates bright light. Your buildings look very warm to it." },
            new CDef { Name = "Skitterwing", Latin = "Volucris acerba", Model = "S/EnemyFlying", Height = 1.4f, Tint = new Color(1f,0.8f,0.9f), Glow = new Color(1f,0.2f,0.5f)*0.5f, Hp = 25, Speed = 5.5f, B = Behav.Hostile, Dmg = 7, H = Habitat.Night, Fly = true, FlyHeight = 3f, Data = 12, Pop = 0, Idle = "Flying_Idle", Walk = "Fast_Flying", Attack = "Headbutt", Hit = "HitReact",
                Lore = "Night swarmers that dive at suit lights. Easy to stun, hard to hit." },
            new CDef { Name = "Rockjaw", Latin = "Trilobita magna", Model = "K/Enemy_Trilobite", Height = 2.4f, Tint = new Color(0.8f,0.8f,0.7f), Glow = new Color(1f,0.6f,0.1f)*0.5f, Hp = 140, Speed = 2.6f, B = Behav.Territorial, Dmg = 18, H = Habitat.Grotto, Data = 20, Pop = 3, Idle = "Idle", Walk = "Walk", Attack = "Attack", Death = "TurnOff", Hit = "Hit",
                Lore = "Armoured guardian of the crystal veins. It treats every crystal as one of its eggs." },
            new CDef { Name = "Hive Mother", Latin = "Scolitex regina", Model = "X/Alien_Scolitex", Height = 4.5f, Glow = new Color(1f,0.3f,0.1f)*0.6f, Hp = 900, Speed = 0f, B = Behav.Boss, Dmg = 15, H = Habitat.Rift, Data = 60, Pop = 1, Walk = "Idle", Attack = "Idle", Death = "Idle", Hit = "Idle",
                Lore = "The heart of the Rift. It does not move; it calls. Every Nightstalker on Veyra hatched here. It is not evil. It is afraid of you." },
            new CDef { Name = "Rift Leviathan", Latin = "Behemoth abyssi", Model = "S/EnemyLarge", Height = 5.5f, Tint = new Color(0.65f,0.55f,0.9f), Glow = new Color(0.8f,0.1f,1f)*0.7f, Hp = 600, Speed = 3.2f, B = Behav.Boss, Dmg = 28, H = Habitat.Rift, Data = 50, Pop = 1, Idle = "Idle", Walk = "Walk", Attack = "Punch", Hit = "HitReact",
                Lore = "Guardian of the Hive Mother. Ancient, scarred... and wearing what is left of an Earth airlock door as armour." },
            new CDef { Name = "Skyray", Latin = "Draco aetherius", Model = "C/YellowDragon", Height = 2.2f, Tint = new Color(0.7f,1f,1f), Glow = new Color(0.2f,0.8f,1f)*0.4f, Hp = 80, Speed = 7f, B = Behav.Passive, H = Habitat.Sky, Fly = true, FlyHeight = 22f, Data = 30, Pop = 3, Idle = "Flying", Walk = "Flying",
                Lore = "Glides over the highlands on thermal winds. Almost impossible to reach without a jetpack. Earth would pay a fortune for a scan." },
            new CDef { Name = "Worker Bot", Latin = "Machina laboriosa", Model = "S/Mech", Height = 1.7f, Hp = 200, Speed = 3.5f, B = Behav.Worker, H = Habitat.None, Data = 0, Pop = 0, Idle = "Idle", Walk = "Walk", Attack = "Kick", Death = "Death", Hit = "HitRecieve_1" },
            new CDef { Name = "Frostmane", Latin = "Ursus nivalis", Model = "C/Yeti", Height = 1.9f, Tint = new Color(0.85f,0.9f,1f), Hp = 120, Speed = 3f, B = Behav.Territorial, Dmg = 14, H = Habitat.Rocks, Data = 18, Pop = 2,
                Lore = "Shaggy hermit of the northern cliffs. Grumpy, territorial, and surprisingly soft." },
        };

        // ---------------------------------------------------------------- Earth directives (main quest chain)
        public static readonly QDef[] Quests =
        {
            new QDef { From = "EARTH CONTROL", Title = "Touchdown", Text = "Welcome to Veyra, crew. You are humanity's first colony team. Gather Xenowood from the glowing forest east of the lander and bring it back.", G = Goal.HaveRes, A = (int)R.Wood, N = 20, Credits = 10, Data = 4, Marker = "forest" },
            new QDef { From = "EARTH CONTROL", Title = "Workshop", Text = "Good. Build a Crafting Bench near the lander (press B).", G = Goal.Build, A = B_Bench, N = 1, Credits = 10, Data = 2 },
            new QDef { From = "EARTH CONTROL", Title = "Science!", Text = "Build a Research Lab. Every discovery you make becomes DATA you can turn into technology.", G = Goal.Build, A = B_Lab, N = 1, Credits = 10, Data = 4 },
            new QDef { From = "EARTH CONTROL", Title = "Life Signs", Text = "Our probes saw movement. Look at a creature and hold Q (or right-click) to scan it. Log 3 different species.", G = Goal.Scan, N = 3, Credits = 20, Data = 6, Marker = "forest" },
            new QDef { From = "EARTH CONTROL", Title = "Breathe Easy", Text = "Your tanks won't last. Research Atmospherics and build an Oxygen Generator.", G = Goal.Build, A = B_O2, N = 1, Credits = 15, Data = 5 },
            new QDef { From = "EARTH CONTROL", Title = "Iron Hollow", Text = "There is a cave to the west. Bring 15 Iron to the colony. Watch your oxygen down there.", G = Goal.HaveRes, A = (int)R.Iron, N = 15, Credits = 20, Data = 6, Marker = "mine0" },
            new QDef { From = "EARTH CONTROL", Title = "Lights On", Text = "Nights are long here. Research Solar Energy, build Solar Arrays and a Floodlight, then survive a night.", G = Goal.SurviveNight, N = 1, Credits = 20, Data = 8 },
            new QDef { From = "EARTH CONTROL", Title = "Phone Home", Text = "Build the Earth Uplink and TRANSMIT your discoveries. We want to hear everything.", G = Goal.Transmit, N = 1, Credits = 25, Data = 6 },
            new QDef { From = "EARTH CONTROL", Title = "Ghost Signal", Text = "...wait. We are picking up an Earth distress beacon north-east of you. That is impossible. You are the first mission. Go and look.", G = Goal.Visit, A = 0, N = 1, Credits = 25, Data = 10, Marker = "wreck" },
            new QDef { From = "EARTH CONTROL", Title = "Crystal Grotto", Text = "Forget the wreck. It is old junk. Focus. Bring 10 Crystal from the cave in the northern cliffs.", G = Goal.HaveRes, A = (int)R.Crystal, N = 10, Credits = 30, Data = 10, Marker = "mine1" },
            new QDef { From = "EARTH CONTROL", Title = "Hold the Line", Text = "Our scans show something big moving under the colony. Build 2 Defense Turrets. Now.", G = Goal.Build, A = B_Turret, N = 2, Credits = 30, Data = 10 },
            new QDef { From = "EARTH CONTROL", Title = "Blood Moon", Text = "The red moon is rising. Every Nightstalker on Veyra is coming for you. Survive the night.", G = Goal.SurviveNight, N = 1, Credits = 40, Data = 15 },
            new QDef { From = "EARTH CONTROL", Title = "The Rift", Text = "The quake has opened a rift to the south-west. Our sensors read XENITE. Bring back 3 Relic Shards from the depths.", G = Goal.Relics, N = 3, Credits = 40, Data = 15, Marker = "mine2" },
            new QDef { From = "EARTH CONTROL", Title = "Translation", Text = "Those shards have writing on them. Research Ancient Linguistics. Earth must know what they say.", G = Goal.Research, A = 15, N = 1, Credits = 40, Data = 0 },
            new QDef { From = "???", Title = "The Heart", Text = "<i>(a voice in the static)</i> They lie to you. Go down to the Hive Mother at the bottom of the Rift. See it with your own eyes. Defeat its guardian.", G = Goal.Defeat, A = C_Leviathan, N = 1, Credits = 0, Data = 30, Marker = "mine2" },
            new QDef { From = "EARTH CONTROL", Title = "Directive Nine", Text = "Build the Deep Space Beacon. When it is done, YOU choose the message: call the Extraction Fleet... or tell Earth to leave Veyra alone.", G = Goal.Beacon, N = 1, Credits = 0, Data = 0 },
            new QDef { From = "VEYRA", Title = "Free Play", Text = "The beacon has spoken. Keep growing the colony, fill the Xenodex and find every log.", G = Goal.Beacon, N = 99, Credits = 0, Data = 0 },
        };

        // ---------------------------------------------------------------- lost logs (story)
        public static readonly LogDef[] Logs =
        {
            new LogDef { Where = "wreck", Title = "ARK-1 // Commander Varga // Day 3", Text = "Earth says we are the first. The forest hums at night, like a choir far away. Osei wants to name every tree. I told him we only have 40 days of oxygen, so name them fast." },
            new LogDef { Where = "mine0", Title = "ARK-1 // Lt. Osei // Day 11", Text = "The Hollow isn't natural. Smooth walls, steps, carvings. Someone lived down here. The Cyclopods leave us alone if we walk softly." },
            new LogDef { Where = "mine1", Title = "ARK-1 // Lt. Osei // Day 19", Text = "My helmet cracked in the Grotto. I should be dead. I'm not. I can hear the crystals. Varga says I glow in the dark now. I think it's beautiful." },
            new LogDef { Where = "lake", Title = "ARK-1 // Commander Varga // Day 31", Text = "Earth sent Directive Nine. They don't want a colony. They want the Xenite, and they want the planet empty first. We stopped answering." },
            new LogDef { Where = "mine2", Title = "ARK-1 // Unknown // Day ???", Text = "The Rift is a door, not a hole. The Hive Mother isn't a monster. She is the planet's memory. The little ones who visit our camp at night... they wear our mission patches." },
            new LogDef { Where = "monolith", Title = "ARK-1 // Varga // Final", Text = "If you are reading this, you came from Earth too. The Glimmerkin are us. Veyra didn't kill us, it took us in. Build the beacon. Then decide who you answer to." },
        };

        public static readonly ShopDef[] Shop =
        {
            new ShopDef { Name = "Supply Crate", Desc = "40 random basic resources dropped from orbit.", Price = 20 },
            new ShopDef { Name = "Alloy Shipment", Desc = "12 Alloy.", Price = 30 },
            new ShopDef { Name = "Data Package", Desc = "+15 DATA from Earth's labs.", Price = 35 },
            new ShopDef { Name = "Xenite Sample", Desc = "3 Xenite (Earth is very keen to get it back).", Price = 60 },
            new ShopDef { Name = "Med Pack", Desc = "2 Medkits for everyone online.", Price = 15 },
            new ShopDef { Name = "Fancy Suit Paint", Desc = "Unlocks gold suit trim for the whole crew.", Price = 50 },
        };

        public static readonly Color[] Suits =
        {
            new Color(1f,1f,1f), new Color(1f,0.55f,0.25f), new Color(0.35f,0.75f,1f), new Color(1f,0.45f,0.75f),
            new Color(0.55f,1f,0.5f), new Color(1f,0.9f,0.3f), new Color(0.7f,0.5f,1f), new Color(1f,0.82f,0.35f)
        };
        public static readonly string[] SuitName = { "White", "Orange", "Sky", "Pink", "Lime", "Yellow", "Violet", "Gold" };

        public static string CostText(int[] c)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < c.Length; i++) if (c[i] > 0) { if (sb.Length > 0) sb.Append("  "); sb.Append(c[i]).Append(' ').Append(RName[i]); }
            return sb.Length == 0 ? "free" : sb.ToString();
        }
    }
}
