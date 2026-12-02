using System.Linq;

namespace Dsgarage.CsBench.Scenarios
{
    [UnityEngine.Scripting.Preserve]
    public sealed class S2LinqLegacy : CsVariant
    {
        int[] _data;
        public override string Scenario { get { return "S2"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }

        public override void Setup(int n)
        {
            _data = new int[n];
            for (int i = 0; i < n; i++) _data[i] = (int)((i * 7919L) % 1000);
        }

        public override long Run()
        {
            int threshold = 500;
            return _data.Where(x => x > threshold).Select(x => (long)x * 2).Sum();
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S2LinqImproved9 : CsVariant
    {
        int[] _data;
        public override string Scenario { get { return "S2"; } }
        public override string Variant { get { return CsTier.Improved9; } }
        public override string Tier { get { return CsTier.Improved9; } }

        public override void Setup(int n)
        {
            _data = new int[n];
            for (int i = 0; i < n; i++) _data[i] = (int)((i * 7919L) % 1000);
        }

        public override long Run()
        {
            System.ReadOnlySpan<int> d = _data;
            long s = 0;
            for (int i = 0; i < d.Length; i++)
            {
                if (d[i] > 500) s += (long)d[i] * 2;
            }
            return s;
        }
    }
}
