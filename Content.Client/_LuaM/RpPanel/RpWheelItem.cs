using Content.Shared._LuaM.RpPanel;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.RpPanel;

public sealed class RpWheelItem(string name, Texture icon, string? category, List<RpInteraction> actions)
{
    public string Name { get; } = name;
    public Texture Icon { get; } = icon;
    public string? Category { get; } = category;
    public List<RpInteraction> Actions { get; } = actions;
    public List<string> Lines { get; set; } = new();
    public bool Ready { get; set; }
}
