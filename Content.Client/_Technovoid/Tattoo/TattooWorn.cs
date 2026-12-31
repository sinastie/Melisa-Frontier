using System.Numerics;
using Content.Shared.Humanoid;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Tattoo;

public sealed class TattooWorn(string ink, bool live) : IDisposable
{
    public readonly string Ink = ink;
    public readonly bool Live = live;
    public readonly Dictionary<HumanoidVisualLayers, TattooPlate> Plates = new();

    public void Dispose()
    {
        foreach (var plate in Plates.Values)
            plate.Dispose();
        Plates.Clear();
    }
}

public sealed class TattooPlate(OwnedTexture map, Vector4 box) : IDisposable
{
    public readonly OwnedTexture Map = map;
    public readonly Vector4 Box = box;
    public RSI? Rsi;
    public RSI.StateId State;
    public Vector2 Offset;

    public void Dispose() => Map.Dispose();
}
