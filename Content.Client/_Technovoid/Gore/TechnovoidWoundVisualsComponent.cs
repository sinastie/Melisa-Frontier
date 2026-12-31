using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._Technovoid.Gore;

[RegisterComponent]
public sealed partial class TechnovoidWoundVisualsComponent : Component
{
    public readonly GoreShape?[] Shapes = new GoreShape?[4];
    public readonly Dictionary<int, TimeSpan> Born = new();
    public OwnedTexture? Map;
    public int Look;
    public bool Stale = true;
    public TimeSpan NextBake;
    public TimeSpan NextLook;
    public TimeSpan Torn;
}
