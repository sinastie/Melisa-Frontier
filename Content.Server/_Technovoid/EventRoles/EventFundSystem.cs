using Content.Server._Technovoid.AdminArrival;
using Content.Server._NF.Bank;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Popups;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.EventRoles;

public sealed partial class EventFundSystem : EntitySystem
{
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private static readonly ProtoId<CurrencyPrototype> Currency = "TechnovoidAidCharge";
    private static readonly ResPath AidIcon = new("/Textures/_LuaM/Interface/AdminArrival/aid.png");

    private readonly Dictionary<NetUserId, int> _spent = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializePanel();
        SubscribeLocalEvent<EventRoleComponent, ComponentStartup>(OnRoleStartup);
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<SealedGiftComponent, UseInHandEvent>(OnGiftUsed, before: new[] { typeof(SpawnItemsOnUseSystem) });
        SubscribeLocalEvent<SealedGiftComponent, PriceCalculationEvent>(OnGiftPrice, after: new[] { typeof(SpawnItemsOnUseSystem) });
    }

    public int Left(NetUserId user)
    {
        return Math.Max(0, _limits[EventUplink.Guide] - _spent.GetValueOrDefault(user));
    }

    public void Sync(EntityUid uid, StoreComponent store, EntityUid? user)
    {
        if (Funded(uid, store) && TryComp(user, out ActorComponent? actor))
            store.Balance[Currency] = Left(actor.PlayerSession.UserId);
    }

    public void Settle(EntityUid uid, StoreComponent store, EntityUid user)
    {
        if (Funded(uid, store) && TryComp(user, out ActorComponent? actor))
            Spend(actor.PlayerSession.UserId, Left(actor.PlayerSession.UserId) - store.Balance[Currency].Int());
    }

    private bool Funded(EntityUid uid, StoreComponent store)
    {
        return HasComp<EventUplinkComponent>(uid) && store.CurrencyWhitelist.Contains(Currency);
    }

    private void Spend(NetUserId user, int amount)
    {
        _spent[user] = _spent.GetValueOrDefault(user) + amount;
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _spent.Clear();
    }

    private void OnRoleStartup(Entity<EventRoleComponent> ent, ref ComponentStartup args)
    {
        RemComp<BankAccountComponent>(ent);
    }

    private void OnGiftUsed(Entity<SealedGiftComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !HasComp<EventRoleComponent>(args.User))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("event-gift-sealed"), ent, args.User);
    }

    private void OnGiftPrice(Entity<SealedGiftComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || !CanAid(args.User, args.Target)
            || !TryComp(args.User, out ActorComponent? actor))
        {
            return;
        }

        var session = actor.PlayerSession;
        var target = args.Target;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("event-aid-verb"),
            Message = Loc.GetString("event-aid-verb-hint", ("left", Left(session.UserId))),
            Icon = new SpriteSpecifier.Texture(AidIcon),
            Priority = 30,
            Act = () => _dialog.OpenDialog<int>(
                session,
                Loc.GetString("event-aid-title", ("target", Identity.Name(target, EntityManager))),
                Loc.GetString("event-aid-prompt", ("left", Left(session.UserId))),
                amount => Give(session, target, amount)),
        });
    }

    private bool CanAid(EntityUid giver, EntityUid target)
    {
        return giver != target
            && TryComp(giver, out EventRoleComponent? role)
            && role.Aid
            && HasComp<BankAccountComponent>(target)
            && HasComp<ActorComponent>(target)
            && !HasComp<EventRoleComponent>(target)
            && !HasComp<AdminArrivalBodyComponent>(target);
    }

    private void Give(ICommonSession session, EntityUid target, int amount)
    {
        if (amount <= 0
            || session.AttachedEntity is not { } giver
            || TerminatingOrDeleted(target)
            || !CanAid(giver, target)
            || !TryComp(target, out ActorComponent? receiver))
        {
            return;
        }

        if (!_interaction.InRangeUnobstructed(giver, target))
        {
            _popup.PopupEntity(Loc.GetString("event-aid-far"), giver, giver);
            return;
        }

        var left = Left(session.UserId);
        if (amount > left)
        {
            _popup.PopupEntity(Loc.GetString("event-aid-short", ("left", left)), giver, giver, PopupType.MediumCaution);
            return;
        }

        if (!_bank.TryBankDeposit(target, amount, false))
        {
            _popup.PopupEntity(Loc.GetString("event-aid-fail"), giver, giver, PopupType.MediumCaution);
            return;
        }

        Spend(session.UserId, amount);
        _log.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(giver):player} gave {amount} from the event fund to {ToPrettyString(target):player}, {left - amount} left");
        _popup.PopupEntity(
            Loc.GetString("event-aid-done", ("amount", amount), ("left", left - amount)),
            giver,
            giver,
            PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("event-aid-received-popup", ("amount", amount)), target, target, PopupType.Large);
        _chat.DispatchServerMessage(
            receiver.PlayerSession,
            Loc.GetString("event-aid-received", ("giver", Identity.Name(giver, EntityManager)), ("amount", amount)));
    }
}
