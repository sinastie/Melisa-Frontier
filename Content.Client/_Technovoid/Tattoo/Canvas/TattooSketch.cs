using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public sealed class TattooSketch(params TattooPicture[] cuts)
{
    private const float Readable = 0.95f;

    public static TattooSketch Read(TattooStampPrototype stamp)
    {
        return new TattooSketch(TattooPicture.Read(stamp.Rows), TattooPicture.Read(stamp.Small), TattooPicture.Read(stamp.Tiny));
    }

    public (TattooPicture Picture, float Zoom) Cut(float size)
    {
        if (cuts.Length == 1)
            return (cuts[0], size);
        for (var i = 0; i < cuts.Length; i++)
        {
            var zoom = size * (1 << i);
            if (zoom >= Readable)
                return (cuts[i], MathF.Max(1f, zoom));
        }
        return (cuts[^1], 1f);
    }
}
