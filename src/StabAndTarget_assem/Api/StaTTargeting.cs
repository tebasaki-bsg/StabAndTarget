using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using StaTSpace.Modules;

namespace StaTSpace.Api
{
    /// <summary>
    /// ロックオンの情報を読む窓口と、撃破・体力・被ミサイル警告を伝える窓口。
    /// 「自分の」はこの端末のプレイヤーのこと。
    /// </summary>
    public static class StaTTargeting
    {
        /// <summary>未割り当て・照準なしを表す ID。</summary>
        public const int NoID = -1;

        // ---- 読み取り ----

        /// <summary>シミュ中か。</summary>
        public static bool IsSimulating { get { return StaTSim.IsSimulating; } }

        /// <summary>この端末のプレイヤー ID（SP は 0）。</summary>
        public static int LocalPlayerId { get { return StaTTargetController.MyPlayerID; } }

        /// <summary>自分が何かを照準しているか（一次ロックを含む）。</summary>
        public static bool LockingSomething { get { return StaTTargetController.LockingSomething; } }

        /// <summary>自分が照準中の IFF の ID。照準なしは <see cref="NoID"/>。</summary>
        public static int CurrentAimID { get { return StaTTargetController.CurrentAimID; } }

        /// <summary>自分が照準中の IFF のロック段階。</summary>
        public static StaTLockState CurrentAimState { get { return StaTTargetController.CurrentAimState; } }

        /// <summary>自分が一次ロック中の IFF の ID。中身は常に最新。</summary>
        public static ReadOnlyCollection<int> PrimaryLocked { get { return StaTTargetController.PrimaryView; } }

        /// <summary>自分が二次ロック済みの IFF の ID。中身は常に最新。</summary>
        public static ReadOnlyCollection<int> SecondaryLocked { get { return StaTTargetController.SecondaryView; } }

        /// <summary>ID から登録中の IFF を引く。</summary>
        public static bool TryGetIFF(int id, out StaTIFFBlockModuleBehaviour iff)
        {
            IFFEntry entry;
            iff = StaTIFFRegistry.TryGet(id, out entry) ? entry.IFF : null;
            return iff != null;
        }

        /// <summary>登録中の全 IFF の ID。</summary>
        public static IEnumerable<int> AllIFFIDs { get { return StaTIFFRegistry.AllIDs; } }

        /// <summary>IFF ブロックの ID を返す。全端末で同じ値になり、登録前でも使える。</summary>
        public static int GetIFFID(BlockBehaviour block)
        {
            return block != null ? StaTIFFRegistry.ComputeID(block) : NoID;
        }

        /// <summary>プレイヤーの照準情報。集約側（SP・MP ホスト・ローカルシミュ中の端末）でだけ取れる。</summary>
        public static bool TryGetPlayerTargeting(int playerId, out PlayerTargetingInfo info)
        {
            info = null;
            return StaTSim.IsAggregator && StaTTargetHost.TryGet(playerId, out info);
        }

        /// <summary>集約中の全プレイヤーの照準情報。集約側以外では空。</summary>
        public static IEnumerable<PlayerTargetingInfo> AllPlayerTargeting
        {
            get { return StaTSim.IsAggregator ? StaTTargetHost.All : (IEnumerable<PlayerTargetingInfo>)new PlayerTargetingInfo[0]; }
        }

        // ---- 撃破・体力・警告 ----

        /// <summary>
        /// IFF を撃破済みにし、全員へ IFFDead を送る。撃破の判定は利用側 Mod が行う。
        /// ホスト・SP・ローカルシミュ中の端末でだけ呼べる（それ以外は false）。
        /// </summary>
        public static bool SetDead(int id)
        {
            if (!StaTSim.DecidesDeath)
            {
                return false;
            }
            IFFEntry entry;
            if (!StaTIFFRegistry.TryGet(id, out entry))
            {
                return false;
            }
            StaTIFFRegistry.ApplyDead(id);
            StaTTargetNet.SendDead(id);
            return true;
        }

        /// <summary>
        /// 体力を設定する（int、maxHealth は 1 以上）。その端末の値だけが変わり、通信しない。
        /// 値のやり取りは利用側 Mod が行う。登録前の ID でも受け付け、登録時に適用する。
        /// </summary>
        public static bool SetHealth(int id, int health, int maxHealth)
        {
            if (maxHealth < 1)
            {
                Mod.Error("SetHealth: maxHealth must be 1 or more.");
                return false;
            }
            StaTIFFRegistry.SetHealth(id, health, maxHealth);
            return true;
        }

        /// <summary>
        /// 自分に向かうミサイルがあることを、警告音の周期 [s, 実時間] で知らせる。ミサイルごとに毎フレーム呼ぶ。
        /// 直近 0.2 秒で一番短い周期を使い、報告が 0.2 秒途切れたら警告を止める。その端末だけで効く。
        /// </summary>
        public static void ReportIncomingMissile(float interval)
        {
            if (interval > 0f)
            {
                StaTAlert.Report(interval);
            }
        }

        // ---- イベント ----

        /// <summary>自分から見た IFF のロック段階が変わった（id, 新しい段階）。</summary>
        public static event Action<int, StaTLockState> LockStateChanged;

        /// <summary>自分の照準対象が変わった（新しい ID。照準なしは NoID）。</summary>
        public static event Action<int> CurrentAimChanged;

        /// <summary>集約側で、あるプレイヤーの照準対象・ロック段階・ロック一覧が更新された（プレイヤー ID）。カメラだけの更新では発火しない。</summary>
        public static event Action<int> PlayerTargetingUpdated;

        /// <summary>IFF が撃破された（受信した端末でも発火）。</summary>
        public static event Action<int> IFFDied;

        /// <summary>その端末で IFF の体力が変わった。</summary>
        public static event Action<int> HealthChanged;

        internal static void RaiseLockStateChanged(int id, StaTLockState state)
        {
            var handler = LockStateChanged;
            if (handler == null) return;
            foreach (Action<int, StaTLockState> h in handler.GetInvocationList())
            {
                try { h(id, state); }
                catch (Exception ex) { Mod.Error("LockStateChanged handler failed: " + ex); }
            }
        }

        internal static void RaiseCurrentAimChanged(int id)
        {
            Raise(CurrentAimChanged, id, "CurrentAimChanged");
        }

        internal static void RaisePlayerTargetingUpdated(int playerId)
        {
            Raise(PlayerTargetingUpdated, playerId, "PlayerTargetingUpdated");
        }

        internal static void RaiseIFFDied(int id)
        {
            Raise(IFFDied, id, "IFFDied");
        }

        internal static void RaiseHealthChanged(int id)
        {
            Raise(HealthChanged, id, "HealthChanged");
        }

        private static void Raise(Action<int> handler, int value, string name)
        {
            if (handler == null) return;
            foreach (Action<int> h in handler.GetInvocationList())
            {
                try { h(value); }
                catch (Exception ex) { Mod.Error(name + " handler failed: " + ex); }
            }
        }
    }
}
