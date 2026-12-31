using System.Linq;
using Content.Shared.Access.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.BarSign;
using Content.Shared.DeviceNetwork;
using Content.Shared.Disposal.Components;
using Content.Shared.Doors.Electronics;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Labels;
using Content.Shared.MachineLinking;
using Content.Shared.Paper;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.RCD;
using Content.Shared.SprayPainter;
using Content.Shared.Throwing;
using Content.Shared.UserInterface;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._Technovoid.Mapping;

public sealed partial class MapperGuardSystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly HashSet<Enum> Windows = new()
    {
        AccessOverriderComponent.AccessOverriderUiKey.Key,
        BarSignUiKey.Key,
        SharedDisposalRouterComponent.DisposalRouterUiKey.Key,
        SharedDisposalTaggerComponent.DisposalTaggerUiKey.Key,
        DoorElectronicsConfigurationUiKey.Key,
        GasCanisterUiKey.Key,
        GasPressurePumpUiKey.Key,
        GasPressureRegulatorUiKey.Key,
        HandLabelerUiKey.Key,
        NavMapBeaconUiKey.Key,
        NetworkConfiguratorUiKey.List,
        PaperComponent.PaperUiKey.Key,
        RcdUiKey.Key,
        SignalTimerUiKey.Key,
        SprayPainterUiKey.Key,
        ThermomachineUiKey.Key,
    };

    private void ListenHands()
    {
        SubscribeLocalEvent<MapperGhostComponent, InteractionAttemptEvent>(OnTouch);
        SubscribeLocalEvent<MapperGhostComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<MapperGhostComponent, UserOpenActivatableUIAttemptEvent>(OnOpenWindow);
        SubscribeLocalEvent<ItemComponent, EntParentChangedMessage>(OnItemMoved);
    }

    private void OnTouch(Entity<MapperGhostComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && !Frozen(target))
            args.Cancelled = true;
    }

    private void OnThrow(Entity<MapperGhostComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnOpenWindow(Entity<MapperGhostComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        if (Frozen(args.Target)
            && TryComp(args.Target, out ActivatableUIComponent? window)
            && window.Key is { } key
            && Windows.Contains(key))
        {
            return;
        }

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("mapper-guard-window"), ent, ent, PopupType.Medium);
    }

    private void OnItemMoved(Entity<ItemComponent> ent, ref EntParentChangedMessage args)
    {
        if (_opened.Count == 0 || TerminatingOrDeleted(ent))
            return;

        if (Frozen(args.Transform.MapID))
        {
            Report(args.OldParent, args.Transform.ParentUid);
            Report(args.Transform.ParentUid, args.OldParent);
            return;
        }

        if (HasComp<MapperGhostComponent>(args.OldParent) || TryComp(args.OldMapId, out MapComponent? map) && Frozen(map.MapId))
            QueueDel(ent);
    }

    private void Report(EntityUid? holder, EntityUid? place)
    {
        if (!HasComp<MapperGhostComponent>(holder)
            || !TryComp(holder, out ActorComponent? actor)
            || !TryComp(place, out TransformComponent? xform)
            || xform.GridUid is not { } grid)
        {
            return;
        }

        var ev = new MapperEditedEvent(grid, actor.PlayerSession);
        RaiseLocalEvent(ref ev);
    }

    private void DropNothing(EntityUid ghost)
    {
        foreach (var held in _hands.EnumerateHeld(ghost).ToArray())
            Del(held);
    }
}

[ByRefEvent]
public readonly record struct MapperEditedEvent(EntityUid Grid, ICommonSession User);
