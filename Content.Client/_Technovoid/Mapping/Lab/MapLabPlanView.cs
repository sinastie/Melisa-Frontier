using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Mapping.Lab;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabPlanView : Control
{
    private const int Batch = 3000;
    private const float Mesh = 10f;
    private const float Padding = 6f;
    private const float Largest = 6f;
    private static readonly Color Back = Color.FromHex("#0A1112");
    private static readonly Color MeshColor = Color.FromHex("#7FD1C7").WithAlpha(0.07f);
    private static readonly Color[] Colors =
    {
        Color.Transparent,
        Color.FromHex("#2C4B47"),
        Color.FromHex("#1C312F"),
        Color.FromHex("#4A7D77"),
        Color.FromHex("#E3B341"),
        Color.FromHex("#5FA8D3"),
        Color.FromHex("#8ADBD1"),
    };

    private readonly Func<MapLabPlan?> _find;
    private readonly List<(Color Color, List<Vector2> Points)> _batches = new();
    private MapLabPlan? _drawn;
    private Vector2i _size;

    public MapLabPlanView(Func<MapLabPlan?> find)
    {
        _find = find;
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, Back);
        var step = Mesh * UIScale;
        for (var x = PixelSize.X / 2f % step; x < PixelSize.X; x += step)
            handle.DrawRect(new UIBox2(MathF.Floor(x), 0, MathF.Floor(x) + 1, PixelSize.Y), MeshColor);

        for (var y = PixelSize.Y / 2f % step; y < PixelSize.Y; y += step)
            handle.DrawRect(new UIBox2(0, MathF.Floor(y), PixelSize.X, MathF.Floor(y) + 1), MeshColor);

        var plan = _find();
        if (plan != _drawn || _size != PixelSize)
            Build(plan);

        foreach (var (color, points) in _batches)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, points, StyleBoxHud.Flat(color));
    }

    private void Build(MapLabPlan? plan)
    {
        _drawn = plan;
        _size = PixelSize;
        _batches.Clear();
        if (plan == null || plan.Size.X <= 0 || plan.Size.Y <= 0)
            return;

        var turned = plan.Size.Y > plan.Size.X * 1.15f && PixelSize.X > PixelSize.Y;
        var size = turned ? new Vector2i(plan.Size.Y, plan.Size.X) : plan.Size;
        var room = (Vector2) PixelSize - new Vector2(Padding * 2 * UIScale);
        var scale = MathF.Min(MathF.Min(room.X / size.X, room.Y / size.Y), Largest * UIScale);
        if (scale <= 0)
            return;

        var origin = ((Vector2) PixelSize - (Vector2) size * scale) / 2f;
        for (var kind = 1; kind < Colors.Length; kind++)
        {
            var points = new List<Vector2>();
            for (var y = 0; y < size.Y; y++)
            {
                for (var x = 0; x < size.X; x++)
                {
                    if (Cell(plan, turned, size, x, y) != kind)
                        continue;

                    var start = x;
                    while (x + 1 < size.X && Cell(plan, turned, size, x + 1, y) == kind)
                        x++;

                    if (points.Count >= Batch)
                    {
                        _batches.Add((Colors[kind], points));
                        points = new List<Vector2>();
                    }

                    Quad(points, origin + new Vector2(start, y) * scale, origin + new Vector2(x + 1, y + 1) * scale);
                }
            }

            if (points.Count > 0)
                _batches.Add((Colors[kind], points));
        }
    }

    private static int Cell(MapLabPlan plan, bool turned, Vector2i size, int x, int y)
    {
        var index = turned ? x * plan.Size.X + y : (size.Y - 1 - y) * plan.Size.X + x;
        return index < plan.Cells.Length ? plan.Cells[index] : 0;
    }

    private static void Quad(List<Vector2> points, Vector2 low, Vector2 high)
    {
        points.Add(low);
        points.Add(new Vector2(high.X, low.Y));
        points.Add(high);
        points.Add(low);
        points.Add(high);
        points.Add(new Vector2(low.X, high.Y));
    }
}
