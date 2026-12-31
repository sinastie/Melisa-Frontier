using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Gore;

[RegisterComponent]
public sealed partial class TechnovoidFlyingBitComponent : Component
{
    public OwnedTexture? Look;
    public Vector2 Velocity;
    public float Height;
    public float Lift;
    public float Spin;
    public Angle Turn;
    public float NextDrop;
    public bool Landed;
    public bool Drifts;
    public TimeSpan Until = TimeSpan.MaxValue;
    public string Blood = "Blood";
}
