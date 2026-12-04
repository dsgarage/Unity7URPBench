using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Dsgarage.CsBench.Scenarios;

namespace Dsgarage.CsBench.Modern
{
    /// <summary>S1 modern: params ReadOnlySpan(C# 13)。</summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class S1ParamsModern : CsVariant
    {
        int _n;
        public override string Scenario => "S1";
        public override string Variant => CsTier.Modern;
        public override string Tier => CsTier.Modern;
        public override void Setup(int n) { _n = n; }

        static int Sum4(params ReadOnlySpan<int> xs) { int s = 0; for (int i = 0; i < xs.Length; i++) s += xs[i]; return s; }

        public override long Run() { long t = 0; for (int i = 0; i < _n; i++) t += Sum4(i, i + 1, i + 2, i + 3); return t; }
    }

    /// <summary>S4 modern: MemoryExtensions.Split(.NET 9)。</summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class S4SplitModern : CsVariant
    {
        string _line;
        public override string Scenario => "S4";
        public override string Variant => CsTier.Modern;
        public override string Tier => CsTier.Modern;
        public override void Setup(int n) { _line = S4Data.Build(n); }

        public override long Run()
        {
            ReadOnlySpan<char> span = _line;
            long s = 0;
            foreach (Range r in span.Split(',')) s += int.Parse(span[r], CultureInfo.InvariantCulture);
            return s;
        }
    }

    /// <summary>S6 modern: List を使い回し、CollectionsMarshal.AsSpan で読む。</summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class S6TempListModern : CsVariant
    {
        int[] _data;
        List<int> _reuse;
        public override string Scenario => "S6";
        public override string Variant => CsTier.Modern;
        public override string Tier => CsTier.Modern;

        public override void Setup(int n)
        {
            _data = new int[n];
            for (int i = 0; i < n; i++) _data[i] = (int)((i * 7919L) % 1000);
            _reuse = new List<int>(n);
        }

        public override long Run()
        {
            _reuse.Clear();
            for (int i = 0; i < _data.Length; i++)
            {
                int x = _data[i];
                if (x % 3 == 0) _reuse.Add(x);
            }
            Span<int> span = CollectionsMarshal.AsSpan(_reuse);
            long s = 0;
            for (int i = 0; i < span.Length; i++) s += span[i];
            return s + span.Length;
        }
    }

    /// <summary>S7 modern: Span.Contains(ベクトル化)。</summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class S7ClosureModern : CsVariant
    {
        int _n;
        int[] _data;
        public override string Scenario => "S7";
        public override string Variant => CsTier.Modern;
        public override string Tier => CsTier.Modern;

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
                if (_data.AsSpan().Contains(target)) hits++;
            }
            return hits;
        }
    }

    /// <summary>S8 modern: System.Threading.Lock(C# 13 / .NET 9)。</summary>
    [UnityEngine.Scripting.Preserve]
    public sealed class S8LockModern : CsVariant
    {
        private readonly System.Threading.Lock _lock = new();
        long _counter;
        int _n;
        public override string Scenario => "S8";
        public override string Variant => CsTier.Modern;
        public override string Tier => CsTier.Modern;
        public override void Setup(int n) { _n = n; }

        public override long Run()
        {
            _counter = 0;
            for (int i = 0; i < _n; i++) { lock (_lock) { _counter++; } }
            return _counter;
        }
    }
}
