using Content.Shared._Technovoid.Diseases;

namespace Content.Server._Technovoid.Diseases;

[RegisterComponent]
public sealed partial class TechnovoidStrainGridComponent : Component
{
    [ViewVariables]
    public TechnovoidStrainPrototype Strain = default!;

    [ViewVariables]
    public readonly Dictionary<Vector2i, StrainCell> Cells = new();

    [ViewVariables]
    public readonly Dictionary<Vector2i, TimeSpan> Scars = new();

    [ViewVariables]
    public EntityUid? Source;

    [ViewVariables]
    public TimeSpan Started;

    [ViewVariables]
    public TimeSpan NextSmell;

    [ViewVariables]
    public TimeSpan? DarkSince;

    [ViewVariables]
    public float Boost = 1f;

    [ViewVariables]
    public float Dying;

    [ViewVariables]
    public bool Withering;

    [ViewVariables]
    public bool Frozen;

    [ViewVariables]
    public bool Forced;

    [ViewVariables]
    public int Cap;

    [ViewVariables]
    public string By = string.Empty;
}

[RegisterComponent]
public sealed partial class TechnovoidWornGridComponent : Component
{
    [ViewVariables]
    public int Holes;

    [ViewVariables]
    public TimeSpan CleanUntil;
}

[RegisterComponent]
public sealed partial class TechnovoidStrainSourceComponent : Component;

public sealed class StrainCell(EntityUid uid, Vector2i? parent, bool wall)
{
    public readonly EntityUid Uid = uid;
    public readonly bool Wall = wall;
    public readonly float Fate = Random.Shared.NextSingle();
    public Vector2i? Parent = parent;
    public float Growth = 0.05f;
    public float Age;
    public float Fire;
    public bool Cracked;
    public bool Holed;
}
