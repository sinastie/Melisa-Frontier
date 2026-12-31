using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TechnovoidAmpouleLookComponent : Component
{
    [DataField, AutoNetworkedField]
    public AmpouleFill Fill = AmpouleFill.Cloudy;

    [DataField, AutoNetworkedField]
    public Color One = Color.FromHex("#8E9C82");

    [DataField, AutoNetworkedField]
    public Color Two = Color.FromHex("#B9C2A6");
}

[Serializable, NetSerializable]
public readonly record struct AmpouleLook(AmpouleFill Fill, Color One, Color Two)
{
    public static readonly string[] Coats = ["one", "two", "glass"];

    public string State(int coat)
    {
        return $"{Fill.ToString().ToLowerInvariant()}-{Coats[coat]}";
    }

    public Color Paint(int coat)
    {
        return coat switch
        {
            0 => One,
            1 => Two,
            _ => Color.White,
        };
    }
}

[Serializable, NetSerializable]
public enum AmpouleFill : byte
{
    Cloudy,
    Milk,
    Thin,
    Layers,
    Gel,
    Swirl,
    Bubbles,
    Crystals,
    Rings,
    Smoke,
    Ripple,
    Threads,
    Spores,
    Specks,
    Flakes,
    Thick,
    Slosh,
    Orbs,
}
