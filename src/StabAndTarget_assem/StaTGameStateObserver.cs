using UnityEngine;
using Modding;

namespace StaTSpace
{
    /// <summary>
    /// シミュの開始・停止を検知し、状態をまとめて初期化・リセットする。開始時の処理は実行順に依存しないように作る。
    /// </summary>
    internal sealed class StaTGameStateObserver : MonoBehaviour
    {
        internal static StaTGameStateObserver Instance { get; private set; }

        private bool wasSimulating;

        private void Awake()
        {
            Instance = this;

            //最初のコアブロックは OnBlockInit が来ないため、カメラ初期化を検知して貼り付ける
            Events.OnSceneWithModsCameraInitialised += AddScriptToCore;
        }

        private void FixedUpdate()
        {
            bool simulating = StaTSim.IsSimulating;

            if (simulating && !wasSimulating)
            {
                wasSimulating = true;
                //IFF の登録は消さない（開始の検知が登録より後に来ても消えないように）
                StaTTargetHost.Clear();
                StaTTargetNet.Reset();
                Mod.Log("Simulation started");
            }
            else if (!simulating && wasSimulating)
            {
                wasSimulating = false;
                StaTIFFRegistry.Clear();
                StaTTargetController.Reset();
                StaTTargetHost.Clear();
                StaTTargetNet.Reset();
                StaTSoundController.StopAll();
                StaTAlert.Reset();
                StatTStabIDContoroller.ClearDictionary();
                Mod.Log("Simulation stopped");
            }

            if (simulating)
            {
                //BlockBehaviour が破棄された IFF の登録を消す
                StaTIFFRegistry.Sweep();
            }
        }

        /// <summary>最初のコアブロックにスクリプトを貼り付ける。</summary>
        private void AddScriptToCore()
        {
            var machine = GameObject.Find("Building Machine");
            if (machine == null) return;
            var core = machine.transform.Find("StartingBlock");
            if (core == null) return;
            if (core.GetComponent<StaTStartingBlockScript>() == null)
            {
                core.gameObject.AddComponent<StaTStartingBlockScript>();
            }
        }
    }
}
