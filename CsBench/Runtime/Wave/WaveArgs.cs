using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>波打つ Mesh(#5)のコマンドライン引数。接頭辞は -wv-。数値は InvariantCulture で読む。</summary>
    public sealed class WaveArgs
    {
        public string Out;
        public string RunId = "local";
        public string Label;                 // null なら cs_build.json の label
        public string Variant = "legacy";    // legacy | improved9
        public string Mode = "measure";      // measure | capture
        public int RunIndex = 1;
        public double WarmSec = 5.0;
        public double RunSec = 60.0;
        public int Vsync = 1;
        public int Grid = 300;
        public bool Shot = true;
        public int ResidentMb = 0;           // 常駐データ(MB)。0 なら作らない

        public static WaveArgs Parse(string[] argv)
        {
            var a = new WaveArgs();
            a.Out = Path.Combine(Application.persistentDataPath, "wave");
            if (argv == null) return a;
            var inv = CultureInfo.InvariantCulture;
            for (int i = 0; i < argv.Length; i++)
            {
                string k = argv[i];
                if (k == null || !k.StartsWith("-wv-", StringComparison.Ordinal)) continue;
                if (i + 1 >= argv.Length) break;
                string v = argv[i + 1];
                switch (k)
                {
                    case "-wv-out": a.Out = v; i++; break;
                    case "-wv-runid": a.RunId = v; i++; break;
                    case "-wv-label": a.Label = v; i++; break;
                    case "-wv-variant": a.Variant = (v == "improved9") ? "improved9" : "legacy"; i++; break;
                    case "-wv-mode": a.Mode = (v == "capture") ? "capture" : "measure"; i++; break;
                    case "-wv-run": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x)) a.RunIndex = x; i++; break; }
                    case "-wv-warm": { double x; if (double.TryParse(v, NumberStyles.Float, inv, out x)) a.WarmSec = x; i++; break; }
                    case "-wv-sec": { double x; if (double.TryParse(v, NumberStyles.Float, inv, out x)) a.RunSec = x; i++; break; }
                    case "-wv-vsync": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x)) a.Vsync = x; i++; break; }
                    case "-wv-grid": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x) && x >= 2) a.Grid = x; i++; break; }
                    case "-wv-resident-mb": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x) && x >= 0) a.ResidentMb = x; i++; break; }
                    case "-wv-shot": a.Shot = v != "0"; i++; break;
                }
            }
            return a;
        }
    }
}
