using System.Collections.Generic;
using UnityEngine;
using StaTSpace.Api;
using StaTSpace.Modules;

namespace StaTSpace
{
    /// <summary>登録中の IFF 1つ分。ロック状態はこの端末のプレイヤーから見たもの。</summary>
    internal sealed class IFFEntry
    {
        internal int ID;
        internal StaTIFFBlockModuleBehaviour IFF;
        internal BlockBehaviour Block;
        internal Transform Transform;
        internal Rigidbody Rigidbody;

        internal StaTLockState LockState = StaTLockState.None;
        internal float Timer;           //二次ロックまでの残り時間 [s, ゲーム内時間]

        internal StaTUILayer.IconView View;   //表示中のアイコン（プールから貸し出し）
    }

    /// <summary>
    /// IFF の登録。ID は (PlayerID &lt;&lt; 16) | BuildIndex で、全端末が自分で計算して自分で登録する（通信しない）。
    /// </summary>
    internal static class StaTIFFRegistry
    {
        private static readonly Dictionary<int, IFFEntry> entries = new Dictionary<int, IFFEntry>();
        private static readonly List<IFFEntry> list = new List<IFFEntry>();
        private static readonly HashSet<int> pendingDead = new HashSet<int>();
        private static readonly Dictionary<int, KeyValuePair<int, int>> pendingHealth = new Dictionary<int, KeyValuePair<int, int>>();

        /// <summary>登録中の全項目。回している間に登録・削除が起きうるので、回す側は写しを取ること。</summary>
        internal static List<IFFEntry> Entries { get { return list; } }

        internal static IEnumerable<int> AllIDs { get { return entries.Keys; } }

        internal static int ComputeID(BlockBehaviour block)
        {
            return (StaTSim.PlayerIdOf(block) << 16) | (block.BuildIndex & 0xFFFF);
        }

        internal static bool TryGet(int id, out IFFEntry entry)
        {
            return entries.TryGetValue(id, out entry);
        }

        /// <summary>team のプレイヤーから狙えるか（生存中で、別チームか敵フラグ ON）。</summary>
        internal static bool IsTargetableBy(IFFEntry entry, MPTeam team)
        {
            var iff = entry.IFF;
            return iff != null && iff.alive && (iff.team != team || iff.isEnemy);
        }

        /// <summary>IFF の OnSimulateStart から呼ぶ。同じ ID があれば（リスポーン）古い方を削除してから登録する。</summary>
        internal static void Register(StaTIFFBlockModuleBehaviour iff)
        {
            var block = iff.BlockBehaviour;
            int id = ComputeID(block);
            iff.iffID = id;

            bool replaced = entries.ContainsKey(id);
            if (replaced)
            {
                Remove(id);
            }

            var entry = new IFFEntry
            {
                ID = id,
                IFF = iff,
                Block = block,
                Transform = iff.transform,
                Rigidbody = block.GetComponent<Rigidbody>()
            };
            entries[id] = entry;
            list.Add(entry);
            Mod.Log("IFF registered " + Describe(iff) + " replaced=" + (replaced ? "true" : "false"));   //確認用（公開前に削除）

            //登録より先に来た体力の設定を適用
            KeyValuePair<int, int> health;
            if (pendingHealth.TryGetValue(id, out health))
            {
                pendingHealth.Remove(id);
                iff.SetHealthValues(health.Key, health.Value);
            }

            StaTUILayer.OnRegistered(entry);

            //登録より先に来た撃破を適用
            if (pendingDead.Remove(id))
            {
                iff.Dead();
            }
        }

        /// <summary>IFF の OnSimulateStop から呼ぶ。その IFF 自身の登録だけを消す。</summary>
        internal static void Unregister(StaTIFFBlockModuleBehaviour iff)
        {
            IFFEntry entry;
            if (entries.TryGetValue(iff.iffID, out entry) && entry.IFF == iff)
            {
                Mod.Log("IFF unregistered " + Describe(iff));   //確認用（公開前に削除）
                Remove(iff.iffID);
            }
        }

        /// <summary>登録を消す。照準中だった・ロック中だった場合の後始末は TargetController が行う。</summary>
        internal static bool Remove(int id)
        {
            IFFEntry entry;
            if (!entries.TryGetValue(id, out entry))
            {
                return false;
            }

            StaTTargetController.OnEntryRemoving(entry);
            entries.Remove(id);
            list.Remove(entry);
            StaTUILayer.OnRemoved(entry);
            return true;
        }

        /// <summary>BlockBehaviour が破棄された項目を消す（プレイヤーの退出・機体の削除など）。</summary>
        internal static void Sweep()
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (i < list.Count && list[i].Block == null)
                {
                    Mod.Log("IFF removed (block destroyed) id=" + FormatID(list[i].ID) + " player=" + (list[i].ID >> 16) + " buildIndex=" + (list[i].ID & 0xFFFF));   //確認用（公開前に削除）
                    Remove(list[i].ID);
                }
            }
        }

        /// <summary>ログ用の説明（確認用、公開前に削除）。</summary>
        internal static string Describe(StaTIFFBlockModuleBehaviour iff)
        {
            var block = iff.BlockBehaviour;
            return "id=" + FormatID(iff.iffID)
                + " player=" + StaTSim.PlayerIdOf(block)
                + " buildIndex=" + (block != null ? block.BuildIndex.ToString() : "?")
                + " name=" + iff.myName;
        }

        internal static string FormatID(int id)
        {
            return "0x" + id.ToString("X8");
        }

        /// <summary>シミュ停止時にだけ呼ぶ（開始時には消さない。開始の検知が登録より後に来ても消えないように）。</summary>
        internal static void Clear()
        {
            list.Clear();
            entries.Clear();
            pendingDead.Clear();
            pendingHealth.Clear();
            StaTUILayer.ReleaseAll();
        }

        /// <summary>撃破を適用する。登録前なら保留して登録時に適用する。</summary>
        internal static void ApplyDead(int id)
        {
            IFFEntry entry;
            if (entries.TryGetValue(id, out entry))
            {
                entry.IFF.Dead();
            }
            else
            {
                Mod.Log("IFF dead (pending, not registered) id=" + FormatID(id) + " player=" + (id >> 16) + " buildIndex=" + (id & 0xFFFF));   //確認用（公開前に削除）
                pendingDead.Add(id);
            }
        }

        /// <summary>体力を設定する。登録前なら保留して登録時に適用する。</summary>
        internal static void SetHealth(int id, int health, int maxHealth)
        {
            IFFEntry entry;
            if (entries.TryGetValue(id, out entry))
            {
                entry.IFF.SetHealthValues(health, maxHealth);
            }
            else
            {
                pendingHealth[id] = new KeyValuePair<int, int>(health, maxHealth);
            }
        }
    }
}
