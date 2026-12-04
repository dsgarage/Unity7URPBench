using System;
using System.Collections.Generic;

namespace Dsgarage.CsBench
{
    public sealed class ScenarioInfo
    {
        public string Id;
        public string TitleJa;
        public int[] Sizes;
    }

    public static class CsRegistry
    {
        static readonly int[] Sizes1M = { 10, 100, 1000, 10000, 100000, 1000000 };
        static readonly int[] Sizes100K = { 10, 100, 1000, 10000, 100000 };

        public static readonly ScenarioInfo[] Scenarios =
        {
            new ScenarioInfo { Id = "S1", TitleJa = "params 引数の呼び出し", Sizes = Sizes1M },
            new ScenarioInfo { Id = "S2", TitleJa = "LINQ による集計", Sizes = Sizes1M },
            new ScenarioInfo { Id = "S3", TitleJa = "文字列の組み立て", Sizes = Sizes100K },
            new ScenarioInfo { Id = "S4", TitleJa = "文字列の分解と数値化", Sizes = Sizes100K },
            new ScenarioInfo { Id = "S5", TitleJa = "インターフェース経由のボックス化", Sizes = Sizes1M },
            new ScenarioInfo { Id = "S6", TitleJa = "一時コレクション", Sizes = Sizes1M },
            new ScenarioInfo { Id = "S7", TitleJa = "ラムダのクロージャ", Sizes = Sizes1M },
            new ScenarioInfo { Id = "S8", TitleJa = "lock", Sizes = Sizes1M },
        };

        static readonly string[] TierOrder =
        {
            CsTier.Legacy, CsTier.LegacyInterp, CsTier.Improved9, CsTier.Modern
        };

        static readonly List<CsVariant> Variants = new List<CsVariant>();
        static bool _coreDone;

        public static void Register(CsVariant v)
        {
            if (v == null) return;
            for (int i = 0; i < Variants.Count; i++)
            {
                if (Variants[i].Scenario == v.Scenario && Variants[i].Variant == v.Variant) return;
            }
            Variants.Add(v);
        }

        /// <summary>本体(C# 9)の書き方を 1 回だけ登録する。</summary>
        public static void EnsureCore()
        {
            if (_coreDone) return;
            _coreDone = true;
            Register(new Scenarios.S1ParamsLegacy());
            Register(new Scenarios.S2LinqLegacy());
            Register(new Scenarios.S2LinqImproved9());
            Register(new Scenarios.S3StringLegacy());
            Register(new Scenarios.S3StringLegacyInterp());
            Register(new Scenarios.S3StringImproved9());
            Register(new Scenarios.S4SplitLegacy());
            Register(new Scenarios.S4SplitImproved9());
            Register(new Scenarios.S5BoxingLegacy());
            Register(new Scenarios.S5BoxingImproved9());
            Register(new Scenarios.S6TempListLegacy());
            Register(new Scenarios.S6TempListImproved9());
            Register(new Scenarios.S7ClosureLegacy());
            Register(new Scenarios.S7ClosureImproved9());
            Register(new Scenarios.S8LockLegacy());
        }

        public static int ScenarioIndex(string id)
        {
            for (int i = 0; i < Scenarios.Length; i++)
            {
                if (Scenarios[i].Id == id) return i;
            }
            return int.MaxValue;
        }

        public static ScenarioInfo FindScenario(string id)
        {
            int i = ScenarioIndex(id);
            return i == int.MaxValue ? null : Scenarios[i];
        }

        static int TierIndex(string tier)
        {
            int i = Array.IndexOf(TierOrder, tier);
            return i < 0 ? TierOrder.Length : i;
        }

        /// <summary>シナリオ ID 順、Tier は legacy, legacy_interp, improved9, modern の順。</summary>
        public static List<CsVariant> Ordered()
        {
            var list = new List<CsVariant>(Variants);
            list.Sort((a, b) =>
            {
                int c = ScenarioIndex(a.Scenario).CompareTo(ScenarioIndex(b.Scenario));
                if (c != 0) return c;
                return TierIndex(a.Tier).CompareTo(TierIndex(b.Tier));
            });
            return list;
        }
    }
}
