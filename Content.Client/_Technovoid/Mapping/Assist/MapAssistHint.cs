using Content.Client._LuaM.UserInterface.Hud;

namespace Content.Client._Technovoid.Mapping.Assist;

public enum MapAssistMood : byte
{
    Plain,
    Good,
    Caution,
    Bad,
}

public sealed class MapAssistHint
{
    public readonly MapAssistMood Mood;
    public readonly string Title;
    public readonly string[] Lines;

    public Vector2i? Target;
    public Vector2i[] Path = Array.Empty<Vector2i>();
    public Color PathColor = HudPalette.Fg;
    public bool Zone;

    public Color Color => Mood switch
    {
        MapAssistMood.Good => HudPalette.Good,
        MapAssistMood.Caution => HudPalette.Caution,
        MapAssistMood.Bad => HudPalette.Bad,
        _ => HudPalette.BorderBright,
    };

    public MapAssistHint(MapAssistMood mood, string title, params string[] lines)
    {
        Mood = mood;
        Title = title;
        Lines = lines;
    }
}
