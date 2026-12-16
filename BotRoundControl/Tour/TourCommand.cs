#nullable enable
using System;
using CommandSystem;
using LabApi.Features.Wrappers;

namespace BotRoundControl;

[CommandHandler(typeof(ClientCommandHandler))]
public sealed class TourCommand : ICommand
{
    public string Command => "tour";
    public string[] Aliases => Array.Empty<string>();
    public string Description => "自由探索 15.0 地表，或用 .tour 953 进入共享展厅。";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        response = "用法：.tour、.tour explore、.tour 953、.tour pair、.tour done、.tour retry 或 .tour skip";
        string action = arguments.Count == 0 ? "" : arguments.At(0).ToLowerInvariant();
        if (arguments.Count > 1 || action is not ("" or "explore" or "953" or "pair" or "done" or "skip" or "retry")) return false;
        response = "地表导览未开放。";
        var player = Player.Get(sender);
        return player != null && BotRoundControlPlugin.Tour?.Command(player, action, out response) == true;
    }
}
