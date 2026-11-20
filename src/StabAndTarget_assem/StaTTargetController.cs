using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using StaTSpace.Api;

namespace StaTSpace
{
    /// <summary>
    /// この端末のプレイヤーのロックオンを計算する。自機コアを持つ端末で毎 FixedUpdate に動く。
    /// 一次ロック: ロック可能領域に入った瞬間。二次ロック: そこからタイマーが 0 になったとき。
    /// </summary>
    internal sealed class StaTTargetController : MonoBehaviour
    {
        internal static StaTTargetController Instance { get; private set; }

        internal static bool init;                 //シミュ開始時に自機コアが SimulationStartInit を呼ぶ
        internal static int MyPlayerID;
        internal static MPTeam MyTeam = MPTeam.None;
        internal static Vector3 CorePosition;
        internal static bool TargetChangePressed;  //コアの Update で立て、FixedUpdate で処理する
        internal static Vector3 CamPosition;
        internal static Vector3 CamForward = Vector3.forward;

        private static Camera mainCamera;

        //ロック一覧。中身は Add / Remove / Clear だけで変え、作り直さない（読み取り専用の窓口が中身を映すため）
        private static readonly List<int> primaryList = new List<int>();
        private static readonly List<int> secondaryList = new List<int>();
        internal static readonly ReadOnlyCollection<int> PrimaryView = primaryList.AsReadOnly();
        internal static readonly ReadOnlyCollection<int> SecondaryView = secondaryList.AsReadOnly();

        internal static int CurrentAimID = StaTTargeting.NoID;
        internal static bool LockingSomething;

        //集約側へ渡す内容が変わったか
        private static bool listsDirty;
        private static bool aimDirty;

        private static readonly List<IFFEntry> buffer = new List<IFFEntry>();

        internal static StaTLockState CurrentAimState
        {
            get
            {
                IFFEntry entry;
                if (!LockingSomething || !StaTIFFRegistry.TryGet(CurrentAimID, out entry)) return StaTLockState.None;
                return entry.LockState;
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        /// <summary>シミュ開始時に自機コアから呼ぶ。</summary>
        internal static void SimulationStartInit()
        {
            Reset();
            if (StatMaster.isMP)
            {
                var local = Modding.Common.Player.GetLocalPlayer();
                MyPlayerID = local != null ? local.NetworkId : 0;
            }
            else
            {
                MyPlayerID = 0;
            }
            mainCamera = Camera.main;
            listsDirty = true;
            aimDirty = true;
            init = true;
        }

        /// <summary>シミュ停止時に呼ぶ。</summary>
        internal static void Reset()
        {
            init = false;
            primaryList.Clear();
            secondaryList.Clear();
            CurrentAimID = StaTTargeting.NoID;
            LockingSomething = false;
            TargetChangePressed = false;
            listsDirty = false;
            aimDirty = false;
        }

        private void FixedUpdate()
        {
            if (!init || !StaTSim.IsSimulating)
            {
                return;
            }
            if (StatMaster.PlayMode == BesiegePlayMode.BuildMode || StatMaster.PlayMode == BesiegePlayMode.Spectator)
            {
                return;
            }

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
                if (mainCamera == null) return;
            }
            Transform camTransform = mainCamera.transform;
            CamPosition = camTransform.position;
            CamForward = camTransform.forward;

            UpdateLock(Time.fixedDeltaTime);

            if (TargetChangePressed)
            {
                TargetChangePressed = false;
                CycleTarget();
            }

            //鳴らす数をロック準備中の数に合わせる
            StaTSoundController.SetLockingCount(primaryList.Count);

            Publish();
        }

        /// <summary>自分の照準情報を、集約側なら直接、送信側なら通信で渡す。</summary>
        private static void Publish()
        {
            if (StaTSim.IsAggregator)
            {
                var info = StaTTargetHost.GetOrCreate(MyPlayerID);
                info.SetLocalCamera(CamPosition, CamForward);
                info.LastUpdateTime = Time.unscaledTime;
                bool changed = false;
                if (aimDirty)
                {
                    info.LockingSomething = LockingSomething;
                    info.CurrentAimID = CurrentAimID;
                    info.LockState = CurrentAimState;
                    aimDirty = false;
                    changed = true;
                }
                if (listsDirty)
                {
                    info.SetLists(new List<int>(primaryList), new List<int>(secondaryList));
                    listsDirty = false;
                    changed = true;
                }
                if (changed)
                {
                    StaTTargeting.RaisePlayerTargetingUpdated(MyPlayerID);
                }
            }
            else if (StaTSim.SendsToHost)
            {
                if (listsDirty)
                {
                    StaTTargetNet.MarkListsDirty();
                    listsDirty = false;
                }
                aimDirty = false;
                StaTTargetNet.ClientTick(LockingSomething, CurrentAimID, CurrentAimState, CamPosition, CamForward, primaryList, secondaryList);
            }
        }

        // ---- ロック計算 ----

        private static void UpdateLock(float dt)
        {
            //回している間に登録・削除が起きても壊れないよう、使い回しのバッファに写してから回す
            buffer.Clear();
            buffer.AddRange(StaTIFFRegistry.Entries);

            for (int i = 0; i < buffer.Count; i++)
            {
                IFFEntry entry = buffer[i];
                if (entry.Block == null) continue;   //掃除はゲーム状態の監視側が行う

                float sqrDistance = 0f;
                bool inRegion = StaTIFFRegistry.IsTargetableBy(entry, MyTeam) && InRegion(entry, out sqrDistance);

                switch (entry.LockState)
                {
                    case StaTLockState.None:
                        if (inRegion)
                        {
                            float lockTime = StaTTargetConfig.LockTimeFor(sqrDistance);
                            entry.Timer = lockTime;
                            entry.IFF.lockTime = lockTime;
                            primaryList.Add(entry.ID);
                            listsDirty = true;
                            SetState(entry, StaTLockState.Primary);

                            //照準が無いときだけ自動で選ぶ（手動で選んだ対象を優先する）
                            if (!LockingSomething)
                            {
                                Select(entry.ID);
                            }
                        }
                        break;

                    case StaTLockState.Primary:
                        if (!inRegion)
                        {
                            Unlock(entry);
                            break;
                        }
                        entry.Timer -= dt;
                        if (entry.Timer <= 0f)
                        {
                            primaryList.Remove(entry.ID);
                            secondaryList.Add(entry.ID);
                            listsDirty = true;
                            SetState(entry, StaTLockState.Secondary);
                            StaTSoundController.PlayLocked();
                            if (CurrentAimID == entry.ID) aimDirty = true;
                        }
                        break;

                    case StaTLockState.Secondary:
                        if (!inRegion)
                        {
                            Unlock(entry);
                        }
                        break;
                }
            }
        }

        /// <summary>ロック可能領域内か。距離 → カメラの前方 → ビューポートの矩形の順に調べる。</summary>
        private static bool InRegion(IFFEntry entry, out float sqrDistance)
        {
            Vector3 position = entry.Transform.position;
            sqrDistance = (position - CorePosition).sqrMagnitude;
            if (sqrDistance > StaTTargetConfig.maxRangeSqr)
            {
                return false;
            }

            Vector3 viewport = mainCamera.WorldToViewportPoint(position);
            if (viewport.z < 0f)
            {
                return false;
            }

            return Mathf.Abs(viewport.x - 0.5f) <= StaTTargetConfig.lockAreaWidth
                && Mathf.Abs(viewport.y - 0.5f) <= StaTTargetConfig.lockAreaHeight;
        }

        private static void Unlock(IFFEntry entry)
        {
            if (entry.LockState == StaTLockState.None) return;
            primaryList.Remove(entry.ID);
            secondaryList.Remove(entry.ID);
            listsDirty = true;
            SetState(entry, StaTLockState.None);
            if (CurrentAimID == entry.ID)
            {
                AutoSelectFirst();
            }
        }

        private static void SetState(IFFEntry entry, StaTLockState state)
        {
            entry.LockState = state;
            entry.IFF.lockState = state;
            StaTUILayer.OnLockStateChanged(entry);
            StaTTargeting.RaiseLockStateChanged(entry.ID, state);
        }

        /// <summary>照準対象を id に変える（NoID で照準なし）。</summary>
        private static void Select(int id)
        {
            if (CurrentAimID == id && LockingSomething == (id != StaTTargeting.NoID)) return;

            IFFEntry entry;
            if (StaTIFFRegistry.TryGet(CurrentAimID, out entry))
            {
                entry.IFF.currentAiming = false;
            }

            CurrentAimID = id;
            LockingSomething = id != StaTTargeting.NoID;

            if (StaTIFFRegistry.TryGet(id, out entry))
            {
                entry.IFF.currentAiming = true;
            }

            aimDirty = true;
            StaTTargeting.RaiseCurrentAimChanged(id);
        }

        /// <summary>並び順（二次ロック済みの後ろに一次ロック済み）の先頭を照準する。</summary>
        private static void AutoSelectFirst()
        {
            if (secondaryList.Count > 0) Select(secondaryList[0]);
            else if (primaryList.Count > 0) Select(primaryList[0]);
            else Select(StaTTargeting.NoID);
        }

        /// <summary>ターゲット切替: 今の照準対象の位置から数えて次へ。位置は押すたびに数え直す。</summary>
        private static void CycleTarget()
        {
            int count = secondaryList.Count + primaryList.Count;
            if (count <= 1) return;

            int index = secondaryList.IndexOf(CurrentAimID);
            if (index < 0)
            {
                index = primaryList.IndexOf(CurrentAimID);
                if (index >= 0) index += secondaryList.Count;
            }

            int next = (index + 1) % count;   //見つからなければ先頭
            Select(next < secondaryList.Count ? secondaryList[next] : primaryList[next - secondaryList.Count]);
        }

        /// <summary>IFF の登録が消える直前に呼ばれる。ロック一覧から外し、照準中なら選び直す。</summary>
        internal static void OnEntryRemoving(IFFEntry entry)
        {
            bool wasAim = CurrentAimID == entry.ID;
            if (entry.LockState != StaTLockState.None)
            {
                primaryList.Remove(entry.ID);
                secondaryList.Remove(entry.ID);
                listsDirty = true;
                entry.LockState = StaTLockState.None;
                if (entry.IFF != null)
                {
                    entry.IFF.lockState = StaTLockState.None;
                }
                StaTTargeting.RaiseLockStateChanged(entry.ID, StaTLockState.None);
            }
            if (entry.IFF != null)
            {
                entry.IFF.currentAiming = false;
            }
            if (wasAim)
            {
                CurrentAimID = StaTTargeting.NoID;   //消える対象を照準解除の対象にしない
                LockingSomething = false;
                AutoSelectFirst();
                if (!LockingSomething)
                {
                    aimDirty = true;
                    StaTTargeting.RaiseCurrentAimChanged(StaTTargeting.NoID);
                }
            }
        }
    }
}
