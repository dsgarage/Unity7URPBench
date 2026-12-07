using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace U7Bench
{
    /// <summary>LED パネルの GI(#7)のコマンドライン引数。接頭辞は -lg-。数値は InvariantCulture で読む。</summary>
    public sealed class LgArgs
    {
        public string Out;
        public string RunId = "local";
        public string Label;                 // null なら lg_build.json の label
        public string Case = "set-shadow";
        public string Mode = "measure";      // measure | capture | shot
        public int RunIndex = 1;
        public double WarmSec = 5.0;
        public double RunSec = 30.0;
        public int Vsync = 0;
        public bool Shot = false;            // mode=shot のときは常に true

        public static LgArgs Parse(string[] argv)
        {
            var a = new LgArgs();
            a.Out = Path.Combine(Application.persistentDataPath, "ledgi");
            if (argv == null) return a;
            var inv = CultureInfo.InvariantCulture;
            for (int i = 0; i < argv.Length; i++)
            {
                string k = argv[i];
                if (k == null || !k.StartsWith("-lg-", StringComparison.Ordinal)) continue;
                if (i + 1 >= argv.Length) break;
                string v = argv[i + 1];
                switch (k)
                {
                    case "-lg-out": a.Out = v; i++; break;
                    case "-lg-runid": a.RunId = v; i++; break;
                    case "-lg-label": a.Label = v; i++; break;
                    case "-lg-case": a.Case = v; i++; break;
                    case "-lg-mode": a.Mode = (v == "capture" || v == "shot") ? v : "measure"; i++; break;
                    case "-lg-run": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x)) a.RunIndex = x; i++; break; }
                    case "-lg-warm": { double x; if (double.TryParse(v, NumberStyles.Float, inv, out x)) a.WarmSec = x; i++; break; }
                    case "-lg-sec": { double x; if (double.TryParse(v, NumberStyles.Float, inv, out x)) a.RunSec = x; i++; break; }
                    case "-lg-vsync": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x)) a.Vsync = x; i++; break; }
                    case "-lg-shot": a.Shot = v != "0"; i++; break;
                }
            }
            if (a.Mode == "shot") a.Shot = true;
            return a;
        }
    }
}
