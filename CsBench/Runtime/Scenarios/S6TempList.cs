using System.Buffers;
using System.Collections.Generic;

namespace Dsgarage.CsBench.Scenarios
{
    [UnityEngine.Scripting.Preserve]
    public sealed class S6TempListLegacy : CsVariant
    {
        int[] _data;
        public override string Scenario { get { return "S6"; } }
        public override string Variant { get { return CsTier.Legacy; } }
        public override string Tier { get { return CsTier.Legacy; } }

        public override void Setup(int n)
        {
            _data = new int[n];
            for (int i = 0; i < n; i++) _data[i] = (int)((i * 7919L) % 1000);
        }

        public override long Run()
        {
            var list = new List<int>();
            for (int i = 0; i < _data.Length; i++)
            {
                int x = _data[i];
                if (x % 3 == 0) list.Add(x);
            }
            int[] arr = list.ToArray();
            long s = 0;
            for (int i = 0; i < arr.Length; i++) s += arr[i];
            return s + arr.Length;
        }
    }

    [UnityEngine.Scripting.Preserve]
    public sealed class S6TempListImproved9 : CsVariant
    {
        int[] _data;
        public override string Scenario { get { return "S6"; } }
        public override string Variant { get { return CsTier.Improved9; } }
        public override string Tier { get { return CsTier.Improved9; } }

        public override void Setup(int n)
        {
            _data = new int[n];
            for (int i = 0; i < n; i++) _data[i] = (int)((i * 7919L) % 1000);
        }

        public override long Run()
        {
            int[] buf = ArrayPool<int>.Shared.Rent(_data.Length);
            int c = 0;
            for (int i = 0; i < _data.Length; i++)
            {
                int x = _data[i];
                if (x % 3 == 0) buf[c++] = x;
            }
            long s = 0;
            for (int i = 0; i < c; i++) s += buf[i];
            ArrayPool<int>.Shared.Return(buf);
            return s + c;
        }
    }
}
