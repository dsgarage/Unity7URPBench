using System;
using System.IO;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>StreamingAssets/cs_build.json(ビルド時にエディタが書く)。</summary>
    [Serializable]
    public sealed class CsBuildInfo
    {
        public string label;
        public string backend;
        public string unityVersion;
        public string buildUtc;

        public static CsBuildInfo Load()
        {
            var info = new CsBuildInfo { label = "unknown", backend = "unknown", unityVersion = "", buildUtc = "" };
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, "cs_build.json");
                if (File.Exists(path))
                {
                    var loaded = JsonUtility.FromJson<CsBuildInfo>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        if (!string.IsNullOrEmpty(loaded.label)) info.label = loaded.label;
                        if (!string.IsNullOrEmpty(loaded.backend)) info.backend = loaded.backend;
                        info.unityVersion = loaded.unityVersion ?? "";
                        info.buildUtc = loaded.buildUtc ?? "";
                    }
                }
            }
            catch (Exception) { }
            return info;
        }
    }
}
