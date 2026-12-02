namespace Dsgarage.CsBench
{
    /// <summary>cells.csv の 1 行(列と 1 対 1)。run_id などの文脈列はアプリ側が埋める。</summary>
    public sealed class CellResult
    {
        public string RunId = "";
        public string Label = "";
        public string UnityVersion = "";
        public string Runtime = "";
        public string Backend = "";
        public string Mode = "";
        public int RunIndex;
        public string Scenario = "";
        public string Variant = "";
        public string Tier = "";
        public int N;
        public string AllocMethod = "";
        public int AllocK;
        public double AllocBytesPerOp = -1;
        public long OpsTotal;
        public long ElementsTotal;
        public int Samples;
        public double NsPerOpMedian;
        public double NsPerOpMin;
        public double NsPerOpMax;
        public double NsPerElemMedian;
        public double ElapsedMs;
        public int Gc0;
        public int Gc1;
        public int Gc2;
        public double Gc0Per10MElem;
        public int Capped;
        public long Checksum;
        public int Ok = 1;
        public string Note = "";
    }
}
