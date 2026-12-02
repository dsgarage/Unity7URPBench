namespace Dsgarage.CsBench.Scenarios
{
    [UnityEngine.Scripting.Preserve]
    public sealed class S1ParamsLegacy : CsVariant
    {
        int _n;
        public override string Scenario { get { return "S1"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }
        public override void Setup(int n) { _n = n; }

        static int Sum4(params int[] xs) { int s = 0; for (int i = 0; i < xs.Length; i++) s += xs[i]; return s; }

        public override long Run() { long t = 0; for (int i = 0; i < _n; i++) t += Sum4(i, i + 1, i + 2, i + 3); return t; }
    }
}
