using System.Numerics;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Technovoid.RescueCar;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RescueCarComponent : Component
{
    [DataField]
    public float Speed = 16f;

    [DataField]
    public float Boost = 40f;

    [DataField]
    public float Pull = 1.9f;

    [DataField]
    public float Turn = 3.4f;

    [DataField]
    public float DockRange = 16f;

    [DataField]
    public Vector2 Zoom = new(1.5f, 1.5f);

    [DataField]
    public SoundSpecifier BeaconSound = new SoundPathSpecifier("/Audio/Effects/Vehicle/ambulancesiren.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField, AutoNetworkedField]
    public bool Beacon;

    [ViewVariables, AutoNetworkedField]
    public bool Thrust;

    [ViewVariables]
    public EntityUid? Driver;

    [ViewVariables]
    public EntityUid? Body;

    [ViewVariables]
    public EntityUid? Port;

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public bool Held;

    [ViewVariables]
    public TimeSpan GiveUp;

    [ViewVariables]
    public TimeSpan LeaveEnd;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RescueCarDriverComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public Angle View;

    [ViewVariables, AutoNetworkedField]
    public bool Outside = true;

    [ViewVariables]
    public Angle? Shown;
}

[RegisterComponent]
public sealed partial class RescueCarBodyComponent : Component
{
    [ViewVariables]
    public int Frame = -1;
}

[RegisterComponent]
public sealed partial class RescueCarSeatComponent : Component
{
    [DataField]
    public List<EntProtoId> Actions = new();

    [ViewVariables]
    public List<EntityUid?> Given = new();
}

[RegisterComponent]
public sealed partial class RescueCarCallComponent : Component
{
    [DataField(required: true)]
    public ResPath Car;

    [DataField(required: true)]
    public EventUplink Role;

    [DataField]
    public float Room = 7f;

    [DataField]
    public float Reach = 240f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/Vehicle/ambulancesiren.ogg", AudioParams.Default.WithVolume(-6f));

    [ViewVariables]
    public EntityUid? Called;
}

public sealed partial class RescueCarDockEvent : InstantActionEvent;

public sealed partial class RescueCarViewEvent : InstantActionEvent;

public sealed partial class RescueCarRadarEvent : InstantActionEvent;

public sealed partial class RescueCarBeaconEvent : InstantActionEvent;

public sealed partial class RescueCarLightEvent : InstantActionEvent;
