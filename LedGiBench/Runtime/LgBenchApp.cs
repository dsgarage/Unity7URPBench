using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace U7Bench
{
    /// <summary>1 プロセス = 1 構成 × 1 ケース。BOOT → WARM → RUN → END。
    /// Update の順序を最も早くして、SetMotion(-10)と Stage(0)より先に毎フレーム時刻を入れる。</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class LgBenchApp : MonoBehaviour
    {
        const int PhBoot = 0, PhWarm = 1, PhRun = 2, PhEnd = 3;
        const int FtmBuf = 8;
        const int ShotWaitFrames = 8;

        LgArgs _args;
        LgCase _case;
        string _label;
        LgBuildInfo _info;
        LgSceneDriver _driver;
        LgRecorder _rec;
        LgEvents _events;
        LgMetaJson _meta;
        FrameTiming[] _ftmBuf;

        int _phase = PhBoot;
        long _freq;
        long _warmStart;
        bool _endStarted;
        bool _finishStarted;
        float _freezeT = float.NaN;
        ulong _lastFtmTs;
        string _shots = "";

        bool _havePrev;
        long _prevTs;
        int _frame;
        byte _pPhase;

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            Cursor.visible = false;
            Application.runInBackground = true;

            _args = LgArgs.Parse(Environment.GetCommandLineArgs());
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            QualitySettings.vSyncCount = _args.Vsync;
            Application.targetFrameRate = -1;

            _info = LgBuildInfo.Load();
            _label = string.IsNullOrEmpty(_args.Label) ? _info.label : _args.Label;
            _freq = Stopwatch.Frequency;

            _case = LgCases.Find(_args.Case);
            if (_case == null)
            {
                Debug.LogError("[LgBenchApp] unknown case: " + _args.Case);
                Application.Quit();
                yield break;
            }

            Directory.CreateDirectory(_args.Out);
            _rec = new LgRecorder();
            _ftmBuf = new FrameTiming[FtmBuf];
            _events = new LgEvents(_args.Out);
            _events.Write(_args.RunId, _label, _case.Id, _args.Mode, _args.RunIndex, "start");
            _meta = BuildMeta();

            SceneManager.LoadScene(_case.ScenePath, LoadSceneMode.Single);
            yield return null;
            yield return null;

            _driver = new LgSceneDriver();
            _driver.Bind();
            _driver.Apply(_case);
            _driver.SetTime(0f);
            FillSceneMeta();
            LgMetaJson.Write(_args.Out, _meta);

            yield return new WaitForSecondsRealtime(2f);
            GC.Collect();

            _events.Write(_args.RunId, _label, _case.Id, _args.Mode, _args.RunIndex, "warm");
            _warmStart = Stopwatch.GetTimestamp();
            _phase = PhWarm;
        }

        LgMetaJson BuildMeta()
        {
            var m = new LgMetaJson
            {
                run_id = _args.RunId,
                label = _label,
                backend = _info.backend,
                unity_version = Application.unityVersion,
                upstream_commit = _info.upstream_commit,
                build_utc = _info.build_utc,
                graphics_jobs = _info.graphics_jobs,
                urp_version = _info.urp_version,
                @case = _case.Id,
                scene = _case.ScenePath,
                mode = _args.Mode,
                run_index = _args.RunIndex,
                warm_sec = _args.WarmSec,
                run_sec = _args.RunSec,
                vsync = _args.Vsync,
                screen_w = Screen.width,
                screen_h = Screen.height,
                graphics_device = SystemInfo.graphicsDeviceType.ToString(),
                gpu_name = SystemInfo.graphicsDeviceName,
                render_pipeline = "",
                shots = "",
            };
            try { m.refresh_hz = Screen.currentResolution.refreshRateRatio.value; } catch (Exception) { }
            try { m.ftm_supported = FrameTimingManager.IsFeatureEnabled(); } catch (Exception) { }
            try { m.ftm_cpu_freq = (long)FrameTimingManager.GetCpuTimerFrequency(); } catch (Exception) { }
            try { m.ftm_gpu_freq = (long)FrameTimingManager.GetGpuTimerFrequency(); } catch (Exception) { }
            return m;
        }

        void FillSceneMeta()
        {
            _meta.stage_found = _driver.StageFound;
            _meta.motion_found = _driver.MotionFound;
            _meta.motion_driven = _driver.MotionDriven;
            _meta.volume_found = _driver.VolumeFound;
            _meta.fog_shader_found = Shader.Find("Hidden/LedGiSample/Fog") != null;
            _meta.depth_shader_found = Shader.Find("Hidden/LedGiSample/Depth") != null;
            _meta.applied_debug_mode = _driver.AppliedDebugMode;
            _meta.applied_shadowed = _driver.AppliedShadowed;
            _meta.applied_fog = _driver.AppliedFog;
            _meta.applied_animate = _driver.AppliedAnimate;
            _meta.screen_w = Screen.width;
            _meta.screen_h = Screen.height;
            RenderPipeline rp = RenderPipelineManager.currentPipeline;
            _meta.render_pipeline = rp != null ? rp.GetType().Name : "";
        }

        void Update()
        {
            if (_phase == PhBoot || _finishStarted) return;

            long now = Stopwatch.GetTimestamp();

            // 前回の Update 先頭から今回の先頭までの区間を 1 行にして閉じる
            if (_havePrev)
            {
                var r = new LgFrameRec
                {
                    Frame = _frame++,
                    Phase = _pPhase,
                    TMs = (float)((now - _warmStart) * 1000.0 / _freq),
                    FrameMs = (float)((now - _prevTs) * 1000.0 / _freq),
                    SceneT = CurrentT(now),
                };
                _rec.AddFrame(ref r);
            }
            _havePrev = true;
            _prevTs = now;

            CaptureFtm(_pPhase);

            // フェーズの遷移
            double el = (now - _warmStart) / (double)_freq;
            if (_phase == PhWarm && el >= _args.WarmSec)
            {
                _phase = PhRun;
                _events.Write(_args.RunId, _label, _case.Id, _args.Mode, _args.RunIndex, "run");
            }
            if (_phase == PhRun && el >= _args.WarmSec + _args.RunSec)
            {
                _phase = PhEnd;
            }
            _pPhase = (byte)(_phase == PhWarm ? 0 : (_phase == PhRun ? 1 : 2));

            // シーンの時刻を入れる(止める時刻があればそれ)
            _driver.SetTime(CurrentT(now));

            if (_phase == PhEnd && !_endStarted)
            {
                _endStarted = true;
                StartCoroutine(EndRoutine());
            }
        }

        float CurrentT(long now)
        {
            if (!float.IsNaN(_freezeT)) return _freezeT;
            return (float)((now - _warmStart) / (double)_freq);
        }

        void CaptureFtm(byte phase)
        {
            try
            {
                FrameTimingManager.CaptureFrameTimings();
                uint n = FrameTimingManager.GetLatestTimings((uint)FtmBuf, _ftmBuf);
                ulong newest = _lastFtmTs;
                // 配列の先頭が最新。古い順に見る
                for (int i = (int)n - 1; i >= 0; i--)
                {
                    FrameTiming ft = _ftmBuf[i];
                    if (ft.frameStartTimestamp <= _lastFtmTs) continue;
                    var r = new LgFtmRec
                    {
                        Phase = phase,
                        FrameStartTs = ft.frameStartTimestamp,
                        CpuFrameMs = ft.cpuFrameTime,
                        CpuMainMs = ft.cpuMainThreadFrameTime,
                        CpuRenderMs = ft.cpuRenderThreadFrameTime,
                        PresentWaitMs = ft.cpuMainThreadPresentWaitTime,
                        GpuMs = ft.gpuFrameTime,
                        SyncInterval = ft.syncInterval,
                    };
                    _rec.AddFtm(ref r);
                    if (ft.frameStartTimestamp > newest) newest = ft.frameStartTimestamp;
                }
                _lastFtmTs = newest;
            }
            catch (Exception) { }
        }

        // ---- END ----

        IEnumerator EndRoutine()
        {
            if (_args.Shot)
            {
                float[] times = LgCases.ShotTimes;
                for (int i = 0; i < times.Length; i++)
                {
                    float T = times[i];
                    _freezeT = T;
                    for (int k = 0; k < ShotWaitFrames; k++) yield return null;
                    yield return new WaitForEndOfFrame();
                    string name = "shot_t" + ((int)T).ToString("00", CultureInfo.InvariantCulture) + ".png";
                    try
                    {
                        var tex = ScreenCapture.CaptureScreenshotAsTexture();
                        if (tex != null)
                        {
                            File.WriteAllBytes(Path.Combine(_args.Out, name), tex.EncodeToPNG());
                            Destroy(tex);
                            _shots += (_shots.Length > 0 ? ";" : "") + name;
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("[LgBenchApp] shot failed: " + e.GetType().Name + " " + e.Message);
                    }
                }
            }
            else
            {
                yield return new WaitForSecondsRealtime(1f);
            }
            _finishStarted = true;
            yield return null;
            try
            {
                _rec.WriteFramesCsv(Path.Combine(_args.Out, "frames.csv"), _args.RunId, _label, _case.Id, _args.Mode, _args.RunIndex);
                _rec.WriteFtmCsv(Path.Combine(_args.Out, "ftm.csv"), _args.RunId, _label, _case.Id, _args.Mode, _args.RunIndex);
                _meta.frames_recorded = _rec.FrameCount;
                _meta.frames_overflow = _rec.FrameOverflow;
                _meta.ftm_recorded = _rec.FtmCount;
                _meta.ftm_overflow = _rec.FtmOverflow;
                _meta.shots = _shots;
                FillSceneMeta();
                LgMetaJson.Write(_args.Out, _meta);
                _events.Write(_args.RunId, _label, _case.Id, _args.Mode, _args.RunIndex, "end");
                _events.Dispose();
                LgMetaJson.WriteDoneFlag(_args.Out);
            }
            catch (Exception e)
            {
                Debug.LogError("[LgBenchApp] finish failed: " + e.GetType().Name + " " + e.Message);
            }
            Application.Quit();
        }
    }
}
