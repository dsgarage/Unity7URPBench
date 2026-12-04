namespace Dsgarage.CsBench.Scenarios
{
    [UnityEngine.Scripting.Preserve]
    public sealed class S8LockLegacy : CsVariant
    {
        readonly object _gate = new object();
        long _counter;
        int _n;
        public override string Scenario { get { return "S8"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }
        public override void Setup(int n) { _n = n; }

        public override long Run()
        {
            _counter = 0;
            for (int i = 0; i < _n; i++) { lock (_gate) { _counter++; } }
            return _counter;
        }
    }
}
