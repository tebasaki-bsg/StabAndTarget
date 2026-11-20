using System.Collections.Generic;
using StaTSpace.Api;

namespace StaTSpace
{
    /// <summary>
    /// 集約側（SP・MP ホスト・ローカルシミュ中の端末）が持つ、全プレイヤーの照準情報。
    /// 自分の分は TargetController が直接、クライアントの分は通信で受け取って入れる。
    /// </summary>
    internal static class StaTTargetHost
    {
        private static readonly Dictionary<int, PlayerTargetingInfo> infos = new Dictionary<int, PlayerTargetingInfo>();

        internal static IEnumerable<PlayerTargetingInfo> All { get { return infos.Values; } }

        internal static bool TryGet(int playerId, out PlayerTargetingInfo info)
        {
            return infos.TryGetValue(playerId, out info);
        }

        internal static PlayerTargetingInfo GetOrCreate(int playerId)
        {
            PlayerTargetingInfo info;
            if (!infos.TryGetValue(playerId, out info))
            {
                info = new PlayerTargetingInfo(playerId);
                infos[playerId] = info;
            }
            return info;
        }

        /// <summary>シミュ開始・停止時に呼ぶ。入れ物の辞書は作り直さない。</summary>
        internal static void Clear()
        {
            infos.Clear();
        }
    }
}
