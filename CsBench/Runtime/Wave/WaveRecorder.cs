using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>1 区間(前回の Update 先頭から今回の Update 先頭まで)の記録。</summary>
    public struct FrameRec
    {
        public int Frame;
        public byte Phase;               // 0 = warm, 1 = run, 2 = end
        public float TMs, FrameMs, ScriptMs, GetMs, CalcMs, SetMs, HudMs;
        public int Gc0, Gc1, Gc2;
        public long AllocScript, AllocFrame;
    }

    /// <summary>あらかじめ確保した配列に溜め、走行の最後にまとめて CSV に書く(計測中に割り当てを起こさない)。</summary>
    public sealed class WaveRecorder
    {
        public const int Capacity = 200000;
        public const string FramesHeader =
            "run_id,label,variant,mode,run_index,frame,phase,t_ms,frame_ms,script_ms,get_ms,calc_ms,set_ms,hud_ms,gc0_delta,gc1_delta,gc2_delta,alloc_script_est,alloc_frame_bytes";

        static readonly string[] PhaseNames = { "warm", "run", "end" };

        readonly FrameRec[] _recs = new FrameRec[Capacity];
        public int Count;
        public int Overflow;

        public void Add(ref FrameRec r)
        {
            if (Count >= Capacity) { Overflow++; return; }
            _recs[Count++] = r;
        }

        static string F3(double d) { return d.ToString("F3", CultureInfo.InvariantCulture); }
        static string I(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        static string S(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace(',', ';').Replace('\r', ' ').Replace('\n', ' ');
        }

        public void WriteFramesCsv(string path, string runId, string label, string variant, string mode, int runIndex)
        {
            string prefix = S(runId) + "," + S(label) + "," + S(variant) + "," + S(mode) + "," + I(runIndex) + ",";
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.WriteLine(FramesHeader);
                var sb = new StringBuilder(256);
                for (int i = 0; i < Count; i++)
                {
                    FrameRec r = _recs[i];
                    sb.Length = 0;
                    sb.Append(prefix).Append(I(r.Frame)).Append(',').Append(PhaseNames[r.Phase < 3 ? r.Phase : 2]).Append(',')
                      .Append(F3(r.TMs)).Append(',').Append(F3(r.FrameMs)).Append(',').Append(F3(r.ScriptMs)).Append(',')
                      .Append(F3(r.GetMs)).Append(',').Append(F3(r.CalcMs)).Append(',').Append(F3(r.SetMs)).Append(',')
                      .Append(F3(r.HudMs)).Append(',').Append(I(r.Gc0)).Append(',').Append(I(r.Gc1)).Append(',')
                      .Append(I(r.Gc2)).Append(',').Append(I(r.AllocScript)).Append(',').Append(I(r.AllocFrame));
                    w.WriteLine(sb.ToString());
                }
            }
        }
    }

    /// <summary>events.csv を開いて 1 行ずつ追記して Flush する。</summary>
    public sealed class WaveEvents : IDisposable
    {
        public const string EventsHeader = "run_id,label,mode,run_index,phase,scenario,variant,n,utc_ms";

        StreamWriter _w;

        public WaveEvents(string dir)
        {
            Directory.CreateDirectory(dir);
            var fs = new FileStream(Path.Combine(dir, "events.csv"), FileMode.Create, FileAccess.Write, FileShare.Read);
            _w = new StreamWriter(fs, new UTF8Encoding(false));
            _w.NewLine = "\n";
            _w.WriteLine(EventsHeader);
            _w.Flush();
        }

        static string S(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace(',', ';').Replace('\r', ' ').Replace('\n', ' ');
        }

        public void Write(string runId, string label, string mode, int runIndex, string phase, string scenario, string variant, int n)
        {
            if (_w == null) return;
            long utc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _w.WriteLine(S(runId) + "," + S(label) + "," + S(mode) + "," + runIndex.ToString(CultureInfo.InvariantCulture) + ","
                         + S(phase) + "," + S(scenario) + "," + S(variant) + "," + n.ToString(CultureInfo.InvariantCulture) + ","
                         + utc.ToString(CultureInfo.InvariantCulture));
            _w.Flush();
        }

        public void Dispose()
        {
            try { if (_w != null) _w.Dispose(); } catch (Exception) { }
            _w = null;
        }
    }

    [Serializable]
    public sealed class WaveMetaJson
    {
        public string run_id;
        public string label;
        public string backend;
        public string unity_version;
        public string runtime;
        public string os;
        public string cpu;
        public int cpu_count;
        public bool gc_incremental;
        public bool server_gc;
        public string gc_latency;
        public string alloc_method;
        public long alloc_calib_bytes;
        public long stopwatch_frequency;
        public string build_utc;
        public string variant;
        public string mode;
        public int run_index;
        public int grid;
        public int vertex_count;
        public int vsync;
        public double warm_sec;
        public double run_sec;
        public double refresh_hz;
        public string render_pipeline;
        public string graphics_device;
        public bool getter_new_array;
        public long getter_alloc_bytes;
        public long probe_alloc_legacy;
        public long probe_alloc_improved9;
        public double probe_sum_y_legacy;
        public double probe_sum_y_improved9;
        public int resident_mb;
        public long resident_objects;
        public long resident_bytes_measured;
        public int frames_recorded;
        public int frames_overflow;

        public static void Write(string dir, WaveMetaJson m)
        {
            File.WriteAllText(Path.Combine(dir, "meta.json"), JsonUtility.ToJson(m, true), new UTF8Encoding(false));
        }

        public static void WriteDoneFlag(string dir)
        {
            File.WriteAllText(Path.Combine(dir, "done.flag"),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false));
        }
    }
}
