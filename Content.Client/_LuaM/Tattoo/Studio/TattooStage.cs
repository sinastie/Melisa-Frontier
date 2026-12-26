using System.Numerics;
using Content.Client._LuaM.Tattoo.Canvas;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._LuaM.Tattoo;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._LuaM.Tattoo.Studio;

public sealed partial class TattooStage : Control
{
    private const int Pixels = TattooBody.Pixels;
    private const int MostFresh = 3000;
    private const int GlowEdges = 48;
    private const float MeshFrom = 11f;
    private const float Air = 6f;
    private const float FocusFar = 2.5f;
    private const float FocusNear = 12f;
    private const float FocusDrop = 16f;

    private static readonly Vector2 FocusRoom = new(80f, 120f);
    private static readonly Color Glow = Color.FromHex("#1B2326");
    private static readonly Color Shade = HudPalette.Background.WithAlpha(0.62f);
    private static readonly Color Mesh = HudPalette.Fg.WithAlpha(0.13f);
    private static readonly Color Axis = HudPalette.Fg.WithAlpha(0.45f);
    private static readonly Color Edge = HudPalette.Fg.WithAlpha(0.1f);
    private static readonly Color Sore = Color.FromHex("#DC463C");

    private readonly TattooCanvas _canvas;
    private readonly TattooDoll _doll;
    private readonly TattooCamera _camera = new();
    private readonly DrawVertexUV2DColor[] _glow = new DrawVertexUV2DColor[GlowEdges + 2];
    private readonly List<(int Left, int Right, int Row)> _shut = new();
    private readonly List<(int Left, int Right, int Row)> _rows = new();
    private readonly List<(int Left, int Right, int Row)> _columns = new();
    private (TattooSide Side, TattooPart Part)? _shown;

    public TattooStage(TattooCanvas canvas, TattooDoll doll)
    {
        _canvas = canvas;
        _doll = doll;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Stop;
        CustomCursorShape = _blank ??= Blank();
    }

    private int Step => _canvas.Grid / Pixels;
    private float Unit => _camera.Zoom * UIScale;
    private Vector2 Corner => (PixelSize / 2f - _camera.At * Unit).Rounded();

    private Vector2 Spot(Vector2 cell) => Corner + cell * Unit;

    private Vector2 World(Vector2 pixel) => (pixel - Corner) / Unit;

    private Vector2i Dot(Vector2 pixel) => (World(pixel) / _canvas.Cell).Floored();

    private UIBox2 Box(float left, float top, float right, float bottom)
    {
        return new UIBox2(Spot(new Vector2(left, top)).Rounded(), Spot(new Vector2(right, bottom)).Rounded());
    }

    protected override void Resized()
    {
        base.Resized();
        Focus(true);
    }

    public void Turn(TattooSide side)
    {
        if (!_canvas.Turn(side))
            return;
        _swapped = _moved = _canvas.Held;
        Focus(false);
    }

    public void Focus(bool now)
    {
        if (Width <= 0f || Height <= 0f)
            return;
        var box = _canvas.Mask.Bounds(_canvas.Side, _canvas.Part) ?? new UIBox2i(Pixels / 4, 0, Pixels * 3 / 4, Pixels);
        var size = (Vector2) box.Size * Step + new Vector2(Air, Air);
        var room = (Size - FocusRoom) / size;
        var zoom = Math.Clamp(MathF.Min(room.X, room.Y), FocusFar, FocusNear);
        _camera.Fly((Vector2) (box.TopLeft + box.BottomRight) * Step / 2f + new Vector2(0f, FocusDrop / zoom), zoom, now);
    }

    protected override void Draw(IRenderHandle renderHandle)
    {
        base.Draw(renderHandle);
        var handle = renderHandle.DrawingHandleScreen;
        DrawBack(handle);
        _doll.Draw(renderHandle, Spot(new Vector2(_canvas.Grid, _canvas.Grid) / 2f), Unit * Step, _canvas.Side);
        Prepare();
        DrawFresh(handle);
        if (!_canvas.Part.Whole)
        {
            foreach (var (left, right, row) in _shut)
                handle.DrawRect(Box(left * Step, row * Step, right * Step, (row + 1) * Step), Shade);
        }
        if (_camera.Zoom * _canvas.Cell >= MeshFrom)
            DrawMesh(handle);
        if (_canvas.Mirror && !TattooBody.Profile(_canvas.Side))
        {
            var axis = TattooBody.Mirror(_canvas.Side, 0, _canvas.Grid) / 2f + 0.5f;
            handle.DrawDottedLine(Spot(new Vector2(axis, 0f)), Spot(new Vector2(axis, _canvas.Grid)), StyleBoxHud.Flat(Axis), 0f, 4f * UIScale, 5f * UIScale);
        }
        DrawCages(handle);
        if (_canvas.Hauling)
        {
            handle.DrawRect(new UIBox2(0f, 0f, Brim * UIScale, PixelSize.Y), Edge);
            handle.DrawRect(new UIBox2(PixelSize.X - Brim * UIScale, 0f, PixelSize.X, PixelSize.Y), Edge);
        }
        DrawTool(handle);
    }

    private void DrawBack(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, HudPalette.Background);
        var middle = new Vector2(PixelSize.X / 2f, PixelSize.Y * 0.45f);
        _glow[0] = new DrawVertexUV2DColor(middle, Glow);
        for (var i = 0; i <= GlowEdges; i++)
        {
            var angle = MathHelper.TwoPi * i / GlowEdges;
            _glow[i + 1] = new DrawVertexUV2DColor(middle + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * PixelSize.Y * 0.75f, HudPalette.Background);
        }
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, _glow);
    }

    private void DrawFresh(DrawingHandleScreen handle)
    {
        var fresh = _canvas.Fresh;
        for (var i = 0; i < fresh.Count; i += 1 + fresh.Count / MostFresh)
        {
            var (cell, born) = fresh[i];
            handle.DrawRect(Box(cell.X - 1, cell.Y - 1, cell.X + 2, cell.Y + 2), Sore.WithAlpha(MathF.Max(0f, 1f - _canvas.FreshAge(born)) * 0.12f));
        }
    }

    private void DrawMesh(DrawingHandleScreen handle)
    {
        foreach (var (left, right, row) in _rows)
        {
            for (var y = row * Step; y < (row + 1) * Step; y += _canvas.Cell)
            {
                var from = Spot(new Vector2(left * Step, y)).Rounded();
                handle.DrawRect(new UIBox2(from.X, from.Y, MathF.Round(Spot(new Vector2(right * Step, y)).X), from.Y + 1f), Mesh);
            }
        }
        foreach (var (top, bottom, column) in _columns)
        {
            for (var x = column * Step; x < (column + 1) * Step; x += _canvas.Cell)
            {
                var from = Spot(new Vector2(x, top * Step)).Rounded();
                handle.DrawRect(new UIBox2(from.X, from.Y, from.X + 1f, MathF.Round(Spot(new Vector2(x, bottom * Step)).Y)), Mesh);
            }
        }
    }

    private void DrawCages(DrawingHandleScreen handle)
    {
        if (_canvas.Busy)
            return;
        if (_drag == TattooDrag.None && _canvas.Hover is { } hover && (hover.Piece == null || hover.Piece != _canvas.Pick) && _canvas.Cage(hover) is { } near)
        {
            var box = Box(near.Left, near.Top, near.Right, near.Bottom);
            var color = StyleBoxHud.Flat(HudPalette.Fg.WithAlpha(0.6f));
            Dash(box.TopLeft, box.TopRight);
            Dash(box.TopRight, box.BottomRight);
            Dash(box.BottomRight, box.BottomLeft);
            Dash(box.BottomLeft, box.TopLeft);

            void Dash(Vector2 from, Vector2 to) => handle.DrawDottedLine(from, to, color, 0f, 5f * UIScale, 4f * UIScale);
        }
        if (_canvas.Pick is not { } pick || _canvas.Cage(pick) is not { } own)
            return;
        var frame = Box(own.Left, own.Top, own.Right, own.Bottom);
        StyleBoxHud.DrawFrame(handle, frame, MathF.Max(1f, MathF.Round(1.5f * UIScale)), HudPalette.Fg);
        handle.DrawCircle(frame.BottomRight, 7f * UIScale, StyleBoxHud.Flat(HudPalette.Fg));
        handle.DrawCircle(frame.BottomRight, 5.5f * UIScale, StyleBoxHud.Flat(HudPalette.Background));
        handle.DrawCircle(frame.BottomRight, 3f * UIScale, StyleBoxHud.Flat(HudPalette.Fg));
    }

    private void Prepare()
    {
        var key = (_canvas.Side, _canvas.Part);
        if (_shown == key)
            return;
        _shown = key;
        _shut.Clear();
        _rows.Clear();
        _columns.Clear();
        for (var line = 0; line < Pixels; line++)
        {
            Runs(_shut, line, x => _canvas.Mask.At(key.Side, x, line) >= 0 && !Open(x, line));
            Runs(_rows, line, x => Open(x, line));
            Runs(_columns, line, y => Open(line, y));
        }

        bool Open(int x, int y) => TattooMask.Holds(key.Part, _canvas.Mask.At(key.Side, x, y), y);
    }

    private static void Runs(List<(int Left, int Right, int Row)> runs, int line, Func<int, bool> holds)
    {
        var from = -1;
        for (var i = 0; i <= Pixels; i++)
        {
            var held = i < Pixels && holds(i);
            if (held && from < 0)
                from = i;
            if (held || from < 0)
                continue;
            runs.Add((from, i, line));
            from = -1;
        }
    }
}
