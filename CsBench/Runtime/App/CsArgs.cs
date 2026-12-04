using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>プレイヤーのコマンドライン引数。数値は InvariantCulture で読む。</summary>
    public sealed class CsArgs
    {
        public string Out;
        public string RunId = "local";
        public string Label;                 // null なら cs_build.json の label
        public string Mode = "measure";      // measure | capture
        public int RunIndex = 1;
        public string[] Scenarios;           // null なら全部
        public int[] Sizes;                  // null ならシナリオごとの既定
        public double TimeCap = 2.0;
        public double PresentSec = 8.0;
        public bool Screenshots = true;
        public string RefPath;

        public static CsArgs Parse(string[] argv)
        {
            var a = new CsArgs();
            a.Out = Path.Combine(Application.persistentDataPath, "csbench");
            if (argv == null) return a;
            var inv = CultureInfo.InvariantCulture;
            for (int i = 0; i < argv.Length; i++)
            {
                string k = argv[i];
                if (k == null || !k.StartsWith("-cs-", StringComparison.Ordinal)) continue;
                if (i + 1 >= argv.Length) break;
                string v = argv[i + 1];
                switch (k)
                {
                    case "-cs-out": a.Out = v; i++; break;
                    case "-cs-runid": a.RunId = v; i++; break;
                    case "-cs-label": a.Label = v; i++; break;
                    case "-cs-mode": a.Mode = (v == "capture") ? "capture" : "measure"; i++; break;
                    case "-cs-run": { int x; if (int.TryParse(v, NumberStyles.Integer, inv, out x)) a.RunIndex = x; i++; break; }
                    case "-cs-scenarios": a.Scenarios = v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); i++; break;
                    case "-cs-sizes": a.Sizes = ParseInts(v); i++; break;
                    case "-cs-timecap": { double x; if (double.TryParse(v, NumberStyles.Float, inv, out x)) a.TimeCap = x; i++; break; }
                    case "-cs-present-sec": { double x; if (double.TryParse(v, NumberStyles.Float, inv, out x)) a.PresentSec = x; i++; break; }
                    case "-cs-screenshots": a.Screenshots = v != "0"; i++; break;
                    case "-cs-ref": a.RefPath = v; i++; break;
                }
            }
            return a;
        }

        static int[] ParseInts(string s)
        {
            var list = new List<int>();
            foreach (var t in s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int x;
                if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out x)) list.Add(x);
            }
            return list.ToArray();
        }
    }
}
