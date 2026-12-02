using System.Globalization;

namespace Dsgarage.CsBench
{
    /// <summary>HUD の数字の文字列キャッシュ。起動時に作り、計測中は文字列の連結・書式化をしない。</summary>
    public static class WaveNumText
    {
        const int Max = 10000;
        const string IntOver = "9999+";
        const string TenthOver = "999.9+";

        static string[] _ints;
        static string[] _tenths;

        public static void Init()
        {
            if (_ints != null) return;
            var inv = CultureInfo.InvariantCulture;
            _ints = new string[Max];
            _tenths = new string[Max];
            for (int i = 0; i < Max; i++)
            {
                _ints[i] = i.ToString(inv);
                _tenths[i] = (i / 10).ToString(inv) + "." + (i % 10).ToString(inv);
            }
        }

        public static string Int(int v)
        {
            if (v < 0) v = 0;
            return v < Max ? _ints[v] : IntOver;
        }

        /// <summary>0.1 刻みで 0.0〜999.9。範囲外は "999.9+"。</summary>
        public static string Tenths(double ms)
        {
            if (ms < 0) ms = 0;
            double x = ms * 10.0 + 0.5;
            if (x >= Max) return TenthOver;
            return _tenths[(int)x];
        }

        /// <summary>v&lt;0 なら "—" と ""。v&lt;10000 なら B、それ以外は KB。</summary>
        public static string Bytes(long v, out string unit)
        {
            if (v < 0) { unit = ""; return "—"; }
            if (v < 10000) { unit = "B"; return Int((int)v); }
            unit = "KB";
            long kb = (v + 512) / 1024;
            return kb < Max ? _ints[(int)kb] : IntOver;
        }
    }
}
