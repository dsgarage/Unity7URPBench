using UnityEngine;
using UnityEngine.UI;

namespace Dsgarage.CsBench
{
    /// <summary>直近 600 フレームのフレーム時間の棒グラフ(灰青 = frame、青 = C# の処理、赤 = GC フレーム)。</summary>
    public sealed class WaveFrameGraph : MaskableGraphic
    {
        public const int Count = 600;
        public const float MaxMs = 50f;
        public const float MarginLeft = 100f;
        public const float MarginTop = 40f;
        public const float MarginRight = 8f;
        public const float MarginBottom = 8f;

        static readonly Color BackColor = new Color32(0x16, 0x1B, 0x22, 0xFF);
        static readonly Color LineColor = new Color(1f, 1f, 1f, 0.35f);
        static readonly Color FrameColor = new Color32(0x5B, 0x6B, 0x7A, 0xFF);
        static readonly Color ScriptColor = new Color32(0x2E, 0x86, 0xAB, 0xFF);
        static readonly Color GcColor = new Color32(0xE4, 0x57, 0x2E, 0xFF);

        readonly float[] _frameMs = new float[Count];
        readonly float[] _scriptMs = new float[Count];
        readonly bool[] _gc = new bool[Count];
        int _head;      // 次に書く位置
        int _filled;

        public Rect PlotArea
        {
            get
            {
                Rect r = rectTransform.rect;
                return new Rect(r.xMin + MarginLeft, r.yMin + MarginBottom,
                    Mathf.Max(1f, r.width - MarginLeft - MarginRight),
                    Mathf.Max(1f, r.height - MarginTop - MarginBottom));
            }
        }

        /// <summary>ms の高さ(ローカル座標の y)。ラベルの配置用。</summary>
        public float MsToY(float ms)
        {
            Rect p = PlotArea;
            return p.yMin + Mathf.Clamp01(ms / MaxMs) * p.height;
        }

        public void Push(float frameMs, float scriptMs, bool gc)
        {
            _frameMs[_head] = frameMs;
            _scriptMs[_head] = scriptMs;
            _gc[_head] = gc;
            _head = (_head + 1) % Count;
            if (_filled < Count) _filled++;
            SetVerticesDirty();
        }

        /// <summary>直近 600 フレームのフレーム時間の最大。</summary>
        public float MaxFrameMs()
        {
            float m = 0f;
            for (int i = 0; i < _filled; i++) { if (_frameMs[i] > m) m = _frameMs[i]; }
            return m;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect p = PlotArea;
            AddRect(vh, p.xMin, p.yMin, p.xMax, p.yMax, BackColor);

            float barW = p.width / Count;
            for (int k = 0; k < _filled; k++)
            {
                // 古い順に左から。新しいほど右に寄せる
                int idx = (_head - _filled + k + Count * 2) % Count;
                float x0 = p.xMin + (Count - _filled + k) * barW;
                float x1 = x0 + barW;
                float f = _frameMs[idx];
                float h = Mathf.Clamp01(f / MaxMs) * p.height;
                bool over = f > MaxMs;
                if (_gc[idx])
                {
                    AddRect(vh, x0, p.yMin, x1, p.yMin + h, GcColor);
                    float my = Mathf.Min(p.yMin + h, p.yMax - 6f);
                    AddRect(vh, x0, my, x1, my + 6f, GcColor);
                }
                else
                {
                    AddRect(vh, x0, p.yMin, x1, p.yMin + h, FrameColor);
                    float sh = Mathf.Clamp01(_scriptMs[idx] / MaxMs) * p.height;
                    if (sh > h) sh = h;
                    AddRect(vh, x0, p.yMin, x1, p.yMin + sh, ScriptColor);
                }
                if (over) AddRect(vh, x0, p.yMax - 4f, x1, p.yMax, Color.white);
            }

            // 16.7ms と 33.3ms の横線
            float y1 = MsToY(16.7f);
            float y2 = MsToY(33.3f);
            AddRect(vh, p.xMin, y1 - 0.5f, p.xMax, y1 + 0.5f, LineColor);
            AddRect(vh, p.xMin, y2 - 0.5f, p.xMax, y2 + 0.5f, LineColor);
        }

        static void AddRect(VertexHelper vh, float x0, float y0, float x1, float y1, Color c)
        {
            int b = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), c, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1), c, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0), c, Vector2.zero);
            vh.AddTriangle(b, b + 1, b + 2);
            vh.AddTriangle(b + 2, b + 3, b);
        }
    }
}
