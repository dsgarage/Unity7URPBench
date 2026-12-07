using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace U7Bench.Editor
{
    /// <summary>LED パネルの GI(#7)のビルドの入口。-lgLabel / -lgBackend(Mono|IL2CPP|CoreCLR)/ -lgOut / -lgUpstream を受ける。</summary>
    public static class LgBuild
    {
        const string GenDir = "Assets/U7Bench/Generated";
        const string BootScene = "Assets/U7Bench/Generated/LgBoot.unity";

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
            string label = Arg("-lgLabel");
            string backend = Arg("-lgBackend");
            string outDir = Arg("-lgOut");
            string upstream = Arg("-lgUpstream");
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(backend) || string.IsNullOrEmpty(outDir) || string.IsNullOrEmpty(upstream))
            {
                Debug.LogError("[LgBuild] -lgLabel / -lgBackend / -lgOut / -lgUpstream が足りません");
                EditorApplication.Exit(2);
                return;
            }

            // 生成物の作り直し
            if (AssetDatabase.IsValidFolder(GenDir)) AssetDatabase.DeleteAsset(GenDir);
            if (!AssetDatabase.IsValidFolder("Assets/U7Bench")) AssetDatabase.CreateFolder("Assets", "U7Bench");
            AssetDatabase.CreateFolder("Assets/U7Bench", "Generated");

            // 起動用のシーン(空のシーン + LgBenchApp)
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var appGo = new GameObject("LgBenchApp");
            appGo.AddComponent<LgBenchApp>();
            EditorSceneManager.SaveScene(scene, BootScene);
            AssetDatabase.SaveAssets();

            // シーンの一覧
            string[] scenePaths =
            {
                BootScene,
                LgCases.SetScene,
                LgCases.MinScene,
                LgCases.ArenaScene,
            };
            var buildScenes = new EditorBuildSettingsScene[scenePaths.Length];
            for (int i = 0; i < scenePaths.Length; i++)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePaths[i]) == null)
                {
                    Debug.LogError("[LgBuild] scene not found: " + scenePaths[i]);
                    EditorApplication.Exit(4);
                    return;
                }
                buildScenes[i] = new EditorBuildSettingsScene(scenePaths[i], true);
            }
            EditorBuildSettings.scenes = buildScenes;

            // Always Included に Hidden のシェーダー 2 本を足す(Shader.Find が実行時に呼ばれるため)
            Shader depth = Shader.Find("Hidden/LedGiSample/Depth");
            Shader fog = Shader.Find("Hidden/LedGiSample/Fog");
            if (depth == null || fog == null)
            {
                Debug.LogError("[LgBuild] shader not found: depth=" + (depth != null) + " fog=" + (fog != null));
                EditorApplication.Exit(5);
                return;
            }
            string depthState = AddAlwaysIncluded(depth);
            string fogState = AddAlwaysIncluded(fog);
            AssetDatabase.SaveAssets();
            Debug.Log("[LgBuild] alwaysIncluded=Depth:" + depthState + ",Fog:" + fogState);

            // PlayerSettings(colorSpace と graphicsJobs は変えない)
            PlayerSettings.companyName = "dsgarage";
            PlayerSettings.productName = "LedGiBench";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.enableFrameTimingStats = true;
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
                Debug.LogError("[LgBuild] backend を解決できません: " + implName + " " + e.GetType().Name);
                EditorApplication.Exit(3);
                return;
            }
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, impl);
            if (backend == "IL2CPP")
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Minimal);
            }

            // StreamingAssets/lg_build.json
            string saDir = Path.Combine(Application.dataPath, "StreamingAssets");
            Directory.CreateDirectory(saDir);
            string urpVersion = "";
            try
            {
                var pi = UnityEditor.PackageManager.PackageInfo.FindForAssembly(
                    typeof(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset).Assembly);
                if (pi != null && pi.version != null) urpVersion = pi.version;
            }
            catch (Exception) { }
            var info = new LgBuildInfo
            {
                label = label,
                backend = backend,
                unity_version = Application.unityVersion,
                upstream_commit = upstream,
                build_utc = DateTime.UtcNow.ToString("o"),
                graphics_jobs = PlayerSettings.graphicsJobs,
                urp_version = urpVersion,
            };
            File.WriteAllText(Path.Combine(saDir, "lg_build.json"), JsonUtility.ToJson(info));
            AssetDatabase.Refresh();

            Debug.Log("[LgBuild] label=" + label + " backend=" + backend + " impl=" + impl
                      + " unity=" + Application.unityVersion + " urp=" + urpVersion
                      + " colorSpace=" + PlayerSettings.colorSpace + " graphicsJobs=" + PlayerSettings.graphicsJobs
                      + " upstream=" + upstream);

            Directory.CreateDirectory(outDir);
            var opts = new BuildPlayerOptions
            {
                scenes = scenePaths,
                locationPathName = Path.Combine(outDir, "LedGiBench.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary sum = report.summary;
            Debug.Log("[LgBuild] result=" + sum.result + " size=" + sum.totalSize + " time=" + sum.totalTime
                      + " errors=" + sum.totalErrors);
            EditorApplication.Exit(sum.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>GraphicsSettings の Always Included Shaders に無ければ足す。"added" か "present" を返す。</summary>
        static string AddAlwaysIncluded(Shader shader)
        {
            var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
            var so = new SerializedObject(gs);
            SerializedProperty arr = so.FindProperty("m_AlwaysIncludedShaders");
            for (int i = 0; i < arr.arraySize; i++)
            {
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == shader) return "present";
            }
            int idx = arr.arraySize;
            arr.InsertArrayElementAtIndex(idx);
            arr.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
            so.ApplyModifiedProperties();
            return "added";
        }
    }
}
