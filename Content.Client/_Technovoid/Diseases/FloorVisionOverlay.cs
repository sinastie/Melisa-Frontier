using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases;

public sealed class FloorVisionOverlay : Overlay
{
    private static readonly ResPath GrassSheet = new("/Textures/Decals/Flora/flora_grass.rsi");
    private static readonly ResPath FlowerSheet = new("/Textures/Decals/Flora/flora_flowers.rsi");
    private static readonly SpriteSpecifier.Rsi Roach = new(new ResPath("/Textures/Mobs/Animals/cockroach.rsi"), "cockroach");

    private readonly AilmentVisionSystem _visions;
    private readonly SharedTransformSystem _transform;
    private readonly Texture[] _grass;
    private readonly Texture[] _flowers;
    private readonly RSI.State _roach;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public FloorVisionOverlay(AilmentVisionSystem visions, SpriteSystem sprites, SharedTransformSystem transform)
    {
        _visions = visions;
        _transform = transform;
        _roach = sprites.GetState(Roach);
        _grass = Load(GrassSheet, "grassd1", "grassd2", "grassd3", "grasse1", "grasse2", "grasse3");
        _flowers = Load(FlowerSheet, "flowersy1", "flowersy2", "flowersy3", "flowersbr1", "flowersbr2", "flowerspv1", "flowerspv2", "flowerspv3");
        return;

        Texture[] Load(ResPath sheet, params string[] states)
        {
            return states.Select(state => sprites.Frame0(new SpriteSpecifier.Rsi(sheet, state))).ToArray();
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _visions.IsOwn(args.Viewport.Eye)
               && _visions.Grid is { } grid
               && _transform.GetMapId(grid) == args.MapId
               && (_visions.Power(DiseaseVision.Bloom) > 0f || _visions.Bugs.Count > 0);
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
            handle.DrawTextureRect(_roach.GetFrame(Side(bug.Turn), moving ? (frame + i) % 2 : 0), Box2.CenteredAround(bug.Spot, Vector2.One));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static RsiDirection Side(Angle turn)
    {
        return turn.GetCardinalDir() switch
        {
            Direction.North => RsiDirection.North,
            Direction.East => RsiDirection.East,
            Direction.West => RsiDirection.West,
            _ => RsiDirection.South,
        };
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
                var sheet = flower ? _flowers : _grass;
                var texture = sheet[(int) (BlightNoise.Hash(tile.X, tile.Y, 50 + i) * sheet.Length)];
                var x = tile.X + (BlightNoise.Hash(tile.X, tile.Y, 60 + i) - 0.5f) * 0.56f;
                var y = tile.Y + (BlightNoise.Hash(tile.X, tile.Y, 70 + i) - 0.5f) * 0.44f;
                var left = x + (1f - grown) / 2f;
                handle.DrawTextureRect(texture, new Box2(left, y, left + grown, y + grown));
            }
        }
    }
}
