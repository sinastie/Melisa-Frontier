using System.Numerics;
using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public readonly record struct TattooSpeck(Color? Ink, float Tone);

public readonly record struct TattooDrop(int X, int Y, TattooSpeck Speck);

public sealed class TattooPicture(int width, int height, TattooSpeck[] specks)
{
    private const int FewestProbes = 4;
    private const int MostProbes = 8;
    private const float ProbesPerSpeck = 3f;
    private const float Contrast = 0.9f;
    private const float Threshold = 0.49f;

    private (Vector2 Shift, float Zoom, int Turn, bool Flip)? _traced;
    private List<TattooDrop> _drops = new();

    public readonly int Width = width;
    public readonly int Height = height;

    public static TattooPicture Read(IReadOnlyList<string> rows)
    {
        var width = rows[0].Length;
        var specks = new TattooSpeck[width * rows.Count];
        for (var i = 0; i < specks.Length; i++)
            specks[i] = new TattooSpeck(null, TattooTone.Of(rows[i / width][i % width]));
        return new TattooPicture(width, rows.Count, specks);
    }

    public List<TattooDrop> Trace(Vector2 shift, float zoom, int turn, bool flip)
    {
        if (_traced == (shift, zoom, turn, flip))
            return _drops;
        _traced = (shift, zoom, turn, flip);
        return _drops = Probe(shift, zoom, turn, flip);
    }

    private List<TattooDrop> Probe(Vector2 shift, float zoom, int turn, bool flip)
    {
        var reach = (int) MathF.Ceiling(MathF.Sqrt(Width * Width + Height * Height) * zoom / 2f) + 1;
        var probes = Math.Clamp((int) MathF.Ceiling(ProbesPerSpeck / zoom), FewestProbes, MostProbes);
        var span = 2 * reach + 2;
        var angle = MathHelper.DegreesToRadians((float) turn);
        var (sin, cos) = (MathF.Sin(angle), MathF.Cos(angle));
        var cover = new float[span * span];
        var found = new TattooSpeck[span * span];
        var tally = new List<(Color? Ink, int Count)>();
        for (var i = 0; i < cover.Length; i++)
        {
            var corner = new Vector2(i % span - reach, i / span - reach) - shift;
            var middle = Turned(corner + new Vector2(0.5f, 0.5f));
            if (MathF.Abs(middle.X) > Width / 2f + 1f / zoom || MathF.Abs(middle.Y) > Height / 2f + 1f / zoom)
                continue;
            var hits = 0;
            var tone = 0f;
            tally.Clear();
            for (var probe = 0; probe < probes * probes; probe++)
            {
                var at = Turned(corner + new Vector2(probe % probes + 0.5f, probe / probes + 0.5f) / probes);
                var speck = At((int) MathF.Floor((flip ? -at.X : at.X) + Width / 2f), (int) MathF.Floor(at.Y + Height / 2f));
                if (speck.Tone <= 0f)
                    continue;
                hits++;
                tone += speck.Tone;
                var known = 0;
                while (known < tally.Count && tally[known].Ink != speck.Ink)
                    known++;
                if (known == tally.Count)
                    tally.Add((speck.Ink, 1));
                else
                    tally[known] = (speck.Ink, tally[known].Count + 1);
            }
            if (hits == 0)
                continue;
            var most = tally[0];
            foreach (var entry in tally)
            {
                if (entry.Count > most.Count)
                    most = entry;
            }
            cover[i] = (float) hits / (probes * probes);
            found[i] = new TattooSpeck(most.Ink, tone / hits);
        }

        var drops = new List<TattooDrop>();
        for (var y = 1; y < span - 1; y++)
        {
            for (var x = 1; x < span - 1; x++)
            {
                var own = cover[y * span + x];
                if (own <= 0f)
                    continue;
                var around = 0f;
                for (var i = 0; i < 9; i++)
                    around += cover[(y + i / 3 - 1) * span + x + i % 3 - 1];
                if (own + Contrast * (own - around / 9f) >= Threshold)
                    drops.Add(new TattooDrop(x - reach, y - reach, found[y * span + x]));
            }
        }
        return drops;

        Vector2 Turned(Vector2 at) => new Vector2(at.X * cos + at.Y * sin, -at.X * sin + at.Y * cos) / zoom;
    }

    private TattooSpeck At(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? default : specks[y * Width + x];
}
