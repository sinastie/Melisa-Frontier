using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases;

public sealed class FloorVisionOverlay : Overlay
{
    public static readonly ResPath Sheet = new("/Textures/_Technovoid/Effects/visions.rsi");
    private const int Kinds = 4;

    private readonly AilmentVisionSystem _visions;
    private readonly SharedTransformSystem _transform;
    private readonly Texture[] _grass;
    private readonly Texture[] _flowers;
    private readonly Texture[] _bugs;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public FloorVisionOverlay(AilmentVisionSystem visions, SpriteSystem sprites, SharedTransformSystem transform)
    {
        _visions = visions;
        _transform = transform;
        _grass = Load("grass", Kinds);
        _flowers = Load("flower", Kinds);
        _bugs = Load("bug", 2);
        return;

        Texture[] Load(string state, int count)
        {
            return Enumerable.Range(1, count).Select(index => sprites.Frame0(new SpriteSpecifier.Rsi(Sheet, $"{state}{index}"))).ToArray();
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _visions.IsOwn(args.Viewport.Eye) && _visions.Grid != null && (_visions.Power(DiseaseVision.Bloom) > 0f || _visions.Bugs.Count > 0);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_visions.Grid is not { } grid)
            return;

        var handle = args.WorldHandle;
        handle.SetTransform(_transform.GetWorldMatrix(grid));
        var bloom = _visions.Power(DiseaseVision.Bloom);
        if (bloom > 0f)
            DrawBloom(handle, bloom);

        var frame = (int) (_visions.Clock * 9f);
        for (var i = 0; i < _visions.Bugs.Count; i++)
        {
            var bug = _visions.Bugs[i];
            var moving = bug.Goal != bug.Spot;
            var box = Box2.CenteredAround(bug.Spot, new Vector2(0.45f, 0.45f));
            handle.DrawTextureRect(_bugs[moving ? (frame + i) % 2 : 0], new Box2Rotated(box, bug.Turn, bug.Spot));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawBloom(DrawingHandleWorld handle, float power)
    {
        var breath = _visions.Calm ? 1f : 0.85f + MathF.Sin(_visions.Clock * 0.35f) * 0.15f;
        foreach (var tile in _visions.Floor)
        {
            for (var i = 0; i < 3; i++)
            {
                var chance = BlightNoise.Hash(tile.X, tile.Y, 40 + i);
                var grown = Math.Clamp((power * breath - chance * 0.8f) * 2.5f, 0f, 1f);
                if (grown <= 0f)
                    continue;

                var flower = i == 2 && BlightNoise.Hash(tile.X, tile.Y, 45) < 0.5f;
                var texture = (flower ? _flowers : _grass)[(int) (BlightNoise.Hash(tile.X, tile.Y, 50 + i) * Kinds)];
                var x = tile.X + (BlightNoise.Hash(tile.X, tile.Y, 60 + i) - 0.5f) * 0.56f;
                var y = tile.Y + (BlightNoise.Hash(tile.X, tile.Y, 70 + i) - 0.5f) * 0.44f;
                var left = x + (1f - grown) / 2f;
                handle.DrawTextureRect(texture, new Box2(left, y, left + grown, y + grown), Color.White.WithAlpha(0.4f + grown * 0.6f));
            }
        }
    }
}
