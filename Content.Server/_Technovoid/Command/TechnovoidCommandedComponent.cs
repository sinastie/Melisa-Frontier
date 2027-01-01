using System.Numerics;
using Content.Shared._Technovoid.Command;
using Robust.Shared.Map;

namespace Content.Server._Technovoid.Command;

[RegisterComponent, UnsavedComponent]
public sealed partial class TechnovoidCommandedComponent : Component
{
    public readonly List<CommandedTask> Queue = new();
    public readonly HashSet<EntityUid> Foes = new();
    public readonly List<(EntityUid From, EntityUid To)> Grudges = new();

    [ViewVariables]
    public CommandFire Fire = CommandFire.Free;

    [ViewVariables]
    public CommandPace Pace = CommandPace.Run;

    [ViewVariables]
    public EntityUid? Foe;

    [ViewVariables]
    public EntityUid? HitBy;

    [ViewVariables]
    public TimeSpan HitAt;

    [ViewVariables]
    public EntityCoordinates Post;

    [ViewVariables]
    public TimeSpan NextThink;

    [ViewVariables]
    public TimeSpan RetryAt;

    [ViewVariables]
    public int Blocks;

    [ViewVariables]
    public bool Borrowed;

    [ViewVariables]
    public bool Steered;

    [ViewVariables]
    public bool Melee;

    [ViewVariables]
    public bool Stand;
}

[RegisterComponent, UnsavedComponent]
public sealed partial class TechnovoidCommandWardComponent : Component
{
    [ViewVariables]
    public EntityUid? HitBy;

    [ViewVariables]
    public TimeSpan HitAt;
}

public sealed class CommandedStep(int id, CommandOrder order)
{
    public readonly int Id = id;
    public readonly CommandOrder Order = order;
    public readonly List<EntityCoordinates> Points = new();
    public EntityUid? Target;
    public EntityUid? HitBy;
    public TimeSpan HitAt;
}

public sealed class CommandedTask(CommandedStep step)
{
    public readonly CommandedStep Step = step;
    public readonly List<EntityCoordinates> Legs = new();
    public EntityCoordinates? Spot;
    public Vector2 Offset;
    public int Leg;
}
