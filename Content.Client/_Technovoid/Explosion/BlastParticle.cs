using System.Numerics;

namespace Content.Client._Technovoid.Explosion;

public enum BlastParticleKind : byte
{
    Puff,
    Spark,
    Ember,
    Chunk,
}

public struct BlastParticle
{
    public BlastParticleKind Kind;
    public Vector2 Position;
    public Vector2 Velocity;
    public Vector3 Color;
    public float Layer;
    public float Height;
    public float Lift;
    public float Drag;
    public float Age;
    public float Life;
    public float Size;
    public float Seed;
    public float Angle;
    public float Spin;
    public float Phase;
    public float Rise;
    public float Alpha;
    public float Glow;
    public float GlowLife;
    public float Hot;
    public float Trail;
    public float TrailScale;
    public float TrailClock;
}

public readonly record struct BlastLitter(Vector2 Position, Vector3 Color, float Size, float Seed, float Angle);

public sealed class BlastPool(int limit)
{
    public BlastParticle[] Items = new BlastParticle[Math.Clamp(limit / 4, 16, 128)];
    public int Count;

    public void Add(in BlastParticle particle)
    {
        if (Count >= limit)
            return;

        if (Count == Items.Length)
            Array.Resize(ref Items, Math.Min(limit, Math.Max(16, Items.Length * 2)));

        Items[Count++] = particle;
    }

    public void Release()
    {
        Items = Array.Empty<BlastParticle>();
        Count = 0;
    }

    public void SortByLayer()
    {
        Array.Sort(Items, 0, Count, Comparer<BlastParticle>.Create(static (a, b) => a.Layer.CompareTo(b.Layer)));
    }
}
