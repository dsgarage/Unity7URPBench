using System;
using System.Globalization;
using System.Text;

namespace Dsgarage.CsBench.Scenarios
{
    [UnityEngine.Scripting.Preserve]
    public sealed class S3StringLegacy : CsVariant
    {
        int _n;
        public override string Scenario { get { return "S3"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }
        public override void Setup(int n) { _n = n; }

        public override long Run()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _n; i++) sb.Append(string.Format("{0},{1:F2};", i, i * 0.5f));
            var s = sb.ToString();
            return s.Length * 31L + s[s.Length / 2];
        }
    }

    /// <summary>$"" の補間。6000.3(C# 9)では string.Format に、7000(C# 14)では補間ハンドラになる。</summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class S3StringLegacyInterp : CsVariant
    {
        int _n;
        public override string Scenario { get { return "S3"; } }
        public override string Variant { get { return CsTier.LegacyInterp; } }
        public override string Tier { get { return CsTier.LegacyInterp; } }
        public override void Setup(int n) { _n = n; }

        public override long Run()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _n; i++) sb.Append($"{i},{i * 0.5f:F2};");
            var s = sb.ToString();
            return s.Length * 31L + s[s.Length / 2];
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S3StringImproved9 : CsVariant
    {
        int _n;
        public override string Scenario { get { return "S3"; } }
        public override string Variant { get { return CsTier.Improved9; } }
        public override string Tier { get { return CsTier.Improved9; } }
        public override void Setup(int n) { _n = n; }

        public override long Run()
        {
            var sb = new StringBuilder(); Span<char> buf = stackalloc char[32];
            for (int i = 0; i < _n; i++)
            {
                i.TryFormat(buf, out int w, default, CultureInfo.InvariantCulture); sb.Append((ReadOnlySpan<char>)buf.Slice(0, w)); sb.Append(',');
                (i * 0.5f).TryFormat(buf, out w, "F2", CultureInfo.InvariantCulture); sb.Append((ReadOnlySpan<char>)buf.Slice(0, w)); sb.Append(';');
            }
            var s = sb.ToString(); return s.Length * 31L + s[s.Length / 2];
        }
    }
}
