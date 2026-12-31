using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Content.Server.GameTicking;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared.Ghost;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using Content.Server._LuaM.Mapping;

namespace Content.Server._Technovoid.Mapping.Lab;

public sealed partial class MapLabSystem
{
    [Dependency] private CleanGridLoaderSystem _clean = default!;

    private const float Berth = 8f;
    private const int StartLight = 60;

    private void ListenRooms()
    {
        Listen<MapLabCreateEvent>(OnCreate);
        Listen<MapLabVisitEvent>(OnVisit);
        Listen<MapLabLeaveEvent>(OnLeave);
        Listen<MapLabPlaceEvent>(OnPlace);
        Listen<MapLabRoomNameEvent>(OnRoomName);
        Listen<MapLabLightEvent>(OnLight);
    }

    private void OnCreate(MapLabCreateEvent ev, ICommonSession session)
    {
        var label = MapLab.CleanName(ev.Label);
        if (label.Length > 0)
            Open(session, label);
    }

    private void OnVisit(MapLabVisitEvent ev, ICommonSession session)
    {
        var map = new MapId(ev.Map);
        if (!_guard.Frozen(map))
        {
            Tell(session, Loc.GetString("maplab-notice-room-gone"), MapLabNoticeKind.Bad);
            return;
        }

        var spot = GridsOn(map) is { Count: > 0 } grids ? WorldBox(grids[0]).Center : Vector2.Zero;
        if (!Enter(session, map, spot))
            Tell(session, Loc.GetString("maplab-notice-no-ghost"), MapLabNoticeKind.Bad);
    }

    private void OnLeave(MapLabLeaveEvent ev, ICommonSession session)
    {
        if (RoomOf(session) is not { } map || session.AttachedEntity is not { } ghost)
            return;

        foreach (var uid in Unsaved(map, session))
        {
            if (ev.Save && Label(uid).Length > 0)
                Save(uid, session);
            else
                Keep(uid, session.UserId);
        }

        if (HasComp<MapperGhostComponent>(ghost))
            _guard.Leave(ghost);
        else if (HasComp<GhostComponent>(ghost))
            _transform.SetCoordinates(ghost, _ticker.GetObserverSpawnPoint());

        if (RoomOf(session) != map)
            Drop(map);
    }

    private void OnPlace(MapLabPlaceEvent ev, ICommonSession session)
    {
        MapLabFile? game = null;
        Work? work = null;
        WorkVersion? version = null;
        ResPath path;
        if (_game?.TryGetValue(ev.File, out game) == true)
        {
            path = new ResPath(ev.File[MapLab.GamePrefix.Length..]);
        }
        else if (_works.TryGetValue(ev.File, out work) && work.Versions.Find(entry => entry.Number == ev.Version) is { } found)
        {
            version = found;
            path = FileOf(work.Id, found.Number);
        }
        else
        {
            Tell(session, Loc.GetString("maplab-notice-no-file"), MapLabNoticeKind.Bad);
            return;
        }

        var label = game?.Label ?? work!.Label;
        var map = RoomOf(session);
        if (ev.NewRoom && !Open(session, label, out map) || map is not { } room)
            return;

        if (!TryLoad(room, path, out var loaded))
        {
            Tell(session, Loc.GetString("maplab-notice-load-failed", ("name", label)), MapLabNoticeKind.Bad);
            return;
        }

        var uid = loaded.Value.Owner;
        var grid = _grids.GetOrNew(uid);
        grid.Kind = game?.Kind ?? work!.Kind;
        grid.Author = work?.Owner;
        EnsureComp<MapLabGridComponent>(uid);
        _meta.SetEntityName(uid, Free(room, label, uid));
        Park(loaded.Value, room);

        if (work != null && version != null && work.OwnerId == session.UserId.UserId)
        {
            grid.Builders[session.UserId] = session.Name;
            if (_grids.Values.Any(other => other.Stamps.GetValueOrDefault(session.UserId)?.Work == work))
                grid.Edits++;
            else
                grid.Stamps[session.UserId] = new Stamp { Work = work, Version = version.Number, Edits = 0, Kept = 0, At = version.At };
        }

        Log.Info($"{session.Name} placed {ev.File} on map {room}: {ToPrettyString(uid)}");
        Fly(session, loaded.Value);
        Tell(session, Loc.GetString("maplab-notice-placed", ("name", Label(uid))), grid: uid, wave: true);
    }

    private void OnRoomName(MapLabRoomNameEvent ev, ICommonSession session)
    {
        var label = MapLab.CleanName(ev.Label);
        if (RoomOf(session) is not { } map || label.Length == 0)
            return;

        Room(map).Label = label;
        _meta.SetEntityName(_map.GetMap(map), label);
    }

    private void OnLight(MapLabLightEvent ev, ICommonSession session)
    {
        if (RoomOf(session) is { } map)
            Shine(map, Math.Clamp(ev.Light, 0, 100));
    }

    private void Shine(MapId map, int light)
    {
        Room(map).Light = light;
        _map.SetAmbientLight(map, new Color(light / 100f, light / 100f, light / 100f));
    }

    private bool Open(ICommonSession session, string label)
    {
        return Open(session, label, out _);
    }

    private bool Open(ICommonSession session, string label, [NotNullWhen(true)] out MapId? map)
    {
        var uid = _map.CreateMap(out var id, false);
        _guard.Open(id);
        if (!Enter(session, id, Vector2.Zero))
        {
            _map.DeleteMap(id);
            Tell(session, Loc.GetString("maplab-notice-no-ghost"), MapLabNoticeKind.Bad);
            map = null;
            return false;
        }

        _meta.SetEntityName(uid, label);
        var room = Room(id);
        room.Label = label;
        room.Owner = session.Name;
        Shine(id, StartLight);
        map = id;
        return true;
    }

    private bool Enter(ICommonSession session, MapId map, Vector2 spot)
    {
        if (session.AttachedEntity is { } ghost && HasComp<GhostComponent>(ghost) && Transform(ghost).MapID == map)
        {
            _transform.SetMapCoordinates(ghost, new MapCoordinates(spot, map));
            return true;
        }

        if (_guard.Enter(session, map, spot))
            return true;

        if (_ticker.RunLevel != GameRunLevel.InRound)
            return false;

        _ticker.JoinAsObserver(session);
        return _guard.Enter(session, map, spot);
    }

    private void Fly(ICommonSession session, Entity<MapGridComponent> grid)
    {
        Enter(session, Transform(grid).MapID, WorldBox(grid).Center);
    }

    private void Drop(MapId map)
    {
        if (GridsOn(map).Count > 0 || _trash.Any(entry => entry.Home == map) || _players.Sessions.Any(session => RoomOf(session) == map))
            return;

        _rooms.Remove(map);
        _map.DeleteMap(map);
    }

    private List<EntityUid> Unsaved(MapId map, ICommonSession session)
    {
        var unsaved = new List<EntityUid>();
        foreach (var uid in GridsOn(map).Select(entry => entry.Owner))
        {
            if (_grids.TryGetValue(uid, out var grid) && grid.Builders.ContainsKey(session.UserId) &&
                grid.Stamps.GetValueOrDefault(session.UserId)?.Edits != grid.Edits)
                unsaved.Add(uid);
        }

        return unsaved;
    }

    private bool TryLoad(MapId map, ResPath path, [NotNullWhen(true)] out Entity<MapGridComponent>? grid)
    {
        _writes.Wait();
        try
        {
            var options = DeserializationOptions.Default with { LogInvalidEntities = false };
            if (_clean.TryLoadGrid(map, path, options, Vector2.Zero, Angle.Zero, out grid, out var report, out var error))
            {
                if (report.Missing.Count > 0)
                    Log.Info($"Loaded {path} without {string.Join(", ", report.Missing.Keys)}");

                return true;
            }

            Log.Warning($"Failed to load {path}: {error}");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load {path}: {e}");
        }

        grid = null;
        return false;
    }

    private void Park(Entity<MapGridComponent> grid, MapId map)
    {
        var others = GridsOn(map).Where(other => other.Owner != grid.Owner).Select(WorldBox).ToList();
        var rotation = Square(_transform.GetWorldRotation(grid.Owner));
        var box = Matrix3Helpers.CreateTransform(Vector2.Zero, rotation).TransformBox(grid.Comp.LocalAABB);
        var x = others.Count == 0 ? -box.Center.X : others.Max(other => other.Right) + Berth - box.Left;
        _transform.SetLocalPositionRotation(grid.Owner, new Vector2(MathF.Round(x), MathF.Round(-box.Center.Y)), rotation);
    }

    private string Free(MapId map, string label, EntityUid self)
    {
        if (!Taken(map, label, self))
            return label;

        var trunk = Regex.Replace(label, @" \d+$", string.Empty);
        var number = 2;
        while (Taken(map, $"{trunk} {number}", self))
            number++;

        return $"{trunk} {number}";
    }

    private bool Taken(MapId map, string label, EntityUid self)
    {
        return GridsOn(map).Any(other => other.Owner != self && string.Equals(Label(other), label, StringComparison.OrdinalIgnoreCase));
    }

    private static Angle Square(Angle angle)
    {
        return new Angle(Math.Round(angle.Theta / (Math.PI / 2)) * (Math.PI / 2));
    }
}
