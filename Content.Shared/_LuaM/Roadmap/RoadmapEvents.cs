using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.Roadmap;

[Serializable, NetSerializable]
public sealed class RoadmapItem
{
    public const int MaxItems = 100;
    public const int MaxNameLength = 80;
    public const int MaxDescriptionLength = 300;

    public int Id;
    public RoadmapStage Stage;
    public string Name = string.Empty;
    public string Description = string.Empty;
}

[Serializable, NetSerializable]
public sealed class RoadmapEvent(List<RoadmapItem> items) : EntityEventArgs
{
    public readonly List<RoadmapItem> Items = items;
}

[Serializable, NetSerializable]
public sealed class RoadmapSaveEvent(RoadmapItem item) : EntityEventArgs
{
    public readonly RoadmapItem Item = item;
}

[Serializable, NetSerializable]
public sealed class RoadmapMoveEvent(int id, bool up) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly bool Up = up;
}

[Serializable, NetSerializable]
public sealed class RoadmapDeleteEvent(int id) : EntityEventArgs
{
    public readonly int Id = id;
}

[Serializable, NetSerializable]
public sealed class RoadmapResetEvent : EntityEventArgs;
