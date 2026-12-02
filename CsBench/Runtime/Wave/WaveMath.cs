using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>波の高さ。2 つの書き方が同じ関数を呼ぶ。</summary>
    public static class WaveMath
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Height(float x, float z, float r, float t)
        {
            return 0.45f * (float)Math.Sin(1.1f * r - 2.2f * t)
                 + 0.25f * (float)Math.Sin(0.7f * x + 0.5f * z + 1.3f * t);
        }
    }

    /// <summary>走行の最初に 1 回だけ作る格子。2 つの書き方が同じ配列を共有する(読み取り専用)。</summary>
    public sealed class WaveGrid
    {
        public const float Size = 20f;

        public int G;
        public float[] X;
        public float[] Z;
        public float[] R;
        public int[] Indices;
        public Vector3[] BasePositions;     // y = 0

        public int VertexCount { get { return X.Length; } }

        public static WaveGrid Build(int g)
        {
            var w = new WaveGrid { G = g };
            int n = g * g;
            w.X = new float[n];
            w.Z = new float[n];
            w.R = new float[n];
            w.BasePositions = new Vector3[n];
            for (int iz = 0; iz < g; iz++)
            {
                for (int ix = 0; ix < g; ix++)
                {
                    int i = iz * g + ix;
                    float x = (ix / (float)(g - 1) - 0.5f) * Size;
                    float z = (iz / (float)(g - 1) - 0.5f) * Size;
                    w.X[i] = x;
                    w.Z[i] = z;
                    w.R[i] = (float)Math.Sqrt(x * x + z * z);
                    w.BasePositions[i] = new Vector3(x, 0f, z);
                }
            }
            w.Indices = new int[(g - 1) * (g - 1) * 6];
            int k = 0;
            for (int iz = 0; iz < g - 1; iz++)
            {
                for (int ix = 0; ix < g - 1; ix++)
                {
                    int a = iz * g + ix;
                    int b = a + 1;
                    int c = a + g;
                    int d = c + 1;
                    w.Indices[k++] = a; w.Indices[k++] = c; w.Indices[k++] = b;
                    w.Indices[k++] = b; w.Indices[k++] = c; w.Indices[k++] = d;
                }
            }
            return w;
        }
    }
}
