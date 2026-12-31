using Content.Server.Popups;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server._Technovoid.EventRoles;

public sealed partial class VehicleCapsuleSystem : EntitySystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VehicleCapsuleComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<VehicleCapsuleComponent, VehicleUnpackDoAfterEvent>(OnUnpack);
        SubscribeLocalEvent<FoldableVehicleComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<FoldableVehicleComponent, VehiclePackDoAfterEvent>(OnPack);
    }

    private void OnUse(Entity<VehicleCapsuleComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay, new VehicleUnpackDoAfterEvent(), ent, used: ent)
        {
            NeedHand = true,
            BreakOnMove = true,
        });
    }

    private void OnUnpack(Entity<VehicleCapsuleComponent> ent, ref VehicleUnpackDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var facing = _transform.GetWorldRotation(args.User);
        var spot = _transform.GetMapCoordinates(args.User).Offset(facing.ToWorldVec());
        if (!_interaction.InRangeUnobstructed(args.User, spot))
        {
            _popup.PopupEntity(Loc.GetString("event-capsule-blocked"), args.User, args.User, PopupType.MediumCaution);
            return;
        }

        var slot = _containers.EnsureContainer<ContainerSlot>(ent, VehicleCapsuleComponent.Slot);
        if (slot.ContainedEntity is { } stored)
        {
            _containers.Remove(stored, slot, force: true);
            _transform.SetMapCoordinates(stored, spot);
            _transform.SetWorldRotation(stored, facing);
        }
        else
        {
            Spawn(ent.Comp.Vehicle, spot, rotation: facing);
        }

        _audio.PlayPvs(ent.Comp.Sound, args.User);
        QueueDel(ent);
    }

    private void OnVerbs(Entity<FoldableVehicleComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || Occupied(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("event-capsule-pack"),
            Priority = 5,
            Act = () => _doAfter.TryStartDoAfter(
                new DoAfterArgs(EntityManager, user, ent.Comp.Delay, new VehiclePackDoAfterEvent(), ent, ent)
                {
                    NeedHand = true,
                    BreakOnMove = true,
                }),
        });
    }

    private void OnPack(Entity<FoldableVehicleComponent> ent, ref VehiclePackDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || Occupied(ent))
            return;

        args.Handled = true;
        var capsule = SpawnAtPosition(ent.Comp.Capsule, Transform(ent).Coordinates);
        var slot = _containers.EnsureContainer<ContainerSlot>(capsule, VehicleCapsuleComponent.Slot);
        if (!_containers.Insert(ent.Owner, slot, force: true))
        {
            QueueDel(capsule);
            return;
        }

        if (TryComp(capsule, out VehicleCapsuleComponent? comp))
            _audio.PlayPvs(comp.Sound, args.User);
        _hands.PickupOrDrop(args.User, capsule);
    }

    private bool Occupied(EntityUid vehicle)
    {
        return TryComp(vehicle, out StrapComponent? strap) && strap.BuckledEntities.Count > 0;
    }
}
