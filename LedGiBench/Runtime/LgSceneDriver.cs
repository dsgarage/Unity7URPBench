using System.Reflection;
using UnityEngine;

namespace U7Bench
{
    /// <summary>元のシーンの Stage / SetMotion / Volume を探し、ケースの設定を当て、時刻を外から入れる。</summary>
    public sealed class LgSceneDriver
    {
        public LedGiSampleStage Stage;
        public LedGiSampleSetMotion Motion;
        public LedGiSampleVolume Volume;
        public bool MotionDriven;

        FieldInfo _timeField;

        public bool StageFound { get { return Stage != null; } }
        public bool MotionFound { get { return Motion != null; } }
        public bool VolumeFound { get { return Volume != null; } }

        public void Bind()
        {
            Stage = Object.FindAnyObjectByType<LedGiSampleStage>();
            Motion = Object.FindAnyObjectByType<LedGiSampleSetMotion>();
            Volume = Object.FindAnyObjectByType<LedGiSampleVolume>();
            _timeField = typeof(LedGiSampleSetMotion).GetField("time", BindingFlags.Instance | BindingFlags.NonPublic);
            MotionDriven = Motion != null && _timeField != null;
        }

        public void Apply(LgCase c)
        {
            if (Stage != null)
            {
                Stage.debugMode = c.DebugMode;
                Stage.shadowed = c.Shadowed;
                Stage.fog = c.Fog;
                Stage.animate = false;
                Stage.Rebuild();
            }
            if (Volume != null)
            {
                Volume.debugMode = 0;
                Volume.animate = false;
            }
            if (Motion != null) Motion.speed = 0f;
        }

        public void SetTime(float t)
        {
            if (Stage != null) Stage.patternTime = t;
            if (Volume != null) Volume.patternTime = t;
            if (MotionDriven) _timeField.SetValue(Motion, t);
        }

        // 読み返した値(meta に書く)
        public int AppliedDebugMode
        {
            get { return Stage != null ? Stage.debugMode : (Volume != null ? Volume.debugMode : -1); }
        }
        public bool AppliedShadowed { get { return Stage != null && Stage.shadowed; } }
        public bool AppliedFog { get { return Stage != null && Stage.fog; } }
        public bool AppliedAnimate
        {
            get { return (Stage != null && Stage.animate) || (Volume != null && Volume.animate); }
        }
    }
}
