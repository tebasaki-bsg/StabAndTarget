using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace StaTSpace.Api
{
    /// <summary>ロックの段階。</summary>
    public enum StaTLockState
    {
        None = 0,
        Primary = 1,
        Secondary = 2
    }

    /// <summary>
    /// 1人のプレイヤーの照準情報。集約側（SP・MP ホスト・ローカルシミュ中の端末）だけが持つ。
    /// 値はすべて読み取り専用。リストは更新のたびに中身ごと置き換わるので、参照を持ち続けず使うたびに取り直すこと。
    /// </summary>
    public sealed class PlayerTargetingInfo
    {
        private const float InterpolationDelay = 0.05f;   //補間で遅らせる時間 [s, 実時間]
        private const float StaleTime = 0.25f;            //これより古ければ最後の値をそのまま使う [s, 実時間]

        private List<int> primary = new List<int>();
        private List<int> secondary = new List<int>();
        private ReadOnlyCollection<int> primaryView;
        private ReadOnlyCollection<int> secondaryView;

        //カメラの値（直近2つ）
        private bool isLocal;
        private bool hasSample;
        private bool hasPrev;
        private Vector3 pos0, pos1, fwd0, fwd1;
        private float time0, time1;

        internal PlayerTargetingInfo(int playerId)
        {
            PlayerId = playerId;
            CurrentAimID = StaTTargeting.NoID;
            fwd1 = Vector3.forward;
        }

        /// <summary>プレイヤーの NetworkId（SP は 0）。</summary>
        public int PlayerId { get; private set; }

        /// <summary>何かを照準しているか（一次ロックを含む）。</summary>
        public bool LockingSomething { get; internal set; }

        /// <summary>照準中の IFF の ID。照準なしは <see cref="StaTTargeting.NoID"/>。</summary>
        public int CurrentAimID { get; internal set; }

        /// <summary>照準中の IFF のロック段階。</summary>
        public StaTLockState LockState { get; internal set; }

        /// <summary>照準中の IFF の Rigidbody。集約側の IFF の登録から引く。照準なし・見つからないときは null。</summary>
        public Rigidbody CurrentAimRigidbody
        {
            get
            {
                if (!LockingSomething) return null;
                IFFEntry entry;
                return StaTIFFRegistry.TryGet(CurrentAimID, out entry) ? entry.Rigidbody : null;
            }
        }

        /// <summary>カメラの位置。他プレイヤーの分は 0.05 秒遅らせて補間した値。</summary>
        public Vector3 CamPosition
        {
            get
            {
                Vector3 pos, fwd;
                GetCamera(out pos, out fwd);
                return pos;
            }
        }

        /// <summary>カメラの向き（単位ベクトル）。他プレイヤーの分は 0.05 秒遅らせて補間した値。</summary>
        public Vector3 CamForward
        {
            get
            {
                Vector3 pos, fwd;
                GetCamera(out pos, out fwd);
                return fwd;
            }
        }

        /// <summary>一次ロック済みの IFF の ID。</summary>
        public ReadOnlyCollection<int> PrimaryLocked
        {
            get { return primaryView ?? (primaryView = primary.AsReadOnly()); }
        }

        /// <summary>二次ロック済みの IFF の ID。</summary>
        public ReadOnlyCollection<int> SecondaryLocked
        {
            get { return secondaryView ?? (secondaryView = secondary.AsReadOnly()); }
        }

        /// <summary>最後に情報が届いた時刻（Time.unscaledTime）。情報の古さは利用側が判断する。</summary>
        public float LastUpdateTime { get; internal set; }

        // ---- 内部 ----

        internal void SetLocalCamera(Vector3 pos, Vector3 fwd)
        {
            isLocal = true;
            hasSample = true;
            pos1 = pos;
            fwd1 = fwd;
        }

        internal void AddCameraSample(Vector3 pos, Vector3 fwd, float time)
        {
            isLocal = false;
            if (hasSample)
            {
                pos0 = pos1;
                fwd0 = fwd1;
                time0 = time1;
                hasPrev = true;
            }
            pos1 = pos;
            fwd1 = fwd;
            time1 = time;
            hasSample = true;
        }

        internal void GetCamera(out Vector3 pos, out Vector3 fwd)
        {
            pos = pos1;
            fwd = fwd1;
            if (isLocal || !hasSample || !hasPrev) return;

            float now = Time.unscaledTime;
            if (now - time1 > StaleTime || time1 <= time0) return;

            float t = Mathf.Clamp01((now - InterpolationDelay - time0) / (time1 - time0));
            pos = Vector3.Lerp(pos0, pos1, t);
            fwd = Vector3.Slerp(fwd0, fwd1, t);
        }

        internal void SetLists(List<int> newPrimary, List<int> newSecondary)
        {
            primary = newPrimary;
            secondary = newSecondary;
            primaryView = null;
            secondaryView = null;
        }
    }
}
