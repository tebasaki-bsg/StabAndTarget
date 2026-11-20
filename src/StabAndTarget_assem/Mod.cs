using System;
using System.Collections.Generic;
using Modding;
using Modding.Blocks;
using UnityEngine;
using UnityEngine.UI;
using Localisation;
using StaTSpace.Modules;

namespace StaTSpace
{
    /// <summary>
    /// Mod の起点。常駐オブジェクトの生成、ブロックモジュールの登録、通信の初期化を行う。
    /// </summary>
    public class Mod : ModEntryPoint
    {
        internal static GameObject StaTMod;
        internal static Canvas ModCanvas;
        internal static bool isJapanese = SingleInstance<LocalisationManager>.Instance.currLangName.Contains("日本語");

        internal static Dictionary<string, Transform> StabBaseDict;   //StabBaseをまとめたもの（スタビライザー用）

        internal static void Log(string msg)
        {
            Debug.Log("StaT Log: " + msg);
        }
        internal static void Warning(string msg)
        {
            Debug.LogWarning("StaT Warning: " + msg);
        }
        internal static void Error(string msg)
        {
            Debug.LogError("StaT Error: " + msg);
        }

        public override void OnLoad()
        {
            //常駐オブジェクト。シーンをまたいで残す
            StaTMod = new GameObject("StaTMod");
            UnityEngine.Object.DontDestroyOnLoad(StaTMod);
            ModCanvas = StaTMod.AddComponent<Canvas>();
            ModCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            ModCanvas.sortingOrder = 0;
            ModCanvas.gameObject.layer = LayerMask.NameToLayer("HUD");

            CanvasScaler scaler = StaTMod.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;   //1080p を基準に画面サイズで拡縮
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            CreateChild<StaTTargetController>("StaTTargetController");
            CreateChild<StaTGameStateObserver>("StaTGameStateObserver");
            CreateChild<StaTSoundController>("StaTSoundController");
            CreateChild<StaTUILayer>("StaTUILayer");

            //コアブロックにスクリプトを貼る係
            SingleInstance<BlockSelector>.Instance.transform.parent = StaTMod.transform;

            //スタビライザー用の辞書
            StabBaseDict = new Dictionary<string, Transform>();

            //XML で使えるようにモジュールを登録
            Modding.Modules.CustomModules.AddBlockModule<StaTStabBaseBlockModule, StaTStabBaseBlockModuleBehaviour>("StaTStabBaseBlockModule", true);
            Modding.Modules.CustomModules.AddBlockModule<StaTStabSlaveBlockModule, StaTStabSlaveBlockModuleBehaviour>("StaTStabSlaveBlockModule", true);
            Modding.Modules.CustomModules.AddBlockModule<StaTIFFBlockModule, StaTIFFBlockModuleBehaviour>("StaTIFFBlockModule", true);
            Modding.Modules.CustomModules.AddBlockModule<StaTTargetingPodBlockModule, StaTTargetingPodBlockModuleBehaviour>("StaTTargetingPodBlockModule", true);

            //メッセージ種別は作成順で ID が決まるので、全端末で同じ順に作る
            StaTTargetNet.Initialize();
        }

        private static T CreateChild<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(StaTMod.transform, false);
            return go.AddComponent<T>();
        }

        /// <summary>
        /// Vector3.SignedAngle の代替（Unity 5.4 に無いため）。from から to への角度を axis 基準の符号付き（-180〜180度）で返す。
        /// </summary>
        internal static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis)
        {
            float unsignedAngle = Vector3.Angle(from, to);
            float sign = Mathf.Sign(Vector3.Dot(Vector3.Cross(from, to), axis));
            return unsignedAngle * sign;
        }
    }

    /// <summary>
    /// ブロック設置時に、コアブロックへスクリプトを貼り付けるクラス。
    /// </summary>
    internal class BlockSelector : SingleInstance<BlockSelector>
    {
        private readonly Dictionary<string, Type> BlockDict = new Dictionary<string, Type>
        {
            {"StartingBlock", typeof(StaTStartingBlockScript) }
        };

        public override string Name
        {
            get { return "StaTBlockSelector"; }
        }

        public void Awake()
        {
            Events.OnBlockInit += AddScript;
        }

        private void AddScript(Block block)
        {
            BlockBehaviour internalObject = block.BuildingBlock.InternalObject;

            Type type;
            if (!BlockDict.TryGetValue(internalObject.name, out type))
            {
                return;
            }

            try
            {
                if (internalObject.GetComponent(type) == null)
                {
                    internalObject.gameObject.AddComponent(type);
                }
            }
            catch (Exception ex)
            {
                Mod.Error("AddScript failed: " + ex);
            }
        }
    }
}
