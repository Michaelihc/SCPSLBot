using System;
using CommandSystem;
using LabApi.Features.Wrappers;

namespace StatsBots.Commands;

[CommandHandler(typeof(ClientCommandHandler))]
internal sealed class WarmupRankCommand : ICommand
{
    public string Command => "warmuprank";
    public string[] Aliases => new[] { "rank" };
    public string Description => "查看你的热身赛季评分和定级进度。";
    public bool SanitizeResponse => true;

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        var runtime = StatsBotsPlugin.Instance?.Runtime;
        var player = Player.Get(sender);
        if (runtime == null || player == null || arguments.Count != 0)
        {
            response = runtime == null ? "赛季评分不可用。" : ".warmuprank";
            return false;
        }
        return runtime.SeasonRank(player.UserId, player, out response);
    }
}

[CommandHandler(typeof(ClientCommandHandler))]
internal sealed class WarmupTopCommand : ICommand
{
    public string Command => "warmuptop";
    public string[] Aliases => new[] { "top" };
    public string Description => "查看热身赛季前十名。";
    public bool SanitizeResponse => true;

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        var runtime = StatsBotsPlugin.Instance?.Runtime;
        var player = Player.Get(sender);
        if (runtime == null || player == null || arguments.Count != 0)
        {
            response = runtime == null ? "赛季排行榜不可用。" : ".warmuptop";
            return false;
        }
        return runtime.SeasonTop(player, out response);
    }
}
