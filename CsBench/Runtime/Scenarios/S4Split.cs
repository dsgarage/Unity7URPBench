using System;
using System.Globalization;
using System.Text;

namespace Dsgarage.CsBench.Scenarios
{
    /// <summary>S4 の入力文字列(カンマ区切りの N 個の整数)を作る。</summary>
    public static class S4Data
    {
        public static string Build(int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append((int)((i * 7919L) % 100000));
            }
            return sb.ToString();
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S4SplitLegacy : CsVariant
    {
        string _line;
        public override string Scenario { get { return "S4"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }
        public override void Setup(int n) { _line = S4Data.Build(n); }

        public override long Run()
        {
            long s = 0;
            string[] parts = _line.Split(',');
            for (int i = 0; i < parts.Length; i++) s += int.Parse(parts[i], CultureInfo.InvariantCulture);
            return s;
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S4SplitImproved9 : CsVariant
    {
        string _line;
        public override string Scenario { get { return "S4"; } }
        public override string Variant { get { return CsTier.Improved9; } }
        public override string Tier { get { return CsTier.Improved9; } }
        public override void Setup(int n) { _line = S4Data.Build(n); }

        public override long Run()
        {
            ReadOnlySpan<char> rest = _line; long s = 0;
            while (true) { int k = rest.IndexOf(','); var tok = k < 0 ? rest : rest.Slice(0, k); s += int.Parse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture); if (k < 0) break; rest = rest.Slice(k + 1); }
            return s;
        }
    }
}
