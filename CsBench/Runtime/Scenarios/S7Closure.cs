using System;

namespace Dsgarage.CsBench.Scenarios
{
    [UnityEngine.Scripting.Preserve]
    public sealed class S7ClosureLegacy : CsVariant
    {
        int _n;
        int[] _data;
        public override string Scenario { get { return "S7"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }

        public override void Setup(int n)
        {
            _n = n;
            _data = new int[64];
            for (int i = 0; i < _data.Length; i++) _data[i] = i * 3;
        }

        public override long Run()
        {
            long hits = 0;
            for (int q = 0; q < _n; q++)
            {
                int target = q % 192;
                if (Array.Exists(_data, x => x == target)) hits++;
            }
            return hits;
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S7ClosureImproved9 : CsVariant
    {
        int _n;
        int[] _data;
        public override string Scenario { get { return "S7"; } }
        public override string Variant { get { return CsTier.Improved9; } }
        public override string Tier { get { return CsTier.Improved9; } }

        public override void Setup(int n)
        {
            _n = n;
            _data = new int[64];
            for (int i = 0; i < _data.Length; i++) _data[i] = i * 3;
        }

        static bool Exists<TState>(int[] a, TState st, Func<int, TState, bool> p) { for (int i = 0; i < a.Length; i++) if (p(a[i], st)) return true; return false; }

        public override long Run()
        {
            long hits = 0;
            for (int q = 0; q < _n; q++)
            {
                int target = q % 192;
                if (Exists(_data, target, static (x, t) => x == t)) hits++;
            }
            return hits;
        }
    }
}
