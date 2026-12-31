using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Technovoid.Leash;

[RegisterComponent]
public sealed partial class TechnovoidCollarComponent : Component;

[RegisterComponent]
public sealed partial class TechnovoidLeashComponent : Component
{
    [DataField(required: true)]
    public SpriteSpecifier.Rsi Line = default!;

    [DataField]
    public List<float> Lengths = new() { 1.5f, 3f, 5f };

    [DataField]
    public int Chosen = 1;

    [DataField]
    public float Slack = 3f;

    [DataField]
    public TimeSpan ClipTime = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan FreeTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan TieTime = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan TugGap = TimeSpan.FromSeconds(1.5);

    [DataField]
    public float TugSpeed = 6f;

    [DataField]
    public float TiedReach = 1.5f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/Handcuffs/cuff_end.ogg", AudioParams.Default.WithVolume(-6f));

    [ViewVariables]
    public EntityUid? Wearer;

    [ViewVariables]
    public EntityUid Holder;

    [ViewVariables]
    public TimeSpan Watch;

    [ViewVariables]
    public TimeSpan NextTug;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidLeashLineComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public SpriteSpecifier.Rsi Line = default!;

    [DataField, AutoNetworkedField]
    public NetEntity Target;

    [DataField, AutoNetworkedField]
    public float Length;
}

[RegisterComponent]
public sealed partial class TechnovoidLeashedComponent : Component
{
    [ViewVariables]
    public EntityUid Leash;
}

[Serializable, NetSerializable]
public sealed partial class LeashClipDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class LeashTieDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class LeashFreeDoAfterEvent : SimpleDoAfterEvent;
