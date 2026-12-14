using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ColonyCrew
{
    /// <summary>Boots the game (camera, world, sky, UI, network) and handles hosting/joining.</summary>
    public class Game : MonoBehaviour
    {
        public static Game I;
        public static Camera Cam; public static AudioListener Listener;
        public static string PlayerName = "Astronaut"; public static int SuitIdx; public static float Sens = 2f;
        public static string Code = ""; public static bool IsHost; public static bool InGame;
        public static string[] Args = new string[0];
        NetworkManager nm; UnityTransport ut; ISession session; float menuT; bool leaving;
        public const ushort Port = 7777;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            var g = new GameObject("Game"); DontDestroyOnLoad(g);
            I = g.AddComponent<Game>();
        }

        public static string Arg(string name, string def = null)
        {
            for (int i = 0; i < Args.Length; i++) if (Args[i] == name) return i + 1 < Args.Length && !Args[i + 1].StartsWith("-") ? Args[i + 1] : "1";
            return def;
        }

        void Start()
        {
            Args = Environment.GetCommandLineArgs();
            Application.targetFrameRate = 144;
            QualitySettings.vSyncCount = 1;
            Application.runInBackground = true;
            LoadPrefs();
            if (Arg("-name") != null) PlayerName = Arg("-name");
            if (Arg("-suit") != null) int.TryParse(Arg("-suit"), out SuitIdx);
            if (Arg("-daylen") != null && float.TryParse(Arg("-daylen"), out var dl)) Colony.DayLen = dl;

            var cg = new GameObject("Main Camera"); DontDestroyOnLoad(cg);
            Cam = cg.AddComponent<Camera>(); cg.tag = "MainCamera";
            Cam.nearClipPlane = 0.06f; Cam.farClipPlane = 2400f; Cam.fieldOfView = 74f;
            var cd = cg.AddComponent<HDAdditionalCameraData>(); cd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing; cd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High; cd.dithering = true;
            Listener = cg.AddComponent<AudioListener>();

            Phys.Init();
            Sfx.Init(); Fx.Init();
            World.Build();
            Sky.Build();
            Ui.Build();
            SetupNetwork();
            Bot.MaybeStart();
        }

        void SetupNetwork()
        {
            var g = new GameObject("NetworkManager"); DontDestroyOnLoad(g);
            ut = g.AddComponent<UnityTransport>();
            nm = g.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = ut,
                PlayerPrefab = Resources.Load<GameObject>("Net/Player"),
                EnableSceneManagement = false,
                ConnectionApproval = false,
                TickRate = 30,
                ClientConnectionBufferTimeout = 15,
            };
            nm.AddNetworkPrefab(Resources.Load<GameObject>("Net/Colony"));
            nm.AddNetworkPrefab(Resources.Load<GameObject>("Net/Rover"));
            nm.OnServerStarted += OnServerStarted;
            nm.OnClientConnectedCallback += id => { if (id == nm.LocalClientId) { InGame = true; Ui.Status = ""; } };
            nm.OnClientStopped += wasHost => OnStopped();
            nm.OnTransportFailure += () => { Ui.Status = "Network failure."; };
        }

        void OnServerStarted()
        {
            IsHost = true;
            var pf = Resources.Load<GameObject>("Net/Colony");
            var c = Instantiate(pf);
            c.GetComponent<NetworkObject>().Spawn();
            InGame = true;
        }

        void OnStopped()
        {
            InGame = false; IsHost = false; Code = "";
            if (!leaving && Ui.Current != Ui.Panel.Menu) Ui.Status = "Disconnected from the colony.";
            leaving = false;
            ResetWorld();
            Ui.Open(Ui.Panel.Menu);
        }

        void ResetWorld()
        {
            if (World.I != null) Destroy(World.I.gameObject);
            World.Build();
        }

        // ------------------------------------------------------------------ host / join
        public static void HostLocal(bool cont, bool lan)
        {
            if (I.nm.IsListening) return;
            PrepareLoad(cont);
            ushort port = lan ? Port : (ushort)UnityEngine.Random.Range(20000, 40000); // solo never collides with anything on 7777
            I.ut.SetConnectionData(lan ? "0.0.0.0" : "127.0.0.1", port, lan ? "0.0.0.0" : "127.0.0.1");
            Code = lan ? "LAN " + LocalIp() : "";
            Ui.Status = "Starting...";
            if (!I.nm.StartHost()) Ui.Status = lan ? "Could not start: port " + Port + " is in use (is another copy of the game open?)" : "Could not start the colony.";
        }

        public static void JoinIp(string ip)
        {
            if (I.nm.IsListening) return;
            if (string.IsNullOrEmpty(ip)) { Ui.Status = "Type the host's IP address"; return; }
            I.ut.SetConnectionData(ip, Port);
            Ui.Status = "Connecting to " + ip + "...";
            if (!I.nm.StartClient()) Ui.Status = "Could not connect";
        }

        static void PrepareLoad(bool cont)
        {
            Colony.PendingLoad = null;
            if (!cont) return;
            try { var json = System.IO.File.ReadAllText(Colony.SavePath); Colony.PendingLoad = JsonUtility.FromJson<SaveData>(json); }
            catch (Exception e) { Debug.LogWarning("[Game] load failed " + e.Message); }
        }

        static async Task<bool> Services()
        {
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    var opts = new InitializationOptions();
                    opts.SetProfile("p" + UnityEngine.Random.Range(1000, 9999));
                    await UnityServices.InitializeAsync(opts);
                }
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
                return true;
            }
            catch (Exception e)
            {
                bool unlinked = e.ToString().Contains("link your Unity project") || e is ServicesInitializationException;
                Ui.Status = unlinked
                    ? "Online play isn't switched on yet: the project must be linked to Unity Cloud once (see README).\nUntil then: LAN HOST / LAN JOIN works on the same Wi-Fi (or over a VPN like Tailscale)."
                    : "Online services unavailable: " + Short(e.Message) + "\nUse LAN HOST / LAN JOIN instead.";
                Debug.LogWarning("[Game] services " + e);
                return false;
            }
        }

        static string Short(string s) => s.Length > 120 ? s.Substring(0, 120) + "..." : s;

        public static async void HostOnline(bool cont)
        {
            if (I.nm.IsListening) return;
            Ui.Status = "Connecting to Unity services...";
            if (!await Services()) return;
            PrepareLoad(cont);
            try
            {
                Ui.Status = "Creating your colony session...";
                var opts = new SessionOptions { MaxPlayers = 8, Name = PlayerName + "'s colony", IsPrivate = false }.WithRelayNetwork();
                I.session = await MultiplayerService.Instance.CreateSessionAsync(opts);
                Code = I.session.Code;
                Ui.Status = "";
                Debug.Log("[Game] hosting session code " + Code);
            }
            catch (Exception e) { Ui.Status = "Could not host online: " + Short(e.Message); Debug.LogWarning(e); }
        }

        public static async void JoinOnline(string code)
        {
            if (I.nm.IsListening) return;
            if (string.IsNullOrEmpty(code)) { Ui.Status = "Type the invite code your friend sees in their pause menu"; return; }
            Ui.Status = "Connecting to Unity services...";
            if (!await Services()) return;
            try
            {
                Ui.Status = "Joining " + code + "...";
                I.session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                Code = code;
            }
            catch (Exception e) { Ui.Status = "Could not join: " + Short(e.Message); Debug.LogWarning(e); }
        }

        public static async void Leave()
        {
            I.leaving = true;
            if (IsHost && Colony.I != null) Colony.I.Save();
            Ui.Status = "";
            try { if (I.session != null) { var s = I.session; I.session = null; await s.LeaveAsync(); } } catch { }
            if (I.nm.IsListening) I.nm.Shutdown();
            else I.OnStopped();
        }

        static string LocalIp()
        {
            try
            {
                foreach (var a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                    if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch { }
            return "(your IP)";
        }

        // ------------------------------------------------------------------ frame
        void Update()
        {
            var c = Colony.I;
            var me = PlayerNet.Local;
            if (InGame && c != null)
            {
                int zone = me != null ? me.Zone : 0;
                var mine = zone > 0 ? World.I.Mines[zone - 1] : null;
                float amt = c.Event == Ev.Spores ? Mathf.Clamp01(c.EventLeft / 6f) * Mathf.Clamp01((100f - c.EventLeft) / 6f) : 1f;
                Sky.I.Apply(c.T01, c.Event, amt, zone, Cam, mine);
            }
            else
            {
                // title screen: slow orbit over the landing site at golden hour
                menuT += Time.deltaTime;
                var lp = World.LanderXZ; lp.y = World.I.Ground(lp.x, lp.z);
                float a = menuT * 0.03f + 2.2f;
                var p = lp + new Vector3(Mathf.Cos(a) * 70f, 0, Mathf.Sin(a) * 70f);
                p.y = Mathf.Max(World.I.Ground(p.x, p.z), lp.y) + 16f;
                Cam.transform.position = p; Cam.transform.LookAt(lp + new Vector3(60, 8, 30));
                Sky.I.Apply(0.57f + Mathf.Sin(menuT * 0.02f) * 0.03f, Ev.None, 0, 0, Cam, null);
                Sfx.Ambience(0.3f, 0.3f, false);
            }
        }

        void OnApplicationQuit()
        {
            if (IsHost && Colony.I != null) Colony.I.Save();
        }

        // ------------------------------------------------------------------ prefs
        public static void LoadPrefs()
        {
            PlayerName = PlayerPrefs.GetString("name", "Astronaut");
            SuitIdx = PlayerPrefs.GetInt("suit", UnityEngine.Random.Range(0, 7));
            Sens = PlayerPrefs.GetFloat("sens", 2f);
            Sfx.Volume = PlayerPrefs.GetFloat("vol", 0.8f);
        }

        public static void SavePrefs()
        {
            PlayerPrefs.SetString("name", PlayerName); PlayerPrefs.SetInt("suit", SuitIdx); PlayerPrefs.SetFloat("sens", Sens); PlayerPrefs.SetFloat("vol", Sfx.Volume);
            PlayerPrefs.Save();
        }
    }
}
