using System.Collections.Generic;

namespace LittleCountdown
{
    // LittleCountdown intentionally has a fixed catalog and no plugin runtime.
    internal static class GameEventExtensions
    {
        internal static readonly object Version = new object();
        internal static string Server(string game) { return "CN"; }
        internal static string[] Servers(string game)
        {
            return game == GameIds.BlueArchive ? GameServerOptions.AllServers : new[] { "CN" };
        }
        internal static IEnumerable<GameEventProvider> Providers() { yield break; }
        internal static GameEventProvider Find(string game, string id) { return null; }
        internal static bool IsSubscription(GameEventProvider provider) { return false; }
        internal static IEnumerable<string> AdditionalGames { get { yield break; } }
        internal static IEnumerable<string> CustomGames { get { yield break; } }
        internal static string CustomName(string game) { return null; }
        internal static IEnumerable<string> Subscriptions(string game) { yield break; }
        internal static string SourceName(string source) { return null; }
        internal static string SyncError { get { return "部分游戏来源暂时无法同步"; } }
    }
}
