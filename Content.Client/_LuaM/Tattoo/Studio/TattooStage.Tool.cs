using System.Numerics;
using Content.Client._LuaM.Tattoo.Canvas;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._LuaM.Tattoo.Studio;

public sealed partial class TattooStage
{
    private const int CursorSide = 32;
    private const float Shiver = 1.2f;
    private const float Leaning = MathF.PI / 4f;

    private static readonly Color Rag = Color.FromHex("#A9B3B6");
    private static readonly Color Steel = Color.FromHex("#8A969B");
    private static readonly Color Chalk = Color.FromHex("#E8E3D8");

    private static ICursor? _blank;

    private readonly Random _random = new();
    private readonly List<Vector2> _tris = new();

    private static ICursor Blank()
    {
        using var image = new Image<Rgba32>(CursorSide, CursorSide);
        return IoCManager.Resolve<IClyde>().CreateCursor(image, Vector2i.Zero);
    }

    private void DrawTool(DrawingHandleScreen handle)
    {
        if (_canvas.Busy)
        {
            var needle = _canvas.Needle is { } spot ? Spot((spot + new Vector2(0.5f, 0.5f)) * _canvas.Cell) : _mouse;
            if (needle is { } at)
                DrawMachine(handle, at, true);
            return;
        }
        if (_mouse is not { } mouse)
            return;
        if (_canvas.Stamp != null)
        {
            foreach (var mark in _canvas.Preview(Dot(mouse)))
                handle.DrawRect(DotBox(mark.Dot.X, mark.Dot.Y), mark.Shut ? HudPalette.Bad.WithAlpha(0.25f) : _canvas.Ink.WithAlpha(mark.Speck.Tone * 0.85f));
        }
        else if (Reaching || _canvas.Held)
        {
            DrawHand(handle, mouse);
            return;
        }
        else if (_canvas.Tool is TattooTool.Brush or TattooTool.Eraser)
            DrawBrush(handle, Dot(mouse));

        if (_canvas.Stamp == null && _canvas.Tool == TattooTool.Eraser)
            DrawRag(handle, mouse, _drag == TattooDrag.Paint);
        else if (_canvas.Stamp == null && _canvas.Tool == TattooTool.Picker)
            DrawPicker(handle, mouse);
        else
            DrawMachine(handle, mouse, Buzzing);
    }

    private UIBox2 DotBox(int x, int y)
    {
        var cell = _canvas.Cell;
        return Box(x * cell, y * cell, (x + 1) * cell, (y + 1) * cell);
    }

    private void DrawBrush(DrawingHandleScreen handle, Vector2i at)
    {
        var size = _canvas.Thickness;
        var thick = MathF.Max(1f, MathF.Round(1.5f * UIScale));
        var color = _canvas.Tool == TattooTool.Eraser ? Chalk : HudPalette.Fg;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (!TattooCanvas.InBrush(size, x, y))
                    continue;
                var box = DotBox(at.X - size / 2 + x, at.Y - size / 2 + y);
                if (!TattooCanvas.InBrush(size, x - 1, y))
                    handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + thick, box.Bottom), color);
                if (!TattooCanvas.InBrush(size, x + 1, y))
                    handle.DrawRect(new UIBox2(box.Right - thick, box.Top, box.Right, box.Bottom), color);
                if (!TattooCanvas.InBrush(size, x, y - 1))
                    handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + thick), color);
                if (!TattooCanvas.InBrush(size, x, y + 1))
                    handle.DrawRect(new UIBox2(box.Left, box.Bottom - thick, box.Right, box.Bottom), color);
            }
        }
    }

    private void DrawMachine(DrawingHandleScreen handle, Vector2 at, bool on)
    {
        var shake = on ? ((float) _random.NextDouble() * 2f - 1f) * Shiver : 0f;
        var body = -44f + shake * 0.4f;
        Slab(handle, at, -0.8f, -13f + shake, 1.6f, 13f, HudPalette.Cream, Leaning);
        Slab(handle, at, -3f, -28f, 6f, 16f, Steel, Leaning);
        Slab(handle, at, -7f, body - 1f, 14f, 19f, HudPalette.Background, Leaning);
        Slab(handle, at, -6f, body, 12f, 17f, HudPalette.LineDim, Leaning);
        Slab(handle, at, -6f, body + 4f, 12f, 3f, HudPalette.FgDim, Leaning);
        Slab(handle, at, -6f, body + 10f, 12f, 3f, HudPalette.FgDim, Leaning);
        Slab(handle, at, -2f, -13f, 4f, 4f, _canvas.Ink, Leaning);
    }

    private void DrawRag(DrawingHandleScreen handle, Vector2 at, bool on)
    {
        var shake = on ? ((float) _random.NextDouble() * 2f - 1f) * Shiver : 0f;
        Slab(handle, at, 1f + shake, -16f, 19f, 16f, HudPalette.Background);
        Slab(handle, at, 2f + shake, -15f, 17f, 14f, HudPalette.Cream);
        Slab(handle, at, 2f + shake, -6f, 17f, 2f, Rag);
        Slab(handle, at, 8f + shake, -15f, 2f, 14f, Rag);
    }

    private void DrawPicker(DrawingHandleScreen handle, Vector2 at)
    {
        Slab(handle, at, -1f, -18f, 2f, 18f, HudPalette.Cream, Leaning);
        Slab(handle, at, -5f, -27f, 10f, 10f, HudPalette.Background, Leaning);
        Slab(handle, at, -4f, -26f, 8f, 8f, HudPalette.Fg, Leaning);
    }

    private void DrawHand(DrawingHandleScreen handle, Vector2 at)
    {
        if (_drag == TattooDrag.Haul)
        {
            Finger(-7f, -7f, 4f, 6f);
            Finger(-3f, -8f, 4f, 7f);
            Finger(1f, -7f, 4f, 6f);
            Finger(5f, -5f, 3f, 5f);
            Finger(-7f, -3f, 15f, 11f);
            return;
        }
        Finger(-7f, -13f, 4f, 12f);
        Finger(-3f, -16f, 4f, 15f);
        Finger(1f, -14f, 4f, 13f);
        Finger(5f, -11f, 4f, 10f);
        Finger(-11f, -3f, 5f, 8f);
        Finger(-7f, -3f, 16f, 13f);

        void Finger(float x, float y, float width, float height)
        {
            Slab(handle, at, x, y, width, height, HudPalette.Background);
            Slab(handle, at, x + 1f, y + 1f, width - 2f, height - 2f, HudPalette.Cream);
        }
    }

    private void Slab(DrawingHandleScreen handle, Vector2 at, float x, float y, float width, float height, Color color, float lean = 0f)
    {
        var (sin, cos) = (MathF.Sin(lean), MathF.Cos(lean));
        _tris.Clear();
        Add(x, y);
        Add(x + width, y);
        Add(x + width, y + height);
        Add(x, y);
        Add(x + width, y + height);
        Add(x, y + height);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(color));

        void Add(float left, float top) => _tris.Add(at + new Vector2(left * cos - top * sin, left * sin + top * cos) * UIScale);
    }
}
