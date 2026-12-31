using Robust.Shared.Audio;

namespace Content.Server._Technovoid.Economy;

[RegisterComponent]
public sealed partial class EnergyConverterComponent : Component
{
    [DataField]
    public string Slot = "cell";

    [DataField(required: true)]
    public float Load;

    [DataField(required: true)]
    public float Efficiency;

    [DataField]
    public bool UsesPlatform;

    [DataField]
    public float HeatShare = 0.15f;

    [DataField]
    public float MaxTemperature = 323.15f;

    [DataField]
    public float MinPressure = 40f;

    [DataField]
    public SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_up.ogg");

    [DataField]
    public SoundSpecifier StopSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_down.ogg");

    [ViewVariables]
    public bool On;

    [ViewVariables]
    public EntityUid? Platform;

    [ViewVariables]
    public float Buffer;

    [ViewVariables]
    public float Received;

    [ViewVariables]
    public float Rejected;
}
