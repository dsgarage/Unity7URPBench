using System;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>常駐ノード(連結リストの 1 要素)。ResidentNode と int[4] の 2 オブジェクトで約 100 B。</summary>
    public sealed class ResidentNode
    {
        public ResidentNode Next;
        public ResidentNode Child;
        public Vector3 Pos;
        public float Hp;
        public int Id;
        public int[] Tags;
    }

    /// <summary>実際のゲームのように生きたオブジェクトを常駐させ、GC 1 回の重さを現実に近づける(値は仮定)。
    /// 乱数は使わず、同じ引数なら毎回同じ形になる。</summary>
    public static class WaveResident
    {
        const int ListLen = 1000;
        const int ChildStep = 7;
        const long BytesPerNode = 100;

        static ResidentNode[] _roots;
        public static long Objects;
        public static long BytesMeasured;

        public static void Build(int mb)
        {
            if (mb <= 0) return;
            long nodes = mb * 1024L * 1024L / BytesPerNode;
            int lists = (int)((nodes + ListLen - 1) / ListLen);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long before = GC.GetTotalMemory(true);

            _roots = new ResidentNode[lists];
            var buf = new ResidentNode[ListLen];
            long made = 0;
            for (int l = 0; l < lists; l++)
            {
                int n = (int)Math.Min((long)ListLen, nodes - made);
                for (int i = 0; i < n; i++)
                {
                    int id = (int)(made + i);
                    var node = new ResidentNode();
                    node.Pos = new Vector3(id % 97, id % 89, id % 83);
                    node.Hp = 100f - (id % 100);
                    node.Id = id;
                    node.Tags = new int[4] { id, id + 1, id + 2, id + 3 };
                    buf[i] = node;
                }
                for (int i = 0; i < n; i++)
                {
                    if (i + 1 < n) buf[i].Next = buf[i + 1];
                    if (i + ChildStep < n) buf[i].Child = buf[i + ChildStep];
                }
                _roots[l] = buf[0];
                made += n;
                Array.Clear(buf, 0, buf.Length);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long after = GC.GetTotalMemory(true);
            BytesMeasured = after - before;
            Objects = made * 2;
        }
    }
}
