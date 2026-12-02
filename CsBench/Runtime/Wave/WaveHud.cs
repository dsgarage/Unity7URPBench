using UnityEngine;
using UnityEngine.UI;

namespace Dsgarage.CsBench
{
    /// <summary>波打つ Mesh(#5)の画面。Canvas 直下に SafeAreaRoot を置き、全操作 UI・テキストをその子にする。
    /// 計測中(RUN)に割り当てを起こさないよう、文字列は WaveNumText のキャッシュを差し替えるだけにする。</summary>
    public sealed class WaveHud
    {
        /// <summary>3D 表示の Camera.rect(基準 1920x1080 で (40,130) から 1160x620)。</summary>
        public static readonly Rect CamRect = new Rect(0.0208f, 0.3056f, 0.6042f, 0.5741f);

        public static readonly Color ColLegacy = new Color32(0xE4, 0x57, 0x2E, 0xFF);
        public static readonly Color ColImproved9 = new Color32(0x2E, 0x86, 0xAB, 0xFF);
        static readonly Color ColBack = new Color32(0x10, 0x14, 0x18, 0xFF);
        static readonly Color ColTrack = new Color32(0x2A, 0x30, 0x38, 0xFF);
        static readonly Color ColGray = new Color32(0x9A, 0xA0, 0xA6, 0xFF);
        static readonly Color ColLampOn = new Color32(0xE4, 0x57, 0x2E, 0xFF);

        const int TrailCount = 12;
        const float TrackW = 1160f;
        const float MarkW = 28f;
        const float GcFlashSec = 0.25f;

        static readonly string[] PhaseLabels = { "BOOT 残り", "WARM 残り", "RUN 残り", "END 残り" };

        Font _font;
        RectTransform _safe;
        Text _sub;
        Text _resident, _vsyncText;
        Text _phase, _remain, _remainUnit;
        Text _fpsV, _frameV, _scriptV, _getV, _calcV, _setV, _allocV, _allocU, _gcV, _gcTotalV;
        Image _lamp;
        WaveFrameGraph _graph;
        RectTransform _marker;
        readonly RectTransform[] _trail = new RectTransform[TrailCount];
        readonly Image[] _trailImg = new Image[TrailCount];
        readonly float[] _trailX = new float[TrailCount];
        int _trailHead;
        float _gcFlashUntil = -1f;
        bool _lampOn;
        int _lastPhase = -1;
        int _lastRemain = -1;

        // ---- 構築 ----

        public void Build(Font font, string variantId, string variantTitle, bool getterNew, long getterAlloc)
        {
            _font = font;

            var canvasGo = new GameObject("WaveCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 背景(全画面側)。3D の Camera.rect の外側を地の色で埋める。SafeArea ルートの外の兄弟
            BuildBackStrips(canvasGo.transform);

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            _safe = (RectTransform)safeGo.transform;
            _safe.anchorMin = Vector2.zero;
            _safe.anchorMax = Vector2.one;
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            safeGo.AddComponent<SafeAreaRoot>();

            // 見出し (40,20, 1840x96)
            var title = NewText(_safe, "Title", 40, TextAnchor.UpperLeft, Color.white);
            SetTopLeft(title.rectTransform, 40, 20, 1840, 50);
            title.text = "波打つ Mesh(9 万頂点)を C# で毎フレーム動かす";
            _sub = NewText(_safe, "Sub", 26, TextAnchor.UpperLeft, new Color32(0xB8, 0xC0, 0xC8, 0xFF));
            SetTopLeft(_sub.rectTransform, 44, 72, 1340, 40);
            _phase = NewText(_safe, "Phase", 26, TextAnchor.UpperRight, new Color32(0xB8, 0xC0, 0xC8, 0xFF));
            SetTopLeft(_phase.rectTransform, 1400, 72, 300, 40);
            _remain = NewText(_safe, "Remain", 26, TextAnchor.UpperRight, Color.white);
            SetTopLeft(_remain.rectTransform, 1700, 72, 100, 40);
            _remainUnit = NewText(_safe, "RemainUnit", 26, TextAnchor.UpperLeft, new Color32(0xB8, 0xC0, 0xC8, 0xFF));
            SetTopLeft(_remainUnit.rectTransform, 1810, 72, 70, 40);
            _remainUnit.text = "秒";

            // 常駐データと垂直同期の行 (44,108)。文字列は SetInfoLine で起動時に 1 回だけ作る
            _resident = NewText(_safe, "Resident", 24, TextAnchor.UpperLeft, new Color32(0xB8, 0xC0, 0xC8, 0xFF));
            SetTopLeft(_resident.rectTransform, 44, 106, 1100, 32);
            _vsyncText = NewText(_safe, "Vsync", 24, TextAnchor.UpperLeft, new Color32(0xB8, 0xC0, 0xC8, 0xFF));
            SetTopLeft(_vsyncText.rectTransform, 1220, 106, 600, 32);

            // 書き方の札 (60,140, 720x56)
            var badge = NewImage(_safe, "VariantBadge", variantId == "improved9" ? ColImproved9 : ColLegacy);
            SetTopLeft(badge.rectTransform, 60, 140, 720, 56);
            var bt = NewText(badge.transform, "Text", 30, TextAnchor.MiddleLeft, Color.white);
            SetTopLeft(bt.rectTransform, 16, 0, 700, 56);
            bt.text = variantTitle;

            BuildMarker();
            BuildPanel(getterNew, getterAlloc);
            BuildGraph();
        }

        void BuildBackStrips(Transform parent)
        {
            float x0 = CamRect.xMin, x1 = CamRect.xMax, y0 = CamRect.yMin, y1 = CamRect.yMax;
            NewStrip(parent, "BackLeft", 0f, 0f, x0, 1f);
            NewStrip(parent, "BackRight", x1, 0f, 1f, 1f);
            NewStrip(parent, "BackBottom", x0, 0f, x1, y0);
            NewStrip(parent, "BackTop", x0, y1, x1, 1f);
        }

        static void NewStrip(Transform parent, string name, float ax0, float ay0, float ax1, float ay1)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(ax0, ay0);
            rt.anchorMax = new Vector2(ax1, ay1);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = ColBack;
            img.raycastTarget = false;
        }

        void BuildMarker()
        {
            // 一定速度の目印 (40,760, 1160x40)
            var track = NewImage(_safe, "MarkerTrack", ColTrack);
            SetTopLeft(track.rectTransform, 40, 760, TrackW, 40);
            for (int i = TrailCount - 1; i >= 0; i--)
            {
                var img = NewImage(track.transform, "Trail" + i, new Color(1f, 1f, 1f, 0.05f));
                SetTopLeft(img.rectTransform, 0, 6, MarkW, MarkW);
                _trail[i] = img.rectTransform;
                _trailImg[i] = img;
            }
            for (int i = 0; i < TrailCount; i++)
            {
                float a = Mathf.Lerp(0.6f, 0.05f, i / (float)(TrailCount - 1));
                _trailImg[i].color = new Color(1f, 1f, 1f, a);
            }
            var mk = NewImage(track.transform, "Marker", Color.white);
            SetTopLeft(mk.rectTransform, 0, 6, MarkW, MarkW);
            _marker = mk.rectTransform;
        }

        void BuildPanel(bool getterNew, long getterAlloc)
        {
            const float px = 1220f;
            const float py = 130f;
            const float rowH = 110f;
            string[] labels =
            {
                "FPS(直近 0.5 秒の平均)",
                "フレーム時間(直近 600 フレームの最大)",
                "C# の処理(Mesh の更新)",
                "1 フレームの割り当て(Mesh の更新)",
                "GC 回数/分(RUN の開始から)",
                "mesh.vertices の挙動(プローブ)",
            };
            for (int i = 0; i < 6; i++)
            {
                var l = NewText(_safe, "RowLabel" + i, 26, TextAnchor.UpperLeft, ColGray);
                SetTopLeft(l.rectTransform, px, py + i * rowH, 660, 34);
                l.text = labels[i];
            }
            _fpsV = Value(0, "fps", out _);
            _frameV = Value(1, "ms", out _);
            _scriptV = Value(2, "ms", out _);
            _allocV = Value(3, "", out _allocU);
            _gcV = Value(4, "回/分", out _);

            // (3) の小さい行: 読む / 計算 / 書く
            string[] sub = { "読む ms", "計算 ms", "書く ms" };
            Text[] subV = new Text[3];
            for (int k = 0; k < 3; k++)
            {
                var sl = NewText(_safe, "SubLabel" + k, 22, TextAnchor.MiddleLeft, ColGray);
                SetTopLeft(sl.rectTransform, 1560, py + 2 * rowH + 6 + k * 30, 140, 30);
                sl.text = sub[k];
                subV[k] = NewText(_safe, "SubValue" + k, 22, TextAnchor.MiddleRight, Color.white);
                SetTopLeft(subV[k].rectTransform, 1700, py + 2 * rowH + 6 + k * 30, 120, 30);
            }
            _getV = subV[0];
            _calcV = subV[1];
            _setV = subV[2];

            // (5) の GC ランプと累計
            var lamp = NewImage(_safe, "GcLamp", ColTrack);
            SetTopLeft(lamp.rectTransform, 1570, py + 4 * rowH + 40, 40, 40);
            _lamp = lamp;
            var tl = NewText(_safe, "GcTotalLabel", 26, TextAnchor.MiddleLeft, ColGray);
            SetTopLeft(tl.rectTransform, 1630, py + 4 * rowH + 40, 70, 40);
            tl.text = "累計";
            _gcTotalV = NewText(_safe, "GcTotalValue", 30, TextAnchor.MiddleLeft, Color.white);
            SetTopLeft(_gcTotalV.rectTransform, 1700, py + 4 * rowH + 40, 170, 40);

            // (6) プローブの結果(起動時に 1 回だけ作る)
            var pv = NewText(_safe, "ProbeValue", 30, TextAnchor.MiddleLeft, Color.white);
            SetTopLeft(pv.rectTransform, px, py + 5 * rowH + 34, 660, 60);
            pv.text = getterNew
                ? "mesh.vertices: 呼ぶたびに新しい配列(" + getterAlloc.ToString(System.Globalization.CultureInfo.InvariantCulture) + " B)"
                : "mesh.vertices: 同じ配列を返す";
        }

        Text Value(int row, string unit, out Text unitText)
        {
            float y = 130f + row * 110f + 30f;
            var v = NewText(_safe, "RowValue" + row, 56, TextAnchor.MiddleRight, Color.white);
            SetTopLeft(v.rectTransform, 1220, y, 240, 70);
            var u = NewText(_safe, "RowUnit" + row, 26, TextAnchor.MiddleLeft, ColGray);
            SetTopLeft(u.rectTransform, 1470, y, 90, 70);
            u.text = unit;
            unitText = u;
            return v;
        }

        void BuildGraph()
        {
            var rt = NewRect("FrameGraph", _safe);
            SetTopLeft(rt, 40, 820, 1840, 230);
            _graph = rt.gameObject.AddComponent<WaveFrameGraph>();
            _graph.raycastTarget = false;
            var t = NewText(rt, "GraphTitle", 24, TextAnchor.UpperLeft, Color.white);
            SetTopLeft(t.rectTransform, 12, 6, 1800, 34);
            t.text = "フレーム時間(直近 600 フレーム。赤 = GC が起きたフレーム、青 = C# の処理)";
            AddTick(rt, "16.7 ms", 16.7f);
            AddTick(rt, "33.3 ms", 33.3f);
        }

        void AddTick(RectTransform parent, string text, float ms)
        {
            var t = NewText(parent, "Tick", 22, TextAnchor.MiddleRight, ColGray);
            var r = t.rectTransform;
            r.anchorMin = new Vector2(0f, 1f);
            r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(1f, 0.5f);
            r.sizeDelta = new Vector2(90f, 28f);
            r.anchoredPosition = new Vector2(WaveFrameGraph.MarginLeft - 6f, _graph.MsToY(ms));
            t.text = text;
        }

        // ---- 部品 ----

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
            t.supportRichText = false;
            t.raycastTarget = false;
            return t;
        }

        static Image NewImage(Transform parent, string name, Color color)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        // ---- 更新(RUN 中も呼ぶ。割り当てを起こさない) ----

        /// <summary>見出しの 2 行目(ラベル・バージョン・ランタイム・割り当ての測り方)。起動時に 1 回。</summary>
        public void SetSubLine(string text) { _sub.text = text; }

        /// <summary>常駐データと垂直同期の表示。起動時に 1 回だけ呼ぶ(RUN 中は呼ばない)。</summary>
        public void SetInfoLine(int residentMb, long residentObjects, int vsync)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            _resident.text = residentMb > 0
                ? "常駐データ: " + residentMb.ToString(inv) + " MB(オブジェクト " + residentObjects.ToString("N0", inv) + " 個)"
                : "常駐データ: なし";
            _vsyncText.text = vsync == 0 ? "垂直同期: なし" : "";
        }

        public void PushFrame(float frameMs, float scriptMs, bool gc)
        {
            _graph.Push(frameMs, scriptMs, gc);
        }

        public float MaxFrameMs() { return _graph.MaxFrameMs(); }

        /// <summary>t は波と同じ経過秒。frac(t/2) の位置に四角を置き、直前 12 フレームの位置に残像を置く。</summary>
        public void UpdateMarker(float t, int frame)
        {
            float f = t * 0.5f;
            f -= Mathf.Floor(f);
            float x = f * (TrackW - MarkW);
            _marker.anchoredPosition = new Vector2(x, _marker.anchoredPosition.y);
            _trailX[_trailHead] = x;
            for (int j = 0; j < TrailCount; j++)
            {
                // j = 0 が 1 フレーム前
                int idx = (_trailHead - 1 - j + TrailCount * 2) % TrailCount;
                var rt = _trail[j];
                rt.anchoredPosition = new Vector2(_trailX[idx], rt.anchoredPosition.y);
            }
            _trailHead = (_trailHead + 1) % TrailCount;
        }

        /// <summary>phase: 0 = BOOT, 1 = WARM, 2 = RUN, 3 = END。</summary>
        public void SetHeader(int phase, int remainSec)
        {
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                _phase.text = PhaseLabels[phase < 0 ? 0 : (phase > 3 ? 3 : phase)];
            }
            if (remainSec != _lastRemain)
            {
                _lastRemain = remainSec;
                _remain.text = WaveNumText.Int(remainSec);
            }
        }

        public void SetValues(float fps, float frameMaxMs, float scriptMs, float getMs, float calcMs, float setMs,
            long allocMedian, bool gcValid, float gcPerMin, int gcTotal)
        {
            _fpsV.text = WaveNumText.Tenths(fps);
            _frameV.text = WaveNumText.Tenths(frameMaxMs);
            _scriptV.text = WaveNumText.Tenths(scriptMs);
            _getV.text = WaveNumText.Tenths(getMs);
            _calcV.text = WaveNumText.Tenths(calcMs);
            _setV.text = WaveNumText.Tenths(setMs);
            string unit;
            _allocV.text = WaveNumText.Bytes(allocMedian, out unit);
            _allocU.text = unit;
            if (gcValid)
            {
                _gcV.text = WaveNumText.Tenths(gcPerMin);
                _gcTotalV.text = WaveNumText.Int(gcTotal);
            }
            else
            {
                _gcV.text = "—";
                _gcTotalV.text = "—";
            }
        }

        public void FlashGc(float now) { _gcFlashUntil = now + GcFlashSec; }

        /// <summary>GC ランプの点灯/消灯(毎フレーム呼ぶ。状態が変わったときだけ色を替える)。</summary>
        public void TickLamp(float now)
        {
            bool on = now < _gcFlashUntil;
            if (on == _lampOn) return;
            _lampOn = on;
            _lamp.color = on ? ColLampOn : ColTrack;
        }
    }
}
