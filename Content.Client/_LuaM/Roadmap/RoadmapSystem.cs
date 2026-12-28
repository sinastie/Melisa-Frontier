using Content.Shared._LuaM.Roadmap;

namespace Content.Client._LuaM.Roadmap;

public sealed class RoadmapSystem : EntitySystem
{
    public List<RoadmapItem> Items { get; private set; } = new();

    public event Action? OnChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoadmapEvent>(OnRoadmap);
    }

    public void Save(RoadmapItem item) => RaiseNetworkEvent(new RoadmapSaveEvent(item));

    public void Move(int id, bool up) => RaiseNetworkEvent(new RoadmapMoveEvent(id, up));

    public void Delete(int id) => RaiseNetworkEvent(new RoadmapDeleteEvent(id));

    public void Reset() => RaiseNetworkEvent(new RoadmapResetEvent());

    private void OnRoadmap(RoadmapEvent args)
    {
        Items = args.Items;
        OnChanged?.Invoke();
    }
}
