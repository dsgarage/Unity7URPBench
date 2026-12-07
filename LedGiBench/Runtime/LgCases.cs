namespace U7Bench
{
    /// <summary>ケース 1 件の定義。C#・ps1・Python で id を同じにする。設定の値は C# と Python の検査だけが持つ。</summary>
    public sealed class LgCase
    {
        public string Id;
        public string ScenePath;
        public int DebugMode;
        public bool Shadowed;
        public bool Fog;
        public bool Measure;
        public bool Shot;
        public bool Record;
    }

    public static class LgCases
    {
        public const string SetScene = "Assets/_LedGiSample/LedGiSampleSet.unity";
        public const string MinScene = "Assets/_LedGiSample/LedGiSample.unity";
        public const string ArenaScene = "Assets/_LedGiSample/LedGiSampleArena.unity";

        /// <summary>撮影する時刻(秒)。ファイル名は shot_t04.png / shot_t11.png。</summary>
        public static readonly float[] ShotTimes = { 4f, 11f };

        public static readonly LgCase[] All =
        {
            new LgCase { Id = "set-merged", ScenePath = SetScene, DebugMode = 0, Shadowed = false, Fog = false, Measure = true, Shot = true, Record = false },
            new LgCase { Id = "set-shadow", ScenePath = SetScene, DebugMode = 5, Shadowed = true, Fog = false, Measure = true, Shot = true, Record = true },
            new LgCase { Id = "set-mask", ScenePath = SetScene, DebugMode = 7, Shadowed = true, Fog = false, Measure = true, Shot = true, Record = false },
            new LgCase { Id = "set-shadow-fog", ScenePath = SetScene, DebugMode = 5, Shadowed = true, Fog = true, Measure = true, Shot = true, Record = true },
            new LgCase { Id = "arena-mask", ScenePath = ArenaScene, DebugMode = 7, Shadowed = true, Fog = false, Measure = true, Shot = true, Record = false },
            new LgCase { Id = "arena-mask-fog", ScenePath = ArenaScene, DebugMode = 7, Shadowed = true, Fog = true, Measure = true, Shot = true, Record = true },
            // 最小シーンは LedGiSampleVolume だけ(Stage なし)。撮影のみ。
            new LgCase { Id = "min-volume", ScenePath = MinScene, DebugMode = 0, Shadowed = false, Fog = false, Measure = false, Shot = true, Record = false },
        };

        public static LgCase Find(string id)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Id == id) return All[i];
            }
            return null;
        }
    }
}
