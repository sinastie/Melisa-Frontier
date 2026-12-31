using Content.Shared._Technovoid.Economy;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    public static readonly ProtoId<StackPrototype> PayStack = "Credit";

    private const int PaySmallMax = 10000;
    private const int PayMediumMax = 100000;

    private static readonly EntProtoId PayCellSmall = "TechnovoidEnergyCellSmall";
    private static readonly EntProtoId PayCellMedium = "LuaMEnergyCellMedium";
    private static readonly EntProtoId PayCellLarge = "LuaMEnergyCellLarge";

    public void PayOut(EntityUid? payee, int amount, EntityCoordinates fallback)
    {
        if (amount <= 0)
            return;

        if (payee is { } player && !HasComp<IronmanComponent>(player) && TryBankDeposit(player, amount))
        {
            _popup.PopupEntity(Loc.GetString("luam-payout-banked", ("amount", amount)), player, player);
            return;
        }

        SpawnCells(amount, fallback);
    }

    public List<EntityUid> SpawnCells(int amount, EntityCoordinates coords)
    {
        var energy = EntityManager.System<EnergyCellSystem>();
        var cells = new List<EntityUid>();
        while (amount > 0)
        {
            var proto = amount > PayMediumMax ? PayCellLarge : amount > PaySmallMax ? PayCellMedium : PayCellSmall;
            var cell = SpawnAtPosition(proto, coords);
            var filled = energy.Fill(cell, amount);
            if (filled <= 0)
            {
                Del(cell);
                break;
            }

            cells.Add(cell);
            amount -= filled;
        }

        return cells;
    }
}
