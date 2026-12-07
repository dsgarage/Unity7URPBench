using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace U7Bench
{
    /// <summary>ビルド時に StreamingAssets/lg_build.json へ書く情報。</summary>
    [Serializable]
    public sealed class LgBuildInfo
    {
        public string label;
        public string backend;
        public string unity_version;
        public string upstream_commit;
        public string build_utc;
        public bool graphics_jobs;
        public string urp_version;

        public static LgBuildInfo Load()
        {
            var info = new LgBuildInfo
            {
                label = "unknown", backend = "unknown", unity_version = "", upstream_commit = "",
                build_utc = "", graphics_jobs = false, urp_version = "",
            };
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, "lg_build.json");
                if (File.Exists(path))
                {
                    var loaded = JsonUtility.FromJson<LgBuildInfo>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        if (!string.IsNullOrEmpty(loaded.label)) info.label = loaded.label;
                        if (!string.IsNullOrEmpty(loaded.backend)) info.backend = loaded.backend;
                        info.unity_version = loaded.unity_version ?? "";
                        info.upstream_commit = loaded.upstream_commit ?? "";
                        info.build_utc = loaded.build_utc ?? "";
                        info.graphics_jobs = loaded.graphics_jobs;
                        info.urp_version = loaded.urp_version ?? "";
                    }
                }
            }
            catch (Exception) { }
            return info;
        }
    }

    [Serializable]
    public sealed class LgMetaJson
    {
        // 走行
        public string run_id;
        public string label;
        public string backend;
        public string unity_version;
        public string upstream_commit;
        public string build_utc;
        public bool graphics_jobs;
        public string urp_version;
        public string @case;
        public string scene;
        public string mode;
        public int run_index;
        public double warm_sec;
        public double run_sec;
        public int vsync;
        // 画面
        public int screen_w;
        public int screen_h;
        public double refresh_hz;
        // 描画
        public string graphics_device;
        public string gpu_name;
        public string render_pipeline;
        // FrameTiming
        public bool ftm_supported;
        public long ftm_cpu_freq;
        public long ftm_gpu_freq;
        // シーン
        public bool stage_found;
        public bool motion_found;
        public bool motion_driven;
        public bool volume_found;
        public bool fog_shader_found;
        public bool depth_shader_found;
        public int applied_debug_mode;
        public bool applied_shadowed;
        public bool applied_fog;
        public bool applied_animate;
        // 件数
        public int frames_recorded;
        public int frames_overflow;
        public int ftm_recorded;
        public int ftm_overflow;
        public string shots;

        public static void Write(string dir, LgMetaJson m)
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
