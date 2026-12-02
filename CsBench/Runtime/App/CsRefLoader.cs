using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Dsgarage.CsBench
{
    /// <summary>-cs-ref の cells.csv から legacy の行だけを読む(軸 b の参照線)。</summary>
    public sealed class CsRefLoader
    {
        public struct Point
        {
            public int N;
            public double Alloc;
            public double NsPerElem;
        }

        public string Label = "";
        readonly Dictionary<string, List<Point>> _byScenario = new Dictionary<string, List<Point>>();

        /// <summary>読めなければ null(参照の線を出さない)。</summary>
        public static CsRefLoader Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (!File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path);
                if (lines.Length < 2) return null;
                string[] h = lines[0].Split(',');
                int iLabel = Array.IndexOf(h, "label");
                int iMode = Array.IndexOf(h, "mode");
                int iScn = Array.IndexOf(h, "scenario");
                int iTier = Array.IndexOf(h, "tier");
                int iN = Array.IndexOf(h, "n");
                int iAlloc = Array.IndexOf(h, "alloc_bytes_per_op");
                int iNs = Array.IndexOf(h, "ns_per_elem_median");
                int iOk = Array.IndexOf(h, "ok");
                if (iScn < 0 || iTier < 0 || iN < 0 || iAlloc < 0 || iNs < 0 || iOk < 0) return null;
                var r = new CsRefLoader();
                var inv = CultureInfo.InvariantCulture;
                for (int li = 1; li < lines.Length; li++)
                {
                    string[] c = lines[li].Split(',');
                    if (c.Length != h.Length) continue;
                    if (c[iTier] != CsTier.Legacy || c[iOk] != "1") continue;
                    if (iMode >= 0 && c[iMode] != "measure") continue;
                    int n; double alloc, ns;
                    if (!int.TryParse(c[iN], NumberStyles.Integer, inv, out n)) continue;
                    if (!double.TryParse(c[iAlloc], NumberStyles.Float, inv, out alloc)) continue;
                    if (!double.TryParse(c[iNs], NumberStyles.Float, inv, out ns)) continue;
                    if (iLabel >= 0 && r.Label.Length == 0) r.Label = c[iLabel];
                    List<Point> list;
                    if (!r._byScenario.TryGetValue(c[iScn], out list))
                    {
                        list = new List<Point>();
                        r._byScenario[c[iScn]] = list;
                    }
                    list.Add(new Point { N = n, Alloc = alloc, NsPerElem = ns });
                }
                if (r._byScenario.Count == 0) return null;
                foreach (var kv in r._byScenario) kv.Value.Sort((a, b) => a.N.CompareTo(b.N));
                return r;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public List<Point> Get(string scenario)
        {
            List<Point> list;
            return _byScenario.TryGetValue(scenario, out list) ? list : null;
        }
    }
}
