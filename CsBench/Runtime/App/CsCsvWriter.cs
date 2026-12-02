using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Dsgarage.CsBench
{
    [Serializable]
    public sealed class CsMetaJson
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
    }

    /// <summary>cells.csv と events.csv をセルごとに追記して Flush する(UTF-8 BOM なし、\n、F3、カンマは ; に置換)。</summary>
    public sealed class CsCsvWriter : IDisposable
    {
        public const string CellsHeader =
            "run_id,label,unity_version,runtime,backend,mode,run_index,scenario,variant,tier,n,alloc_method,alloc_k,alloc_bytes_per_op,ops_total,elements_total,samples,ns_per_op_median,ns_per_op_min,ns_per_op_max,ns_per_elem_median,elapsed_ms,gc0,gc1,gc2,gc0_per_10m_elem,capped,checksum,ok,note";
        public const string EventsHeader = "run_id,label,mode,run_index,phase,scenario,variant,n,utc_ms";

        readonly string _dir;
        StreamWriter _cells;
        StreamWriter _events;

        public CsCsvWriter(string dir)
        {
            _dir = dir;
            Directory.CreateDirectory(dir);
            _cells = Open(Path.Combine(dir, "cells.csv"), CellsHeader);
            _events = Open(Path.Combine(dir, "events.csv"), EventsHeader);
        }

        static StreamWriter Open(string path, string header)
        {
            var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
            var w = new StreamWriter(fs, new UTF8Encoding(false));
            w.NewLine = "\n";
            w.WriteLine(header);
            w.Flush();
            return w;
        }

        static string F3(double d) { return d.ToString("F3", CultureInfo.InvariantCulture); }
        static string I(long v) { return v.ToString(CultureInfo.InvariantCulture); }

        static string S(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace(',', ';').Replace('\r', ' ').Replace('\n', ' ');
        }

        public void WriteCell(CellResult r)
        {
            var sb = new StringBuilder(256);
            sb.Append(S(r.RunId)).Append(',').Append(S(r.Label)).Append(',').Append(S(r.UnityVersion)).Append(',')
              .Append(S(r.Runtime)).Append(',').Append(S(r.Backend)).Append(',').Append(S(r.Mode)).Append(',')
              .Append(I(r.RunIndex)).Append(',').Append(S(r.Scenario)).Append(',').Append(S(r.Variant)).Append(',')
              .Append(S(r.Tier)).Append(',').Append(I(r.N)).Append(',').Append(S(r.AllocMethod)).Append(',')
              .Append(I(r.AllocK)).Append(',').Append(F3(r.AllocBytesPerOp)).Append(',').Append(I(r.OpsTotal)).Append(',')
              .Append(I(r.ElementsTotal)).Append(',').Append(I(r.Samples)).Append(',').Append(F3(r.NsPerOpMedian)).Append(',')
              .Append(F3(r.NsPerOpMin)).Append(',').Append(F3(r.NsPerOpMax)).Append(',').Append(F3(r.NsPerElemMedian)).Append(',')
              .Append(F3(r.ElapsedMs)).Append(',').Append(I(r.Gc0)).Append(',').Append(I(r.Gc1)).Append(',').Append(I(r.Gc2)).Append(',')
              .Append(F3(r.Gc0Per10MElem)).Append(',').Append(I(r.Capped)).Append(',').Append(I(r.Checksum)).Append(',')
              .Append(I(r.Ok)).Append(',').Append(S(r.Note));
            _cells.WriteLine(sb.ToString());
            _cells.Flush();
        }

        public void WriteEvent(string runId, string label, string mode, int runIndex, string phase, string scenario, string variant, int n)
        {
            long utc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _events.WriteLine(S(runId) + "," + S(label) + "," + S(mode) + "," + I(runIndex) + "," + S(phase) + ","
                              + S(scenario) + "," + S(variant) + "," + I(n) + "," + I(utc));
            _events.Flush();
        }

        public void WriteMeta(CsMetaJson m)
        {
            File.WriteAllText(Path.Combine(_dir, "meta.json"), JsonUtility.ToJson(m, true), new UTF8Encoding(false));
        }

        public void WriteDoneFlag()
        {
            File.WriteAllText(Path.Combine(_dir, "done.flag"),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try { if (_cells != null) _cells.Dispose(); } catch (Exception) { }
            try { if (_events != null) _events.Dispose(); } catch (Exception) { }
            _cells = null;
            _events = null;
        }
    }
}
