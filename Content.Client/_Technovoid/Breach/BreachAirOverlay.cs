using System.Numerics;
using Content.Client._LuaM.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Breach;

public sealed partial class BreachAirOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Inside = 4.6f;
    private const float Outside = 4f;
    private const float Spread = 2.4f;
    private const float MinPower = 0.02f;
    private const float Loop = 3600f;
    private const int MaxVents = 128;
    private static readonly ProtoId<ShaderPrototype> AirShader = "LuaMBreachAir";

    private readonly BreachVisualsSystem _system;
    private readonly ShaderInstance _shader;
    private readonly DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[MaxVents * 12];
    private int _count;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public BreachAirOverlay(BreachVisualsSystem system, IPrototypeManager prototypes)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _shader = prototypes.Index(AirShader).InstanceUnique();
        ZIndex = 510;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.Vents.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var transform = _entities.System<SharedTransformSystem>();
        var bounds = args.WorldAABB.Enlarged(Inside + Outside);
        _count = 0;
        foreach (var vent in _system.Vents)
        {
            if (vent.Power < MinPower
                || _count + 12 > _vertices.Length
                || !_entities.TryGetComponent<TransformComponent>(vent.Grid, out var xform)
                || xform.MapID != args.MapId)
                continue;

            var matrix = transform.GetWorldMatrix(xform);
            var normal = (Vector2) vent.Axis;
            var tangent = new Vector2(-normal.Y, normal.X);
            var middle = Vector2.Transform(normal * ((vent.Back + vent.Front) * 0.5f) + tangent * vent.Middle, matrix);
            if (!bounds.Contains(middle))
                continue;

            Strip(vent, matrix, normal, tangent, vent.Back - Inside, vent.Back, -Inside, 0f);
            Strip(vent, matrix, normal, tangent, vent.Front, vent.Front + Outside, 0.001f, Outside);
        }

        if (_count == 0)
            return;

        _shader.SetParameter("artPixel", PixelArt.Size(args.Viewport));
        _shader.SetParameter("time", (float) (_timing.RealTime.TotalSeconds % Loop));
        var handle = args.WorldHandle;
        handle.UseShader(_shader);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, 0, _count));
        handle.UseShader(null);
    }

    private void Strip(BreachVent vent, Matrix3x2 matrix, Vector2 normal, Vector2 tangent, float from, float to, float low, float high)
    {
        var half = vent.Half + Spread;
        Corner(vent, matrix, normal * from + tangent * (vent.Middle - half), new Vector2(low, -half));
        Corner(vent, matrix, normal * to + tangent * (vent.Middle - half), new Vector2(high, -half));
        Corner(vent, matrix, normal * to + tangent * (vent.Middle + half), new Vector2(high, half));
        Corner(vent, matrix, normal * from + tangent * (vent.Middle - half), new Vector2(low, -half));
        Corner(vent, matrix, normal * to + tangent * (vent.Middle + half), new Vector2(high, half));
        Corner(vent, matrix, normal * from + tangent * (vent.Middle + half), new Vector2(low, half));
    }

    private void Corner(BreachVent vent, Matrix3x2 matrix, Vector2 spot, Vector2 local)
    {
        _vertices[_count++] = new DrawVertexUV2DColor
        {
            Position = Vector2.Transform(spot, matrix),
            UV = local,
            UV2 = new Vector2(vent.Half, vent.Power),
            Color = Color.White,
        };
    }

    protected override void DisposeBehavior()
    {
        _shader.Dispose();
        base.DisposeBehavior();
    }
}
