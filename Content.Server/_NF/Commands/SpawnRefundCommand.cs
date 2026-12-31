using Content.Server._NF.Bank; // LuaM
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Hands.Systems;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._Technovoid.Economy; // LuaM
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Popups;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._NF.Commands;

[AdminCommand(AdminFlags.Admin)]
public sealed partial class SpawnRefundCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IEntitySystemManager _entity = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    private static readonly EntProtoId CashPrototypeId = "SpaceCash";

    public string Command => "spawnrefund";

    public string Description => "Spawns an exact number of spesos to be given as a refund. You must be a ghost with a free hand.";

    public string Help => $"${Command} <amount> [reason]";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is not (1 or 2))
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (shell.Player is not { } player)
        {
            shell.WriteError("Could not find the player executing the command");
            return;
        }

        if (player.AttachedEntity is not { } uid)
        {
            shell.WriteError("Could not find your attached entity");
            return;
        }

        // By allowing only ghosts to spawn refunds, we reduce the risk of badmins
        // spawning themselves random money whenever they need it.
        if (!_entityManager.HasComponent<GhostComponent>(uid))
        {
            shell.WriteError("You must be an aghost to spawn a refund");
            return;
        }

        if (!int.TryParse(args[0], out var amount))
        {
            shell.WriteError($"Could not parse the amount '{args[0]}' as an integer");
            return;
        }
        if (amount <= 0)
        {
            shell.WriteError($"Refund amount must be greater than zero; attempted to spawn {amount} spesos");
            return;
        }
        args.TryGetValue(1, out var reason);

        // LuaM-start
        var cells = _entity.GetEntitySystem<BankSystem>().SpawnCells(amount, _entityManager.GetComponent<TransformComponent>(uid).Coordinates);
        if (cells.Count == 0)
        {
            shell.WriteError("Could not spawn the refund cells");
            return;
        }

        var refund = cells[^1];
        // LuaM-end

        if (!_entity.GetEntitySystem<EnergyCellSystem>().IsDragOnly(refund) && !_entity.GetEntitySystem<HandsSystem>().TryPickupAnyHand(uid, refund)) // LuaM
        {
            shell.WriteError("You must have an empty hand");
            _entity.GetEntitySystem<PopupSystem>().PopupEntity("You must have an empty hand", uid, player, PopupType.MediumCaution);
            foreach (var cell in cells) // LuaM
                _entityManager.DeleteEntity(cell); // LuaM
            return;
        }

        _adminLog.Add(LogType.AdminRefund, LogImpact.Medium,
            $"{_entityManager.ToPrettyString(uid)} spawned a refund of {amount} spesos, {_entityManager.ToPrettyString(refund)}. Reason: {reason}");
        shell.WriteLine($"Spawned a refund of {amount} spesos");
    }
}
