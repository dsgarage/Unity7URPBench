using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Dsgarage.CsBench
{
    /// <summary>1 プロセス = 1 構成 × 1 書き方。BOOT → WARM → RUN → END。
    /// RUN の間は割り当てを起こさない(記録は配列への書き込みだけ、HUD は事前に作った文字列の差し替えだけ)。</summary>
    public sealed class WaveApp : MonoBehaviour
    {
        public MeshFilter Target;
        public Camera Cam;

        const int PhBoot = 0, PhWarm = 1, PhRun = 2, PhEnd = 3;
        const float EndSec = 3f;
        const float ShotAtSec = 1f;
        const double HudPeriod = 0.25;
        const int AllocRing = 512;

        WaveArgs _args;
        string _label;
        string _runtimeText;
        CsBuildInfo _info;
        WaveGrid _grid;
        Mesh _mesh;
        IWaveVariant _variant;
        WaveHud _hud;
        WaveRecorder _rec;
        WaveEvents _events;
        WaveMetaJson _meta;
        Vector3[] _sinkArr;

        int _phase = PhBoot;
        bool _thread;
        bool _heapDelta;
        long _freq;
        long _t0;
        long _warmStart;
        long _endStart;
        bool _shotStarted;
        bool _shotRunning;
        bool _finishStarted;

        // 区間の記録
        bool _havePrev;
        long _prevTs;
        int _prevG0, _prevG1, _prevG2;
        long _prevAlloc;
        int _frame;
        WaveTiming _tm;
        // 前回の Update で測った値(次の区間の行に入る)
        byte _pPhase;
        float _pScript, _pGet, _pCalc, _pSet, _pHud;
        long _pAllocScript;

        // HUD の集計(0.25 秒ごとに 2 区間ぶんを合わせて 0.5 秒の平均にする)
        double _nextHudAt;
        int _aN, _bN;
        double _aSec, _bSec, _aScript, _bScript, _aGet, _bGet, _aCalc, _bCalc, _aSet, _bSet;
        readonly long[] _allocVals = new long[AllocRing];
        readonly float[] _allocAt = new float[AllocRing];
        readonly long[] _allocScratch = new long[AllocRing];
        int _allocHead;
        int _allocFilled;
        int _runGcTotal;

        IEnumerator Start()
        {
            Cursor.visible = false;
            Application.runInBackground = true;

            _args = WaveArgs.Parse(Environment.GetCommandLineArgs());
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            QualitySettings.vSyncCount = _args.Vsync;
            Application.targetFrameRate = -1;

            CsMeasure.Calibrate();
            _thread = CsMeasure.AllocMethod == "thread";
            _heapDelta = CsMeasure.AllocMethod == "heapdelta";

            _info = CsBuildInfo.Load();
            _label = string.IsNullOrEmpty(_args.Label) ? _info.label : _args.Label;
            _runtimeText = ReadRuntimeText(_info.backend);
            _freq = Stopwatch.Frequency;
            _t0 = Stopwatch.GetTimestamp();
            WaveNumText.Init();

            if (Cam != null) Cam.rect = WaveHud.CamRect;

            // 格子と Mesh
            _grid = WaveGrid.Build(_args.Grid);
            _mesh = new Mesh();
            _mesh.name = "WaveMesh";
            _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.MarkDynamic();
            _mesh.SetVertices(_grid.BasePositions);
            _mesh.SetIndices(_grid.Indices, MeshTopology.Triangles, 0);
            if (Target != null) Target.sharedMesh = _mesh;

            Directory.CreateDirectory(_args.Out);
            WaveResident.Build(_args.ResidentMb);
            _rec = new WaveRecorder();
            _events = new WaveEvents(_args.Out);
            _meta = BuildMeta();

            // プローブ(mesh.vertices が本当に毎回コピーするかを各書き方で確かめる)
            RunProbe();

            // HUD
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "Arial" }, 32);
            _hud = new WaveHud();
            _hud.Build(font, _variant.Id, _variant.TitleJa, _meta.getter_new_array, _meta.getter_alloc_bytes);
            _hud.SetSubLine(_label + " | Unity " + Application.unityVersion + " | " + _runtimeText
                            + " | 割り当ての測り方: " + CsMeasure.AllocMethod);
            _hud.SetInfoLine(_args.ResidentMb, WaveResident.Objects, _args.Vsync);
            _hud.SetHeader(PhBoot, 3);

            WaveMetaJson.Write(_args.Out, _meta);
            _events.Write(_args.RunId, _label, _args.Mode, _args.RunIndex, "start", "WAVE", _args.Variant, _grid.VertexCount);

            yield return new WaitForSecondsRealtime(3f);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            _events.Write(_args.RunId, _label, _args.Mode, _args.RunIndex, "warm", "WAVE", _args.Variant, _grid.VertexCount);
            _warmStart = Stopwatch.GetTimestamp();
            _nextHudAt = 0;
            _phase = PhWarm;
        }

        // ---- プローブ ----

        void RunProbe()
        {
            var a = _mesh.vertices;
            var b = _mesh.vertices;
            _meta.getter_new_array = !ReferenceEquals(a, b);
            _meta.getter_alloc_bytes = ProbeAlloc(() => _sinkArr = _mesh.vertices);

            var legacy = new WaveLegacy();
            var improved = new WaveImproved9();
            legacy.Setup(_mesh, _grid);
            improved.Setup(_mesh, _grid);
            var tm = new WaveTiming();
            for (int i = 0; i < 3; i++)
            {
                legacy.Tick(0f, ref tm);
                improved.Tick(0f, ref tm);
            }
            _meta.probe_alloc_legacy = ProbeAlloc(() => legacy.Tick(1f, ref tm));
            _meta.probe_alloc_improved9 = ProbeAlloc(() => improved.Tick(1f, ref tm));

            legacy.Tick(1f, ref tm);
            _meta.probe_sum_y_legacy = SumY(_mesh.vertices);
            improved.Tick(1f, ref tm);
            _meta.probe_sum_y_improved9 = SumY(_mesh.vertices);

            // 本番で使う書き方で 1 回 Tick して Mesh の状態をそろえる
            _variant = WaveVariants.Create(_args.Variant);
            _variant.Setup(_mesh, _grid);
            _variant.Tick(0f, ref tm);
        }

        static double SumY(Vector3[] v)
        {
            double s = 0;
            for (int i = 0; i < v.Length; i++) s += v[i].y;
            return s;
        }

        long ProbeAlloc(Action act)
        {
            if (_thread)
            {
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                act();
                return GC.GetAllocatedBytesForCurrentThread() - a0;
            }
            if (_heapDelta)
            {
                GC.Collect();
                GC.Collect();
                long m0 = 0, m1 = 0;
                UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Disabled;
                try
                {
                    m0 = GC.GetTotalMemory(false);
                    act();
                    m1 = GC.GetTotalMemory(false);
                }
                finally
                {
                    UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Enabled;
                    GC.Collect();
                }
                return Math.Max(0L, m1 - m0);
            }
            act();
            return -1;
        }

        WaveMetaJson BuildMeta()
        {
            var m = new WaveMetaJson
            {
                run_id = _args.RunId,
                label = _label,
                backend = _info.backend,
                unity_version = Application.unityVersion,
                runtime = _runtimeText,
                os = SystemInfo.operatingSystem,
                cpu = SystemInfo.processorType,
                cpu_count = SystemInfo.processorCount,
                alloc_method = CsMeasure.AllocMethod,
                alloc_calib_bytes = CsMeasure.CalibBytes,
                stopwatch_frequency = Stopwatch.Frequency,
                build_utc = _info.buildUtc,
                gc_latency = "",
                variant = _args.Variant,
                mode = _args.Mode,
                run_index = _args.RunIndex,
                grid = _args.Grid,
                vertex_count = _grid.VertexCount,
                vsync = _args.Vsync,
                resident_mb = _args.ResidentMb,
                resident_objects = WaveResident.Objects,
                resident_bytes_measured = WaveResident.BytesMeasured,
                warm_sec = _args.WarmSec,
                run_sec = _args.RunSec,
                render_pipeline = (QualitySettings.renderPipeline != null || GraphicsSettings.defaultRenderPipeline != null) ? "URP" : "builtin",
                graphics_device = SystemInfo.graphicsDeviceType.ToString(),
            };
            try { m.refresh_hz = Screen.currentResolution.refreshRateRatio.value; } catch (Exception) { }
            try { m.gc_incremental = UnityEngine.Scripting.GarbageCollector.isIncremental; } catch (Exception) { }
            try { m.server_gc = System.Runtime.GCSettings.IsServerGC; } catch (Exception) { }
            try { m.gc_latency = System.Runtime.GCSettings.LatencyMode.ToString(); } catch (Exception) { }
            return m;
        }

        static string ReadRuntimeText(string backend)
        {
            string fw = "";
            try { fw = RuntimeInformation.FrameworkDescription; } catch (Exception) { }
            return string.IsNullOrEmpty(fw) ? backend : backend + " " + fw;
        }

        // ---- 毎フレーム ----

        void Update()
        {
            if (_phase == PhBoot || _finishStarted) return;

            long now = Stopwatch.GetTimestamp();
            int g0 = GC.CollectionCount(0);
            int g1 = GC.CollectionCount(1);
            int g2 = GC.CollectionCount(2);
            long allocNow = _thread ? GC.GetAllocatedBytesForCurrentThread() : -1;
            double nowSec = (now - _t0) / (double)_freq;

            // 前回の Update 先頭から今回の先頭までの区間を 1 行にして閉じる
            if (_havePrev)
            {
                double frameMs = (now - _prevTs) * 1000.0 / _freq;
                var r = new FrameRec
                {
                    Frame = _frame++,
                    Phase = _pPhase,
                    TMs = (float)((now - _warmStart) * 1000.0 / _freq),
                    FrameMs = (float)frameMs,
                    ScriptMs = _pScript,
                    GetMs = _pGet,
                    CalcMs = _pCalc,
                    SetMs = _pSet,
                    HudMs = _pHud,
                    Gc0 = g0 - _prevG0,
                    Gc1 = g1 - _prevG1,
                    Gc2 = g2 - _prevG2,
                    AllocScript = _pAllocScript,
                    AllocFrame = _thread ? allocNow - _prevAlloc : -1,
                };
                _rec.Add(ref r);
                bool gc = r.Gc0 > 0;
                _hud.PushFrame((float)frameMs, r.ScriptMs, gc);
                if (gc) _hud.FlashGc((float)nowSec);
                if (_pPhase == 1) _runGcTotal += r.Gc0;
                _aN++;
                _aSec += frameMs / 1000.0;
                _aScript += r.ScriptMs; _aGet += r.GetMs; _aCalc += r.CalcMs; _aSet += r.SetMs;
                if (_pAllocScript >= 0)
                {
                    _allocVals[_allocHead] = _pAllocScript;
                    _allocAt[_allocHead] = (float)nowSec;
                    _allocHead = (_allocHead + 1) % AllocRing;
                    if (_allocFilled < AllocRing) _allocFilled++;
                }
            }
            _havePrev = true;
            _prevTs = now;
            _prevG0 = g0; _prevG1 = g1; _prevG2 = g2;
            _prevAlloc = allocNow;

            // (a) フェーズの遷移
            double el = (now - _warmStart) / (double)_freq;
            if (_phase == PhWarm && el >= _args.WarmSec)
            {
                _phase = PhRun;
                _events.Write(_args.RunId, _label, _args.Mode, _args.RunIndex, "run", "WAVE", _args.Variant, _grid.VertexCount);
            }
            if (_phase == PhRun && el >= _args.WarmSec + _args.RunSec)
            {
                _phase = PhEnd;
                _endStart = now;
            }
            double endEl = 0;
            if (_phase == PhEnd)
            {
                endEl = (now - _endStart) / (double)_freq;
                if (_args.Shot && !_shotStarted && endEl >= ShotAtSec)
                {
                    _shotStarted = true;
                    StartCoroutine(ShotRoutine());
                }
                if (endEl >= EndSec && !_finishStarted)
                {
                    _finishStarted = true;
                    StartCoroutine(FinishRoutine());
                    return;
                }
            }
            _pPhase = (byte)(_phase == PhWarm ? 0 : (_phase == PhRun ? 1 : 2));

            // (b) 波の更新
            float t = (float)nowSec;
            long a0 = 0;
            int c0 = 0;
            if (_thread) a0 = GC.GetAllocatedBytesForCurrentThread();
            else if (_heapDelta) { a0 = GC.GetTotalMemory(false); c0 = GC.CollectionCount(0); }
            long s0 = Stopwatch.GetTimestamp();
            _variant.Tick(t, ref _tm);
            long s1 = Stopwatch.GetTimestamp();
            if (_thread) _pAllocScript = GC.GetAllocatedBytesForCurrentThread() - a0;
            else if (_heapDelta)
            {
                long d = GC.GetTotalMemory(false) - a0;
                _pAllocScript = (GC.CollectionCount(0) == c0 && d >= 0) ? d : -1;
            }
            else _pAllocScript = -1;
            double toMs = 1000.0 / _freq;
            _pScript = (float)((s1 - s0) * toMs);
            _pGet = (float)(_tm.GetTicks * toMs);
            _pCalc = (float)(_tm.CalcTicks * toMs);
            _pSet = (float)(_tm.SetTicks * toMs);

            // (c) HUD の更新
            long h0 = Stopwatch.GetTimestamp();
            _hud.UpdateMarker(t, _frame);
            _hud.TickLamp(t);
            if (nowSec >= _nextHudAt)
            {
                _nextHudAt = nowSec + HudPeriod;
                RefreshHud(nowSec, el, endEl);
            }
            _pHud = (float)((Stopwatch.GetTimestamp() - h0) * toMs);
        }

        void RefreshHud(double nowSec, double el, double endEl)
        {
            int n = _aN + _bN;
            double sec = _aSec + _bSec;
            float fps = sec > 0 ? (float)(n / sec) : 0f;
            float sc = n > 0 ? (float)((_aScript + _bScript) / n) : 0f;
            float ge = n > 0 ? (float)((_aGet + _bGet) / n) : 0f;
            float ca = n > 0 ? (float)((_aCalc + _bCalc) / n) : 0f;
            float se = n > 0 ? (float)((_aSet + _bSet) / n) : 0f;
            _bN = _aN; _bSec = _aSec; _bScript = _aScript; _bGet = _aGet; _bCalc = _aCalc; _bSet = _aSet;
            _aN = 0; _aSec = 0; _aScript = 0; _aGet = 0; _aCalc = 0; _aSet = 0;

            // 直近 1 秒の有効な割り当ての中央値
            int m = 0;
            for (int i = 0; i < _allocFilled; i++)
            {
                if (_allocAt[i] >= nowSec - 1.0) _allocScratch[m++] = _allocVals[i];
            }
            long med = -1;
            if (m > 0)
            {
                for (int i = 1; i < m; i++)
                {
                    long x = _allocScratch[i];
                    int j = i - 1;
                    while (j >= 0 && _allocScratch[j] > x) { _allocScratch[j + 1] = _allocScratch[j]; j--; }
                    _allocScratch[j + 1] = x;
                }
                med = _allocScratch[m / 2];
            }

            bool gcValid = _phase >= PhRun;
            double runElapsed = Math.Min(Math.Max(0.0, el - _args.WarmSec), _args.RunSec);
            float gcPerMin = (gcValid && runElapsed > 0.5) ? (float)(_runGcTotal / (runElapsed / 60.0)) : 0f;

            _hud.SetValues(fps, _hud.MaxFrameMs(), sc, ge, ca, se, med, gcValid, gcPerMin, _runGcTotal);

            int remain;
            if (_phase == PhWarm) remain = (int)Math.Ceiling(_args.WarmSec - el);
            else if (_phase == PhRun) remain = (int)Math.Ceiling(_args.WarmSec + _args.RunSec - el);
            else remain = (int)Math.Ceiling(EndSec - endEl);
            _hud.SetHeader(_phase, remain < 0 ? 0 : remain);
        }

        // ---- END(RUN の外で行う。大きな割り当てを伴う) ----

        IEnumerator ShotRoutine()
        {
            _shotRunning = true;
            yield return new WaitForEndOfFrame();
            try
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    File.WriteAllBytes(Path.Combine(_args.Out, "shot.png"), tex.EncodeToPNG());
                    Destroy(tex);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[WaveApp] shot failed: " + e.GetType().Name + " " + e.Message);
            }
            _shotRunning = false;
        }

        IEnumerator FinishRoutine()
        {
            while (_shotRunning) yield return null;
            yield return null;
            try
            {
                _rec.WriteFramesCsv(Path.Combine(_args.Out, "frames.csv"), _args.RunId, _label, _args.Variant, _args.Mode, _args.RunIndex);
                _meta.frames_recorded = _rec.Count;
                _meta.frames_overflow = _rec.Overflow;
                WaveMetaJson.Write(_args.Out, _meta);
                _events.Write(_args.RunId, _label, _args.Mode, _args.RunIndex, "end", "WAVE", _args.Variant, _grid.VertexCount);
                _events.Dispose();
                WaveMetaJson.WriteDoneFlag(_args.Out);
            }
            catch (Exception e)
            {
                Debug.LogError("[WaveApp] finish failed: " + e.GetType().Name + " " + e.Message);
            }
            Application.Quit();
        }
    }
}
