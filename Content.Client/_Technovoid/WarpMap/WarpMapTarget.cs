using System.Numerics;

namespace Content.Client._Technovoid.WarpMap;

public readonly record struct WarpMapTarget(NetEntity Map, Vector2 Position, string Label, NetEntity? Entity);
