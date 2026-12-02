using System.Collections.Generic;

namespace Dsgarage.CsBench
{
    /// <summary>画面に出す日本語の説明。</summary>
    public static class CsText
    {
        static readonly Dictionary<string, string> Descriptions = new Dictionary<string, string>
        {
            { "S1:legacy", "従来: params int[](呼ぶたびに配列を割り当て)" },
            { "S1:modern", "C# 13: params ReadOnlySpan<int>(割り当て 0)" },
            { "S2:legacy", "従来: LINQ の Where と Select(クロージャ・反復子)" },
            { "S2:improved9", "C# 9: Span の for ループ(割り当て 0)" },
            { "S3:legacy", "従来: string.Format(ボックス化と一時文字列)" },
            { "S3:legacy_interp", "補間 $\"\"(6000.3 は string.Format、7000 はハンドラ)" },
            { "S3:improved9", "C# 9: TryFormat と stackalloc" },
            { "S4:legacy", "従来: Split と int.Parse(string)" },
            { "S4:improved9", "C# 9: IndexOf で切り出し、Span で Parse" },
            { "S4:modern", ".NET 9: MemoryExtensions.Split" },
            { "S5:legacy", "従来: IShape 引数(呼ぶたびにボックス化)" },
            { "S5:improved9", "C# 9: ジェネリック制約(ボックス化しない)" },
            { "S6:legacy", "従来: new List と ToArray" },
            { "S6:improved9", "C# 9: ArrayPool から借りる" },
            { "S6:modern", ".NET: List の使い回しと CollectionsMarshal" },
            { "S7:legacy", "従来: Array.Exists とクロージャ" },
            { "S7:improved9", "C# 9: static ラムダと状態の引数" },
            { "S7:modern", ".NET: Span.Contains(ベクトル化)" },
            { "S8:legacy", "従来: lock(object)" },
            { "S8:modern", "C# 13: lock(System.Threading.Lock)" },
        };

        public static string Describe(string scenario, string variant)
        {
            string s;
            return Descriptions.TryGetValue(scenario + ":" + variant, out s) ? s : variant;
        }

        public static string TierLabel(string tier)
        {
            switch (tier)
            {
                case CsTier.Legacy: return "従来";
                case CsTier.LegacyInterp: return "補間";
                case CsTier.Improved9: return "C# 9 の改善";
                case CsTier.Modern: return "C# 13 以降";
                default: return tier;
            }
        }
    }
}
