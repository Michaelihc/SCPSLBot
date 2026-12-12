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
    public string Description => "参加 15.0 地表导览和 SCP-953 体验，或输入 .tour skip 跳过。";

    public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
    {
        response = "用法：.tour 或 .tour skip";
        if (arguments.Count > 1 || (arguments.Count == 1 &&
            !string.Equals(arguments.At(0), "skip", StringComparison.OrdinalIgnoreCase))) return false;
        response = "地表导览未开放。";
        var player = Player.Get(sender);
        return player != null && BotRoundControlPlugin.Tour?.Command(player, arguments.Count == 1, out response) == true;
    }
}
