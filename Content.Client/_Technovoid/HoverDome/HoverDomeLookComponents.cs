using System.Numerics;

namespace Content.Client._Technovoid.HoverDome;

[RegisterComponent]
public sealed partial class HoverDomeLookComponent : Component
{
    [ViewVariables]
    public EntityUid Glass;

    [ViewVariables]
    public float Hit;

    [ViewVariables]
    public TimeSpan NextTrace;
}

[RegisterComponent]
public sealed partial class HoverDomeSeatComponent : Component
{
    [ViewVariables]
    public Vector2 Clean;

    [ViewVariables]
    public Vector2 Written;

    [ViewVariables]
    public int Depth;
}
