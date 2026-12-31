using System.Linq;
using System.Numerics;
using Content.Client._Technovoid.Tattoo.Canvas;
using Content.Client.Clickable;
using Content.Client.Lobby;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooDoll : IDisposable
{
    private const int Pixels = TattooBody.Pixels;

    private static readonly (HumanoidVisualLayers Layer, sbyte Spot)[] Veils =
    {
        (HumanoidVisualLayers.Hair, TattooMask.Hair),
        (HumanoidVisualLayers.FacialHair, TattooMask.Hair),
        (HumanoidVisualLayers.Eyes, TattooMask.Eyes),
        (HumanoidVisualLayers.Snout, TattooMask.Hidden),
        (HumanoidVisualLayers.HeadSide, TattooMask.Hidden),
        (HumanoidVisualLayers.HeadTop, TattooMask.Hidden),
        (HumanoidVisualLayers.Tail, TattooMask.Hidden),
        (HumanoidVisualLayers.TailExtras, TattooMask.Hidden),
        (HumanoidVisualLayers.Wings, TattooMask.Hidden),
        (HumanoidVisualLayers.LArmExtension, TattooMask.Hidden),
        (HumanoidVisualLayers.RArmExtension, TattooMask.Hidden),
    };

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPrototypeManager _proto = IoCManager.Resolve<IPrototypeManager>();
    private readonly IClickMapManager _clicks = IoCManager.Resolve<IClickMapManager>();
    private readonly SpriteSystem _sprites;
    private readonly TattooSystem _tattoo;
    private readonly EntityUid _body;

    public TattooDoll(HumanoidCharacterProfile profile)
    {
        _sprites = _entities.System<SpriteSystem>();
        _tattoo = _entities.System<TattooSystem>();
        _body = IoCManager.Resolve<IUserInterfaceManager>().GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
    }

    public void Dispose()
    {
        _tattoo.Forget(_body);
        _entities.DeleteEntity(_body);
    }

    public void Show(TattooSheet sheet, IEnumerable<HumanoidVisualLayers> changed) => _tattoo.Show(_body, sheet, changed);

    public void Draw(IRenderHandle render, Vector2 middle, float pixel, TattooSide side)
    {
        if (!_entities.TryGetComponent<SpriteComponent>(_body, out var sprite))
            return;
        _sprites.ForceUpdate(_body);
        var scale = new Vector2(pixel, pixel) / sprite.Scale;
        var offset = new Vector2(sprite.Offset.X, -sprite.Offset.Y) * EyeManager.PixelsPerMeter * scale;
        render.DrawEntity(_body, middle - offset, scale, Angle.Zero, Angle.Zero, Toward(side), sprite);
    }

    public TattooMask? Read()
    {
        if (!_entities.TryGetComponent<HumanoidAppearanceComponent>(_body, out var body) || !_entities.TryGetComponent<SpriteComponent>(_body, out var sprite))
            return null;
        Entity<SpriteComponent?> doll = (_body, sprite);
        var covers = new List<(int Index, sbyte Spot)>();
        foreach (var layer in TattooBody.Layers)
        {
            if (_sprites.LayerMapTryGet(doll, layer, out var index, false))
                covers.Add((index, _tattoo.Skin((_body, body), layer) ? TattooMask.Spot(layer) : TattooMask.Hidden));
        }
        if (covers.All(cover => cover.Spot < 0))
            return null;

        foreach (var (layer, spot) in Veils)
        {
            if (_sprites.LayerMapTryGet(doll, layer, out var index, false))
                covers.Add((index, spot));
        }
        foreach (var marking in body.MarkingSet.Markings.Values.SelectMany(list => list))
        {
            if (!_proto.TryIndex<MarkingPrototype>(marking.MarkingId, out var drawn) || TattooMask.Spot(drawn.BodyPart) >= 0)
                continue;
            var veil = Veils.FirstOrDefault(known => known.Layer == drawn.BodyPart, (Layer: drawn.BodyPart, Spot: TattooMask.Hidden));
            foreach (var state in drawn.Sprites)
            {
                if (state is SpriteSpecifier.Rsi rsi && _sprites.LayerMapTryGet(doll, $"{drawn.ID}-{rsi.RsiState}", out var index, false))
                    covers.Add((index, veil.Spot));
            }
        }

        var mask = new TattooMask();
        foreach (var (index, spot) in covers.OrderBy(cover => cover.Index))
            Cover(mask, doll, index, spot);
        return mask;
    }

    private void Cover(TattooMask mask, Entity<SpriteComponent?> doll, int index, sbyte spot)
    {
        if (!_sprites.TryGetLayer(doll, index, out var layer, false) || !layer.Visible || layer.ActualRsi is not { } rsi ||
            !rsi.TryGetState(layer.State, out var state))
            return;
        var shift = (state.Size - new Vector2i(Pixels, Pixels)) / 2 - new Vector2i(
            (int) MathF.Round(layer.Offset.X * EyeManager.PixelsPerMeter),
            -(int) MathF.Round(layer.Offset.Y * EyeManager.PixelsPerMeter));
        for (var i = 0; i < TattooBody.Sides * Pixels * Pixels; i++)
        {
            var side = i / Pixels / Pixels;
            var spotAt = new Vector2i(i % Pixels, i / Pixels % Pixels);
            if (_clicks.IsSolid(rsi, layer.State, (RsiDirection) side, spotAt + shift))
                mask.Cover((TattooSide) side, spotAt.X, spotAt.Y, spot);
        }
    }

    private static Direction Toward(TattooSide side) => side switch
    {
        TattooSide.North => Direction.North,
        TattooSide.East => Direction.East,
        TattooSide.West => Direction.West,
        _ => Direction.South,
    };
}
