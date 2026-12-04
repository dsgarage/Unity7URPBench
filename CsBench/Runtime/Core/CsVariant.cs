namespace Dsgarage.CsBench
{
    /// <summary>Tier の文字列定数。Variant は Tier と同じ文字列を使う(1 シナリオに同じ Tier は 1 つだけ)。</summary>
    public static class CsTier
    {
        public const string Legacy = "legacy";
        public const string LegacyInterp = "legacy_interp";
        public const string Improved9 = "improved9";
        public const string Modern = "modern";
    }

    /// <summary>計測する 1 つの書き方。Run() は規模 N を 1 回こなして checksum を返す。</summary>
    public abstract class CsVariant
    {
        public abstract string Scenario { get; }
        public abstract string Variant { get; }
        public abstract string Tier { get; }
        public virtual void Setup(int n) { }
        public abstract long Run();
        public virtual void Teardown() { }
    }
}
