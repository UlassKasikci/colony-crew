using System.Collections.Generic;
using UnityEngine;

namespace ColonyCrew
{
    /// <summary>
    /// Physical effects on Veyra (0.73 g): felled trees topple and bounce, rocks shatter into fragments, shockwaves throw
    /// debris and loose props, things float on the lake. All of it is local eye candy driven by networked events.
    /// </summary>
    public static class Phys
    {
        public const float Gravity = 7.2f;
        static readonly string[] Shards = { "PH/stone_01", "PH/moon_rock_03", "PH/rock_07" };
        static int alive;

        public static void Init()
        {
            Physics.gravity = new Vector3(0, -Gravity, 0);
            Physics.defaultSolverIterations = 8;
            Physics.bounceThreshold = 1.5f;
        }

        /// <summary>Loose physical prop (barrels, crates): box collider from its bounds, pushable, floats.</summary>
        public static Rigidbody Prop(GameObject g, float mass)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return null;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var bc = g.AddComponent<BoxCollider>();
            bc.center = g.transform.InverseTransformPoint(b.center); bc.size = Vector3.Scale(b.size, new Vector3(1f / Mathf.Max(0.001f, g.transform.lossyScale.x), 1f / Mathf.Max(0.001f, g.transform.lossyScale.y), 1f / Mathf.Max(0.001f, g.transform.lossyScale.z))) * 0.95f;
            var rb = g.AddComponent<Rigidbody>(); rb.mass = mass; rb.linearDamping = 0.1f; rb.angularDamping = 0.3f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            g.AddComponent<Floaty>();
            return rb;
        }

        /// <summary>A node was destroyed: trees fall, rocks and ore burst apart.</summary>
        public static void Break(Node n, Vector3 from)
        {
            if (n == null || n.Go == null) return;
            if (Game.Cam != null && (Game.Cam.transform.position - n.Pos).sqrMagnitude > 160f * 160f) return;
            switch (n.Kind)
            {
                case NodeKind.Tree: case NodeKind.BigTree: Fell(n, from); break;
                case NodeKind.Plant: case NodeKind.Fruit: case NodeKind.Terminal: case NodeKind.Relic: break;
                default: Shatter(n.Pos + Vector3.up * n.Radius * 0.6f, n.Radius, n.Kind); break;
            }
        }

        static void Fell(Node n, Vector3 from)
        {
            var g = Object.Instantiate(n.Go, n.Go.transform.position, n.Go.transform.rotation);
            g.SetActive(true); g.name = "fallingTree";
            foreach (var c in g.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            foreach (var h in g.GetComponentsInChildren<Hit>()) Object.Destroy(h);
            float hgt = Mathf.Max(3f, n.Height > 0 ? n.Height : 6f);
            var cap = g.AddComponent<CapsuleCollider>(); cap.radius = Mathf.Max(0.35f, hgt * 0.06f); cap.height = hgt * 0.9f; cap.center = Vector3.up * hgt * 0.45f;
            var rb = g.AddComponent<Rigidbody>(); rb.mass = 80f * hgt; rb.angularDamping = 0.6f; rb.linearDamping = 0.2f;
            rb.centerOfMass = Vector3.up * hgt * 0.45f;
            // topple away from whoever cut it
            var away = n.Pos - from; away.y = 0; if (away.sqrMagnitude < 0.01f) away = Random.insideUnitSphere; away.y = 0; away.Normalize();
            var axis = Vector3.Cross(Vector3.up, away);
            rb.AddForceAtPosition(away * rb.mass * 2.2f, n.Pos + Vector3.up * hgt * 0.85f, ForceMode.Impulse);
            rb.AddTorque(axis * rb.mass * 0.6f, ForceMode.Impulse);
            g.AddComponent<Debris>().Init(9f, true, new Color(0.55f, 0.45f, 0.6f));
            Sfx.At("crack", n.Pos, 1f, 0.6f);
        }

        public static void Shatter(Vector3 p, float size, NodeKind kind)
        {
            if (alive > 140) return;
            int count = Mathf.Clamp(Mathf.RoundToInt(size * 4f), 5, 11);
            Color tint = kind == NodeKind.Iron ? new Color(1f, 0.7f, 0.6f) : kind == NodeKind.Copper ? new Color(0.7f, 1f, 0.95f) : kind == NodeKind.Meteorite ? new Color(0.5f, 0.45f, 0.45f) : new Color(0.92f, 0.9f, 1f);
            for (int i = 0; i < count; i++)
            {
                GameObject g;
                if (kind == NodeKind.Crystal || kind == NodeKind.Xenite)
                {
                    var c = kind == NodeKind.Xenite ? new Color(1f, 0.4f, 0.9f) : new Color(0.5f, 0.9f, 1f);
                    g = new GameObject("shard"); Crystal.Make(g.transform, i, Random.Range(0.25f, 0.55f), c, c * 0.8f, false);
                }
                else g = Art.Spawn(Shards[Random.Range(0, Shards.Length)], Random.Range(0.18f, 0.45f) * Mathf.Max(1f, size * 0.6f), tint, default, null, false, 1f);
                g.transform.position = p + Random.insideUnitSphere * size * 0.5f;
                g.transform.rotation = Random.rotation;
                var sc = g.AddComponent<SphereCollider>(); sc.radius = 0.15f * Mathf.Max(1f, size * 0.6f); sc.center = Vector3.up * sc.radius;
                var rb = g.AddComponent<Rigidbody>(); rb.mass = 6f; rb.angularDamping = 0.4f;
                rb.AddExplosionForce(55f, p - Vector3.up * 0.4f, size * 3f, 0.6f, ForceMode.Impulse);
                g.AddComponent<Debris>().Init(Random.Range(6f, 9f), false, tint);
                g.AddComponent<Floaty>();
            }
        }

        /// <summary>Shockwave: throws every rigidbody nearby and knocks the local player.</summary>
        public static void Explode(Vector3 p, float radius, float force)
        {
            foreach (var c in Physics.OverlapSphere(p, radius))
            {
                var rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic) rb.AddExplosionForce(force * rb.mass, p, radius, 1.2f, ForceMode.Impulse);
            }
            var me = PlayerNet.Local;
            if (me != null)
            {
                var d = me.transform.position - p; float k = 1f - d.magnitude / radius;
                if (k > 0f) me.Knock((d.normalized + Vector3.up * 0.8f) * force * 0.08f * k);
            }
        }

        public static void Count(int d) { alive += d; }
    }

    /// <summary>Short-lived physical debris that settles, then sinks into the ground.</summary>
    public class Debris : MonoBehaviour
    {
        float life, t; bool tree; Color dust; bool landed;
        public void Init(float lifetime, bool isTree, Color dustColor) { life = lifetime; tree = isTree; dust = dustColor; Phys.Count(1); }
        void OnDestroy() { Phys.Count(-1); }
        void OnCollisionEnter(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v < 2.5f) return;
            if (tree && !landed && t > 0.6f)
            {
                landed = true;
                Fx.Smoke(c.GetContact(0).point + Vector3.up * 0.3f, new Color(0.5f, 0.45f, 0.4f, 0.5f), 18, 1.6f, 0.8f);
                Sfx.At("boom", transform.position, 0.6f, 1.6f);
                PlayerNet.ShakeNear(transform.position, 0.25f, 25f);
            }
            else if (!tree && v > 4f) Sfx.At("step", transform.position, 0.4f, Random.Range(1.4f, 1.8f));
        }
        void Update()
        {
            t += Time.deltaTime;
            if (t > life)
            {
                var rb = GetComponent<Rigidbody>(); if (rb != null) { rb.isKinematic = true; }
                foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
                transform.position += Vector3.down * Time.deltaTime * (tree ? 0.8f : 0.4f);
                if (t > life + 3f) Destroy(gameObject);
            }
        }
    }

    /// <summary>Buoyancy in the lake: pushes up proportionally to depth, with water drag.</summary>
    public class Floaty : MonoBehaviour
    {
        Rigidbody rb;
        void Start() { rb = GetComponent<Rigidbody>(); }
        void FixedUpdate()
        {
            if (rb == null || rb.isKinematic) return;
            float depth = World.WaterY - transform.position.y;
            if (depth <= 0f || World.ZoneOf(transform.position) != 0) return;
            if (World.I != null && World.I.Ground(transform.position) > World.WaterY) return;
            rb.AddForce(Vector3.up * Phys.Gravity * Mathf.Clamp01(depth + 0.3f) * 1.6f, ForceMode.Acceleration);
            rb.linearVelocity *= 0.97f; rb.angularVelocity *= 0.96f;
        }
    }
}
