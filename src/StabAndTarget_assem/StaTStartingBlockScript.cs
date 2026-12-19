using UnityEngine;
using Modding;
using StaTSpace.Api;

namespace StaTSpace
{
    /// <summary>
    /// コアブロックに追加するスクリプト。キー（UI 表示・ターゲット切替え）と音量をキーマッパーに足し、
    /// シミュ開始時に自機のコアからロックオン処理を初期化する。
    /// </summary>
    internal class StaTStartingBlockScript : BlockScript
    {
        internal static StaTStartingBlockScript Instance { get; private set; }   //自機のシミュ中のコア

        private MKey activateUIKey;
        private MKey targetChangeKey;
        private MSlider volumeSlider;

        //色の設定（非推奨。StaTUI.SetColor に置き換え予定。残す間は自機のコアからだけ SetColor を呼ぶ）
        private MToggle appearUIConfigToggle;
        private MColourSlider backgroundColorSlider;
        private MColourSlider noneColorSlider;
        private MColourSlider primaryColorSlider;
        private MColourSlider secondaryColorSlider;

        private BlockBehaviour blockBehaviour;
        private bool localIsOwner;

        public void Awake()
        {
            blockBehaviour = GetComponent<BlockBehaviour>();

            activateUIKey = blockBehaviour.AddKey(Mod.isJapanese ? "StaT: UI起動" : "Activate UI", "stat-activate-ui", KeyCode.P);
            targetChangeKey = blockBehaviour.AddKey(Mod.isJapanese ? "ターゲット切替え" : "Change Target", "target-change", KeyCode.B);
            volumeSlider = blockBehaviour.AddSlider(Mod.isJapanese ? "StaT: ロック音量" : "StaT: Sound", "stat-sound-volume", 0.2f, 0.01f, 1f);

            appearUIConfigToggle = blockBehaviour.AddToggle(Mod.isJapanese ? "StaT: UIの色を変更" : "StaT: UI color", "pd-config", false);
            appearUIConfigToggle.DisplayInMapper = true;
            appearUIConfigToggle.Toggled += AppearUIConfig;

            backgroundColorSlider = AddColor(Mod.isJapanese ? "背景色" : "Background Color", "stat-bg-color", StaTUIColor.LockAreaFrame);
            noneColorSlider = AddColor(Mod.isJapanese ? "通常色" : "Normal Color", "stat-none-color", StaTUIColor.LockNone);
            primaryColorSlider = AddColor(Mod.isJapanese ? "一次ロック" : "PrimaryLock Color", "stat-primary-color", StaTUIColor.LockPrimary);
            secondaryColorSlider = AddColor(Mod.isJapanese ? "二次ロック" : "SecondaryLock Color", "stat-secondary-color", StaTUIColor.LockSecondary);

            //シミュ中の自機のコアならロックオン処理を初期化
            if (!blockBehaviour.isBuildBlock && StatMaster.PlayMode != BesiegePlayMode.Spectator && StaTSim.IsLocalPlayers(blockBehaviour))
            {
                localIsOwner = true;
                StaTTargetController.MyTeam = StaTSim.TeamOf(StaTSim.PlayerIdOf(blockBehaviour));
                //リスポーン時は初期化しない（ロック一覧と各 IFF のロック状態がずれないように）
                if (!StaTTargetController.init)
                {
                    StaTTargetController.SimulationStartInit();
                }
                Instance = this;
            }
        }

        private MColourSlider AddColor(string displayName, string key, StaTUIColor kind)
        {
            MColourSlider slider = blockBehaviour.AddColourSlider(displayName, key, StaTUI.GetColor(kind), true);
            slider.DisplayInMapper = false;
            slider.ValueChanged += color =>
            {
                if (StaTSim.IsLocalPlayers(blockBehaviour))
                {
                    StaTUI.SetColor(kind, color);
                }
            };
            return slider;
        }

        public void Start()
        {
            if (Instance == this)
            {
                StaTSoundController.ChangeVolume(volumeSlider.Value);
            }
        }

        public void Update()
        {
            if (blockBehaviour.isBuildBlock)
            {
                if (StaTSim.IsLocalPlayers(blockBehaviour))
                {
                    StaTUILayer.ActivateUI = false;
                }
                return;
            }

            if (!localIsOwner) return;

            StaTTargetController.CorePosition = transform.position;

            if (targetChangeKey.IsPressed || targetChangeKey.EmulationPressed())
            {
                StaTTargetController.TargetChangePressed = true;
            }

            if (activateUIKey.IsPressed || activateUIKey.EmulationPressed())
            {
                StaTUILayer.ActivateUI = !StaTUILayer.ActivateUI;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void AppearUIConfig(bool value)
        {
            backgroundColorSlider.DisplayInMapper = value;
            noneColorSlider.DisplayInMapper = value;
            primaryColorSlider.DisplayInMapper = value;
            secondaryColorSlider.DisplayInMapper = value;
        }
    }
}
