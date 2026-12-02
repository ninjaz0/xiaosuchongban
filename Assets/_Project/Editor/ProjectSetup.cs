using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Xiaosu.Bootstrap.Desktop;

namespace Xiaosu.EditorTools
{
    /// <summary>
    /// Idempotent project setup for the FUMI-37 macOS prototype: graybox material, desktop scene,
    /// build scene list, player settings and native plugin import settings.
    /// Batch: Unity -batchmode -quit -projectPath . -executeMethod Xiaosu.EditorTools.ProjectSetup.Run
    /// </summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/XiaosuDesktop.unity";
        public const string BaselineScenePath = "Assets/_Project/Scenes/BaselineDemo.unity";
        public const string MaterialPath = "Assets/_Project/Avatar/Graybox/Graybox_Lit.mat";
        public const string PluginPath = "Assets/Plugins/macOS/XiaosuDesktop.bundle";

        [MenuItem("Xiaosu/Prototype/Run Project Setup")]
        public static void Run()
        {
            var material = EnsureMaterial();
            EnsureScene(material);
            EnsureBuildScenes();
            ConfigurePlayer();
            ConfigurePlugin();
            AssetDatabase.SaveAssets();
            Debug.Log("[Xiaosu] Project setup complete.");
        }

        private static Material EnsureMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new BuildFailedException("URP Lit shader not found.");
            material = new Material(shader) { name = "Graybox_Lit" };
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", 0.3f);
            material.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        private static void EnsureScene(Material material)
        {
            var scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = Object.FindFirstObjectByType<XiaosuDesktopApp>();
            if (app == null)
            {
                var go = new GameObject("Xiaosu Desktop App");
                app = go.AddComponent<XiaosuDesktopApp>();
                SceneManager.MoveGameObjectToScene(go, scene);
            }
            var serialized = new SerializedObject(app);
            serialized.FindProperty("litMaterial").objectReferenceValue = material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static void EnsureBuildScenes()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != BaselineScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            if (File.Exists(BaselineScenePath)) scenes.Insert(1, new EditorBuildSettingsScene(BaselineScenePath, false));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Xiaosu";
            PlayerSettings.productName = "Xiaosu Companion";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.xiaosu.companion.prototype");
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 480;
            PlayerSettings.defaultScreenHeight = 320;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.allowFullscreenSwitch = false;
            PlayerSettings.macRetinaSupport = true;
            PlayerSettings.forceSingleInstance = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.SplashScreen.show = false;
        }

        private static void ConfigurePlugin()
        {
            if (!Directory.Exists(PluginPath)) return;
            AssetDatabase.ImportAsset(PluginPath, ImportAssetOptions.ForceUpdate);
            if (!(AssetImporter.GetAtPath(PluginPath) is PluginImporter importer)) return;
            importer.SetCompatibleWithAnyPlatform(false);
            importer.SetCompatibleWithEditor(false);
            importer.SetCompatibleWithPlatform(BuildTarget.StandaloneOSX, true);
            importer.SetCompatibleWithPlatform(BuildTarget.StandaloneWindows64, false);
            importer.SaveAndReimport();
        }
    }
}
