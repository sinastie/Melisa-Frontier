using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Lore;

public sealed partial class LoreChangeArrow : Control
{
    private const float GridWidth = 104f;
    private const float GridHeight = 26f;
    private const int BarCount = 4;
    private const float BarStep = 18f;
    private const float Period = 1.8f;
    private const float BarDelay = 0.16f;
    private const float DimAlpha = 0.3f;

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly List<Vector2> _tris = new();
    private readonly bool _reducedMotion;
    private float _gridScale;
    private Vector2 _origin;

    public Color ArrowColor { get; set; } = Color.FromHex("#66C278");
    public bool Running { get; set; }

    public LoreChangeArrow()
    {
        IoCManager.InjectDependencies(this);
        _reducedMotion = _config.GetCVar(CCVars.ReducedMotion);
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = new Vector2(96, 24);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        _gridScale = MathF.Min(PixelSize.X / GridWidth, PixelSize.Y / GridHeight);
        _origin = new Vector2(PixelSize.X - GridWidth * _gridScale, PixelSize.Y - GridHeight * _gridScale) / 2f;

        for (var i = 0; i < BarCount; i++)
        {
            var x = i * BarStep;
            _tris.Clear();
            AddQuad(new Vector2(x, 18), new Vector2(x + 5, 8), new Vector2(x + 17, 8), new Vector2(x + 12, 18));
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(ArrowColor.WithAlpha(BarAlpha(i))));
        }

        _tris.Clear();
        AddQuad(new Vector2(72, 18), new Vector2(77, 8), new Vector2(82, 8), new Vector2(82, 18));
        AddTriangle(new Vector2(82, 8), new Vector2(78, 1), new Vector2(104, 13));
        AddTriangle(new Vector2(82, 8), new Vector2(104, 13), new Vector2(82, 18));
        AddTriangle(new Vector2(82, 18), new Vector2(104, 13), new Vector2(78, 25));
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(ArrowColor));
    }

    private float BarAlpha(int index)
    {
        if (!Running)
            return DimAlpha;

        if (_reducedMotion)
            return 0.6f;

        var phase = (float) ((_timing.RealTime.TotalSeconds + Period - index * BarDelay) % Period) / Period;
        var light = phase < 0.22f ? phase / 0.22f : MathF.Max(0f, (0.6f - phase) / 0.38f);
        return DimAlpha + (1f - DimAlpha) * light;
    }

    private void AddTriangle(Vector2 a, Vector2 b, Vector2 c)
    {
        _tris.Add(_origin + a * _gridScale);
        _tris.Add(_origin + b * _gridScale);
        _tris.Add(_origin + c * _gridScale);
    }

    private void AddQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        AddTriangle(a, b, c);
        AddTriangle(a, c, d);
    }
}
