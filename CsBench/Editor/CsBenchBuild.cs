using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dsgarage.CsBench.Editor
{
    /// <summary>executeMethod の入口。-csLabel / -csBackend(Mono|IL2CPP|CoreCLR)/ -csOut(出力フォルダ)を受ける。</summary>
    public static class CsBenchBuild
    {
        const string GenDir = "Assets/CsGenerated";
        const string ScenePath = "Assets/CsGenerated/CsBench.unity";

        static string Arg(string name)
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == name) return a[i + 1];
            }
            return null;
        }

        public static void Build()
        {
            string label = Arg("-csLabel");
            string backend = Arg("-csBackend");
            string outDir = Arg("-csOut");
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(backend) || string.IsNullOrEmpty(outDir))
            {
                Debug.LogError("[CsBuild] -csLabel / -csBackend / -csOut が足りません");
                EditorApplication.Exit(2);
                return;
            }

            // シーンの生成
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            AssetDatabase.CreateFolder("Assets", "CsGenerated");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var appGo = new GameObject("CsBench");
            appGo.AddComponent<CsBenchApp>();
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x10, 0x14, 0x18, 0xFF);
            cam.cullingMask = 0;
            EditorSceneManager.SaveScene(scene, ScenePath);

            // 7000 だけ URP を割り当てる(Modern の Editor アセンブリがあるときだけ。6000.3 では何もしない)
            var urpType = Type.GetType("Dsgarage.CsBench.Modern.Editor.CsUrpSetup, Dsgarage.CsBench.Modern.Editor");
            var urpEnsure = urpType != null ? urpType.GetMethod("Ensure") : null;
            if (urpEnsure != null) urpEnsure.Invoke(null, null);
            Debug.Log("[CsBuild] urp=" + (urpEnsure != null ? "applied" : "absent"));
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // PlayerSettings
            PlayerSettings.companyName = "dsgarage";
            PlayerSettings.productName = "CsBench";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });

            // バックエンド(7000 には Mono2x が無いので Enum.Parse で名前から引く)
            string implName = backend == "Mono" ? "Mono2x" : backend;
            ScriptingImplementation impl;
            try
            {
                impl = (ScriptingImplementation)Enum.Parse(typeof(ScriptingImplementation), implName);
            }
            catch (Exception e)
            {
                Debug.LogError("[CsBuild] backend を解決できません: " + implName + " " + e.GetType().Name);
                EditorApplication.Exit(3);
                return;
            }
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, impl);
            if (backend == "IL2CPP")
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);
            }

            // StreamingAssets/cs_build.json
            string saDir = Path.Combine(Application.dataPath, "StreamingAssets");
            Directory.CreateDirectory(saDir);
            var info = new CsBuildInfo
            {
                label = label,
                backend = backend,
                unityVersion = Application.unityVersion,
                buildUtc = DateTime.UtcNow.ToString("o"),
            };
            File.WriteAllText(Path.Combine(saDir, "cs_build.json"), JsonUtility.ToJson(info));
            AssetDatabase.Refresh();

            Debug.Log("[CsBuild] label=" + label + " backend=" + backend + " impl=" + impl
                      + " unity=" + Application.unityVersion
                      + " api=" + PlayerSettings.GetApiCompatibilityLevel(NamedBuildTarget.Standalone)
                      + " gcIncremental=" + PlayerSettings.gcIncremental);

            Directory.CreateDirectory(outDir);
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(outDir, "CsBench.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary sum = report.summary;
            Debug.Log("[CsBuild] result=" + sum.result + " size=" + sum.totalSize + " time=" + sum.totalTime
                      + " errors=" + sum.totalErrors);
            EditorApplication.Exit(sum.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
