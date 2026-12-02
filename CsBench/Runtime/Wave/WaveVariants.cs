using System;
using System.Diagnostics;
using UnityEngine;

namespace Dsgarage.CsBench
{
    /// <summary>Stopwatch.GetTimestamp の差(ティック)。</summary>
    public struct WaveTiming { public long GetTicks, CalcTicks, SetTicks; }

    public interface IWaveVariant
    {
        string Id { get; }        // "legacy" / "improved9"
        string TitleJa { get; }
        void Setup(Mesh mesh, WaveGrid grid);
        void Tick(float t, ref WaveTiming tm);
    }

    public static class WaveVariants
    {
        public static IWaveVariant Create(string id)
        {
            if (id == "improved9") return new WaveImproved9();
            return new WaveLegacy();
        }
    }

    /// <summary>従来の書き方。mesh.vertices を読むたびに新しい配列(約 1MB)が来る。</summary>
    public sealed class WaveLegacy : IWaveVariant
    {
        Mesh _mesh;
        WaveGrid _g;

        public string Id { get { return "legacy"; } }
        public string TitleJa { get { return "従来: 毎フレーム mesh.vertices を読む"; } }

        public void Setup(Mesh mesh, WaveGrid grid)
        {
            _mesh = mesh;
            _g = grid;
        }

        public void Tick(float t, ref WaveTiming tm)
        {
            long a = Stopwatch.GetTimestamp();
            Vector3[] v = _mesh.vertices;                 // 呼ぶたびに新しい配列(約 1MB)
            long b = Stopwatch.GetTimestamp();
            for (int i = 0; i < v.Length; i++) v[i].y = WaveMath.Height(_g.X[i], _g.Z[i], _g.R[i], t);
            long c = Stopwatch.GetTimestamp();
            _mesh.vertices = v;
            long d = Stopwatch.GetTimestamp();
            tm.GetTicks = b - a; tm.CalcTicks = c - b; tm.SetTicks = d - c;
        }
    }

    /// <summary>C# 9 で書ける改善。配列を使い回し、Span で計算して SetVertices を呼ぶ。</summary>
    public sealed class WaveImproved9 : IWaveVariant
    {
        Mesh _mesh;
        WaveGrid _g;
        Vector3[] _buf;

        public string Id { get { return "improved9"; } }
        public string TitleJa { get { return "改善: 配列を使い回して SetVertices"; } }

        public void Setup(Mesh mesh, WaveGrid grid)
        {
            _mesh = mesh;
            _g = grid;
            _buf = (Vector3[])grid.BasePositions.Clone();
        }

        public void Tick(float t, ref WaveTiming tm)
        {
            long b = Stopwatch.GetTimestamp();
            Span<Vector3> v = _buf;                       // 配列を使い回す
            for (int i = 0; i < v.Length; i++) v[i].y = WaveMath.Height(_g.X[i], _g.Z[i], _g.R[i], t);
            long c = Stopwatch.GetTimestamp();
            _mesh.SetVertices(_buf);                      // 既定のフラグ(境界の再計算あり。setter と同じ条件)
            long d = Stopwatch.GetTimestamp();
            tm.GetTicks = 0; tm.CalcTicks = c - b; tm.SetTicks = d - c;
        }
    }
}
