using System;
using System.Collections.Generic;
using System.IO;
using Modding;
using Modding.Common;
using UnityEngine;
using StaTSpace.Api;

namespace StaTSpace
{
    /// <summary>
    /// 通信。クライアント → ホストの照準情報（TargetState・LockLists）と、ホスト → 全員の撃破（IFFDead）の3種類。
    /// ModNetworking は必ず届ける方式なので、送る頻度を実時間で抑え、状態は差分ではなく全体を送る（取りこぼしは次の送信で直る）。
    /// </summary>
    internal static class StaTTargetNet
    {
        private const float StateInterval = 0.05f;      //TargetState は 20Hz [s, 実時間]
        private const float ListsMinInterval = 0.05f;   //LockLists の変化時の送信は最大 20Hz
        private const float ListsResendInterval = 1f;   //LockLists は変化が無くても1秒ごとに送り直す
        private const int SeqRestartGap = 1000;         //順番がこれ以上戻ったら送り主の再開とみなす

        private static MessageType stateType, listsType, deadType;

        private static readonly MemoryStream writeBuffer = new MemoryStream();
        private static readonly BinaryWriter writer = new BinaryWriter(writeBuffer);

        //送信側
        private static int stateSeq, listsSeq;
        private static float nextStateTime, nextListsTime, listsAllowedTime;
        private static bool listsDirty = true;

        //受信側（ホスト）: 送り主ごとの最後の順番
        private static readonly Dictionary<int, int> lastStateSeq = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> lastListsSeq = new Dictionary<int, int>();

        /// <summary>Mod の読込時に1回。種別の ID は作成順で決まるので、この順を変えない。後から足す種別は末尾に作る。</summary>
        internal static void Initialize()
        {
            if (stateType != null) return;
            stateType = ModNetworking.CreateMessageType(DataType.ByteArray);   //1: TargetState
            listsType = ModNetworking.CreateMessageType(DataType.ByteArray);   //2: LockLists
            deadType = ModNetworking.CreateMessageType(DataType.ByteArray);    //3: IFFDead
            ModNetworking.Callbacks[stateType] += Receive(OnState, true);
            ModNetworking.Callbacks[listsType] += Receive(OnLists, true);
            ModNetworking.Callbacks[deadType] += Receive(OnDead, false);
        }

        /// <summary>シミュ開始・停止時に呼ぶ。</summary>
        internal static void Reset()
        {
            stateSeq = 0;
            listsSeq = 0;
            nextStateTime = 0f;
            nextListsTime = 0f;
            listsAllowedTime = 0f;
            listsDirty = true;
            lastStateSeq.Clear();
            lastListsSeq.Clear();
        }

        internal static void MarkListsDirty()
        {
            listsDirty = true;
        }

        // ---- 送信（クライアント） ----

        /// <summary>クライアントの TargetController が毎 FixedUpdate に呼ぶ。送るかどうかはここで実時間を見て決める。</summary>
        internal static void ClientTick(bool locking, int aimId, StaTLockState lockState, Vector3 camPosition, Vector3 camForward, List<int> primary, List<int> secondary)
        {
            float now = Time.unscaledTime;

            if (now >= nextStateTime)
            {
                nextStateTime += StateInterval;
                if (nextStateTime < now) nextStateTime = now + StateInterval;
                SendState(locking, aimId, lockState, camPosition, camForward);
            }

            if ((listsDirty && now >= listsAllowedTime) || now >= nextListsTime)
            {
                listsDirty = false;
                listsAllowedTime = now + ListsMinInterval;
                nextListsTime = now + ListsResendInterval;
                SendLists(primary, secondary);
            }
        }

        private static void SendState(bool locking, int aimId, StaTLockState lockState, Vector3 camPosition, Vector3 camForward)
        {
            BeginWrite();
            writer.Write(++stateSeq);
            writer.Write((byte)(locking ? 1 : 0));
            writer.Write(aimId);
            writer.Write((byte)lockState);
            WriteVector(camPosition);
            WriteDirection(camForward);
            SendToHost(stateType.CreateMessage(EndWrite()));
        }

        private static void SendLists(List<int> primary, List<int> secondary)
        {
            BeginWrite();
            writer.Write(++listsSeq);
            WriteIds(primary);
            WriteIds(secondary);
            SendToHost(listsType.CreateMessage(EndWrite()));
        }

        /// <summary>撃破をクライアントへ配る（MP ホストのグローバルシミュだけ）。</summary>
        internal static void SendDead(int id)
        {
            if (!StaTSim.PublishesToClients) return;
            BeginWrite();
            writer.Write(id);
            try { ModNetworking.SendToAll(deadType.CreateMessage(EndWrite())); }
            catch (Exception ex) { Mod.Error("IFFDead send failed: " + ex); }
        }

        // ---- 受信 ----

        /// <summary>ホスト: クライアントの照準対象とカメラ。</summary>
        private static void OnState(Message message, BinaryReader reader)
        {
            int playerId = message.Sender.NetworkId;
            int seq = reader.ReadInt32();
            bool locking = reader.ReadByte() != 0;
            int aimId = reader.ReadInt32();
            var lockState = (StaTLockState)reader.ReadByte();
            Vector3 camPosition = ReadVector(reader);
            Vector3 camForward = ReadDirection(reader);

            if (!IsNewer(lastStateSeq, playerId, seq)) return;

            //照準対象が、送り主のチームから狙える登録済みの IFF か確かめる
            if (locking && !IsValidTarget(aimId, StaTSim.TeamOf(playerId)))
            {
                locking = false;
            }
            if (!locking)
            {
                aimId = StaTTargeting.NoID;
                lockState = StaTLockState.None;
            }

            var info = StaTTargetHost.GetOrCreate(playerId);
            bool changed = info.LockingSomething != locking || info.CurrentAimID != aimId || info.LockState != lockState;
            info.LockingSomething = locking;
            info.CurrentAimID = aimId;
            info.LockState = lockState;
            info.AddCameraSample(camPosition, camForward, Time.unscaledTime);
            info.LastUpdateTime = Time.unscaledTime;
            if (changed)
            {
                StaTTargeting.RaisePlayerTargetingUpdated(playerId);
            }
        }

        /// <summary>ホスト: クライアントのロック一覧。狙えない ID は取り除く。</summary>
        private static void OnLists(Message message, BinaryReader reader)
        {
            int playerId = message.Sender.NetworkId;
            int seq = reader.ReadInt32();
            if (!IsNewer(lastListsSeq, playerId, seq)) return;

            MPTeam team = StaTSim.TeamOf(playerId);
            List<int> primary = ReadIds(reader, team);
            List<int> secondary = ReadIds(reader, team);

            var info = StaTTargetHost.GetOrCreate(playerId);
            info.SetLists(primary, secondary);
            info.LastUpdateTime = Time.unscaledTime;
            StaTTargeting.RaisePlayerTargetingUpdated(playerId);
        }

        /// <summary>クライアント: ホストからの撃破。未登録の ID は保留して登録時に適用する。</summary>
        private static void OnDead(Message message, BinaryReader reader)
        {
            if (!message.Sender.IsHost) return;
            StaTIFFRegistry.ApplyDead(reader.ReadInt32());
        }

        // ---- 共通 ----

        /// <summary>受信処理の共通の入口。役割を確かめ、例外はログに出して続ける。</summary>
        private static Action<Message> Receive(Action<Message, BinaryReader> handler, bool hostSide)
        {
            return message =>
            {
                //ホスト向けはグローバルシミュのホストだけ、クライアント向けはローカルシミュ中でないクライアントだけが受け付ける
                if (hostSide ? !StaTSim.ReceivesFromClients : !StaTSim.SendsToHost) return;
                if (message.Sender == null) return;
                try
                {
                    var bytes = (byte[])message.GetData(0);
                    using (var reader = new BinaryReader(new MemoryStream(bytes)))
                    {
                        handler(message, reader);
                    }
                }
                catch (Exception ex)
                {
                    Mod.Error("Receive failed: " + ex);
                }
            };
        }

        private static bool IsNewer(Dictionary<int, int> lastSeq, int playerId, int seq)
        {
            int last;
            if (lastSeq.TryGetValue(playerId, out last) && seq <= last && seq > last - SeqRestartGap)
            {
                return false;   //古い（順序が入れ替わった）もの
            }
            lastSeq[playerId] = seq;
            return true;
        }

        private static bool IsValidTarget(int id, MPTeam team)
        {
            IFFEntry entry;
            return StaTIFFRegistry.TryGet(id, out entry) && StaTIFFRegistry.IsTargetableBy(entry, team);
        }

        private static void SendToHost(Message message)
        {
            try { ModNetworking.SendToHost(message); }
            catch (Exception ex) { Mod.Error("Send failed: " + ex); }
        }

        private static void BeginWrite()
        {
            writeBuffer.SetLength(0);
        }

        private static byte[] EndWrite()
        {
            writer.Flush();
            return writeBuffer.ToArray();
        }

        private static void WriteVector(Vector3 value)
        {
            writer.Write(value.x);
            writer.Write(value.y);
            writer.Write(value.z);
        }

        private static Vector3 ReadVector(BinaryReader reader)
        {
            return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }

        /// <summary>単位ベクトルを各成分 ×32767 の int16 で書く（誤差は約 0.002°）。</summary>
        private static void WriteDirection(Vector3 value)
        {
            value.Normalize();
            writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(value.x, -1f, 1f) * 32767f));
            writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(value.y, -1f, 1f) * 32767f));
            writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(value.z, -1f, 1f) * 32767f));
        }

        private static Vector3 ReadDirection(BinaryReader reader)
        {
            var value = new Vector3(reader.ReadInt16() / 32767f, reader.ReadInt16() / 32767f, reader.ReadInt16() / 32767f);
            return value.sqrMagnitude > 1e-6f ? value.normalized : Vector3.forward;
        }

        private static void WriteIds(List<int> ids)
        {
            int count = Mathf.Min(ids.Count, ushort.MaxValue);
            writer.Write((ushort)count);
            for (int i = 0; i < count; i++)
            {
                writer.Write(ids[i]);
            }
        }

        private static List<int> ReadIds(BinaryReader reader, MPTeam team)
        {
            int count = reader.ReadUInt16();
            var ids = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                int id = reader.ReadInt32();
                if (IsValidTarget(id, team)) ids.Add(id);
            }
            return ids;
        }
    }
}
