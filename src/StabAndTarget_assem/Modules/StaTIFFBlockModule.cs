using System.ComponentModel;
using System.Xml.Serialization;
using Modding;
using Modding.Modules;
using Modding.Serialization;
using UnityEngine;
using Vector3 = UnityEngine.Vector3;
using StaTSpace.Api;

namespace StaTSpace.Modules
{
    /// <summary>
    /// IFF（敵味方識別）モジュール。ロックオンの対象になるブロックに付ける。
    /// Icon・LockIcon・UseHealth・ShowHealthText は省略できる（省略時は既定の画像、体力バー無し、数字無し）。
    /// 省略できる要素には [DefaultValue] を付ける（付けないと、省略した XML でモジュールが働かなかった）。
    /// </summary>
    [XmlRoot("StaTIFFBlockModule")]
    [Reloadable]
    public class StaTIFFBlockModule : BlockModule
    {
        [XmlElement("IsEnemyToggle")]
        [RequireToValidate]
        public MToggleReference IsEnemyToggle;

        [XmlElement("Icon")]
        [DefaultValue(null)]
        public ResourceReference Icon;

        [XmlElement("LockIcon")]
        [DefaultValue(null)]
        public ResourceReference LockIcon;

        [XmlElement("UseHealth")]
        [DefaultValue(false)]
        public bool UseHealth;

        [XmlElement("ShowHealthText")]
        [DefaultValue(false)]
        public bool ShowHealthText;
    }

    /// <summary>
    /// IFF ブロックが持つ情報。値の書き換えは StaT の内部だけが行い、外からは読み取り専用。
    /// 撃破は StaTTargeting.SetDead、体力は StaTTargeting.SetHealth で設定する。
    /// </summary>
    public class StaTIFFBlockModuleBehaviour : BlockModuleBehaviour<StaTIFFBlockModule>
    {
        internal MToggle isEnemyToggle;
        internal MText myNameText;

        internal int iffID = StaTTargeting.NoID;
        internal bool isEnemy;
        internal string myName = "";
        internal MPTeam team = MPTeam.None;
        internal bool alive = true;
        internal bool useHealth;
        internal bool showHealthText;
        internal int health = 1;
        internal int maxHealth = 1;
        internal StaTLockState lockState = StaTLockState.None;
        internal float lockTime;
        internal bool currentAiming;

        internal Texture2D xmlIcon;       //XML の Icon（無ければ null）
        internal Texture2D xmlLockIcon;   //XML の LockIcon（無ければ null）

        /// <summary>機体名（キーマッパーで入力）。</summary>
        public string MyName { get { return myName; } }

        /// <summary>IFF の ID。(PlayerID &lt;&lt; 16) | BuildIndex。全端末で同じ値になる。未登録は NoID。</summary>
        public int IFFID { get { return iffID; } }

        /// <summary>持ち主のチーム（MP 以外は None）。</summary>
        public MPTeam Team { get { return team; } }

        /// <summary>敵フラグ。ON なら同じチームからも狙える。</summary>
        public bool IsEnemy { get { return isEnemy; } }

        /// <summary>生存中か。</summary>
        public bool Alive { get { return alive; } }

        /// <summary>体力バーを表示するか（XML の UseHealth）。</summary>
        public bool UseHealth { get { return useHealth; } }

        /// <summary>体力の数字を出すか（XML の ShowHealthText）。StaTUI.SetHealthTextVisible の種類ごとの指定があればそちらが優先される。</summary>
        public bool ShowHealthText { get { return showHealthText; } }

        /// <summary>現在の体力（この端末に設定された値）。</summary>
        public int Health { get { return health; } }

        /// <summary>最大体力（この端末に設定された値）。</summary>
        public int MaxHealth { get { return maxHealth; } }

        /// <summary>体力の割合 0～1。</summary>
        public float HealthRatio
        {
            get { return maxHealth > 0 ? Mathf.Clamp01((float)health / maxHealth) : 0f; }
        }

        /// <summary>この端末のプレイヤーから見たロック状態。</summary>
        public StaTLockState LockState { get { return lockState; } }

        /// <summary>一次ロック時に決まった二次ロックまでの所要時間 [s]。</summary>
        public float LockTime { get { return lockTime; } }

        /// <summary>この端末のプレイヤーが照準中か。</summary>
        public bool CurrentAiming { get { return currentAiming; } }

        public override void SafeAwake()
        {
            base.SafeAwake();
            myNameText = BlockBehaviour.AddText(Mod.isJapanese ? "機体名" : "Machine Name", "machine-name", "UNKNOWN");
            myNameText.DisplayInMapper = true;
        }

        public override void OnSimulateStart()
        {
            base.OnSimulateStart();
            LoadSettings();

            alive = true;
            health = 1;
            maxHealth = 1;
            lockState = StaTLockState.None;
            lockTime = 0f;
            currentAiming = false;

            StaTIFFRegistry.Register(this);
        }

        public override void OnSimulateStop()
        {
            base.OnSimulateStop();
            StaTIFFRegistry.Unregister(this);
        }

        private void LoadSettings()
        {
            isEnemyToggle = GetToggle(Module.IsEnemyToggle);
            isEnemy = isEnemyToggle.IsActive;
            myName = myNameText != null ? myNameText.Value : "";
            team = StaTSim.TeamOf(StaTSim.PlayerIdOf(BlockBehaviour));
            useHealth = Module.UseHealth;
            showHealthText = Module.ShowHealthText;
            xmlIcon = LoadTexture(Module.Icon);
            xmlLockIcon = LoadTexture(Module.LockIcon);
        }

        private Texture2D LoadTexture(ResourceReference reference)
        {
            if (reference == null) return null;
            var resource = GetResource(reference) as ModTexture;
            if (resource == null || resource.Texture == null) return null;
            resource.Texture.wrapMode = TextureWrapMode.Clamp;
            return resource.Texture;
        }

        /// <summary>撃破を適用する（StaTIFFRegistry.ApplyDead から）。ロック・照準から外し、アイコンを消す。</summary>
        internal void Dead()
        {
            if (!alive) return;
            Mod.Log("IFF dead " + StaTIFFRegistry.Describe(this));   //確認用（公開前に削除）
            alive = false;
            int id = iffID;
            StaTIFFRegistry.Unregister(this);
            lockState = StaTLockState.None;
            currentAiming = false;
            StaTTargeting.RaiseIFFDied(id);
        }

        /// <summary>体力を設定する（StaTIFFRegistry.SetHealth から）。</summary>
        internal void SetHealthValues(int newHealth, int newMaxHealth)
        {
            maxHealth = Mathf.Max(1, newMaxHealth);
            health = Mathf.Clamp(newHealth, 0, maxHealth);
            StaTUILayer.OnHealthChanged(iffID);
            StaTTargeting.RaiseHealthChanged(iffID);
        }
    }
}
