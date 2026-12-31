using Content.Server._NF.Bank;
using Content.Server.Chat.Managers;
using Content.Shared.GameTicking;

namespace Content.Server._Technovoid.Economy;

public sealed partial class EarningHintSystem : EntitySystem
{
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private IChatManager _chat = default!;

    private const int PoorBalance = 3000;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
    }

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        if (args.JobId != null && _bank.TryGetBalance(args.Player, out var balance) && balance < PoorBalance)
            _chat.DispatchServerMessage(args.Player, Loc.GetString("luam-earning-hint"));
    }
}
