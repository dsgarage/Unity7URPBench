using System;
using System.Diagnostics;
using System.Threading;

namespace Dsgarage.CsBench
{
    public sealed class CsMeasureConfig
    {
        public double TargetElements = 1e7;
        public int Samples = 20;
        public double TimeCapSec = 2.0;
        public int WarmupMinOps = 30;
        public double WarmupMinSec = 0.1;
        public double WarmupMaxSec = 1.0;
        public int TierSleepMs = 150;
    }

    /// <summary>1 セルの計測(4.2 と 4.3)。同期で動き、フレームを返さない。</summary>
    public static class CsMeasure
    {
        const long HeapCapBytes = 1073741824L;

        /// <summary>"thread" / "heapdelta" / "none"</summary>
        public static string AllocMethod = "none";
        public static long CalibBytes;

        static byte[] _calibSink;
        static long _sink;

        /// <summary>最後の結果を捨てないための参照(最適化で Run が消えないように)。</summary>
        public static long Sink { get { return _sink; } }

        public static void Calibrate()
        {
            CalibBytes = -1;
            try
            {
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                _calibSink = new byte[1 << 20];
                long d = GC.GetAllocatedBytesForCurrentThread() - a0;
                CalibBytes = d;
                if (d >= 1000000)
                {
                    AllocMethod = "thread";
                    return;
                }
            }
            catch (Exception)
            {
                CalibBytes = -1;
            }
            AllocMethod = TryHeapDelta() ? "heapdelta" : "none";
        }

        static bool TryHeapDelta()
        {
            try
            {
                UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Disabled;
                bool ok = UnityEngine.Scripting.GarbageCollector.GCMode == UnityEngine.Scripting.GarbageCollector.Mode.Disabled;
                UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Enabled;
                return ok;
            }
            catch (Exception)
            {
                try { UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Enabled; }
                catch (Exception) { }
                return false;
            }
        }

        static void FullGc()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        /// <summary>nearest-rank: idx = ceil(p/100*n)-1。入力は昇順。</summary>
        public static double Percentile(double[] sorted, double p)
        {
            if (sorted == null || sorted.Length == 0) return 0;
            int idx = (int)Math.Ceiling(p / 100.0 * sorted.Length) - 1;
            if (idx < 0) idx = 0;
            if (idx >= sorted.Length) idx = sorted.Length - 1;
            return sorted[idx];
        }

        public static CellResult RunCell(CsVariant v, int n, CsMeasureConfig c)
        {
            var r = new CellResult
            {
                Scenario = v.Scenario,
                Variant = v.Variant,
                Tier = v.Tier,
                N = n,
                AllocMethod = AllocMethod,
                AllocBytesPerOp = -1,
                Ok = 1,
                Note = "",
            };
            bool setupDone = false;
            try
            {
                v.Setup(n);
                setupDone = true;
                FullGc();

                // ウォームアップ
                long acc = 0;
                var wsw = Stopwatch.StartNew();
                int wcount = 0;
                while (true)
                {
                    acc += v.Run();
                    wcount++;
                    double el = wsw.Elapsed.TotalSeconds;
                    if (el >= c.WarmupMaxSec) break;
                    if (wcount >= c.WarmupMinOps && el >= c.WarmupMinSec) break;
                }
                // CoreCLR のバックグラウンドのティア 1 コンパイルを待つ
                Thread.Sleep(c.TierSleepMs);

                // 割り当ての測定
                if (!MeasureAlloc(v, n, r, ref acc))
                {
                    _sink = acc;
                    return r;
                }

                // 時間と GC の測定
                long opsTotal = Math.Max(20L, (long)Math.Ceiling(c.TargetElements / n));
                int samples = c.Samples;
                int reps = (int)Math.Ceiling(opsTotal / (double)samples);
                if (reps < 1) reps = 1;
                var ns = new double[samples];
                int done = 0;
                int g0 = GC.CollectionCount(0);
                int g1 = GC.CollectionCount(1);
                int g2 = GC.CollectionCount(2);
                var total = Stopwatch.StartNew();
                for (int s = 0; s < samples; s++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    for (int k = 0; k < reps; k++) acc += v.Run();
                    long t1 = Stopwatch.GetTimestamp();
                    ns[s] = (t1 - t0) * 1e9 / Stopwatch.Frequency / reps;
                    done++;
                    if (total.Elapsed.TotalSeconds > c.TimeCapSec)
                    {
                        if (s + 1 < samples) r.Capped = 1;
                        break;
                    }
                }
                total.Stop();
                _sink = acc;
                r.Gc0 = GC.CollectionCount(0) - g0;
                r.Gc1 = GC.CollectionCount(1) - g1;
                r.Gc2 = GC.CollectionCount(2) - g2;
                r.ElapsedMs = total.Elapsed.TotalMilliseconds;

                if (done < 3)
                {
                    r.Ok = 0;
                    r.Note = "too_few_samples";
                    return r;
                }
                var sorted = new double[done];
                Array.Copy(ns, sorted, done);
                Array.Sort(sorted);
                r.Samples = done;
                r.OpsTotal = (long)done * reps;
                r.ElementsTotal = r.OpsTotal * n;
                r.NsPerOpMedian = Percentile(sorted, 50);
                r.NsPerOpMin = sorted[0];
                r.NsPerOpMax = sorted[done - 1];
                r.NsPerElemMedian = r.NsPerOpMedian / n;
                r.Gc0Per10MElem = r.ElementsTotal > 0 ? r.Gc0 * 1e7 / r.ElementsTotal : 0;
            }
            catch (Exception e)
            {
                r.Ok = 0;
                r.Note = e.GetType().Name;
            }
            finally
            {
                if (setupDone)
                {
                    try { v.Teardown(); } catch (Exception) { }
                }
            }
            return r;
        }

        /// <summary>割り当ての測定。false なら打ち切り(ok=0)。checksum は最初の Run の戻り値。</summary>
        static bool MeasureAlloc(CsVariant v, int n, CellResult r, ref long acc)
        {
            int k = (int)Math.Min(2000L, Math.Max(4L, (long)Math.Ceiling(2000000.0 / n)));
            if (AllocMethod == "thread")
            {
                r.AllocK = k;
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                r.Checksum = v.Run();
                for (int i = 1; i < k; i++) acc += v.Run();
                long a1 = GC.GetAllocatedBytesForCurrentThread();
                r.AllocBytesPerOp = (a1 - a0) / (double)k;
                return true;
            }
            if (AllocMethod == "heapdelta")
            {
                FullGc();
                long m0 = 0;
                long m1 = 0;
                int ran = 0;
                bool capped = false;
                UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Disabled;
                try
                {
                    m0 = GC.GetTotalMemory(false);
                    for (int i = 0; i < k; i++)
                    {
                        long x = v.Run();
                        if (i == 0) r.Checksum = x; else acc += x;
                        ran++;
                        if ((i & 7) == 7 && GC.GetTotalMemory(false) - m0 > HeapCapBytes)
                        {
                            capped = true;
                            break;
                        }
                    }
                    m1 = GC.GetTotalMemory(false);
                }
                finally
                {
                    UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Enabled;
                    GC.Collect();
                }
                r.AllocK = ran;
                if (capped || m1 - m0 > HeapCapBytes)
                {
                    r.Ok = 0;
                    r.Note = "heap_cap";
                    return false;
                }
                r.AllocBytesPerOp = Math.Max(0L, m1 - m0) / (double)Math.Max(1, ran);
                return true;
            }
            // none: checksum だけ取る
            r.AllocK = 1;
            r.Checksum = v.Run();
            r.AllocBytesPerOp = -1;
            return true;
        }
    }
}
