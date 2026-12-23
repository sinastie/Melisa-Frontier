using Content.Shared._LuaM.RpPanel;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.RpPanel;

public sealed class RpWheelItem(string name, Texture icon, string? category, List<RpInteraction> actions, EntityUid? spot = null)
{
    public string Name { get; } = name;
    public Texture Icon { get; } = icon;
    public string? Category { get; } = category;
    public EntityUid? Spot { get; } = spot;
    public List<RpInteraction> Actions { get; } = actions;
    public RpWheelLabel? Label { get; set; }
    public bool Ready { get; set; }

    public bool Folder => Category != null || Spot != null;
}
