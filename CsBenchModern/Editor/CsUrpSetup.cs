using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Dsgarage.CsBench.Modern.Editor
{
    /// <summary>7000 では Render Pipeline Asset が無いとカメラも Overlay の Canvas も描かれないので、URP のアセットを作って割り当てる。</summary>
    public static class CsUrpSetup
    {
        const string RendererPath = "Assets/CsGenerated/CsUrp_Renderer.asset";
        const string AssetPath = "Assets/CsGenerated/CsUrp_Asset.asset";

        public static void Ensure()
        {
            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, RendererPath);
            var urp = UniversalRenderPipelineAsset.Create(rendererData);
            AssetDatabase.CreateAsset(urp, AssetPath);
            AssetDatabase.SaveAssets();

            GraphicsSettings.defaultRenderPipeline = urp;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
            }
            QualitySettings.SetQualityLevel(cur, false);
            AssetDatabase.SaveAssets();
        }
    }
}
