using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed class LiquidView : IDisposable
{
    public const int FieldCount = 3;

    public readonly IRenderTexture?[] Fields = new IRenderTexture?[FieldCount];
    public readonly Dictionary<EntityUid, LiquidLayer> Layers = new();

    public void Dispose()
    {
        foreach (var field in Fields)
            field?.Dispose();

        foreach (var layer in Layers.Values)
            layer.Surface?.Dispose();

        Layers.Clear();
    }
}

public sealed class LiquidLayer
{
    public IRenderTexture? Surface;
    public Box2i Region;
    public float Texel;
    public float Painted = float.MinValue;
    public float Seen;
    public readonly LiquidBatch Tiles = new();
    public readonly List<Vector2i> Wet = new();

    public Vector2 Origin => new(Region.Left, Region.Bottom);
}
