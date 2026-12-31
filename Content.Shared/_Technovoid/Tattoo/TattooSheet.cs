using Content.Shared.Humanoid;

namespace Content.Shared._Technovoid.Tattoo;

public sealed class TattooSheet(int grid)
{
    public const int ToneBits = 4;
    public const int Tones = 1 << ToneBits;

    public readonly int Grid = grid;
    public readonly List<Color> Inks = new();
    public readonly Dictionary<(HumanoidVisualLayers Layer, TattooSide Side), byte[]> Faces = new();

    public byte[] Face(HumanoidVisualLayers layer, TattooSide side)
    {
        if (Faces.TryGetValue((layer, side), out var face))
            return face;
        face = new byte[Grid * Grid];
        Faces[(layer, side)] = face;
        return face;
    }

    public static byte Cell(int ink, float density)
    {
        var tone = Math.Clamp((int) MathF.Round(density * Tones) - 1, 0, Tones - 1);
        return (byte) (ink << ToneBits | tone);
    }

    public static int InkOf(byte cell) => cell >> ToneBits;

    public static float DensityOf(byte cell) => ((cell & Tones - 1) + 1f) / Tones;

    public TattooSheet Copy()
    {
        var copy = new TattooSheet(Grid);
        copy.Inks.AddRange(Inks);
        foreach (var (key, face) in Faces)
            copy.Faces[key] = (byte[]) face.Clone();
        return copy;
    }
}
