using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ColonyCrew.EditorTools
{
    public static partial class CrewSetup
    {
        static partial void BuildSceneImpl()
        {
            GlbLegacy();
            Directory.CreateDirectory("Assets/Resources/Net");
            MakePrefab("Assets/Resources/Net/Player.prefab", g =>
            {
                var cc = g.AddComponent<CharacterController>(); cc.radius = 0.4f; cc.height = 1.8f; cc.center = new Vector3(0, 0.9f, 0); cc.slopeLimit = 50f; cc.stepOffset = 0.5f; cc.skinWidth = 0.05f;
                g.AddComponent<NetworkObject>();
                var nt = g.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
                nt.SyncRotAngleX = false; nt.SyncRotAngleZ = false; nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false; nt.Interpolate = true;
                g.AddComponent<PlayerNet>();
            });
            MakePrefab("Assets/Resources/Net/Colony.prefab", g =>
            {
                g.AddComponent<NetworkObject>();
                g.AddComponent<Colony>();
            });
            MakePrefab("Assets/Resources/Net/Rover.prefab", g =>
            {
                g.AddComponent<NetworkObject>();
                var nt = g.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
                nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false; nt.Interpolate = true;
                g.AddComponent<Rover>();
            });
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, Scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Crew] scene + prefabs built");
        }

        static void MakePrefab(string path, System.Action<GameObject> fill)
        {
            var g = new GameObject(Path.GetFileNameWithoutExtension(path));
            fill(g);
            PrefabUtility.SaveAsPrefabAsset(g, path);
            Object.DestroyImmediate(g);
        }

        /// <summary>glTFast imports animation for Mecanim by default; the game plays clips by name with the legacy Animation component.</summary>
        [MenuItem("Tools/Colony Crew/GLB Legacy Animation")]
        public static void GlbLegacy()
        {
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("", new[] { "Assets/Resources/M/S" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!p.EndsWith(".glb")) continue;
                var imp = AssetImporter.GetAtPath(p);
                if (imp == null) continue;
                var so = new SerializedObject(imp);
                var prop = so.FindProperty("importSettings.animationMethod");
                if (prop == null) { Debug.LogWarning("[Crew] no animationMethod on " + p); continue; }
                if (prop.intValue == 1) continue;
                prop.intValue = 1; // Legacy
                so.ApplyModifiedPropertiesWithoutUndo();
                imp.SaveAndReimport();
                changed++;
            }
            Debug.Log("[Crew] glb set to legacy: " + changed);
        }

        public static void Prepare()
        {
            Setup();
            BuildScene();
            Report();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
