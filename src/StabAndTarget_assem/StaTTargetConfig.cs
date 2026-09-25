using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace StaTSpace
{
    /// <summary>
    /// ロックオンの性能をまとめたコンフィグ用のクラス。
    /// modに応じてここを書き換えさせる。
    /// </summary>
    public static class StaTTargetConfig
    {
        //ロックオン可能距離, ロックオン可能範囲
        internal static float maxRange = 1000f;
        internal static float maxRangeSqr = 1000f * 1000f;
        internal static float lockAreaWidth = 0.22f;    //「中心から画面サイズの何%まで」なので、幅自体は2倍になることに注意
        internal static float lockAreaHeight = 0.32f;   //「中心から画面サイズの何%まで」なので、高さ自体は2倍になることに注意

        //ロックオンの所要時間の最小・最大とその時の距離、これ以上/以下は所用時間が固定となる
        internal static float minLockTime = 0.3f;
        internal static float minLockTimeRangeSqr = 50f * 50f;
        internal static float maxLockTime = 1.0f;
        internal static float maxLockTimeRangeSqr = 800f * 800f;

        //ロックオンの所要時間を計算するための定数, （ロックオン所要時間) = LockTimeProportional * (距離)^2 + LockTimeConstant
        internal static float LockTimeProportional = (maxLockTime - minLockTime) / (maxLockTimeRangeSqr - minLockTimeRangeSqr);
        internal static float LockTimeConstant = (maxLockTimeRangeSqr * minLockTime - minLockTimeRangeSqr * maxLockTime) / (maxLockTimeRangeSqr - minLockTimeRangeSqr);

        //各定数のゲッター
        public static float MaxRange
        {
            get
            {
                return maxRange;
            }
        }

        //「中心から画面サイズの何%まで」なので、幅自体は2倍になることに注意
        public static float LockAreaWidth
        {
            get
            {
                return lockAreaWidth;
            }
        }

        //「中心から画面サイズの何%まで」なので、高さ自体は2倍になることに注意
        public static float LockAreaHeight
        {
            get
            {
                return lockAreaHeight;
            }
        }

        public static float MinLockTime
        {
            get
            {
                return minLockTime;
            }
        }

        public static float MinLockTimeRange
        {
            get
            {
                return Mathf.Sqrt(minLockTimeRangeSqr);
            }
        }

        public static float MaxLockTime
        {
            get
            {
                return maxLockTime;
            }
        }

        public static float MaxLockTimeRange
        {
            get
            {
                return Mathf.Sqrt(maxLockTimeRangeSqr);
            }
        }

        /// <summary>
        /// ロックオン可能距離を変える関数
        /// </summary>
        public static void ChangeMaxRange(float value)
        {
            if(maxLockTimeRangeSqr > value * value)
            {
                Mod.Error("MaxRange must be larger than MaxLockTimeRange. You must change MaxLockTimeRange before.");
            }

            else
            {
                maxRange = value;
                maxRangeSqr = value * value;
            }
        }

        public static void ChangeLockAreaWidth(float value)
        {
            lockAreaWidth = value;
        }

        public static void ChangeLockAreaHeight(float value)
        {
            lockAreaHeight = value;
        }

        public static void ChangeLockSpeed(float minTime, float minRange, float maxTime, float maxRange)
        {
            if(minRange < 0f || maxRange <= minRange || maxTime < minTime)
            {
                Mod.Error("Failed to change lock speed. The parameter is Invalid.");
            }

            minLockTime = minTime;
            minLockTimeRangeSqr = minRange * minRange;
            maxLockTime = maxTime;
            maxLockTimeRangeSqr = maxRange * maxRange;

            LockTimeProportional = (maxTime - minTime) / (maxRange * maxRange - minRange * minRange);
            LockTimeConstant = (maxRange * maxRange * minTime - minRange * minRange * maxTime) / (maxRange * maxRange - minRange * minRange);

        }
    }
}
