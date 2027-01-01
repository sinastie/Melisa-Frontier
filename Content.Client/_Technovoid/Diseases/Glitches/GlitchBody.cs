using System.Numerics;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class GlitchBody(EntityUid? uid, EntityUid grid, Vector2 spot, string label)
{
    public readonly EntityUid? Uid = uid;
    public readonly EntityUid Grid = grid;
    public readonly string Label = label;
    public Vector2 Spot = spot;
    public List<Vector2> Route = new();
    public float Speed = 2.5f;
    public float Walked;
    public bool Loud;
}
