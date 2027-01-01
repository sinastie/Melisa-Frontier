using System.Numerics;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class GlitchGround
{
    private const float Girth = 0.3f;
    private static readonly Vector2i[] Ways = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    public readonly HashSet<Vector2i> Cells = new();

    public static IReadOnlyList<Vector2i> Steps => Ways;

    public static Vector2 Middle(Vector2i cell)
    {
        return cell + new Vector2(0.5f, 0.5f);
    }

    public static Vector2i Cell(Vector2 spot)
    {
        return new Vector2i((int) MathF.Floor(spot.X), (int) MathF.Floor(spot.Y));
    }

    public Vector2 Slide(Vector2 from, Vector2 step)
    {
        if (Fits(from + step))
            return from + step;

        var across = from + new Vector2(step.X, 0f);
        if (step.X != 0f && Fits(across))
            return across;

        var along = from + new Vector2(0f, step.Y);
        return step.Y != 0f && Fits(along) ? along : from;
    }

    public List<Vector2> Route(Vector2i from, Vector2i to)
    {
        var route = new List<Vector2>();
        var came = new Dictionary<Vector2i, Vector2i> { [from] = from };
        var edge = new Queue<Vector2i>();
        edge.Enqueue(from);
        while (edge.TryDequeue(out var cell) && cell != to)
        {
            foreach (var way in Ways)
            {
                if (Cells.Contains(cell + way) && came.TryAdd(cell + way, cell))
                    edge.Enqueue(cell + way);
            }
        }

        if (!came.ContainsKey(to))
            return route;

        var cells = new List<Vector2>();
        for (var cell = to; cell != from; cell = came[cell])
            cells.Add(Middle(cell));

        cells.Reverse();
        var spot = Middle(from);
        for (var i = 0; i < cells.Count; i++)
        {
            var last = i;
            while (last + 1 < cells.Count && IsOpen(spot, cells[last + 1]))
                last++;

            spot = cells[last];
            route.Add(spot);
            i = last;
        }

        return route;
    }

    private bool IsOpen(Vector2 from, Vector2 to)
    {
        var line = to - from;
        var steps = Math.Max(1, (int) (line.Length() * 4f));
        for (var i = 1; i <= steps; i++)
        {
            if (!Fits(from + line * i / steps))
                return false;
        }

        return true;
    }

    private bool Fits(Vector2 spot)
    {
        return Cells.Contains(Cell(spot + new Vector2(Girth, Girth)))
               && Cells.Contains(Cell(spot + new Vector2(-Girth, Girth)))
               && Cells.Contains(Cell(spot + new Vector2(Girth, -Girth)))
               && Cells.Contains(Cell(spot + new Vector2(-Girth, -Girth)));
    }
}
