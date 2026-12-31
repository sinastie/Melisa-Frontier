using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Fluids.Liquid;

public enum LiquidCell : byte
{
    Space,
    Floor,
    Solid,
}

public readonly record struct LiquidMaterial(Vector3 Color, float Density, float Film, float Fizz, float Drying, bool Blood = false);

public readonly record struct LiquidSpot(EntityUid Frame, Vector2i Tile);

public readonly record struct LiquidSource(EntityUid Frame, Vector2 Position, Vector2 Velocity, float Raise, LiquidMaterial Material);

public readonly record struct LiquidMask(Texture Texture, UIBox2 Region, Box2 Area, Matrix3x2 Matrix, Vector2 Center);

public struct LiquidDrop
{
    public EntityUid Frame;
    public Vector2 Position;
    public Vector2 Velocity;
    public float Height;
    public float Lift;
    public float Size;
    public float Adrift;
    public LiquidMaterial Material;
}

public readonly record struct LiquidStroke(Vector2 Position, Vector2 Normal, float Width, float Ink, float Along);

public struct LiquidRipple
{
    public EntityUid Frame;
    public Vector2 Position;
    public float Age;
    public float Power;
}

public struct LiquidArtery
{
    public EntityUid Target;
    public LiquidMaterial Material;
    public float Heading;
    public float Power;
    public float Left;
    public float Next;
}

public sealed class LiquidStain
{
    public EntityUid Frame;
    public Vector2 Position;
    public Vector2 Axis;
    public Vector2 Face;
    public float Depth;
    public float Lift;
    public LiquidMaterial Material;
    public float Age;
    public float Life;
    public float Time;
    public float Faint;
    public bool Wall;
    public bool Track;
    public Vector3[] Blobs = new Vector3[4];
    public int Count;
    public Vector4[] Drips = new Vector4[2];
    public int DripCount;
    public LiquidStroke[] Strokes = Array.Empty<LiquidStroke>();
    public int StrokeCount;
    public uint Serial;

    public void Add(float x, float y, float size)
    {
        if (Count == Blobs.Length)
            Array.Resize(ref Blobs, Count * 2);

        Blobs[Count++] = new Vector3(x, y, size);
    }

    public void AddStroke(in LiquidStroke stroke)
    {
        if (StrokeCount == Strokes.Length)
            Array.Resize(ref Strokes, Math.Max(6, StrokeCount * 2));

        Strokes[StrokeCount++] = stroke;
    }

    public void AddDrip(float side, float length, float speed, float size)
    {
        if (DripCount < Drips.Length)
            Drips[DripCount++] = new Vector4(side, length, speed, size);
    }
}

public sealed class LiquidPool
{
    public const int LobeCount = 9;
    public const int BeadCount = 5;

    public EntityUid Frame;
    public Vector2i Tile;
    public Vector2 Origin;
    public Vector2 Position;
    public LiquidMaterial Material;
    public float Volume;
    public float Held;
    public float Shown;
    public float Fade = 1f;
    public float Dry;
    public float Radius;
    public string Solution = string.Empty;
    public Color Fallback;
    public float NextLook;
    public int Reagents;
    public float Blood;
    public uint Seed;
    public bool Placed;
    public bool Active;
    public bool Gone;
    public readonly Vector4[] Lobes = new Vector4[LobeCount];
    public readonly Vector4[] Beads = new Vector4[BeadCount];
}

public sealed class LiquidWalker
{
    public EntityUid Frame;
    public Vector2 Last;
    public Vector2 Velocity;
    public LiquidMaterial Soaked;
    public float Wet;
    public float Distance;
    public float NextDrip;
    public float NextBeat;
    public float Heading;
    public float Along;
    public float Run;
    public float Idle;
    public uint Seed;
    public Vector2 Normal;
    public LiquidStain? Trail;
    public uint TrailSerial;
    public bool Left;
    public uint Seen;
}
