using UnityEngine;

namespace StaTSpace
{
    /// <summary>
    /// どの端末が何を担当するかの判定をまとめたクラス。各クラスは StatMaster を直接見ず、ここを通す。
    /// </summary>
    internal static class StaTSim
    {
        /// <summary>シミュ中か。</summary>
        internal static bool IsSimulating
        {
            get { return StatMaster.levelSimulating; }
        }

        /// <summary>全プレイヤーの照準情報を集める側か（SP・MP ホストのグローバルシミュ・ローカルシミュ中の端末）。</summary>
        internal static bool IsAggregator
        {
            get { return !StatMaster.isMP || StatMaster.isHosting || StatMaster.isLocalSim; }
        }

        /// <summary>クライアントからの照準情報を受け付ける側か（MP・ホスト・非ローカルシミュ・シミュ中）。</summary>
        internal static bool ReceivesFromClients
        {
            get { return StatMaster.isMP && StatMaster.isHosting && !StatMaster.isLocalSim && StatMaster.levelSimulating; }
        }

        /// <summary>自分の照準情報をホストへ送る側か（MP・クライアント・非ローカルシミュ・シミュ中）。</summary>
        internal static bool SendsToHost
        {
            get { return StatMaster.isMP && !StatMaster.isHosting && !StatMaster.isLocalSim && StatMaster.levelSimulating; }
        }

        /// <summary>IFFDead を全員へ配る側か（MP・ホスト・非ローカルシミュ・シミュ中）。</summary>
        internal static bool PublishesToClients
        {
            get { return ReceivesFromClients; }
        }

        /// <summary>撃破の判定を受け付ける側か（SP・ホスト・ローカルシミュ中の端末）。</summary>
        internal static bool DecidesDeath
        {
            get { return IsAggregator; }
        }

        /// <summary>このピアのプレイヤーのブロックか（SP は常に true）。</summary>
        internal static bool IsLocalPlayers(BlockBehaviour block)
        {
            if (block == null || block.ParentMachine == null) return false;
            return !StatMaster.isMP || block.ParentMachine.isLocalMachine;
        }

        /// <summary>ブロックの持ち主のプレイヤー ID（SP は 0）。</summary>
        internal static ushort PlayerIdOf(BlockBehaviour block)
        {
            return block != null && block.ParentMachine != null ? block.ParentMachine.PlayerID : (ushort)0;
        }

        /// <summary>プレイヤーのチーム。MP 以外は None。</summary>
        internal static MPTeam TeamOf(int playerId)
        {
            if (!StatMaster.isMP) return MPTeam.None;
            var player = Modding.Common.Player.From((ushort)playerId);
            return player != null ? player.Team : MPTeam.None;
        }
    }
}
