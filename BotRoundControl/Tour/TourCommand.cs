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
    public string Description => "参加 15.0 地表导览和 SCP-953 体验。用 .tour explore 自由探索，.tour guide 恢复引导。";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        response = "用法：.tour、.tour explore、.tour guide、.tour 953、.tour retry 或 .tour skip";
        string action = arguments.Count == 0 ? "" : arguments.At(0).ToLowerInvariant();
        if (arguments.Count > 1 || action is not ("" or "explore" or "guide" or "953" or "skip" or "retry")) return false;
        response = "地表导览未开放。";
        var player = Player.Get(sender);
        return player != null && BotRoundControlPlugin.Tour?.Command(player, action, out response) == true;
    }
}
