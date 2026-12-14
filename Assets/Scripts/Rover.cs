using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>A 4x4 rover. Whoever drives it owns it, so steering is lag-free for the driver.</summary>
    public class Rover : NetworkBehaviour
    {
        public readonly NetworkVariable<ulong> Driver = new NetworkVariable<ulong>(ulong.MaxValue);
        GameObject model; Light[] heads = new Light[2]; float speed, steer, ramCd; NetworkTransform nt; float yaw;
        Rigidbody rb; readonly WheelCollider[] wheels = new WheelCollider[4];

        public override void OnNetworkSpawn()
        {
            nt = GetComponent<NetworkTransform>();
            model = Art.Spawn("S/Rover", 2.4f, new Color(1f, 0.95f, 0.9f), default, transform, false, 4.6f);
            var col = gameObject.AddComponent<BoxCollider>(); col.size = new Vector3(2.8f, 2f, 4.2f); col.center = Vector3.up * 1.1f;
            var h = gameObject.AddComponent<Hit>(); h.Type = Hit.T.Rover; h.Id = (int)NetworkObjectId;
            for (int i = 0; i < 2; i++)
            {
                heads[i] = new GameObject("headlight").AddComponent<Light>(); heads[i].transform.SetParent(transform, false);
                heads[i].transform.localPosition = new Vector3(i == 0 ? -0.8f : 0.8f, 1.2f, 2.2f); heads[i].transform.localRotation = Quaternion.Euler(8, 0, 0);
                heads[i].type = LightType.Spot; heads[i].range = 40f; heads[i].spotAngle = 55f; heads[i].intensity = (4f) * Art.LM; heads[i].color = new Color(1f, 0.95f, 0.8f); heads[i].shadows = LightShadows.None; Art.HD(heads[i], true);
            }
            yaw = transform.eulerAngles.y;
            // real vehicle physics: 1.4 t body, four suspended wheels
            rb = gameObject.AddComponent<Rigidbody>(); rb.mass = 1400f; rb.centerOfMass = new Vector3(0, 0.55f, 0); rb.linearDamping = 0.05f; rb.angularDamping = 0.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate; rb.isKinematic = true;
            for (int i = 0; i < 4; i++)
            {
                var w = new GameObject("wheel" + i); w.transform.SetParent(transform, false);
                w.transform.localPosition = new Vector3(i % 2 == 0 ? -1.15f : 1.15f, 0.75f, i < 2 ? 1.45f : -1.45f);
                var wc = w.AddComponent<WheelCollider>(); wc.radius = 0.55f; wc.mass = 30f; wc.suspensionDistance = 0.45f; wc.wheelDampingRate = 1f;
                var spring = wc.suspensionSpring; spring.spring = 26000f; spring.damper = 3200f; spring.targetPosition = 0.45f; wc.suspensionSpring = spring;
                var fwd = wc.forwardFriction; fwd.stiffness = 1.6f; wc.forwardFriction = fwd;
                var side = wc.sidewaysFriction; side.stiffness = 1.9f; wc.sidewaysFriction = side;
                wheels[i] = wc;
            }
            Driver.OnValueChanged += (a, b) => OnDriver(b);
        }

        public void RequestDrive()
        {
            if (Driver.Value != ulong.MaxValue) { Ui.Toast("Someone is already driving", new Color(1f, 0.7f, 0.5f)); return; }
            DriveRpc();
        }

        [Rpc(SendTo.Server, RequireOwnership = false)]
        void DriveRpc(RpcParams p = default)
        {
            if (Driver.Value != ulong.MaxValue) return;
            NetworkObject.ChangeOwnership(p.Receive.SenderClientId);
            Driver.Value = p.Receive.SenderClientId;
        }

        [Rpc(SendTo.Server, RequireOwnership = false)]
        void LeaveRpc(RpcParams p = default)
        {
            if (Driver.Value != p.Receive.SenderClientId) return;
            Driver.Value = ulong.MaxValue;
            NetworkObject.RemoveOwnership();
        }

        void OnDriver(ulong id)
        {
            var me = PlayerNet.Local;
            if (me == null) return;
            if (id == me.OwnerClientId) { me.EnterCar(this); yaw = transform.eulerAngles.y; Ui.Toast("Driving! WASD to drive, SPACE to brake, E to get out", new Color(0.8f, 0.9f, 1f)); }
            else if (me.Car == this) { var p = transform.position + transform.right * 2.8f; p.y = World.I.Ground(p.x, p.z) + 0.3f; me.ExitCar(p); }
        }

        void Update()
        {
            bool night = Sky.I != null && Sky.I.Night > 0.25f;
            foreach (var l in heads) if (l != null) l.enabled = night && Driver.Value != ulong.MaxValue;
            var me = PlayerNet.Local;
            // the owner simulates the body (server while parked, the driver while driving); everyone else follows the network
            if (rb != null) rb.isKinematic = !IsOwner;
            if (IsOwner && (me == null || me.Car != this)) { foreach (var w in wheels) { w.motorTorque = 0; w.brakeTorque = 3000f; } return; }
            if (me == null || me.Car != this || !IsOwner) return;
            float dt = Time.deltaTime;
            bool ui = Ui.Blocking;
            rb.isKinematic = false;
            float throttle = ui ? 0 : (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            float turn = ui ? 0 : (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            bool brake = !ui && Input.GetKey(KeyCode.Space);
            float max = 21f;
            speed = Vector3.Dot(rb.linearVelocity, transform.forward);
            steer = Mathf.Lerp(steer, turn * Mathf.Lerp(32f, 12f, Mathf.Clamp01(Mathf.Abs(speed) / max)), dt * 5f);
            for (int i = 0; i < 4; i++)
            {
                var w = wheels[i];
                if (i < 2) w.steerAngle = steer;
                bool reversing = throttle < 0 && speed > 1f, braking = brake || reversing;
                w.motorTorque = braking || Mathf.Abs(speed) > max ? 0f : throttle * 1100f;
                w.brakeTorque = braking ? 4200f : (throttle == 0 ? 180f : 0f);
            }
            // keep it from flipping on rough alien ground; dust behind the wheels
            if (Vector3.Dot(transform.up, Vector3.up) < 0.35f) { rb.AddTorque(Vector3.Cross(transform.up, Vector3.up) * rb.mass * 6f, ForceMode.Force); }
            if (Mathf.Abs(speed) > 5f && Random.value < 0.4f) Fx.Smoke(transform.position - transform.forward * 2f, new Color(0.7f, 0.68f, 0.7f, 0.25f), 1, 0.7f, 0.2f);
            var fwd = transform.forward;
            yaw = transform.eulerAngles.y;
            // ram creatures
            ramCd -= dt;
            if (Mathf.Abs(speed) > 8f && ramCd <= 0f && Colony.I != null)
                foreach (var kv in Colony.I.CViews)
                {
                    var cv = kv.Value; if (cv == null || cv.Type == Def.C_Bot || cv.Friend) continue;
                    if ((cv.transform.position - transform.position).sqrMagnitude < 9f) { Colony.I.HitCreatureRpc(cv.Id, 25); ramCd = 0.8f; Sfx.At("crack", cv.transform.position, 1f, 0.8f); break; }
                }
            // driver rides along
            me.transform.SetPositionAndRotation(transform.position + transform.up * 1.4f - transform.forward * 0.3f, Quaternion.Euler(0, yaw, 0));
            Sfx.SetLoop("engine", 0.25f + Mathf.Abs(speed) / max * 0.4f, 0.7f + Mathf.Abs(speed) / max * 0.9f);
            if (!ui && Input.GetKeyDown(KeyCode.E)) { Sfx.SetLoop(null, 0f); speed = 0; foreach (var w in wheels) { w.motorTorque = 0; w.brakeTorque = 5000f; } LeaveRpc(); }
        }
    }
}
