using System.Numerics;
using Content.Shared._WG.PlanetMap;
using Content.Shared.Mobs;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.WarpMap;

[Serializable, NetSerializable]
public enum WarpMapLayer : byte
{
    Space,
    Orbit,
    Air,
    Surface,
    Cave,
}

[Serializable, NetSerializable]
public enum WarpMapPlaceKind : byte
{
    Station,
    Site,
    Ship,
    Point,
}

[Serializable, NetSerializable]
public readonly record struct WarpMapWorld(NetEntity Map, NetEntity? Planet, string Group, string Name, WarpMapLayer Layer);

[Serializable, NetSerializable]
public readonly record struct WarpMapPlace(
    NetEntity Map,
    NetEntity? Entity,
    string Name,
    Vector2 Position,
    float Side,
    Color Color,
    WarpMapPlaceKind Kind);

[Serializable, NetSerializable]
public readonly record struct WarpMapPerson(
    NetEntity Entity,
    NetEntity Map,
    string Name,
    string Place,
    Vector2 Position,
    MobState State,
    bool Flying);

[Serializable, NetSerializable]
public sealed class WarpMapWorldsMessage(List<WarpMapWorld> worlds, List<WarpMapPlace> places) : BoundUserInterfaceMessage
{
    public readonly List<WarpMapWorld> Worlds = worlds;
    public readonly List<WarpMapPlace> Places = places;
}

[Serializable, NetSerializable]
public sealed class WarpMapPeopleMessage(
    List<WarpMapPerson> people,
    NetEntity map,
    Vector2 position,
    bool back,
    TimeSpan ready) : BoundUserInterfaceMessage
{
    public readonly List<WarpMapPerson> People = people;
    public readonly NetEntity Map = map;
    public readonly Vector2 Position = position;
    public readonly bool Back = back;
    public readonly TimeSpan Ready = ready;
}

[Serializable, NetSerializable]
public sealed class WarpMapPlanetMessage(
    NetEntity planet,
    Vector2 centre,
    float radius,
    float roadWidth,
    WGPlanetMapTerrain? terrain,
    List<WGPlanetMapLine> lines) : BoundUserInterfaceMessage
{
    public readonly NetEntity Planet = planet;
    public readonly Vector2 Centre = centre;
    public readonly float Radius = radius;
    public readonly float RoadWidth = roadWidth;
    public readonly WGPlanetMapTerrain? Terrain = terrain;
    public readonly List<WGPlanetMapLine> Lines = lines;
}

[Serializable, NetSerializable]
public sealed class WarpMapPlanetRequestMessage(NetEntity planet) : BoundUserInterfaceMessage
{
    public readonly NetEntity Planet = planet;
}

[Serializable, NetSerializable]
public sealed class WarpMapPointMessage(NetEntity map, Vector2 position) : BoundUserInterfaceMessage
{
    public readonly NetEntity Map = map;
    public readonly Vector2 Position = position;
}

[Serializable, NetSerializable]
public sealed class WarpMapEntityMessage(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class WarpMapBackMessage : BoundUserInterfaceMessage;
