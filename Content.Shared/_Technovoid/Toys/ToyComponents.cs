using Content.Shared._LuaM.RpPanel;
using Content.Shared.Chat.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Toys;

public enum ToyUse : byte
{
    Touch,
    Hold,
    Attach,
    Equip,
    Cuff,
    Remote,
}

[RegisterComponent]
public sealed partial class TechnovoidToyComponent : Component
{
    [DataField(required: true)]
    public List<ProtoId<RpInteractionPrototype>> Actions = new();

    [DataField]
    public ToyUse Use;

    [DataField]
    public string Slot = string.Empty;

    [DataField]
    public TimeSpan AttachTime = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan Shiver;

    [DataField]
    public ProtoId<EmotePrototype>? Emote;

    [DataField]
    public float UserHeat;

    [ViewVariables]
    public int Chosen;
}

[DataDefinition]
public sealed partial class ToyMode
{
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public string Lines = string.Empty;

    [DataField]
    public float Heat = 3f;

    [DataField]
    public bool Wave;

    [DataField]
    public float Volume = -8f;

    [DataField]
    public float Pitch = 1f;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidVibratorComponent : Component
{
    [DataField(required: true)]
    public List<ToyMode> Modes = new();

    [DataField]
    public bool Handheld;

    [DataField]
    public TimeSpan Gap = TimeSpan.FromSeconds(4);

    [DataField]
    public float Reach = 1.5f;

    [DataField]
    public float RemoteReach = 10f;

    [DataField]
    public float Heard = 5f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/buzz_loop.ogg");

    [ViewVariables, AutoNetworkedField]
    public int Mode;

    [ViewVariables]
    public bool Private;

    [ViewVariables]
    public EntityUid? Contact;

    [ViewVariables]
    public EntityUid? Controller;

    [ViewVariables]
    public EntityUid? Stream;

    [ViewVariables]
    public TimeSpan Next;

    [ViewVariables]
    public bool Crest;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidToyRemoteComponent : Component
{
    [DataField]
    public SoundSpecifier Click = new SoundPathSpecifier("/Audio/Machines/button.ogg", AudioParams.Default.WithVolume(-6f));

    [ViewVariables, AutoNetworkedField]
    public EntityUid? Linked;
}

[RegisterComponent]
public sealed partial class TechnovoidToyCuffsComponent : Component
{
    [ViewVariables]
    public EntityUid? By;
}

[RegisterComponent]
public sealed partial class TechnovoidToySuctionComponent : Component
{
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/pop.ogg", AudioParams.Default.WithVolume(-6f));

    [ViewVariables]
    public bool Stuck;
}

[RegisterComponent]
public sealed partial class TechnovoidToyWearerComponent : Component;

[RegisterComponent]
public sealed partial class TechnovoidToyAskComponent : Component
{
    [ViewVariables]
    public EntityUid Toy;

    [ViewVariables]
    public EntityUid Target;

    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public bool Private;
}

[Serializable, NetSerializable]
public sealed partial class ToyAttachDoAfterEvent : SimpleDoAfterEvent;
