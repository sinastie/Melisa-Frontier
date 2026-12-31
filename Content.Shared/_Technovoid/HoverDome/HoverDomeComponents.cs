using System.Numerics;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.HoverDome;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class HoverDomeComponent : Component
{
    public const string Cabin = "hover_dome";

    [DataField(required: true)]
    public EventUplink Role;

    [DataField, AutoNetworkedField]
    public float Speed = 5f;

    [DataField, AutoNetworkedField]
    public float Boost = 1.8f;

    [DataField, AutoNetworkedField]
    public float Softness = 0.3f;

    [DataField, AutoNetworkedField]
    public float Dash = 5f;

    [DataField, AutoNetworkedField]
    public int Tint;

    [DataField, AutoNetworkedField]
    public float Density = 0.8f;

    [DataField, AutoNetworkedField]
    public bool Gloss = true;

    [DataField, AutoNetworkedField]
    public bool Light = true;

    [DataField, AutoNetworkedField]
    public float Reach = 8f;

    [ViewVariables, AutoNetworkedField]
    public EntityUid? Pilot;

    [ViewVariables, AutoNetworkedField]
    public EntityUid? Patient;

    [ViewVariables, AutoNetworkedField]
    public bool Vacuum;

    [ViewVariables, AutoNetworkedField]
    public Vector2 DashVelocity;

    [ViewVariables, AutoNetworkedField]
    public TimeSpan DashEnd;

    [ViewVariables]
    public TimeSpan NextHit;

    [DataField]
    public List<EntProtoId> Actions = new();

    [ViewVariables]
    public List<EntityUid?> Given = new();

    [DataField]
    public SoundSpecifier BoardSound = new SoundPathSpecifier("/Audio/Machines/windoor_open.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier HitSound = new SoundPathSpecifier("/Audio/Effects/glass_knock.ogg", AudioParams.Default.WithVolume(-6f));

    [DataField]
    public SoundSpecifier DashSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithVolume(-3f));
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HoverDomeRiderComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Dome;

    [ViewVariables, AutoNetworkedField]
    public bool Patient;
}

public static class HoverDomeLimits
{
    public const float MinSpeed = 2f;
    public const float MaxSpeed = 12f;
    public const float MinBoost = 1f;
    public const float MaxBoost = 3f;
    public const float MinDash = 2f;
    public const float MaxDash = 8f;
    public const float MinDensity = 0.2f;
    public const float MinReach = 3f;
    public const float MaxReach = 14f;
    public const float TopSpeed = 22f;

    public static readonly Color[] Tints =
    [
        Color.FromHex("#7FD1C7"),
        Color.FromHex("#FF8A7C"),
        Color.FromHex("#8FB2FF"),
        Color.FromHex("#FFD27A"),
        Color.FromHex("#C79BFF"),
        Color.FromHex("#E8F2F4"),
    ];
}

[Serializable, NetSerializable]
public readonly record struct HoverDomeSettings(
    float Speed,
    float Boost,
    float Softness,
    float Dash,
    int Tint,
    float Density,
    bool Gloss,
    bool Light,
    float Reach);

[Serializable, NetSerializable]
public enum HoverDomeUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class HoverDomeSettingsMessage(HoverDomeSettings settings) : BoundUserInterfaceMessage
{
    public readonly HoverDomeSettings Settings = settings;
}

[Serializable, NetSerializable]
public sealed class HoverDomeMapMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class HoverDomeFoldMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class HoverDomeHitEvent(NetEntity dome, Vector2 side) : EntityEventArgs
{
    public readonly NetEntity Dome = dome;
    public readonly Vector2 Side = side;
}

public sealed partial class HoverDomeExitEvent : InstantActionEvent;

public sealed partial class HoverDomePanelEvent : InstantActionEvent;

public sealed partial class HoverDomeDashEvent : InstantActionEvent;

public sealed partial class HoverDomeMapEvent : InstantActionEvent;

public sealed partial class HoverDomeLightEvent : InstantActionEvent;

public sealed partial class HoverDomePatientEvent : InstantActionEvent;
