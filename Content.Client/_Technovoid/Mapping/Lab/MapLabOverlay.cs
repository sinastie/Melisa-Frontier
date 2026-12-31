using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabOverlay : Overlay
{
    public static readonly TimeSpan WaveLength = TimeSpan.FromSeconds(0.9);
    private const int MeshLimit = 120;

    private readonly MapLabSystem _lab;
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public MapLabOverlay(MapLabSystem lab, IEntityManager entities, IGameTiming timing)
    {
        _lab = lab;
        _entities = entities;
        _timing = timing;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_lab.Room is not { } room)
            return;

        var handle = args.WorldHandle;
        foreach (var entry in room.Grids)
        {
            if (!_entities.TryGetEntity(entry.Grid, out var uid) ||
                !_entities.TryGetComponent(uid, out MapGridComponent? grid) ||
                !_entities.TryGetComponent(uid, out TransformComponent? xform) ||
                xform.MapID != args.MapId)
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(uid.Value));
            var box = grid.LocalAABB;
            if (_lab.ShowMesh)
                DrawMesh(handle, box, _transform.GetInvWorldMatrix(uid.Value).TransformBox(args.WorldBounds));

            if (entry.Grid == _lab.Selected)
                DrawBrackets(handle, box);

            if (_lab.Waves.TryGetValue(entry.Grid, out var start))
                DrawWave(handle, box, (float) ((_timing.RealTime - start) / WaveLength));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawMesh(DrawingHandleWorld handle, Box2 box, Box2 view)
    {
        var low = Vector2.Max(box.BottomLeft, view.BottomLeft).Floored();
        var high = Vector2.Min(box.TopRight, view.TopRight).Ceiled();
        if (high.X <= low.X || high.Y <= low.Y || high.X - low.X > MeshLimit || high.Y - low.Y > MeshLimit)
            return;

        var color = HudPalette.Fg.WithAlpha(0.22f);
        for (var x = low.X; x <= high.X; x++)
            handle.DrawLine(new Vector2(x, low.Y), new Vector2(x, high.Y), color);

        for (var y = low.Y; y <= high.Y; y++)
            handle.DrawLine(new Vector2(low.X, y), new Vector2(high.X, y), color);
    }

    private static void DrawBrackets(DrawingHandleWorld handle, Box2 box)
    {
        const float width = 0.12f;
        box = box.Enlarged(0.5f);
        var length = MathF.Min(2.5f, MathF.Min(box.Width, box.Height) / 3f);
        for (var i = 0; i < 4; i++)
        {
            var right = (i & 1) != 0;
            var top = (i & 2) != 0;
            var corner = new Vector2(right ? box.Right : box.Left, top ? box.Top : box.Bottom);
            var along = corner + new Vector2(right ? -length : length, top ? -width : width);
            var across = corner + new Vector2(right ? -width : width, top ? -length : length);
            handle.DrawRect(Span(corner, along), HudPalette.Fg);
            handle.DrawRect(Span(corner, across), HudPalette.Fg);
        }
    }

    private static void DrawWave(DrawingHandleWorld handle, Box2 box, float time)
    {
        if (time is < 0f or > 1f)
            return;

        var front = MathHelper.Lerp(box.Left, box.Right, time);
        var tail = MathF.Max(box.Left, front - box.Width * 0.35f);
        handle.DrawRect(new Box2(tail, box.Bottom, front, box.Top), HudPalette.Good.WithAlpha(0.3f * (1f - time)));
        handle.DrawRect(box.Enlarged(0.5f + time * 1.5f), HudPalette.Good.WithAlpha(1f - time), false);
    }

    private static Box2 Span(Vector2 first, Vector2 second)
    {
        var low = Vector2.Min(first, second);
        var high = Vector2.Max(first, second);
        return new Box2(low, high);
    }
}
