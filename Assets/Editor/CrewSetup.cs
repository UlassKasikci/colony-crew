using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ColonyCrew.EditorTools
{
    /// <summary>Tools > Colony Crew: HDRP pipeline, material templates, photoscan bake (materials + mesh LODs), builds.</summary>
    public static partial class CrewSetup
    {
        public const string Scene = "Assets/Scenes/Main.unity";
        const string Dir = "Assets/Settings", PipelinePath = Dir + "/CrewHDRP.asset";

        [MenuItem("Tools/Colony Crew/Setup Project")]
        public static void Setup()
        {
            PlayerSettings.companyName = "Kasikci";
            PlayerSettings.productName = "Colony Crew";
            PlayerSettings.bundleVersion = "0.2.0";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.kasikci.colonycrew");
            PlayerSettings.defaultScreenWidth = 1728;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            var ps = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var input = ps.FindProperty("activeInputHandler");
            if (input != null && input.intValue != 0) { input.intValue = 0; ps.ApplyModifiedProperties(); }
            Pipeline();
            Materials();
            AssetDatabase.SaveAssets();
            Debug.Log("[Crew] setup done");
        }

        static void Pipeline()
        {
            Directory.CreateDirectory(Dir);
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(PipelinePath);
            if (asset == null) { asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>(); AssetDatabase.CreateAsset(asset, PipelinePath); }
            var s = asset.currentPlatformRenderPipelineSettings;
            s.supportVolumetrics = true; s.supportVolumetricClouds = true; s.supportWater = true;
            s.supportSSR = true; s.supportSSAO = true; s.supportMotionVectors = true; s.supportLightLayers = false;
            s.hdShadowInitParams.maxDirectionalShadowMapResolution = 4096;
            s.hdShadowInitParams.maxShadowRequests = 64;
            asset.currentPlatformRenderPipelineSettings = s;
            EditorUtility.SetDirty(asset);
            GraphicsSettings.defaultRenderPipeline = asset;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = asset; }
            QualitySettings.SetQualityLevel(cur, false);
        }

        static Texture2D TexAt(string p) => AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        static string G(string id, string map) => "Assets/Art/Ground/" + id + "/" + id + "_" + map + "_2k." + (map == "mask" ? "png" : "jpg");

        static Material Make(string name, string shader, System.Action<Material> setup, string folder = "Assets/Resources/Mat")
        {
            Directory.CreateDirectory(folder);
            string path = folder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogError("[Crew] missing shader " + shader); return null; }
            if (fresh) m = new Material(sh); else m.shader = sh;
            setup(m);
            if (shader.StartsWith("HDRP/")) HDMaterial.ValidateMaterial(m);
            if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Lit templates for every feature combination we use, so each shader variant is compiled into the build.</summary>
        static void Materials()
        {
            foreach (var old in new[] { "Lit", "Glow", "Clear", "UnlitClear", "Unlit", "Particle", "ParticleAlpha", "Sky", "Terrain", "SkyGrad", "Stars" })
                AssetDatabase.DeleteAsset("Assets/Resources/Mat/" + old + ".mat");
            var dDiff = TexAt(G("dark_rock", "diff")); var dNor = TexAt(G("dark_rock", "nor_gl")); var dMask = TexAt(G("dark_rock", "mask"));
            for (int n = 0; n < 2; n++) for (int k = 0; k < 2; k++) for (int e = 0; e < 2; e++) for (int c = 0; c < 2; c++)
            {
                int N = n, K = k, E = e, C = c;
                Make("H_n" + n + "m" + k + "e" + e + "c" + c, "HDRP/Lit", m =>
                {
                    m.SetTexture("_BaseColorMap", dDiff);
                    m.SetTexture("_NormalMap", N == 1 ? dNor : null);
                    m.SetTexture("_MaskMap", K == 1 ? dMask : null);
                    m.SetTexture("_EmissiveColorMap", E == 1 ? dDiff : null);
                    m.SetColor("_EmissiveColor", Color.black);
                    m.SetFloat("_EmissiveExposureWeight", 0f);
                    m.SetFloat("_AlphaCutoffEnable", C); m.SetFloat("_AlphaCutoff", 0.45f);
                    m.SetFloat("_DoubleSidedEnable", C);
                    m.SetFloat("_Smoothness", 0.3f);
                    m.enableInstancing = true;
                });
            }
            Make("H_trans", "HDRP/Lit", m => { m.SetFloat("_SurfaceType", 1f); m.SetFloat("_BlendMode", 0f); m.SetFloat("_DoubleSidedEnable", 1f); m.SetColor("_BaseColor", new Color(1, 1, 1, 0.4f)); m.SetFloat("_EmissiveExposureWeight", 0f); });
            Make("VC_Add", "ColonyCrew/HDVertexColor", m => { m.SetFloat("_Src", (float)BlendMode.SrcAlpha); m.SetFloat("_Dst", (float)BlendMode.One); m.SetFloat("_Intensity", 1.6f); });
            Make("VC_Alpha", "ColonyCrew/HDVertexColor", m => { m.SetFloat("_Src", (float)BlendMode.SrcAlpha); m.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_Intensity", 1f); });
            Make("SkyBody", "ColonyCrew/HDSkyBody", m => { });

            // the ground: four scanned layers blended by a biome mask painted at runtime
            var placeholder = TexAt(G("dark_rock", "mask"));
            Make("GroundLayered", "HDRP/LayeredLit", m =>
            {
                m.SetFloat("_LayerCount", 4f);
                m.SetTexture("_LayerMaskMap", placeholder);
                string[] ids = { "aerial_rocks_02", "aerial_grass_rock", "forest_ground_04", "coast_sand_01" };
                float[] tile = { 42f, 55f, 70f, 75f };
                Color[] tint = { new Color(0.9f, 0.88f, 0.95f), Color.white, new Color(0.95f, 0.9f, 1f), new Color(1f, 0.97f, 0.94f) };
                for (int i = 0; i < 4; i++)
                {
                    var alien = TexAt("Assets/Art/Ground/" + ids[i] + "/" + ids[i] + "_alien_2k.png");
                    m.SetTexture("_BaseColorMap" + i, alien != null ? alien : TexAt(G(ids[i], "diff")));
                    m.SetTexture("_NormalMap" + i, TexAt(G(ids[i], "nor_gl")));
                    m.SetTexture("_MaskMap" + i, TexAt(G(ids[i], "mask")));
                    m.SetTextureScale("_BaseColorMap" + i, new Vector2(tile[i], tile[i]));
                    m.SetColor("_BaseColor" + i, tint[i]);
                    m.SetFloat("_NormalScale" + i, 1.2f);
                    m.SetFloat("_SmoothnessRemapMax" + i, 0.55f);
                }
            });
            foreach (var id in new[] { "dark_rock", "concrete_floor_02", "metal_plate", "moon_dusted_02", "rock_face", "snow_02" })
            {
                string gid = id;
                Make("G_" + id, "HDRP/Lit", m =>
                {
                    m.SetTexture("_BaseColorMap", TexAt(G(gid, "diff"))); m.SetTexture("_NormalMap", TexAt(G(gid, "nor_gl"))); m.SetTexture("_MaskMap", TexAt(G(gid, "mask")));
                    m.SetTextureScale("_BaseColorMap", Vector2.one * (gid == "metal_plate" ? 1f : 2f));
                    m.SetFloat("_EmissiveExposureWeight", 0f);
                });
            }
        }

        /// <summary>Turns every Poly Haven glTF into a prefab with HDRP materials (albedo/normal/mask, alpha cut-outs) and automatic mesh LODs.</summary>
        [MenuItem("Tools/Colony Crew/Bake Photoscans")]
        public static void BakePhotoscans()
        {
            const string src = "Assets/Resources/M/P", outPf = "Assets/Resources/M/PH", gen = "Assets/Generated/PH";
            Directory.CreateDirectory(outPf); Directory.CreateDirectory(gen);
            var lod = typeof(Editor).Assembly.GetType("UnityEditor.MeshLodUtility");
            var gm = lod?.GetMethods().FirstOrDefault(x => x.Name == "GenerateMeshLods");
            if (gm != null) Debug.Log("[Crew] MeshLodUtility.GenerateMeshLods(" + string.Join(", ", gm.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name)) + ")");
            int count = 0;
            foreach (var dir in Directory.GetDirectories(src))
            {
                string id = Path.GetFileName(dir);
                string gltf = dir + "/" + id + ".gltf", man = dir + "/ph_materials.txt";
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(gltf);
                if (go == null || !File.Exists(man)) { Debug.LogWarning("[Crew] skip " + id); continue; }
                var mats = BuildMats(id, dir, man, gen, "");
                var inst = (GameObject)Object.Instantiate(go);
                inst.name = id;
                foreach (var a in inst.GetComponentsInChildren<Animation>()) Object.DestroyImmediate(a);
                foreach (var a in inst.GetComponentsInChildren<Animator>()) Object.DestroyImmediate(a);
                int mi = 0;
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null) continue;
                    string mp = gen + "/" + id + "_" + (mi++) + ".asset";
                    AssetDatabase.DeleteAsset(mp);
                    var copy = Object.Instantiate(mf.sharedMesh); copy.name = id + "_mesh" + mi;
                    if (gm != null)
                    {
                        var ps = gm.GetParameters(); var args = new object[ps.Length];
                        for (int p = 0; p < ps.Length; p++)
                        {
                            var t = ps[p].ParameterType;
                            if (t == typeof(Mesh)) args[p] = copy;
                            else if (t == typeof(int)) args[p] = 5;
                            else if (ps[p].HasDefaultValue) args[p] = ps[p].DefaultValue;
                            else args[p] = t.IsValueType ? System.Activator.CreateInstance(t) : null;
                        }
                        try { gm.Invoke(null, args); } catch (System.Exception e) { Debug.LogWarning("[Crew] LOD gen failed " + id + ": " + e.InnerException?.Message); }
                    }
                    AssetDatabase.CreateAsset(copy, mp);
                    mf.sharedMesh = copy;
                    var r = mf.GetComponent<MeshRenderer>();
                    if (r != null)
                    {
                        var sm = r.sharedMaterials;
                        for (int k = 0; k < sm.Length; k++)
                        {
                            string n = sm[k] != null ? sm[k].name.Replace(" (Instance)", "") : "";
                            if (!mats.TryGetValue(n, out var hm)) hm = mats.Values.FirstOrDefault(v => n.Length > 0 && v.name.EndsWith(n)) ?? (mats.Count > 0 ? mats.Values.First() : null);
                            sm[k] = hm;
                        }
                        r.sharedMaterials = sm;
                    }
                }
                PrefabUtility.SaveAsPrefabAsset(inst, outPf + "/" + id + ".prefab");
                // alien foliage variants share the meshes and only swap materials
                foreach (var vm in Directory.GetFiles(dir, "ph_materials_*.txt"))
                {
                    string v = Path.GetFileNameWithoutExtension(vm).Substring("ph_materials_".Length);
                    var vmats = BuildMats(id, dir, vm, gen, "_" + v);
                    var map = new Dictionary<Material, Material>();
                    for (int i = 0; i < mats.Count; i++) map[mats.Values.ElementAt(i)] = vmats.Values.ElementAt(i);
                    foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
                    {
                        var sm = r.sharedMaterials;
                        for (int k = 0; k < sm.Length; k++) if (sm[k] != null && map.TryGetValue(sm[k], out var nm)) sm[k] = nm;
                        r.sharedMaterials = sm;
                    }
                    PrefabUtility.SaveAsPrefabAsset(inst, outPf + "/" + id + "@" + v + ".prefab");
                    foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
                    {
                        var sm = r.sharedMaterials;
                        for (int k = 0; k < sm.Length; k++) { var back = map.FirstOrDefault(x => x.Value == sm[k]).Key; if (back != null) sm[k] = back; }
                        r.sharedMaterials = sm;
                    }
                }
                Object.DestroyImmediate(inst);
                count++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Crew] baked photoscans: " + count);
        }

        public static void PrepareHD()
        {
            Setup();
            BakePhotoscans();
            BuildScene();
            Report();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static readonly HashSet<string> Plants = new HashSet<string> { "fern_02", "shrub_01", "shrub_02", "shrub_03", "shrub_04", "nettle_plant", "wild_rooibos_bush", "othonna_cerarioides", "grass_medium_01", "grass_medium_02", "grass_bermuda_01", "moss_01", "weed_plant_02", "crystalline_iceplant", "cheiridopsis_succulent", "periwinkle_plant", "flower_gazania", "flower_empodium", "flower_ursinia", "flower_heliophila", "dandelion_01", "celandine_01" };

        /// <summary>HDRP materials for one manifest, keyed by glTF material name (insertion order = manifest order). Foliage gets a "_leaf" tag.</summary>
        static Dictionary<string, Material> BuildMats(string id, string dir, string man, string gen, string suffix)
        {
            var lines = File.ReadAllLines(man).Where(l => l.Length > 0).Select(l => l.Split('|')).ToList();
            var mats = new Dictionary<string, Material>();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i]; string mname = l[0], mode = l[1];
                var diff = TexAt(dir + "/" + l[3]); var nor = l[4].Length > 0 ? TexAt(dir + "/" + l[4]) : null;
                var maskP = l[5].Length > 0 ? dir + "/" + l[5].Replace("_arm_", "_mask_").Replace(".jpg", ".png") : null;
                var mask = maskP != null ? TexAt(maskP) : null;
                bool cut = mode == "MASK" || (mode == "BLEND" && l[3].Contains("_rgba"));
                bool ds = l[2] == "1" || cut;
                bool foliage = cut || mname.ToLower().Contains("leaf") || mname.ToLower().Contains("leaves") || Plants.Contains(id);
                var m = Make("PH_" + id + "_" + i + (foliage ? "_leaf" : "") + suffix, "HDRP/Lit", mm =>
                {
                    mm.SetTexture("_BaseColorMap", diff); mm.SetTexture("_NormalMap", nor); mm.SetTexture("_MaskMap", mask);
                    mm.SetFloat("_AlphaCutoffEnable", cut ? 1f : 0f); mm.SetFloat("_AlphaCutoff", 0.4f);
                    mm.SetFloat("_DoubleSidedEnable", ds ? 1f : 0f);
                    mm.SetFloat("_EmissiveExposureWeight", 0f);
                    mm.SetFloat("_SmoothnessRemapMax", foliage ? 0.5f : 0.85f);
                    mm.enableInstancing = true;
                }, gen);
                mats[mname] = m;
            }
            return mats;
        }

        public static void Init()
        {
            Setup();
            AssetDatabase.ImportAsset("Assets/Resources/M", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
            AssetDatabase.SaveAssets();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Writes every model's size, clips and materials to ModelReport.txt.</summary>
        [MenuItem("Tools/Colony Crew/Model Report")]
        public static void Report()
        {
            var sb = new StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/Resources/M" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                int tris = 0;
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) tris += (int)(mf.sharedMesh.GetIndexCount(0) / 3);
                sb.Append(path).Append(" tris=").Append(tris).Append(" mats=");
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null) sb.Append(m.name).Append('[').Append(m.shader.name).Append("],");
                sb.AppendLine();
            }
            File.WriteAllText("ModelReport.txt", sb.ToString());
            Debug.Log("[Crew] report written");
        }

        [MenuItem("Tools/Colony Crew/Build Mac App")]
        public static void BuildMac()
        {
            Setup();
            BuildScene();
            string path = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory), "ColonyCrew.app");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene }, locationPathName = path, target = BuildTarget.StandaloneOSX, targetGroup = BuildTargetGroup.Standalone });
            bool ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log(ok ? "[Crew] Build SUCCEEDED " + path : "[Crew] Build FAILED");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        [MenuItem("Tools/Colony Crew/Build Windows")]
        public static void BuildWindows()
        {
            Setup();
            BuildScene();
            string path = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory), "ColonyCrew_Windows", "ColonyCrew.exe");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene }, locationPathName = path, target = BuildTarget.StandaloneWindows64, targetGroup = BuildTargetGroup.Standalone });
            bool ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log(ok ? "[Crew] Windows build SUCCEEDED " + path : "[Crew] Windows build FAILED");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        static partial void BuildSceneImpl();
        public static void BuildScene() { BuildSceneImpl(); }
    }

    /// <summary>Legacy animation for FBX; normal/mask/HDRI import rules for the photoscans.</summary>
    public class ModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Legacy;
            mi.importCameras = false;
            mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        void OnPreprocessTexture()
        {
            var ti = (TextureImporter)assetImporter;
            string p = assetPath.ToLower();
            if (p.Contains("/sky/nightcube")) { ti.textureShape = TextureImporterShape.TextureCube; ti.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap; ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; return; }
            if (p.Contains("_normal") || p.Contains("_nor_gl")) ti.textureType = TextureImporterType.NormalMap;
            if (p.Contains("_orm") || p.Contains("_mask_") || p.Contains("_arm_") || p.Contains("mask")) ti.sRGBTexture = false;
            if (p.Contains("_rgba")) ti.alphaIsTransparency = true;
            ti.maxTextureSize = 2048;
        }
    }
}
