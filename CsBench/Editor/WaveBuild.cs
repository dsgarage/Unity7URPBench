using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Dsgarage.CsBench.Editor
{
    /// <summary>波打つ Mesh(#5)のビルドの入口。-csLabel / -csBackend(Mono|IL2CPP|CoreCLR)/ -csOut(出力フォルダ)/ -csGcIncremental(0|1、省略可)を受ける。</summary>
    public static class WaveBuild
    {
        const string GenDir = "Assets/CsGenerated";
        const string ScenePath = "Assets/CsGenerated/Wave.unity";
        const string MatPath = "Assets/CsGenerated/WaveHeight.mat";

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
            string gcInc = Arg("-csGcIncremental");
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(backend) || string.IsNullOrEmpty(outDir))
            {
                Debug.LogError("[WaveBuild] -csLabel / -csBackend / -csOut が足りません");
                EditorApplication.Exit(2);
                return;
            }

            // 生成物の作り直し(CsUrpSetup がこのフォルダを前提にしている)
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            AssetDatabase.CreateFolder("Assets", "CsGenerated");

            // シーンの生成
            Shader sh = Shader.Find("Dsgarage/WaveHeight");
            if (sh == null)
            {
                Debug.LogError("[WaveBuild] shader not found: Dsgarage/WaveHeight");
                EditorApplication.Exit(4);
                return;
            }
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, MatPath);

            var waveGo = new GameObject("Wave");
            var mf = waveGo.AddComponent<MeshFilter>();
            var mr = waveGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 11f, -15f);
            camGo.transform.rotation = Quaternion.Euler(38f, 0f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(0x10, 0x14, 0x18, 0xFF);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.cullingMask = ~0;
            cam.rect = WaveHud.CamRect;

            var appGo = new GameObject("WaveApp");
            var app = appGo.AddComponent<WaveApp>();
            app.Target = mf;
            app.Cam = cam;
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();

            // 7000 だけ URP を割り当てる(Modern の Editor アセンブリがあるときだけ。6000.3 では何もしない)
            var urpType = Type.GetType("Dsgarage.CsBench.Modern.Editor.CsUrpSetup, Dsgarage.CsBench.Modern.Editor");
            var urpEnsure = urpType != null ? urpType.GetMethod("Ensure") : null;
            if (urpEnsure != null) urpEnsure.Invoke(null, null);
            Debug.Log("[WaveBuild] urp=" + (urpEnsure != null ? "applied" : "absent"));
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // PlayerSettings(colorSpace は変えない)
            PlayerSettings.companyName = "dsgarage";
            PlayerSettings.productName = "WaveMesh";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });

            // バックエンド(7000 には Mono2x が無いので Enum.Parse で名前から引く)
            string implName = backend == "Mono" ? "Mono2x" : backend;
            ScriptingImplementation impl;
            try
            {
                impl = (ScriptingImplementation)Enum.Parse(typeof(ScriptingImplementation), implName);
            }
            catch (Exception e)
            {
                Debug.LogError("[WaveBuild] backend を解決できません: " + implName + " " + e.GetType().Name);
                EditorApplication.Exit(3);
                return;
            }
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, impl);
            if (backend == "IL2CPP")
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);
            }

            // インクリメンタル GC(指定があるときだけ変え、ビルド後に必ず元へ戻す)
            bool prevInc = PlayerSettings.gcIncremental;
            bool incChanged = false;
            if (gcInc == "0" || gcInc == "1")
            {
                PlayerSettings.gcIncremental = gcInc == "1";
                incChanged = true;
            }

            int exitCode = 1;
            try
            {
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

                Debug.Log("[WaveBuild] label=" + label + " backend=" + backend + " impl=" + impl
                          + " unity=" + Application.unityVersion
                          + " gcIncremental=" + PlayerSettings.gcIncremental);

                Directory.CreateDirectory(outDir);
                var opts = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = Path.Combine(outDir, "WaveMesh.exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                };
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary sum = report.summary;
                Debug.Log("[WaveBuild] result=" + sum.result + " size=" + sum.totalSize + " time=" + sum.totalTime
                          + " errors=" + sum.totalErrors);
                exitCode = sum.result == BuildResult.Succeeded ? 0 : 1;
            }
            finally
            {
                if (incChanged)
                {
                    PlayerSettings.gcIncremental = prevInc;
                    AssetDatabase.SaveAssets();
                }
            }
            EditorApplication.Exit(exitCode);
        }
    }
}
