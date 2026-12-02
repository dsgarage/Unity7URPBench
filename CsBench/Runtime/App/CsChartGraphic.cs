using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dsgarage.CsBench
{
    /// <summary>折れ線グラフの 1 系列。X は規模 N、Y は値。</summary>
    public sealed class CsSeries
    {
        public string Name;
        public Color Color;
        public readonly List<double> X = new List<double>();
        public readonly List<double> Y = new List<double>();
    }

    /// <summary>MaskableGraphic による自作の対数軸グラフ(格子・折れ線・点を四角形で描く)。</summary>
    public sealed class CsChartGraphic : MaskableGraphic
    {
        public enum YMode { AllocBytes, TimeNs }

        public const float MarginLeft = 120f;
        public const float MarginRight = 30f;
        public const float MarginTop = 84f;
        public const float MarginBottom = 56f;

        public YMode Mode = YMode.AllocBytes;
        public double XMinLog = 1.0;      // log10(10)
        public double XMaxLog = 6.0;      // log10(1M)

        static readonly Color BackColor = new Color32(0x17, 0x1C, 0x22, 0xFF);
        static readonly Color GridColor = new Color(1f, 1f, 1f, 0.25f);

        List<CsSeries> _series = new List<CsSeries>();

        /// <summary>Y の段(目盛り)の数。AllocBytes は 0 の行 + 1〜1e9 の 10 段 = 11 本、TimeNs は 0.1〜1e4 の 6 本。</summary>
        public int YLevelCount { get { return Mode == YMode.AllocBytes ? 11 : 6; } }

        public void SetSeries(List<CsSeries> series)
        {
            _series = series ?? new List<CsSeries>();
            SetVerticesDirty();
        }

        public Rect PlotArea
        {
            get
            {
                Rect r = rectTransform.rect;
                return new Rect(r.xMin + MarginLeft, r.yMin + MarginBottom,
                    Math.Max(1f, r.width - MarginLeft - MarginRight),
                    Math.Max(1f, r.height - MarginBottom - MarginTop));
            }
        }

        /// <summary>目盛りの段 level(0〜YLevelCount-1)の 0〜1 の高さ。</summary>
        public float LevelToT(int level)
        {
            return level / (float)(YLevelCount - 1);
        }

        float XToT(double n)
        {
            double t = (Math.Log10(Math.Max(1.0, n)) - XMinLog) / Math.Max(1e-9, XMaxLog - XMinLog);
            return (float)Math.Min(1.0, Math.Max(0.0, t));
        }

        float YToT(double v)
        {
            if (Mode == YMode.AllocBytes)
            {
                if (v <= 0) return 0f;
                double level = 1.0 + Math.Log10(Math.Max(1.0, v));      // 1 → 段 1、1e9 → 段 10
                level = Math.Min(10.0, Math.Max(1.0, level));
                return (float)(level / 10.0);
            }
            double lv = Math.Log10(Math.Max(1e-9, v));                   // 0.1〜1e4
            double t = (lv + 1.0) / 5.0;
            return (float)Math.Min(1.0, Math.Max(0.0, t));
        }

        /// <summary>規模 N と値を、この RectTransform のローカル座標にする。</summary>
        public Vector2 Map(double n, double v)
        {
            Rect p = PlotArea;
            return new Vector2(p.xMin + XToT(n) * p.width, p.yMin + YToT(v) * p.height);
        }

        public Vector2 MapX(double n)
        {
            Rect p = PlotArea;
            return new Vector2(p.xMin + XToT(n) * p.width, p.yMin);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect p = PlotArea;
            AddRect(vh, p.xMin, p.yMin, p.xMax, p.yMax, BackColor);

            // 格子線: 縦は N の 10 のべき乗、横は目盛りの段ごと
            for (int e = (int)Math.Ceiling(XMinLog); e <= (int)Math.Floor(XMaxLog + 1e-9); e++)
            {
                float x = p.xMin + (float)((e - XMinLog) / (XMaxLog - XMinLog)) * p.width;
                AddRect(vh, x - 0.5f, p.yMin, x + 0.5f, p.yMax, GridColor);
            }
            for (int lv = 0; lv < YLevelCount; lv++)
            {
                float y = p.yMin + LevelToT(lv) * p.height;
                AddRect(vh, p.xMin, y - 0.5f, p.xMax, y + 0.5f, GridColor);
            }

            // 系列(太さ 4px の折れ線と 12px の点)
            for (int si = 0; si < _series.Count; si++)
            {
                CsSeries s = _series[si];
                int count = Math.Min(s.X.Count, s.Y.Count);
                Color col = s.Color;
                Vector2 prev = Vector2.zero;
                for (int i = 0; i < count; i++)
                {
                    Vector2 cur = Map(s.X[i], s.Y[i]);
                    if (i > 0) AddLine(vh, prev, cur, 4f, col);
                    prev = cur;
                }
                for (int i = 0; i < count; i++)
                {
                    Vector2 cur = Map(s.X[i], s.Y[i]);
                    AddRect(vh, cur.x - 6f, cur.y - 6f, cur.x + 6f, cur.y + 6f, col);
                }
            }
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

        static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color c)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.001f) return;
            Vector2 nrm = new Vector2(-d.y, d.x) / len * (thickness * 0.5f);
            int i0 = vh.currentVertCount;
            vh.AddVert(new Vector3(a.x + nrm.x, a.y + nrm.y), c, Vector2.zero);
            vh.AddVert(new Vector3(a.x - nrm.x, a.y - nrm.y), c, Vector2.zero);
            vh.AddVert(new Vector3(b.x - nrm.x, b.y - nrm.y), c, Vector2.zero);
            vh.AddVert(new Vector3(b.x + nrm.x, b.y + nrm.y), c, Vector2.zero);
            vh.AddTriangle(i0, i0 + 1, i0 + 2);
            vh.AddTriangle(i0 + 2, i0 + 3, i0);
        }
    }
}
