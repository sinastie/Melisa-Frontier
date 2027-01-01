using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Pinpointer;
using Content.Server.Popups;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Database;
using Content.Shared.Interaction.Events;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Technovoid.RescueCar;

public sealed partial class RescueCarCallSystem : EntitySystem
{
    [Dependency] private EventUplinkSystem _uplinks = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private PinpointerSystem _pointers = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const int Sides = 16;
    private const float Step = 4f;

    private List<Entity<MapGridComponent>> _grids = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RescueCarCallComponent, UseInHandEvent>(OnUse);
    }

    private void OnUse(Entity<RescueCarCallComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || Exists(ent.Comp.Called))
            return;

        args.Handled = true;
        var user = args.User;
        if (!_uplinks.IsAllowed(user, ent.Comp.Role))
        {
            _popup.PopupEntity(Loc.GetString("rescue-car-call-denied"), ent, user, PopupType.Medium);
            return;
        }

        var here = _transform.GetMapCoordinates(user);
        if (!TryFindRoom(here, ent.Comp, out var spot)
            || !_loader.TryLoadGrid(here.MapId, ent.Comp.Car, out var car, offset: spot))
        {
            _popup.PopupEntity(Loc.GetString("rescue-car-call-none"), ent, user, PopupType.MediumCaution);
            return;
        }

        ent.Comp.Called = car.Value;
        _pointers.SetTarget(ent, car.Value);
        if (TryComp(ent, out PinpointerComponent? pointer) && !pointer.IsActive)
            _pointers.TogglePinpointer(ent, pointer);

        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("rescue-car-call-done"), ent, user, PopupType.Medium);
        _log.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(user):player} called the rescue car {ToPrettyString(car.Value)}");
    }

    private bool TryFindRoom(MapCoordinates here, RescueCarCallComponent call, out Vector2 spot)
    {
        spot = default;
        if (!_maps.TryGetMap(here.MapId, out var map) || HasComp<MapGridComponent>(map) || HasComp<FTLMapComponent>(map))
            return false;

        for (var far = call.Room; far <= call.Reach; far += Step)
        {
            for (var side = 0; side < Sides; side++)
            {
                spot = here.Position + new Angle(MathHelper.TwoPi * side / Sides).ToVec() * far;
                _grids.Clear();
                _maps.FindGridsIntersecting(here.MapId, Box2.CenteredAround(spot, new Vector2(call.Room * 2f)), ref _grids, approx: false, includeMap: false);
                if (_grids.Count == 0)
                    return true;
            }
        }

        return false;
    }
}
