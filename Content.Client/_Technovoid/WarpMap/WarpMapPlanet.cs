using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client._WG.PlanetMap;
using Content.Shared._Technovoid.WarpMap;
using Content.Shared._WG.PlanetMap;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.WarpMap;

public sealed class WarpMapPlanet
{
    private const float RoadPixels = 1.5f;
    private const float TrailPixels = 1f;
    private const float ZoomSlack = 0.02f;
    private const float AirDim = 0.45f;
    private const float CaveDim = 0.7f;
    private static readonly Color RoadColor = Color.FromHex("#8A8570");
    private static readonly Color TrailColor = Color.FromHex("#6B6446");
    private static readonly Color TunnelColor = Color.FromHex("#5A5860");
    private static readonly Color CaveFloor = Color.FromHex("#17171A");
    private static readonly Color CaveRock = Color.FromHex("#2B2A2E");

    private static readonly Color[] Grounds =
    {
        Color.Transparent,
        Color.FromHex("#0A0F12"),
        Color.FromHex("#2F4A35"),
        Color.FromHex("#6B6446"),
        Color.FromHex("#8A969C"),
        Color.FromHex("#46504A"),
        Color.FromHex("#274030"),
        Color.FromHex("#565E5A"),
        Color.FromHex("#1F4A57"),
        Color.FromHex("#8C4526"),
        Color.FromHex("#5B447E"),
        Color.FromHex("#5E2C36"),
    };

    private readonly WarpMapPlanetMessage _data;
    private readonly List<WGPlanetMapMesh.Patch> _patches = new();
    private readonly Vector2[] _base = Array.Empty<Vector2>();
    private readonly List<(Box2 Bounds, WGPlanetMapLineKind Kind, Vector2[] Triangles)> _lines = new();
    private float _zoom;

    public Vector2 Centre => _data.Centre;
    public float Radius { get; }
    public bool Bounded => _data.Radius > 0f;

    public WarpMapPlanet(WarpMapPlanetMessage data)
    {
        _data = data;
        Radius = data.Radius;
        if (data.Terrain is not { } terrain)
            return;

        _patches = WGPlanetMapMesh.Terrain(terrain);
        if (Bounded)
        {
            _base = WGPlanetMapMesh.Disc(data.Centre, data.Radius);
            return;
        }

        var min = (Vector2) terrain.Origin;
        var max = min + new Vector2(terrain.Width, terrain.Height) * terrain.Cell;
        _base = new[] { min, new Vector2(max.X, min.Y), max, min, max, new Vector2(min.X, max.Y) };
        Radius = MathF.Max(terrain.Width, terrain.Height) * terrain.Cell / 2f;
    }

    public void Draw(DrawingHandleScreen handle, Matrix3x2 view, Box2 seen, float zoom, WarpMapLayer layer, Color back)
    {
        BuildLines(zoom);
        var previous = handle.GetTransform();
        handle.SetTransform(view * previous);
        if (_base.Length > 0 && _data.Terrain is { } terrain)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _base, Tone(terrain.Base, layer, back));

        foreach (var patch in _patches)
        {
            if (patch.Bounds.Intersects(seen))
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, patch.Triangles, Tone(patch.Ground, layer, back));
        }

        foreach (var (bounds, kind, triangles) in _lines)
        {
            if (IsShown(kind, layer) && bounds.Intersects(seen))
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, triangles, StyleBoxHud.Flat(LineColor(kind)));
        }

        handle.SetTransform(previous);
    }

    private static bool IsShown(WGPlanetMapLineKind kind, WarpMapLayer layer)
    {
        return kind == WGPlanetMapLineKind.Tunnel ? layer == WarpMapLayer.Cave : layer == WarpMapLayer.Surface;
    }

    private static Color LineColor(WGPlanetMapLineKind kind)
    {
        return kind switch
        {
            WGPlanetMapLineKind.Road => RoadColor,
            WGPlanetMapLineKind.Trail => TrailColor,
            _ => TunnelColor,
        };
    }

    private static Color Tone(WGPlanetMapGround ground, WarpMapLayer layer, Color back)
    {
        var tone = layer switch
        {
            WarpMapLayer.Cave => Color.InterpolateBetween(back, IsRock(ground) ? CaveRock : CaveFloor, CaveDim),
            WarpMapLayer.Air => Color.InterpolateBetween(back, Grounds[(int) ground], AirDim),
            _ => Grounds[(int) ground],
        };
        return StyleBoxHud.Flat(tone);
    }

    private static bool IsRock(WGPlanetMapGround ground)
    {
        return ground is WGPlanetMapGround.Rock or WGPlanetMapGround.Formation or WGPlanetMapGround.Vegetation;
    }

    private void BuildLines(float zoom)
    {
        if (MathF.Abs(_zoom - zoom) <= zoom * ZoomSlack)
            return;

        _zoom = zoom;
        _lines.Clear();
        foreach (var line in _data.Lines)
        {
            if (line.Points.Length < 2)
                continue;

            var width = line.Kind == WGPlanetMapLineKind.Trail
                ? MathF.Max(1f, TrailPixels / zoom)
                : MathF.Max(_data.RoadWidth, RoadPixels / zoom);
            var points = line.Points.Select(point => new Vector2(point.X + 0.5f, point.Y + 0.5f)).ToList();
            var mesh = new List<Vector2>();
            WGPlanetMapMesh.Strip(mesh, points, width);
            if (mesh.Count > 0)
                _lines.Add((WGPlanetMapMesh.Bounds(points).Enlarged(width), line.Kind, mesh.ToArray()));
        }
    }
}
