using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>起動 → 計測(全セル)→ シナリオごとの紹介とスクリーンショット → 終了。</summary>
    public sealed class CsBenchApp : MonoBehaviour
    {
        IEnumerator Start()
        {
            Cursor.visible = false;
            Application.runInBackground = true;

            var args = CsArgs.Parse(Environment.GetCommandLineArgs());
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            CsRegistry.EnsureCore();
            CsMeasure.Calibrate();

            var info = CsBuildInfo.Load();
            string label = string.IsNullOrEmpty(args.Label) ? info.label : args.Label;
            string runtimeText = ReadRuntimeText(info.backend);

            var writer = new CsCsvWriter(args.Out);
            writer.WriteMeta(BuildMeta(args, info, label, runtimeText));
            writer.WriteEvent(args.RunId, label, args.Mode, args.RunIndex, "start", "", "", 0);

            var refs = CsRefLoader.Load(args.RefPath);
            var view = new CsView();
            view.Build();
            var state = new CsViewState
            {
                UnityVersion = Application.unityVersion,
                RuntimeText = runtimeText,
                AllocMethod = CsMeasure.AllocMethod,
                Phase = "BOOT",
            };
            view.ShowBoot(state);
            yield return new WaitForSecondsRealtime(3f);

            // 対象の書き方とシナリオ
            var variants = CsRegistry.Ordered();
            var scenarios = new List<ScenarioInfo>();
            foreach (var sc in CsRegistry.Scenarios)
            {
                if (args.Scenarios != null && Array.IndexOf(args.Scenarios, sc.Id) < 0) continue;
                var sizes = new List<int>();
                foreach (int n in sc.Sizes)
                {
                    if (args.Sizes == null || Array.IndexOf(args.Sizes, n) >= 0) sizes.Add(n);
                }
                if (sizes.Count == 0) continue;
                scenarios.Add(new ScenarioInfo { Id = sc.Id, TitleJa = sc.TitleJa, Sizes = sizes.ToArray() });
            }
            int total = 0;
            foreach (var sc in scenarios)
            {
                foreach (var v in variants) { if (v.Scenario == sc.Id) total += sc.Sizes.Length; }
            }
            state.Total = total;

            var cfg = new CsMeasureConfig { TimeCapSec = args.TimeCap };
            var all = new List<CellResult>();
            state.Phase = "MEASURE";

            foreach (var sc in scenarios)
            {
                var cur = new List<CellResult>();
                foreach (int n in sc.Sizes)
                {
                    foreach (var v in variants)
                    {
                        if (v.Scenario != sc.Id) continue;
                        CellResult r = CsMeasure.RunCell(v, n, cfg);
                        r.RunId = args.RunId;
                        r.Label = label;
                        r.UnityVersion = Application.unityVersion;
                        r.Runtime = runtimeText;
                        r.Backend = info.backend;
                        r.Mode = args.Mode;
                        r.RunIndex = args.RunIndex;
                        writer.WriteCell(r);
                        writer.WriteEvent(args.RunId, label, args.Mode, args.RunIndex, "cell", r.Scenario, r.Variant, r.N);
                        all.Add(r);
                        cur.Add(r);
                        state.Done++;
                        view.Show(sc, cur, refs, state);
                        yield return null;
                    }
                }
            }

            // 紹介: シナリオごとに表示し、1 秒たったらスクリーンショット
            state.Phase = "PRESENT";
            state.Done = 0;
            state.Total = scenarios.Count;
            string shotsDir = Path.Combine(args.Out, "shots");
            if (args.Screenshots) Directory.CreateDirectory(shotsDir);
            foreach (var sc in scenarios)
            {
                var cur = all.FindAll(x => x.Scenario == sc.Id);
                state.Done++;
                view.Show(sc, cur, refs, state);
                writer.WriteEvent(args.RunId, label, args.Mode, args.RunIndex, "present", sc.Id, "", 0);
                float start = Time.realtimeSinceStartup;
                if (args.Screenshots)
                {
                    yield return new WaitForSecondsRealtime(1f);
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    if (tex != null)
                    {
                        File.WriteAllBytes(Path.Combine(shotsDir, sc.Id + ".png"), tex.EncodeToPNG());
                        Destroy(tex);
                    }
                    yield return null;
                }
                float remain = (float)args.PresentSec - (Time.realtimeSinceStartup - start);
                if (remain > 0f) yield return new WaitForSecondsRealtime(remain);
            }

            writer.WriteEvent(args.RunId, label, args.Mode, args.RunIndex, "end", "", "", 0);
            writer.WriteDoneFlag();
            writer.Dispose();
            Application.Quit();
        }

        static string ReadRuntimeText(string backend)
        {
            string fw = "";
            try { fw = RuntimeInformation.FrameworkDescription; } catch (Exception) { }
            return string.IsNullOrEmpty(fw) ? backend : backend + " " + fw;
        }

        static CsMetaJson BuildMeta(CsArgs args, CsBuildInfo info, string label, string runtimeText)
        {
            var m = new CsMetaJson
            {
                run_id = args.RunId,
                label = label,
                backend = info.backend,
                unity_version = Application.unityVersion,
                runtime = runtimeText,
                os = SystemInfo.operatingSystem,
                cpu = SystemInfo.processorType,
                cpu_count = SystemInfo.processorCount,
                alloc_method = CsMeasure.AllocMethod,
                alloc_calib_bytes = CsMeasure.CalibBytes,
                stopwatch_frequency = System.Diagnostics.Stopwatch.Frequency,
                build_utc = info.buildUtc,
                gc_latency = "",
            };
            try { m.gc_incremental = UnityEngine.Scripting.GarbageCollector.isIncremental; } catch (Exception) { }
            try { m.server_gc = System.Runtime.GCSettings.IsServerGC; } catch (Exception) { }
            try { m.gc_latency = System.Runtime.GCSettings.LatencyMode.ToString(); } catch (Exception) { }
            return m;
        }
    }
}
