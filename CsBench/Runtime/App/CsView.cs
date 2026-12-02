using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace Dsgarage.CsBench
{
    /// <summary>画面の状態(ヘッダの 2 行目に出す)。</summary>
    public sealed class CsViewState
    {
        public string UnityVersion = "";
        public string RuntimeText = "";      // 例: "CoreCLR .NET 10.0.10"
        public string AllocMethod = "";
        public string Phase = "";            // BOOT / MEASURE / PRESENT
        public int Done;
        public int Total;
    }

    /// <summary>uGUI の画面。Canvas 直下に SafeAreaRoot を置き、全要素をその子にする。</summary>
    public sealed class CsView
    {
        public static readonly Color ColLegacy = new Color32(0xE4, 0x57, 0x2E, 0xFF);
        public static readonly Color ColLegacyInterp = new Color32(0xF3, 0xA7, 0x12, 0xFF);
        public static readonly Color ColImproved9 = new Color32(0x2E, 0x86, 0xAB, 0xFF);
        public static readonly Color ColModern = new Color32(0x3B, 0xB2, 0x73, 0xFF);
        public static readonly Color ColRef = new Color32(0x9A, 0xA0, 0xA6, 0xFF);

        const int MaxRows = 4;
        const float RowH = 44f;

        Font _font;
        RectTransform _safe;
        Text _title;
        Text _sub;
        CsChartGraphic _allocChart;
        CsChartGraphic _timeChart;
        Text _allocTitle;
        Text _timeTitle;
        Text _allocLegend;
        Text _timeLegend;
        readonly List<Text> _allocXLabels = new List<Text>();
        readonly List<Text> _allocYLabels = new List<Text>();
        readonly List<Text> _timeXLabels = new List<Text>();
        readonly List<Text> _timeYLabels = new List<Text>();
        Text[] _tableHeader;
        Image[] _rowSwatch;
        Text[][] _rowCells;      // [row][col]

        static readonly float[] ColX = { 44f, 760f, 910f, 1060f, 1210f, 1360f, 1510f, 1660f };
        static readonly float[] ColW = { 700f, 140f, 140f, 140f, 140f, 140f, 140f, 180f };

        public static Color TierColor(string tier)
        {
            switch (tier)
            {
                case CsTier.Legacy: return ColLegacy;
                case CsTier.LegacyInterp: return ColLegacyInterp;
                case CsTier.Improved9: return ColImproved9;
                case CsTier.Modern: return ColModern;
                default: return ColRef;
            }
        }

        public static string ColorHex(Color c)
        {
            Color32 k = c;
            return k.r.ToString("X2") + k.g.ToString("X2") + k.b.ToString("X2");
        }

        // ---- 構築 ----

        public void Build()
        {
            _font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "Arial" }, 32);

            var canvasGo = new GameObject("CsCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            _safe = (RectTransform)safeGo.transform;
            _safe.anchorMin = Vector2.zero;
            _safe.anchorMax = Vector2.one;
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            safeGo.AddComponent<SafeAreaRoot>();

            // ヘッダ (40,24, 1840x110)
            _title = NewText(_safe, "Title", 44, TextAnchor.UpperLeft, Color.white);
            SetTopLeft(_title.rectTransform, 40, 24, 1840, 60);
            _sub = NewText(_safe, "Sub", 26, TextAnchor.UpperLeft, new Color32(0xB8, 0xC0, 0xC8, 0xFF));
            SetTopLeft(_sub.rectTransform, 44, 84, 1836, 50);

            // グラフ 2 枚
            _allocChart = NewChart(_safe, "AllocChart", 40, 160, 900, 600, CsChartGraphic.YMode.AllocBytes);
            _timeChart = NewChart(_safe, "TimeChart", 980, 160, 900, 600, CsChartGraphic.YMode.TimeNs);
            _allocTitle = ChartTitle(_allocChart, "1 回あたりの割り当て(bytes)", 0);
            _timeTitle = ChartTitle(_timeChart, "1 要素あたりの時間(ns)", 0);
            _allocLegend = ChartTitle(_allocChart, "", 1);
            _timeLegend = ChartTitle(_timeChart, "", 1);
            BuildAxisLabels(_allocChart, _allocXLabels, _allocYLabels);
            BuildAxisLabels(_timeChart, _timeXLabels, _timeYLabels);

            // 表 (40,790, 1840x250)
            BuildTable();
        }

        static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void SetTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        Text NewText(Transform parent, string name, int size, TextAnchor anchor, Color color)
        {
            var rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.raycastTarget = false;
            return t;
        }

        CsChartGraphic NewChart(Transform parent, string name, float x, float y, float w, float h, CsChartGraphic.YMode mode)
        {
            var rt = NewRect(name, parent);
            SetTopLeft(rt, x, y, w, h);
            var g = rt.gameObject.AddComponent<CsChartGraphic>();
            g.raycastTarget = false;
            g.Mode = mode;
            return g;
        }

        Text ChartTitle(CsChartGraphic chart, string text, int line)
        {
            var t = NewText(chart.transform, line == 0 ? "ChartTitle" : "ChartLegend", line == 0 ? 30 : 24,
                TextAnchor.UpperLeft, Color.white);
            SetTopLeft(t.rectTransform, 12, line == 0 ? 8 : 48, 876, 36);
            t.text = text;
            return t;
        }

        void BuildAxisLabels(CsChartGraphic chart, List<Text> xs, List<Text> ys)
        {
            var gray = new Color32(0xB8, 0xC0, 0xC8, 0xFF);
            for (int e = 1; e <= 6; e++)
            {
                var t = NewText(chart.transform, "XL" + e, 22, TextAnchor.MiddleCenter, gray);
                SetCenter(t.rectTransform, 100, 28);
                xs.Add(t);
            }
            for (int lv = 0; lv < chart.YLevelCount; lv++)
            {
                var t = NewText(chart.transform, "YL" + lv, 22, TextAnchor.MiddleRight, gray);
                SetCenter(t.rectTransform, 100, 28);
                ys.Add(t);
            }
        }

        static void SetCenter(RectTransform rt, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
        }

        void BuildTable()
        {
            var table = NewRect("Table", _safe);
            SetTopLeft(table, 40, 790, 1840, 250);
            var gray = new Color32(0xB8, 0xC0, 0xC8, 0xFF);
            string[] heads = { "書き方", "割当B @100", "@10k", "@最大", "ns/要素 @100", "@10k", "@最大", "GC0/1000万要素" };
            _tableHeader = new Text[heads.Length];
            for (int c = 0; c < heads.Length; c++)
            {
                var t = NewText(table, "H" + c, 24, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, gray);
                SetTopLeft(t.rectTransform, ColX[c], 0, ColW[c], RowH);
                t.text = heads[c];
                _tableHeader[c] = t;
            }
            _rowSwatch = new Image[MaxRows];
            _rowCells = new Text[MaxRows][];
            for (int r = 0; r < MaxRows; r++)
            {
                var sw = NewRect("Sw" + r, table);
                SetTopLeft(sw, 6, (r + 1) * RowH + 10, 24, 24);
                var img = sw.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                _rowSwatch[r] = img;
                _rowCells[r] = new Text[heads.Length];
                for (int c = 0; c < heads.Length; c++)
                {
                    int size = c == 0 ? 26 : 28;
                    var t = NewText(table, "R" + r + "C" + c, size, c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Color.white);
                    SetTopLeft(t.rectTransform, ColX[c], (r + 1) * RowH, ColW[c], RowH);
                    _rowCells[r][c] = t;
                }
            }
            ClearTable();
        }

        void ClearTable()
        {
            for (int r = 0; r < MaxRows; r++)
            {
                _rowSwatch[r].enabled = false;
                for (int c = 0; c < _rowCells[r].Length; c++) _rowCells[r][c].text = "";
            }
        }

        // ---- 表示 ----

        static string UnitFormat(double v)
        {
            if (v < 0) return "-";
            var inv = CultureInfo.InvariantCulture;
            if (v >= 1e9) return (v / 1e9).ToString("F1", inv) + "G";
            if (v >= 1e6) return (v / 1e6).ToString("F1", inv) + "M";
            if (v >= 1e4) return (v / 1e3).ToString("F1", inv) + "k";
            if (v >= 100) return v.ToString("F0", inv);
            return v.ToString("F1", inv);
        }

        static string NsFormat(double v)
        {
            if (v < 0) return "-";
            var inv = CultureInfo.InvariantCulture;
            if (v >= 1000) return v.ToString("F0", inv);
            return v.ToString("F2", inv);
        }

        static string NLabel(int e)
        {
            switch (e)
            {
                case 1: return "10";
                case 2: return "100";
                case 3: return "1k";
                case 4: return "10k";
                case 5: return "100k";
                default: return "1M";
            }
        }

        void UpdateHeader(string titleText, CsViewState st)
        {
            _title.text = titleText;
            string phase = st.Phase;
            if (st.Total > 0 && st.Phase != "BOOT") phase += " " + st.Done + "/" + st.Total;
            _sub.text = "Unity " + st.UnityVersion + " | " + st.RuntimeText + " | 割り当て: " + st.AllocMethod + " | " + phase;
        }

        void UpdateAxes(CsChartGraphic chart, List<Text> xl, List<Text> yl, bool alloc)
        {
            chart.XMinLog = 1.0;
            for (int i = 0; i < xl.Count; i++)
            {
                int e = i + 1;
                bool visible = e <= chart.XMaxLog + 1e-9;
                xl[i].gameObject.SetActive(visible);
                if (!visible) continue;
                xl[i].text = NLabel(e);
                Vector2 p = chart.MapX(Math.Pow(10, e));
                xl[i].rectTransform.anchoredPosition = new Vector2(p.x, p.y - 22f);
            }
            Rect plot = chart.PlotArea;
            for (int lv = 0; lv < yl.Count; lv++)
            {
                string text;
                if (alloc) text = lv == 0 ? "0" : (lv == 1 ? "1" : (lv == 2 ? "10" : "1e" + (lv - 1)));
                else text = lv == 0 ? "0.1" : (lv == 1 ? "1" : (lv == 2 ? "10" : (lv == 3 ? "100" : "1e" + (lv - 1))));
                yl[lv].text = text;
                float y = plot.yMin + chart.LevelToT(lv) * plot.height;
                yl[lv].rectTransform.anchoredPosition = new Vector2(plot.xMin - 62f, y);
            }
        }

        string Legend(List<CsSeries> series)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < series.Count; i++)
            {
                if (i > 0) sb.Append("  ");
                sb.Append("<color=#").Append(ColorHex(series[i].Color)).Append(">■</color> ").Append(series[i].Name);
            }
            return sb.ToString();
        }

        public void ShowBoot(CsViewState st)
        {
            UpdateHeader("C# の書き方と GC の計測", st);
            _allocChart.SetSeries(null);
            _timeChart.SetSeries(null);
            _allocLegend.text = "";
            _timeLegend.text = "";
            UpdateAxes(_allocChart, _allocXLabels, _allocYLabels, true);
            UpdateAxes(_timeChart, _timeXLabels, _timeYLabels, false);
            ClearTable();
        }

        public void Show(ScenarioInfo sc, List<CellResult> results, CsRefLoader refs, CsViewState st)
        {
            UpdateHeader(sc.Id + " " + sc.TitleJa, st);

            // 系列(variant ごと)
            var allocSeries = new List<CsSeries>();
            var timeSeries = new List<CsSeries>();
            var variantOrder = new List<string>();
            var tierOf = new Dictionary<string, string>();
            foreach (var r in results)
            {
                if (r.Scenario != sc.Id || r.Ok != 1) continue;
                if (!variantOrder.Contains(r.Variant)) { variantOrder.Add(r.Variant); tierOf[r.Variant] = r.Tier; }
            }
            variantOrder.Sort((a, b) => TierRank(tierOf[a]).CompareTo(TierRank(tierOf[b])));
            double xMaxLog = sc.Sizes.Length > 0 ? Math.Log10(sc.Sizes[sc.Sizes.Length - 1]) : 6.0;
            xMaxLog = Math.Min(6.0, Math.Max(2.0, Math.Ceiling(xMaxLog - 1e-9)));
            _allocChart.XMaxLog = xMaxLog;
            _timeChart.XMaxLog = xMaxLog;

            foreach (string variant in variantOrder)
            {
                var sa = new CsSeries { Name = CsText.TierLabel(tierOf[variant]), Color = TierColor(tierOf[variant]) };
                var st2 = new CsSeries { Name = sa.Name, Color = sa.Color };
                foreach (var r in results)
                {
                    if (r.Scenario != sc.Id || r.Variant != variant || r.Ok != 1) continue;
                    sa.X.Add(r.N); sa.Y.Add(r.AllocBytesPerOp < 0 ? 0 : r.AllocBytesPerOp);
                    st2.X.Add(r.N); st2.Y.Add(r.NsPerElemMedian);
                }
                allocSeries.Add(sa);
                timeSeries.Add(st2);
            }
            // 参照の線(軸 b)
            List<CsRefLoader.Point> refPts = refs != null ? refs.Get(sc.Id) : null;
            if (refPts != null && refPts.Count > 0)
            {
                var ra = new CsSeries { Name = "参照: " + refs.Label + " の従来の書き方", Color = ColRef };
                var rt = new CsSeries { Name = ra.Name, Color = ColRef };
                foreach (var pt in refPts)
                {
                    ra.X.Add(pt.N); ra.Y.Add(pt.Alloc < 0 ? 0 : pt.Alloc);
                    rt.X.Add(pt.N); rt.Y.Add(pt.NsPerElem);
                }
                allocSeries.Add(ra);
                timeSeries.Add(rt);
            }
            _allocChart.SetSeries(allocSeries);
            _timeChart.SetSeries(timeSeries);
            _allocLegend.text = Legend(allocSeries);
            _timeLegend.text = Legend(timeSeries);
            UpdateAxes(_allocChart, _allocXLabels, _allocYLabels, true);
            UpdateAxes(_timeChart, _timeXLabels, _timeYLabels, false);

            // 表
            ClearTable();
            int maxSize = sc.Sizes.Length > 0 ? sc.Sizes[sc.Sizes.Length - 1] : 0;
            int atMax = 0;
            foreach (var r in results) { if (r.Scenario == sc.Id && r.Ok == 1 && r.N > atMax) atMax = r.N; }
            if (atMax == 0) atMax = maxSize;
            for (int row = 0; row < variantOrder.Count && row < MaxRows; row++)
            {
                string variant = variantOrder[row];
                _rowSwatch[row].enabled = true;
                _rowSwatch[row].color = TierColor(tierOf[variant]);
                _rowCells[row][0].text = CsText.Describe(sc.Id, variant);
                int[] pts = { 100, 10000, atMax };
                for (int k = 0; k < 3; k++)
                {
                    CellResult cr = Find(results, sc.Id, variant, pts[k]);
                    _rowCells[row][1 + k].text = cr == null ? "-" : UnitFormat(cr.AllocBytesPerOp);
                    _rowCells[row][4 + k].text = cr == null ? "-" : NsFormat(cr.NsPerElemMedian);
                }
                CellResult last = Find(results, sc.Id, variant, atMax);
                _rowCells[row][7].text = last == null ? "-" : last.Gc0Per10MElem.ToString("F1", CultureInfo.InvariantCulture);
            }
        }

        static int TierRank(string tier)
        {
            switch (tier)
            {
                case CsTier.Legacy: return 0;
                case CsTier.LegacyInterp: return 1;
                case CsTier.Improved9: return 2;
                case CsTier.Modern: return 3;
                default: return 4;
            }
        }

        static CellResult Find(List<CellResult> results, string scenario, string variant, int n)
        {
            for (int i = results.Count - 1; i >= 0; i--)
            {
                var r = results[i];
                if (r.Scenario == scenario && r.Variant == variant && r.N == n && r.Ok == 1) return r;
            }
            return null;
        }
    }
}
