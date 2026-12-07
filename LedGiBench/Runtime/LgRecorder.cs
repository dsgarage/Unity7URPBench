using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace U7Bench
{
    /// <summary>1 区間(前回の Update 先頭から今回の Update 先頭まで)の記録。</summary>
    public struct LgFrameRec
    {
        public int Frame;
        public byte Phase;               // 0 = warm, 1 = run, 2 = end
        public float TMs, FrameMs, SceneT;
    }

    /// <summary>FrameTimingManager から取った 1 フレームぶん。</summary>
    public struct LgFtmRec
    {
        public byte Phase;
        public ulong FrameStartTs;
        public double CpuFrameMs, CpuMainMs, CpuRenderMs, PresentWaitMs, GpuMs;
        public uint SyncInterval;
    }

    /// <summary>あらかじめ確保した配列に溜め、走行の最後にまとめて CSV に書く。</summary>
    public sealed class LgRecorder
    {
        public const int Capacity = 200000;
        public const string FramesHeader = "run_id,label,case,mode,run_index,frame,phase,t_ms,frame_ms,scene_t";
        public const string FtmHeader = "run_id,label,case,mode,run_index,phase,frame_start_ts,cpu_frame_ms,cpu_main_ms,cpu_render_ms,present_wait_ms,gpu_ms,sync_interval";

        static readonly string[] PhaseNames = { "warm", "run", "end" };

        readonly LgFrameRec[] _frames = new LgFrameRec[Capacity];
        readonly LgFtmRec[] _ftm = new LgFtmRec[Capacity];
        public int FrameCount;
        public int FrameOverflow;
        public int FtmCount;
        public int FtmOverflow;

        public void AddFrame(ref LgFrameRec r)
        {
            if (FrameCount >= Capacity) { FrameOverflow++; return; }
            _frames[FrameCount++] = r;
        }

        public void AddFtm(ref LgFtmRec r)
        {
            if (FtmCount >= Capacity) { FtmOverflow++; return; }
            _ftm[FtmCount++] = r;
        }

        static string F3(double d) { return d.ToString("F3", CultureInfo.InvariantCulture); }
        static string I(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        static string U(ulong v) { return v.ToString(CultureInfo.InvariantCulture); }
        static string P(byte p) { return PhaseNames[p < 3 ? p : 2]; }
        internal static string S(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace(',', ';').Replace('\r', ' ').Replace('\n', ' ');
        }

        static string Prefix(string runId, string label, string caseId, string mode, int runIndex)
        {
            return S(runId) + "," + S(label) + "," + S(caseId) + "," + S(mode) + "," + I(runIndex) + ",";
        }

        public void WriteFramesCsv(string path, string runId, string label, string caseId, string mode, int runIndex)
        {
            string prefix = Prefix(runId, label, caseId, mode, runIndex);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.WriteLine(FramesHeader);
                var sb = new StringBuilder(160);
                for (int i = 0; i < FrameCount; i++)
                {
                    LgFrameRec r = _frames[i];
                    sb.Length = 0;
                    sb.Append(prefix).Append(I(r.Frame)).Append(',').Append(P(r.Phase)).Append(',')
                      .Append(F3(r.TMs)).Append(',').Append(F3(r.FrameMs)).Append(',').Append(F3(r.SceneT));
                    w.WriteLine(sb.ToString());
                }
            }
        }

        public void WriteFtmCsv(string path, string runId, string label, string caseId, string mode, int runIndex)
        {
            string prefix = Prefix(runId, label, caseId, mode, runIndex);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.WriteLine(FtmHeader);
                var sb = new StringBuilder(200);
                for (int i = 0; i < FtmCount; i++)
                {
                    LgFtmRec r = _ftm[i];
                    sb.Length = 0;
                    sb.Append(prefix).Append(P(r.Phase)).Append(',').Append(U(r.FrameStartTs)).Append(',')
                      .Append(F3(r.CpuFrameMs)).Append(',').Append(F3(r.CpuMainMs)).Append(',').Append(F3(r.CpuRenderMs)).Append(',')
                      .Append(F3(r.PresentWaitMs)).Append(',').Append(F3(r.GpuMs)).Append(',').Append(I(r.SyncInterval));
                    w.WriteLine(sb.ToString());
                }
            }
        }
    }

    /// <summary>events.csv を開いて 1 行ずつ追記して Flush する(wavemesh の segment_offset がそのまま読める列名)。</summary>
    public sealed class LgEvents : IDisposable
    {
        public const string EventsHeader = "run_id,label,case,mode,run_index,phase,utc_ms";

        StreamWriter _w;

        public LgEvents(string dir)
        {
            Directory.CreateDirectory(dir);
            var fs = new FileStream(Path.Combine(dir, "events.csv"), FileMode.Create, FileAccess.Write, FileShare.Read);
            _w = new StreamWriter(fs, new UTF8Encoding(false));
            _w.NewLine = "\n";
            _w.WriteLine(EventsHeader);
            _w.Flush();
        }

        public void Write(string runId, string label, string caseId, string mode, int runIndex, string phase)
        {
            if (_w == null) return;
            long utc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _w.WriteLine(LgRecorder.S(runId) + "," + LgRecorder.S(label) + "," + LgRecorder.S(caseId) + "," + LgRecorder.S(mode) + ","
                         + runIndex.ToString(CultureInfo.InvariantCulture) + "," + LgRecorder.S(phase) + ","
                         + utc.ToString(CultureInfo.InvariantCulture));
            _w.Flush();
        }

        public void Dispose()
        {
            try { if (_w != null) _w.Dispose(); } catch (Exception) { }
            _w = null;
        }
    }
}
