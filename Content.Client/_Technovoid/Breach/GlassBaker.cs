using System.Numerics;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Breach;

public sealed class GlassBaker : BreachCanvas
{
    private const int MaxImpacts = 4;
    private static readonly Vector3 Line = new(190f, 210f, 217f);
    private static readonly Vector3 LitEdge = new(196f, 216f, 223f);
    private static readonly Vector3 DimEdge = new(116f, 140f, 150f);

    private readonly bool[] _gone = new bool[Side * Side];
    private readonly float[] _lines = new float[Side * Side];

    public void Crack(int seed, float level)
    {
        Begin();
        var random = new System.Random(seed);
        var count = Math.Clamp((int) MathF.Ceiling(level * MaxImpacts), 1, MaxImpacts);
        for (var i = 0; i < count; i++)
        {
            var spot = new Vector2(7f + random.NextSingle() * 18f, 7f + random.NextSingle() * 18f);
            var share = random.NextSingle();
            var hole = level > 0.5f && i % 2 == 0 ? 1.6f + level * 4f * (0.7f + share * 0.6f) : 0.6f;
            Impact(new System.Random(seed * 31 + i), spot, hole, 5f + level * 11f);
        }

        End();
    }

    public void Remnant(int seed)
    {
        Begin();
        var random = new System.Random(seed);
        var middle = new Vector2(12f + random.NextSingle() * 8f, 12f + random.NextSingle() * 8f);
        Impact(random, middle, 15f + random.NextSingle() * 7f, 7f);
        for (var i = 0; i < 4; i++)
        {
            if (random.NextSingle() > 0.55f)
                continue;

            var corner = new Vector2((i & 1) == 0 ? 4f : 28f, i < 2 ? 4f : 28f);
            var shift = new Vector2(random.NextSingle() * 4f - 2f, random.NextSingle() * 4f - 2f);
            Impact(random, corner + shift, 3f + random.NextSingle() * 5f, 5f);
        }

        End();
    }

    private void Begin()
    {
        Clean();
        Array.Clear(_gone);
        Array.Clear(_lines);
    }

    private void Impact(System.Random random, Vector2 center, float hole, float reach)
    {
        var count = 5 + random.Next(4);
        var outline = new Vector2[count * 2];
        var spokes = new Vector2[count];
        var angle = random.NextSingle() * MathF.Tau;
        for (var i = 0; i < count; i++)
        {
            angle += MathF.Tau / count * (0.65f + random.NextSingle() * 0.7f);
            var far = hole * (0.85f + random.NextSingle() * 0.55f);
            outline[i * 2] = center + Way(angle) * far;
            var between = angle + MathF.Tau / count * (0.35f + random.NextSingle() * 0.3f);
            outline[i * 2 + 1] = center + Way(between) * hole * (0.42f + random.NextSingle() * 0.3f);
            var bend = far + reach * (0.35f + random.NextSingle() * 0.4f);
            var tip = reach * (0.3f + random.NextSingle() * 0.5f);
            var knee = center + Way(angle) * bend;
            Segment(outline[i * 2], knee, 1f);
            Segment(knee, knee + Way(angle + (random.NextSingle() - 0.5f) * 0.5f) * tip, 0.7f);
            spokes[i] = knee;
        }

        if (hole > 1.5f)
            Fill(outline, (x, y) => _gone[y * Side + x] = true);

        for (var i = 0; i < count; i++)
        {
            var next = spokes[(i + 1) % count];
            if (random.NextSingle() < 0.5f && Vector2.Distance(spokes[i], next) < reach * 1.5f + 3f)
                Segment(spokes[i], next, 0.6f);
        }
    }

    private static Vector2 Way(float angle)
    {
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    private void Segment(Vector2 from, Vector2 to, float strength)
    {
        var steps = Math.Max(1, (int) MathF.Ceiling(MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y))));
        for (var i = 0; i <= steps; i++)
        {
            var part = i / (float) steps;
            var spot = Vector2.Lerp(from, to, part);
            var x = (int) MathF.Floor(spot.X);
            var y = (int) MathF.Floor(spot.Y);
            if (x < 0 || y < 0 || x >= Side || y >= Side)
                continue;

            ref var line = ref _lines[y * Side + x];
            line = MathF.Max(line, strength * (1f - 0.55f * part));
        }
    }

    private bool Gone(int x, int y)
    {
        return x >= 0 && y >= 0 && x < Side && y < Side && _gone[y * Side + x];
    }

    private void End()
    {
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var index = y * Side + x;
                if (_gone[index])
                    Cut[index] = new Rgba32(255, 255, 255, 255);
                else if (Gone(x + 1, y) || Gone(x, y + 1))
                    Paint(x, y, LitEdge, 0.75f);
                else if (Gone(x - 1, y) || Gone(x, y - 1))
                    Paint(x, y, DimEdge, 0.75f);
                else if (_lines[index] > 0f)
                    Paint(x, y, Line, 0.2f + _lines[index] * 0.42f);
            }
        }

        Finish(false);
    }
}
