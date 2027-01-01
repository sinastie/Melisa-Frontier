using Content.Shared._Technovoid.Diseases;

namespace Content.Server._Technovoid.Diseases;

[RegisterComponent]
public sealed partial class TechnovoidStrainGridComponent : Component
{
    [ViewVariables]
    public readonly List<StrainColony> Colonies = new();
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

public sealed class StrainColony(TechnovoidStrainPrototype strain)
{
    public readonly TechnovoidStrainPrototype Strain = strain;
    public readonly Dictionary<Vector2i, StrainCell> Cells = new();
    public readonly Dictionary<Vector2i, TimeSpan> Scars = new();
    public readonly Dictionary<EntityUid, TimeSpan> Soles = new();
    public readonly Dictionary<EntityUid, TimeSpan> Soaked = new();
    public readonly Dictionary<EntityUid, TimeSpan> Jammed = new();
    public readonly HashSet<EntityUid> Swapped = new();
    public readonly HashSet<EntityUid> Dimmed = new();
    public readonly HashSet<EntityUid> Brood = new();
    public readonly int Seed = Random.Shared.Next();
    public EntityUid? Source;
    public TimeSpan Started;
    public TimeSpan NextSmell;
    public TimeSpan? DarkSince;
    public TimeSpan NextDeed;
    public TimeSpan QuietUntil;
    public TimeSpan HelmUntil;
    public EntityUid? Helm;
    public int Rams;
    public bool Gasping;
    public float Drain;
    public int Melted;
    public float Boost = 1f;
    public float Dying;
    public bool Withering;
    public bool Frozen;
    public bool Forced;
    public int Cap;
    public string By = string.Empty;
}

public sealed class StrainCell(EntityUid uid, Vector2i? parent, bool wall, float limit)
{
    public readonly EntityUid Uid = uid;
    public readonly bool Wall = wall;
    public readonly float Fate = Random.Shared.NextSingle();
    public Vector2i? Parent = parent;
    public float Limit = limit;
    public float Growth = 0.05f;
    public float Age;
    public float Fire;
    public float Surface;
    public float Wait;
    public float Parch;
    public TimeSpan Charred;
    public bool Cracked;
    public bool Holed;

    public bool Ripe => Growth >= Limit;
    public bool Weak => Fate < 0.66f;
}
