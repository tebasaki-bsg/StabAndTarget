using UnityEngine;

namespace StaTSpace.Api
{
    /// <summary>
    /// ロックオンの性能。値はその端末のロック計算にだけ効き、通信では同期しない（端末ごとに違ってもよい）。
    /// 変更用メソッドは入力を確かめ、不正なら何も変えずに false を返す。変更は次の FixedUpdate から効き、動作中のタイマーは計算し直さない。
    /// </summary>
    public static class StaTTargetConfig
    {
        //ロックオン可能距離 [m] とその二乗
        internal static float maxRange = 1000f;
        internal static float maxRangeSqr = 1000f * 1000f;

        //ロック可能領域。「画面中心から画面サイズの何割まで」なので、幅・高さ自体は2倍になる
        internal static float lockAreaWidth = 0.22f;
        internal static float lockAreaHeight = 0.32f;

        //二次ロックまでの時間 [s, ゲーム内時間] と、その時間になる距離の二乗 [m²]
        internal static float minLockTime = 0.3f;
        internal static float minLockTimeRangeSqr = 50f * 50f;
        internal static float maxLockTime = 1.0f;
        internal static float maxLockTimeRangeSqr = 800f * 800f;

        //（二次ロックまでの時間）= LockTimeProportional × 距離² + LockTimeConstant を、minLockTime〜maxLockTime に収める
        internal static float LockTimeProportional = (maxLockTime - minLockTime) / (maxLockTimeRangeSqr - minLockTimeRangeSqr);
        internal static float LockTimeConstant = (maxLockTimeRangeSqr * minLockTime - minLockTimeRangeSqr * maxLockTime) / (maxLockTimeRangeSqr - minLockTimeRangeSqr);

        /// <summary>ロックオン可能距離 [m]。</summary>
        public static float MaxRange { get { return maxRange; } }

        /// <summary>ロック可能領域の幅（画面中心から片側、画面幅に対する割合）。</summary>
        public static float LockAreaWidth { get { return lockAreaWidth; } }

        /// <summary>ロック可能領域の高さ（画面中心から片側、画面高さに対する割合）。</summary>
        public static float LockAreaHeight { get { return lockAreaHeight; } }

        /// <summary>二次ロックまでの最短時間 [s, ゲーム内時間]。</summary>
        public static float MinLockTime { get { return minLockTime; } }

        /// <summary>二次ロックまでの時間が最短になる距離 [m]。これより近くても最短時間。</summary>
        public static float MinLockTimeRange { get { return Mathf.Sqrt(minLockTimeRangeSqr); } }

        /// <summary>二次ロックまでの最長時間 [s, ゲーム内時間]。</summary>
        public static float MaxLockTime { get { return maxLockTime; } }

        /// <summary>二次ロックまでの時間が最長になる距離 [m]。これより遠くても最長時間。</summary>
        public static float MaxLockTimeRange { get { return Mathf.Sqrt(maxLockTimeRangeSqr); } }

        /// <summary>ロックオン可能距離を変える。MaxLockTimeRange との大小は問わない（遠い分のロック時間が使われないだけ）。</summary>
        public static bool ChangeMaxRange(float value)
        {
            if (!(value > 0f))
            {
                Mod.Error("ChangeMaxRange: value must be greater than 0.");
                return false;
            }
            maxRange = value;
            maxRangeSqr = value * value;
            return true;
        }

        /// <summary>ロック可能領域の幅を変える（0 &lt; value ≦ 0.5）。</summary>
        public static bool ChangeLockAreaWidth(float value)
        {
            if (!(value > 0f && value <= 0.5f))
            {
                Mod.Error("ChangeLockAreaWidth: value must be in (0, 0.5].");
                return false;
            }
            lockAreaWidth = value;
            return true;
        }

        /// <summary>ロック可能領域の高さを変える（0 &lt; value ≦ 0.5）。</summary>
        public static bool ChangeLockAreaHeight(float value)
        {
            if (!(value > 0f && value <= 0.5f))
            {
                Mod.Error("ChangeLockAreaHeight: value must be in (0, 0.5].");
                return false;
            }
            lockAreaHeight = value;
            return true;
        }

        /// <summary>
        /// 二次ロックまでの時間を変える。minRange [m] 以下で minTime [s]、maxTimeRange [m] 以上で maxTime [s]、その間は距離の二乗に対して直線。
        /// 条件: 0 ≦ minTime ≦ maxTime、0 ≦ minRange &lt; maxTimeRange。
        /// </summary>
        public static bool ChangeLockSpeed(float minTime, float minRange, float maxTime, float maxTimeRange)
        {
            if (!(minTime >= 0f && maxTime >= minTime && minRange >= 0f && maxTimeRange > minRange))
            {
                Mod.Error("ChangeLockSpeed: requires 0 <= minTime <= maxTime and 0 <= minRange < maxTimeRange.");
                return false;
            }

            float minSqr = minRange * minRange;
            float maxSqr = maxTimeRange * maxTimeRange;

            minLockTime = minTime;
            minLockTimeRangeSqr = minSqr;
            maxLockTime = maxTime;
            maxLockTimeRangeSqr = maxSqr;

            LockTimeProportional = (maxTime - minTime) / (maxSqr - minSqr);
            LockTimeConstant = (maxSqr * minTime - minSqr * maxTime) / (maxSqr - minSqr);
            return true;
        }

        /// <summary>距離の二乗から二次ロックまでの時間を求める。</summary>
        internal static float LockTimeFor(float sqrDistance)
        {
            return Mathf.Clamp(LockTimeProportional * sqrDistance + LockTimeConstant, minLockTime, maxLockTime);
        }
    }
}
