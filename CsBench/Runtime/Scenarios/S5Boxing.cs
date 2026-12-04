namespace Dsgarage.CsBench.Scenarios
{
    public interface IShape { long Area(); }

    public struct Rect : IShape
    {
        public int W, H;
        public Rect(int w, int h) { W = w; H = h; }
        public long Area() => (long)W * H;
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S5BoxingLegacy : CsVariant
    {
        int _n;
        public override string Scenario { get { return "S5"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }
        public override void Setup(int n) { _n = n; }

        static long AreaOf(IShape s) => s.Area();

        public override long Run() { long t = 0; for (int i = 0; i < _n; i++) t += AreaOf(new Rect(i & 1023, 3)); return t; }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S5BoxingImproved9 : CsVariant
    {
        int _n;
        public override string Scenario { get { return "S5"; } }
        public override string Variant { get { return CsTier.Improved9; } }
        public override string Tier { get { return CsTier.Improved9; } }
        public override void Setup(int n) { _n = n; }

        static long AreaOf<T>(T s) where T : struct, IShape => s.Area();

        public override long Run() { long t = 0; for (int i = 0; i < _n; i++) t += AreaOf(new Rect(i & 1023, 3)); return t; }
    }
}
