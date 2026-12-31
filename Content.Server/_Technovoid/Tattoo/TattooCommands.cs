using System.Globalization;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Tattoo;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class TattooStripCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private TattooSystem _tattoos = default!;

    public override string Command => "tattoostrip";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteLine(Help);
            return;
        }
        if (await _locator.LookupIdByNameOrIdAsync(args[0]) is not { } player)
        {
            shell.WriteLine(Loc.GetString("cmd-tattoo-unknown", ("name", args[0])));
            return;
        }
        await _tattoos.Strip(player.UserId, player.Username, shell.Player?.Name ?? "console");
        shell.WriteLine(Loc.GetString("cmd-tattoostrip-done", ("name", player.Username)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-tattoo-hint-player"))
            : CompletionResult.Empty;
    }
}

[AdminCommand(AdminFlags.Ban)]
public sealed partial class TattooBanCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private TattooSystem _tattoos = default!;

    public override string Command => "tattooban";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is < 1 or > 2)
        {
            shell.WriteLine(Help);
            return;
        }
        if (await _locator.LookupIdByNameOrIdAsync(args[0]) is not { } player)
        {
            shell.WriteLine(Loc.GetString("cmd-tattoo-unknown", ("name", args[0])));
            return;
        }
        TimeSpan? length = null;
        if (args.Length > 1 && int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days > 0)
            length = TimeSpan.FromDays(days);
        await _tattoos.Close(player.UserId, player.Username, length, shell.Player?.Name ?? "console");
        shell.WriteLine(Loc.GetString("cmd-tattooban-done", ("name", player.Username)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-tattoo-hint-player")),
            2 => CompletionResult.FromHintOptions(new[] { "1", "7", "0" }, Loc.GetString("cmd-tattoo-hint-days")),
            _ => CompletionResult.Empty,
        };
    }
}

[AdminCommand(AdminFlags.Ban)]
public sealed partial class TattooUnbanCommand : LocalizedEntityCommands
{
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private TattooSystem _tattoos = default!;

    public override string Command => "tattoounban";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteLine(Help);
            return;
        }
        if (await _locator.LookupIdByNameOrIdAsync(args[0]) is not { } player)
        {
            shell.WriteLine(Loc.GetString("cmd-tattoo-unknown", ("name", args[0])));
            return;
        }
        var opened = _tattoos.Open(player.UserId, player.Username, shell.Player?.Name ?? "console");
        shell.WriteLine(Loc.GetString(opened ? "cmd-tattoounban-done" : "cmd-tattoounban-none", ("name", player.Username)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("cmd-tattoo-hint-player"))
            : CompletionResult.Empty;
    }
}
