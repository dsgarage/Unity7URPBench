using UnityEngine;

namespace Dsgarage.CsBench
{
    /// Canvas 直下に置く。Screen.safeArea をアンカーに反映(回転・解像度変化にも追従)
    public class SafeAreaRoot : MonoBehaviour
    {
        Rect _applied;
        void Awake() { Apply(); }
        void Update() { if (Screen.safeArea != _applied) Apply(); }   // 回転対応
        void Apply()
        {
            _applied = Screen.safeArea;
            var rt = (RectTransform)transform;
            rt.anchorMin = new Vector2(_applied.xMin / Screen.width, _applied.yMin / Screen.height);
            rt.anchorMax = new Vector2(_applied.xMax / Screen.width, _applied.yMax / Screen.height);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
