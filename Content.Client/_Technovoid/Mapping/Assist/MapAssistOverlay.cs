using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Atmos.Components;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Assist;

public sealed class MapAssistOverlay : Overlay
{
    private const float LayerShift = 0.21875f;
    private const float Period = 0.5f;
    private const int MarkLimit = 8;
    private const int Particles = 26;

    private static readonly Vector2 Half = new(0.5f, 0.5f);
    private static readonly Vector2i[] PipeSides = { new(0, 1), new(0, -1), new(-1, 0), new(1, 0) };
    private static readonly (MapAssistTile Kind, Color Color, float Width)[] Nets =
    {
        (MapAssistTile.Hv, MapAssistText.Hv, 0.28f),
        (MapAssistTile.Mv, MapAssistText.Mv, 0.19f),
        (MapAssistTile.Lv, MapAssistText.Lv, 0.1f),
    };

    private readonly IEntityManager _entities;
    private readonly IEyeManager _eye;
    private readonly IGameTiming _timing;
    private readonly IUserInterfaceManager _ui;
    private readonly MapAssistSystem _assist;
    private readonly SharedTransformSystem _transform;
    private readonly Font _roomFont;
    private readonly Font _numberFont;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    public MapAssistOverlay(
        IEntityManager entities,
        IEyeManager eye,
        IGameTiming timing,
        IResourceCache resources,
        IUserInterfaceManager ui,
        MapAssistSystem assist)
    {
        _entities = entities;
        _eye = eye;
        _timing = timing;
        _ui = ui;
        _assist = assist;
        _transform = entities.System<SharedTransformSystem>();
        _roomFont = LobbyHudStyles.UiFont(resources, 12);
        _numberFont = LobbyHudStyles.MonoMediumFont(resources, 12);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_assist.View is not { } view || !_entities.TryGetComponent(view.Grid, out TransformComponent? xform))
            return false;

        return args.Space == OverlaySpace.ScreenSpace
            ? args.ViewportControl == _eye.MainViewport && xform.MapID == _eye.CurrentEye.Position.MapId
            : xform.MapID == args.MapId;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_assist.View is not { } view)
            return;

        if (args.Space == OverlaySpace.ScreenSpace)
        {
            DrawLabels(args.ScreenHandle, view, args.ViewportBounds);
            return;
        }

        var bounds = _transform.GetInvWorldMatrix(view.Grid).TransformBox(args.WorldBounds);
        var min = Vector2i.ComponentMax(view.Min, bounds.BottomLeft.Floored());
        var max = Vector2i.ComponentMin(view.Max, bounds.TopRight.Floored());
        var time = (float) (_timing.RealTime.TotalSeconds % 3600);
        var pulse = (MathF.Sin(time * 4f) + 1f) / 2f;
        var handle = args.WorldHandle;
        handle.SetTransform(_transform.GetWorldMatrix(view.Grid));
        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
            DrawFloor(handle, view, min, max, pulse);
        else
            DrawMarks(handle, view, min, max, time, pulse);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawFloor(DrawingHandleWorld handle, MapAssistView view, Vector2i min, Vector2i max, float pulse)
    {
        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var tile = new Vector2i(x, y);
                if (!view.Has(tile))
                    continue;

                var box = Cell(tile);
                if (_assist.ShowDim)
                    handle.DrawRect(box, HudPalette.Background.WithAlpha(0.5f));

                var room = view.Room(tile);
                if (!_assist.ShowZones || room == MapAssist.NoRoom)
                    continue;

                if (_assist.Atmos)
                {
                    var info = view.Report.Rooms[room];
                    var color = info.Leak ? HudPalette.Bad.WithAlpha(0.2f + 0.1f * pulse)
                        : info.Minor || info.Vent && info.Scrubber ? HudPalette.Good.WithAlpha(0.13f)
                        : HudPalette.Caution.WithAlpha(0.17f);
                    handle.DrawRect(box, color);
                    continue;
                }

                if ((view.Flags(tile) & MapAssistTile.Fed) != 0)
                {
                    handle.DrawRect(box, HudPalette.Good.WithAlpha(0.14f));
                    continue;
                }

                var hatch = HudPalette.Bad.WithAlpha(0.4f);
                handle.DrawRect(box, HudPalette.Bad.WithAlpha(0.13f));
                handle.DrawLine(new Vector2(x, y + 0.5f), new Vector2(x + 0.5f, y + 1), hatch);
                handle.DrawLine(new Vector2(x, y), new Vector2(x + 1, y + 1), hatch);
                handle.DrawLine(new Vector2(x + 0.5f, y), new Vector2(x + 1, y + 0.5f), hatch);
            }
        }
    }

    private void DrawMarks(DrawingHandleWorld handle, MapAssistView view, Vector2i min, Vector2i max, float time, float pulse)
    {
        for (var x = min.X; _assist.ShowNets && x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var tile = new Vector2i(x, y);
                if (_assist.Atmos)
                    DrawPipes(handle, view, tile, time);
                else
                    DrawCables(handle, view, tile, time);
            }
        }

        if (_assist.Atmos)
        {
            foreach (var draft in view.Drafts)
                DrawDraft(handle, draft, time);
        }
        else
            DrawLamps(handle, view, min, max);

        foreach (var step in _assist.Steps())
        {
            foreach (var issue in step.Issues)
                DrawIssue(handle, issue, pulse);
        }

        DrawSelected(handle, view, min, max, time);
        DrawHover(handle, view, time);
    }

    private static void DrawCables(DrawingHandleWorld handle, MapAssistView view, Vector2i tile, float time)
    {
        var flags = view.Flags(tile);
        foreach (var (kind, color, width) in Nets)
        {
            if ((flags & kind) == 0)
                continue;

            var live = (flags & (MapAssistTile) ((byte) kind << 1)) != 0;
            var alone = true;
            for (var i = 0; i < MapAssistView.Sides.Length; i++)
            {
                var side = MapAssistView.Sides[i];
                if ((view.Flags(tile + side) & kind) == 0)
                    continue;

                alone = false;
                if (side.X + side.Y > 0)
                    DrawWire(handle, Center(tile), Center(tile + side), width, color, live, time);
            }

            if (alone)
                handle.DrawRect(Box2.CenteredAround(Center(tile), new Vector2(width * 1.4f)), live ? color.WithAlpha(0.6f) : HudPalette.Bad);
        }
    }

    private static void DrawPipes(DrawingHandleWorld handle, MapAssistView view, Vector2i tile, float time)
    {
        if (!view.Pipes.TryGetValue(tile, out var pipes))
            return;

        foreach (var pipe in pipes)
        {
            var shift = pipe.Layer switch
            {
                AtmosPipeLayer.Secondary => new Vector2(LayerShift, LayerShift),
                AtmosPipeLayer.Tertiary => new Vector2(-LayerShift, -LayerShift),
                _ => Vector2.Zero,
            };
            var center = Center(tile) + shift;
            var color = (pipe.Flow & MapAssistFlow.Supply) != 0 ? MapAssistText.Supply : MapAssistText.Exhaust;
            for (var i = 0; i < PipeSides.Length; i++)
            {
                if (((int) pipe.Links & (1 << i)) == 0)
                    continue;

                var edge = center + (Vector2) PipeSides[i] * 0.5f;
                if (PipeSides[i].X + PipeSides[i].Y > 0)
                    DrawWire(handle, center, edge, 0.13f, color, pipe.Flow != MapAssistFlow.None, time);
                else
                    DrawWire(handle, edge, center, 0.13f, color, pipe.Flow != MapAssistFlow.None, time);
            }
        }
    }

    private static void DrawWire(DrawingHandleWorld handle, Vector2 from, Vector2 to, float width, Color color, bool live, float time)
    {
        if (!live)
        {
            DrawDashes(handle, from, to, width * 0.6f, HudPalette.Bad, 0f, 0.17f, 0.34f);
            return;
        }

        DrawStroke(handle, from, to, width, color.WithAlpha(0.55f));
        DrawDashes(handle, from, to, 0.05f, HudPalette.Cream.WithAlpha(0.85f), time * 0.7f, 0.08f, Period);
    }

    private static void DrawLamps(DrawingHandleWorld handle, MapAssistView view, Vector2i min, Vector2i max)
    {
        foreach (var device in view.Report.Devices)
        {
            if (device.Kind < MapAssistDeviceKind.Receiver
                || device.Tile.X < min.X || device.Tile.X > max.X
                || device.Tile.Y < min.Y || device.Tile.Y > max.Y)
            {
                continue;
            }

            var spot = device.Tile + new Vector2(0.86f, 0.14f);
            handle.DrawRect(Box2.CenteredAround(spot, new Vector2(0.2f)), HudPalette.Void);
            handle.DrawRect(Box2.CenteredAround(spot, new Vector2(0.15f)), device.Input ? HudPalette.Good : HudPalette.Bad);
        }
    }

    private static void DrawDraft(DrawingHandleWorld handle, MapAssistView.Draft draft, float time)
    {
        for (var i = 0; draft.Cells.Count > 0 && i < Particles; i++)
        {
            var tile = draft.Cells[i * 37 % draft.Cells.Count];
            var way = (time * 0.9f + i * 0.37f) % 1f * draft.Depth[tile];
            for (; way >= 1f && draft.Next.TryGetValue(tile, out var passed); way--)
                tile = passed;

            if (!draft.Next.TryGetValue(tile, out var next))
                continue;

            var step = (Vector2) (next - tile);
            var spread = new Vector2((i % 5 - 2) * 0.125f, (i % 7 - 3) * 0.09f);
            var head = Center(tile) + step * way + spread;
            DrawStroke(handle, head - step * 0.25f, head, 0.05f, HudPalette.Cream.WithAlpha(0.75f));
        }
    }

    private void DrawIssue(DrawingHandleWorld handle, MapAssistIssue issue, float pulse)
    {
        var selected = issue == _assist.Selected;
        if (!selected && MapAssistText.WholeRoom(issue.Problem))
            return;

        var color = selected ? HudPalette.Cream : IssueColor(issue);
        var count = selected ? issue.Cells.Length : Math.Min(MarkLimit, issue.Cells.Length);
        for (var i = 0; i < count; i++)
            DrawBrackets(handle, issue.Cells[i], color, 0.09f + pulse * (selected ? 0.12f : 0.06f));
    }

    private void DrawSelected(DrawingHandleWorld handle, MapAssistView view, Vector2i min, Vector2i max, float time)
    {
        if (_assist.Selected is not { } issue)
            return;

        if (issue.Path.Length > 1 && _assist.Hint is not { Path.Length: > 0 })
            DrawPath(handle, issue.Path, MapAssistText.PathColor(issue.Problem), time);

        if (issue.Room == MapAssist.NoRoom || !MapAssistText.WholeRoom(issue.Problem))
            return;

        for (var x = min.X; x <= max.X; x++)
        {
            for (var y = min.Y; y <= max.Y; y++)
            {
                var tile = new Vector2i(x, y);
                if (view.Room(tile) != issue.Room)
                    continue;

                foreach (var side in MapAssistView.Sides)
                {
                    if (view.Room(tile + side) == issue.Room)
                        continue;

                    var middle = Center(tile) + (Vector2) side * 0.5f;
                    var along = new Vector2(Math.Abs(side.Y), Math.Abs(side.X)) * 0.5f;
                    DrawDashes(handle, middle - along, middle + along, 0.06f, HudPalette.Cream, 0f, 0.28f, Period);
                }
            }
        }
    }

    private void DrawHover(DrawingHandleWorld handle, MapAssistView view, float time)
    {
        if (_assist.Hover is not { } tile)
            return;

        if (_assist.Hint is not { } hint)
        {
            handle.DrawRect(Cell(tile), HudPalette.Cream.WithAlpha(0.5f), false);
            return;
        }

        if (hint.Zone)
        {
            for (var x = -MapAssist.Reach; x <= MapAssist.Reach; x++)
            {
                for (var y = -MapAssist.Reach; y <= MapAssist.Reach; y++)
                {
                    var near = tile + new Vector2i(x, y);
                    if (x * x + y * y <= MapAssist.Reach * MapAssist.Reach && view.Has(near))
                        handle.DrawRect(Cell(near), HudPalette.Good.WithAlpha(0.13f));
                }
            }
        }

        if (hint.Target is { } target)
        {
            handle.DrawLine(Center(tile), Center(target), hint.Color);
            handle.DrawCircle(Center(target), 0.14f, hint.Color);
        }

        if (hint.Path.Length > 1)
            DrawPath(handle, hint.Path, hint.PathColor, time);

        handle.DrawRect(Cell(tile), hint.Color, false);
    }

    private static void DrawPath(DrawingHandleWorld handle, Vector2i[] path, Color color, float time)
    {
        foreach (var tile in path)
            handle.DrawRect(Cell(tile).Enlarged(-0.1f), color.WithAlpha(0.2f));

        for (var i = 1; i < path.Length; i++)
            DrawDashes(handle, Center(path[i - 1]), Center(path[i]), 0.1f, color, time * 0.8f, 0.28f, Period);
    }

    private static void DrawBrackets(DrawingHandleWorld handle, Vector2i tile, Color color, float grow)
    {
        const float length = 0.28f;
        const float width = 0.07f;
        var center = Center(tile);
        var reach = 0.5f + grow;
        for (var x = -1; x <= 1; x += 2)
        {
            for (var y = -1; y <= 1; y += 2)
            {
                var corner = center + new Vector2(x, y) * reach;
                DrawStroke(handle, corner, corner - new Vector2(x * length, 0), width, color);
                DrawStroke(handle, corner, corner - new Vector2(0, y * length), width, color);
            }
        }
    }

    private static void DrawDashes(DrawingHandleWorld handle, Vector2 from, Vector2 to, float width, Color color, float shift, float dash, float period)
    {
        var span = to - from;
        var length = span.Length();
        var step = span / length;
        for (var start = shift % period - period; start < length; start += period)
        {
            var begin = MathF.Max(0f, start);
            var end = MathF.Min(length, start + dash);
            if (end > begin)
                DrawStroke(handle, from + step * begin, from + step * end, width, color);
        }
    }

    private static void DrawStroke(DrawingHandleWorld handle, Vector2 from, Vector2 to, float width, Color color)
    {
        var half = MathF.Abs(from.X - to.X) > MathF.Abs(from.Y - to.Y)
            ? new Vector2(0, width / 2f)
            : new Vector2(width / 2f, 0);
        handle.DrawRect(new Box2(Vector2.Min(from, to) - half, Vector2.Max(from, to) + half), color);
    }

    private void DrawLabels(DrawingHandleScreen handle, MapAssistView view, UIBox2i bounds)
    {
        var scale = _ui.RootControl.UIScale;
        var matrix = _transform.GetWorldMatrix(view.Grid);
        for (var i = 0; i < view.Report.Rooms.Length; i++)
        {
            var room = view.Report.Rooms[i];
            if (!room.Minor)
                DrawLabel(handle, _roomFont, MapAssistText.Room(view.Report, i), Screen(matrix, room.Label), scale, bounds, HudPalette.Cream, HudPalette.Background.WithAlpha(0.75f));
        }

        foreach (var step in _assist.Steps())
        {
            foreach (var issue in step.Issues)
            {
                var selected = issue == _assist.Selected;
                if (issue.Cells.Length == 0 || !selected && MapAssistText.WholeRoom(issue.Problem))
                    continue;

                var center = Screen(matrix, issue.Cells[0]);
                var cell = (Screen(matrix, issue.Cells[0] + Vector2i.Right) - center).Length();
                DrawLabel(handle, _numberFont, issue.Number.ToString(), center - new Vector2(cell * 0.55f, cell * 0.75f), scale, bounds, HudPalette.Void, selected ? HudPalette.Cream : IssueColor(issue));
            }
        }
    }

    private static void DrawLabel(DrawingHandleScreen handle, Font font, string text, Vector2 center, float scale, UIBox2i bounds, Color color, Color background)
    {
        var size = handle.GetDimensions(font, text, scale);
        var corner = center - size / 2f;
        var margin = new Vector2(4, 1) * scale;
        var box = new UIBox2(corner - margin, corner + size + margin);
        if (box.Right < bounds.Left || box.Left > bounds.Right || box.Bottom < bounds.Top || box.Top > bounds.Bottom)
            return;

        handle.DrawRect(box, background);
        handle.DrawString(font, corner, text, scale, color);
    }

    private Vector2 Screen(Matrix3x2 matrix, Vector2i tile)
    {
        return _eye.WorldToScreen(Vector2.Transform(Center(tile), matrix));
    }

    private static Color IssueColor(MapAssistIssue issue)
    {
        return issue.Bad ? HudPalette.Bad : HudPalette.Caution;
    }

    private static Vector2 Center(Vector2i tile)
    {
        return tile + Half;
    }

    private static Box2 Cell(Vector2i tile)
    {
        return new Box2(tile, tile + Vector2i.One);
    }
}
