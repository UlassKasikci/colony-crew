using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ColonyCrew
{
    /// <summary>
    /// HDRP atmosphere director: physically based sky (alien-tinted), volumetric clouds with shadows, volumetric fog and
    /// god rays, real starfield, sun + moon lights in physical units, auto exposure, and post-processing.
    /// </summary>
    public class Sky : MonoBehaviour
    {
        public static Sky I;
        public Light Sun, Moon;
        HDAdditionalLightData sunHD, moonHD;
        Transform rig, planet, moonBody;
        Material planetMat, moonMat;
        Volume vol;
        PhysicallyBasedSky pbs; VolumetricClouds clouds; Fog fog; Exposure exposure; Bloom bloom; ColorAdjustments color; Vignette vignette;
        HDShadowSettings shadows;
        public float Night { get; private set; }
        public float Wind { get; private set; }
        ParticleSystem motes;
        public static int Quality = 2; // 0 performance, 1 high, 2 ultra

        public static Sky Build()
        {
            var g = new GameObject("Sky");
            I = g.AddComponent<Sky>();
            I.Make();
            return I;
        }

        void Make()
        {
            var sg = new GameObject("Sun"); sg.transform.SetParent(transform);
            Sun = sg.AddComponent<Light>(); Sun.type = LightType.Directional; Sun.shadows = LightShadows.Soft;
            sunHD = sg.AddComponent<HDAdditionalLightData>();
            Sun.lightUnit = LightUnit.Lux; Sun.intensity = 90000f;
            sunHD.angularDiameter = 1.4f; sunHD.flareSize = 3f; sunHD.flareMultiplier = 1.2f; sunHD.interactsWithSky = true;
            sunHD.affectsVolumetric = true; sunHD.SetShadowResolution(4096);
            RenderSettings.sun = Sun;

            var mg = new GameObject("Moonlight"); mg.transform.SetParent(transform);
            Moon = mg.AddComponent<Light>(); Moon.type = LightType.Directional; Moon.shadows = LightShadows.Soft;
            moonHD = mg.AddComponent<HDAdditionalLightData>();
            Moon.lightUnit = LightUnit.Lux; Moon.intensity = 0.4f; Moon.color = new Color(0.62f, 0.72f, 1f);
            moonHD.angularDiameter = 0f; moonHD.interactsWithSky = false; moonHD.affectsVolumetric = true; moonHD.SetShadowResolution(2048);
            mg.transform.rotation = Quaternion.Euler(48f, -35f, 0);

            rig = new GameObject("SkyRig").transform; rig.SetParent(transform);
            var bodyT = Resources.Load<Material>("Mat/SkyBody");
            planet = Body("S/Planet-9g1aIbfR9Y", 300f, new Vector3(0.5f, 0.55f, 0.66f), 1600f, bodyT, new Color(1f, 0.85f, 0.95f), new Color(0.5f, 0.45f, 1f), null, out planetMat);
            moonBody = Body("S/Planet-IVnmauIgWX", 60f, new Vector3(-0.6f, 0.4f, -0.5f), 1550f, bodyT, new Color(0.85f, 0.9f, 1f), new Color(0.4f, 0.9f, 1f), Art.White, out moonMat);

            vol = gameObject.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 1;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var env = prof.Add<VisualEnvironment>(true);
            env.skyType.Override((int)SkyType.PhysicallyBased);
            env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            pbs = prof.Add<PhysicallyBasedSky>(true);
            pbs.airTint.Override(new Color(0.72f, 0.92f, 1f));
            pbs.aerosolTint.Override(new Color(1f, 0.82f, 0.92f));
            pbs.aerosolDensity.Override(0.012f);
            pbs.horizonTint.Override(new Color(1f, 0.9f, 0.95f));
            pbs.zenithTint.Override(new Color(0.85f, 0.95f, 1f));
            pbs.groundTint.Override(new Color(0.18f, 0.2f, 0.22f));
            var stars = Resources.Load<Cubemap>("Sky/NightCube");
            if (stars != null) { pbs.spaceEmissionTexture.Override(stars); pbs.spaceEmissionMultiplier.Override(0.02f); }
            clouds = prof.Add<VolumetricClouds>(true);
            clouds.enable.Override(Quality > 0);
            clouds.cloudPreset = VolumetricClouds.CloudPresets.Sparse;
            clouds.shadows.Override(true);
            clouds.bottomAltitude.Override(900f); clouds.altitudeRange.Override(1600f);
            fog = prof.Add<Fog>(true);
            fog.enabled.Override(true); fog.enableVolumetricFog.Override(true);
            fog.meanFreePath.Override(380f); fog.baseHeight.Override(0f); fog.maximumHeight.Override(160f);
            fog.albedo.Override(new Color(0.88f, 0.95f, 1f)); fog.anisotropy.Override(0.65f); fog.depthExtent.Override(160f);
            exposure = prof.Add<Exposure>(true);
            exposure.mode.Override(ExposureMode.AutomaticHistogram);
            exposure.limitMin.Override(-4f); exposure.limitMax.Override(15f); exposure.compensation.Override(0.4f);
            exposure.adaptationSpeedDarkToLight.Override(2.5f); exposure.adaptationSpeedLightToDark.Override(1.2f);
            var tone = prof.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            bloom = prof.Add<Bloom>(true); bloom.intensity.Override(0.25f); bloom.scatter.Override(0.72f); bloom.threshold.Override(0.9f);
            color = prof.Add<ColorAdjustments>(true); color.saturation.Override(12f); color.contrast.Override(8f);
            vignette = prof.Add<Vignette>(true); vignette.intensity.Override(0.22f); vignette.smoothness.Override(0.5f);
            var wb = prof.Add<WhiteBalance>(true); wb.temperature.Override(-4f); wb.tint.Override(3f);
            var ao = prof.Add<ScreenSpaceAmbientOcclusion>(true); ao.intensity.Override(1.2f); ao.radius.Override(1.6f); ao.directLightingStrength.Override(0.25f);
            var ssr = prof.Add<ScreenSpaceReflection>(true); ssr.enabled.Override(Quality > 0);
            var cs = prof.Add<ContactShadows>(true); cs.enable.Override(true); cs.length.Override(0.35f);
            var micro = prof.Add<MicroShadowing>(true); micro.enable.Override(true);
            shadows = prof.Add<HDShadowSettings>(true); shadows.maxShadowDistance.Override(Quality >= 2 ? 260f : 160f); shadows.cascadeShadowSplitCount.Override(4);
            var mb = prof.Add<MotionBlur>(true); mb.intensity.Override(0.1f);
            var grain = prof.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.intensity.Override(0.12f);
            var chroma = prof.Add<ChromaticAberration>(true); chroma.intensity.Override(0.06f);
            vol.sharedProfile = prof;
            Motes();
        }

        Transform Body(string model, float size, Vector3 dir, float dist, Material tmpl, Color tint, Color rim, Texture forceTex, out Material mat)
        {
            var g = Art.Spawn(model, size, Color.white, default, rig);
            mat = null;
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var tex = forceTex != null ? forceTex : (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_BaseColorMap") ? r.sharedMaterial.GetTexture("_BaseColorMap") : null);
                var m = new Material(tmpl);
                if (tex != null) m.SetTexture("_MainTex", tex);
                m.SetColor("_Color", tint); m.SetColor("_Rim", rim);
                r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                mat = m;
            }
            g.transform.localPosition = dir.normalized * dist - Vector3.up * size * 0.5f;
            g.transform.localRotation = Quaternion.Euler(18f, 30f, -12f);
            return g.transform;
        }

        void Motes()
        {
            var g = new GameObject("Motes"); g.transform.SetParent(transform);
            motes = g.AddComponent<ParticleSystem>();
            var main = motes.main; main.loop = true; main.startLifetime = 7f; main.startSpeed = 0.2f; main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f); main.maxParticles = 500;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.4f, 1f, 0.9f), new Color(0.9f, 0.5f, 1f));
            var em = motes.emission; em.rateOverTime = 60f;
            var sh = motes.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(40, 8, 40);
            var noise = motes.noise; noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.3f;
            var col = motes.colorOverLifetime; col.enabled = true;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.3f), new GradientAlphaKey(1, 0.7f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = Art.Particle;
        }

        static Color L(Color a, Color b, float t) => Color.Lerp(a, b, t);

        /// <summary>Graphics quality: 0 = performance, 1 = high, 2 = ultra.</summary>
        public void SetQuality(int q)
        {
            Quality = q;
            if (clouds != null) clouds.enable.Override(q > 0);
            if (shadows != null) shadows.maxShadowDistance.Override(q >= 2 ? 260f : q == 1 ? 180f : 110f);
            if (vol != null && vol.sharedProfile.TryGet<ScreenSpaceReflection>(out var ssr)) ssr.enabled.Override(q > 0);
            if (fog != null) fog.enableVolumetricFog.Override(q > 0);
            QualitySettings.lodBias = q >= 2 ? 2f : q == 1 ? 1.4f : 0.9f;
        }

        /// <summary>t: 0 = dawn, 0.31 = noon, 0.62 = dusk, 0.81 = midnight.</summary>
        public void Apply(float t, Ev ev, float evAmt, int zone, Camera cam, Mine mine)
        {
            if (cam != null)
            {
                rig.position = cam.transform.position;
                motes.transform.position = cam.transform.position + Vector3.up * 1f;
            }
            const float dayLen = 0.62f;
            float sunUp = t < dayLen ? Mathf.Sin(Mathf.PI * t / dayLen) : -Mathf.Sin(Mathf.PI * (t - dayLen) / (1 - dayLen));
            float day = Mathf.Clamp01(sunUp * 3f + 0.25f);
            Night = 1f - day;
            bool blood = ev == Ev.BloodMoon;
            float spores = ev == Ev.Spores ? evAmt : 0f;
            Wind = 0.35f + spores * 0.6f + (ev == Ev.Meteor ? 0.2f : 0f);

            if (zone > 0 && mine != null)
            {
                // underground: no sky light at all, dense coloured air lit only by lamps and crystals
                Sun.enabled = false; Moon.enabled = false;
                rig.gameObject.SetActive(false);
                fog.meanFreePath.Override(75f); fog.albedo.Override(Color.Lerp(mine.Rock, Color.white, 0.4f)); fog.maximumHeight.Override(400f);
                clouds.enable.Override(false);
                exposure.limitMin.Override(-6f); exposure.compensation.Override(0.5f);
                motes.gameObject.SetActive(true);
                var mm = motes.main; mm.startColor = new ParticleSystem.MinMaxGradient(mine.Rock * 1.5f, Color.white * 0.6f);
                Art.SetNight(1f);
                return;
            }
            rig.gameObject.SetActive(true);
            clouds.enable.Override(Quality > 0);
            exposure.limitMin.Override(-6f); exposure.compensation.Override(0.4f + Night * 1.1f);

            // the sun arcs across the sky; after dusk the ringed planet's reflected light takes over
            float az = 70f + t * 160f;
            float elev = sunUp > 0f ? Mathf.Lerp(-2f, 64f, sunUp) : Mathf.Lerp(-2f, -30f, -sunUp);
            Sun.transform.rotation = Quaternion.Euler(elev, az, 0);
            Sun.enabled = elev > -8f;
            Sun.intensity = 90000f * Mathf.Clamp01(sunUp * 4f + 0.1f) * (1f - spores * 0.5f);
            Sun.shadows = sunUp > 0.02f ? LightShadows.Soft : LightShadows.None;
            Moon.enabled = Night > 0.05f;
            Moon.intensity = 1.6f * Night * (blood ? 1.4f : 1f);
            Moon.color = blood ? new Color(1f, 0.35f, 0.32f) : new Color(0.62f, 0.72f, 1f);
            Moon.shadows = Night > 0.5f ? LightShadows.Soft : LightShadows.None;

            // fog: clear alien air by day, low mist at night, choking spores, red Blood Moon haze
            var fogAlb = L(new Color(0.88f, 0.95f, 1f), new Color(0.6f, 0.7f, 1f), Night);
            if (blood) fogAlb = L(fogAlb, new Color(1f, 0.35f, 0.35f), Night);
            fogAlb = L(fogAlb, new Color(0.8f, 0.55f, 1f), spores);
            fog.albedo.Override(fogAlb);
            fog.meanFreePath.Override(Mathf.Lerp(Mathf.Lerp(420f, 220f, Night), 45f, spores));
            fog.maximumHeight.Override(Mathf.Lerp(160f, 60f, Night));
            clouds.cloudPreset = spores > 0.5f ? VolumetricClouds.CloudPresets.Overcast : (ev == Ev.Meteor ? VolumetricClouds.CloudPresets.Cloudy : VolumetricClouds.CloudPresets.Sparse);
            pbs.airTint.Override(blood ? L(new Color(0.72f, 0.92f, 1f), new Color(1f, 0.5f, 0.5f), Night) : new Color(0.72f, 0.92f, 1f));
            pbs.spaceEmissionMultiplier.Override(0.02f * (1f - spores * 0.8f));

            var ld = -Sun.transform.forward;
            planetMat.SetVector("_LightDir", sunUp > 0 ? (Vector4)ld : new Vector4(0.2f, 0.4f, -0.9f, 0));
            planetMat.SetFloat("_Brightness", Mathf.Lerp(0.9f, 0.55f, Night) * (1f - spores * 0.7f));
            planetMat.SetColor("_Color", blood ? new Color(1f, 0.45f, 0.4f) : new Color(1f, 0.85f, 0.95f));
            moonMat.SetVector("_LightDir", ld);
            moonMat.SetFloat("_Brightness", Mathf.Lerp(0.8f, 0.5f, Night));
            planet.Rotate(0, Time.deltaTime * 0.4f, 0, Space.Self);

            color.colorFilter.Override(blood ? L(Color.white, new Color(1f, 0.78f, 0.78f), Night) : Color.white);
            vignette.intensity.Override(0.22f + spores * 0.15f + Night * 0.06f);
            motes.gameObject.SetActive(Night > 0.3f || spores > 0.2f);
            var m2 = motes.main;
            m2.startColor = spores > 0.2f ? new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.5f, 1f), new Color(0.5f, 0.3f, 0.8f)) : new ParticleSystem.MinMaxGradient(new Color(0.4f, 1f, 0.9f), new Color(0.9f, 0.5f, 1f));
            Art.SetNight(Night);
        }

        public void Hurt(float k) { if (vignette != null) vignette.color.Override(Color.Lerp(Color.black, new Color(0.7f, 0f, 0f), k)); }
    }
}
