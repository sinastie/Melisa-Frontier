using System.Numerics;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Tattoo;

public sealed partial class TattooSystem : SharedTattooSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "LuaMTattoo";
    private static readonly Vector4 Nowhere = new(-1f, -1f, -1f, -1f);

    private readonly Dictionary<EntityUid, TattooWorn> _worn = new();
    private Action<TattooAnswerEvent>? _waiting;
    private ShaderInstance? _reset;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TattooComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TattooComponent, ComponentShutdown>(OnShutdown);
        SubscribeNetworkEvent<TattooAnswerEvent>(OnAnswer);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var worn in _worn.Values)
            worn.Dispose();
        _worn.Clear();
    }

    public void Ask(Action<TattooAnswerEvent> reply)
    {
        _waiting = reply;
        RaiseNetworkEvent(new TattooAskEvent());
    }

    private void OnAnswer(TattooAnswerEvent ev)
    {
        var reply = _waiting;
        _waiting = null;
        reply?.Invoke(ev);
    }

    private void OnState(Entity<TattooComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<HumanoidAppearanceComponent>(ent, out var body) && TryComp<SpriteComponent>(ent, out var sprite))
            Redraw((ent, body, sprite));
    }

    private void OnShutdown(Entity<TattooComponent> ent, ref ComponentShutdown args) => Forget(ent);

    public void Redraw(Entity<HumanoidAppearanceComponent, SpriteComponent> body)
    {
        if (Worn(body) is not { } worn)
            return;
        foreach (var (layer, plate) in worn.Plates)
            Lay(body, layer, plate);
    }

    public void Show(EntityUid doll, TattooSheet sheet, IEnumerable<HumanoidVisualLayers> changed)
    {
        if (!TryComp<HumanoidAppearanceComponent>(doll, out var body) || !TryComp<SpriteComponent>(doll, out var sprite))
            return;
        if (!_worn.TryGetValue(doll, out var worn) || !worn.Live)
        {
            Forget(doll);
            _worn[doll] = worn = new TattooWorn(string.Empty, true);
        }
        foreach (var layer in changed)
        {
            Peel((doll, sprite), layer);
            if (worn.Plates.Remove(layer, out var old))
                old.Dispose();
            if (TattooPainter.Paint(_clyde, sheet, layer) is not { } plate)
                continue;
            worn.Plates[layer] = plate;
            Lay((doll, body, sprite), layer, plate);
        }
    }

    public void Forget(EntityUid uid)
    {
        if (!_worn.Remove(uid, out var worn))
            return;
        if (!TerminatingOrDeleted(uid) && TryComp<SpriteComponent>(uid, out var sprite))
        {
            foreach (var layer in worn.Plates.Keys)
                Peel((uid, sprite), layer);
        }
        if (worn.Live)
            worn.Dispose();
    }

    public bool Skin(Entity<HumanoidAppearanceComponent> body, HumanoidVisualLayers layer)
    {
        return body.Comp.BaseLayers.TryGetValue(layer, out var drawn) &&
            _proto.TryIndex(body.Comp.Species, out var species) &&
            _proto.TryIndex<HumanoidSpeciesBaseSpritesPrototype>(species.SpriteSet, out var set) &&
            set.Sprites.TryGetValue(layer, out var id) &&
            (drawn.ID == id || drawn.ID == HumanoidVisualLayersExtension.GetSexMorph(layer, body.Comp.Sex, id));
    }

    private TattooWorn? Worn(EntityUid uid)
    {
        if (_worn.TryGetValue(uid, out var worn) && worn.Live)
            return worn;
        var ink = GetInk(uid);
        if (worn != null && worn.Ink == ink)
            return worn;
        Forget(uid);
        if (ink.Length == 0 || !_proto.TryIndex(TattooRulesPrototype.Default, out var rules) || !TattooCode.TryRead(ink, rules.Limits, out var sheet))
            return null;

        worn = new TattooWorn(ink, false);
        foreach (var layer in TattooBody.Layers)
        {
            if (TattooPainter.Paint(_clyde, sheet, layer) is { } plate)
                worn.Plates[layer] = plate;
        }
        _worn[uid] = worn;
        return worn;
    }

    private void Lay(Entity<HumanoidAppearanceComponent, SpriteComponent> body, HumanoidVisualLayers layer, TattooPlate plate)
    {
        Entity<SpriteComponent?> sprite = (body.Owner, body.Comp2);
        if (!Skin((body.Owner, body.Comp1), layer) ||
            !_sprite.LayerMapTryGet(sprite, layer, out var index, false) || !_sprite.TryGetLayer(sprite, index, out var drawn, false) ||
            _sprite.LayerGetEffectiveRsi(sprite, index) is not { } rsi || !rsi.TryGetState(_sprite.LayerGetRsiState(sprite, index), out var state))
        {
            Peel(sprite, layer);
            return;
        }

        var key = Key(layer);
        if (!_sprite.LayerMapTryGet(sprite, key, out var own, false) || plate.Rsi != rsi || plate.State != state.StateId || plate.Offset != drawn.Offset)
        {
            Peel(sprite, layer);
            if (!_sprite.LayerMapTryGet(sprite, layer, out index, false))
                return;
            var top = Above(body, layer, index);
            _sprite.AddTextureLayer(sprite, Texture.Transparent, top);
            _sprite.LayerMapSet(sprite, ResetKey(layer), top);
            body.Comp2.LayerSetShader(top, _reset ??= Reset(), Shader);
            own = _sprite.AddRsiLayer(sprite, state.StateId, rsi, top + 1);
            _sprite.LayerMapSet(sprite, key, own);
            _sprite.LayerSetOffset(sprite, own, drawn.Offset);
            body.Comp2.LayerSetShader(own, Ink(plate, state, drawn.Offset), Shader);
            plate.Rsi = rsi;
            plate.State = state.StateId;
            plate.Offset = drawn.Offset;
        }
        _sprite.LayerSetVisible(sprite, own, drawn.Visible);
        _sprite.LayerSetColor(sprite, own, Color.White.WithAlpha(drawn.Color.A));
    }

    private ShaderInstance Reset()
    {
        var shader = _proto.Index(Shader).InstanceUnique();
        shader.SetParameter("inkBox", Vector4.Zero);
        return shader;
    }

    private ShaderInstance Ink(TattooPlate plate, RSI.State state, Vector2 offset)
    {
        var grid = _proto.Index(TattooRulesPrototype.Default).Limits.Grid;
        var size = (Vector2) state.Size * grid / TattooBody.Pixels;
        var shift = (new Vector2(grid, grid) - size) / 2f + new Vector2(offset.X, -offset.Y) * grid;
        var shader = _proto.Index(Shader).InstanceUnique();
        shader.SetParameter("inkMap", plate.Map);
        shader.SetParameter("inkBox", plate.Box);
        shader.SetParameter("frame", new Vector4(size.X, size.Y, shift.X, shift.Y));
        shader.SetParameter("sideNorth", Frame(state, RsiDirection.North));
        shader.SetParameter("sideEast", Frame(state, RsiDirection.East));
        shader.SetParameter("sideWest", Frame(state, RsiDirection.West));
        return shader;
    }

    private static Vector4 Frame(RSI.State state, RsiDirection side)
    {
        if (state.RsiDirections == RsiDirectionType.Dir1 || state.GetFrame(side, 0) is not AtlasTexture atlas)
            return Nowhere;
        var (width, height) = atlas.SourceTexture.Size;
        var region = atlas.SubRegion;
        return new Vector4(region.Left / width, (height - region.Bottom) / height, region.Right / width, (height - region.Top) / height);
    }

    private int Above(Entity<HumanoidAppearanceComponent, SpriteComponent> body, HumanoidVisualLayers layer, int skin)
    {
        var top = skin;
        Entity<SpriteComponent?> sprite = (body.Owner, body.Comp2);
        foreach (var markings in body.Comp1.MarkingSet.Markings.Values)
        {
            foreach (var marking in markings)
            {
                if (!_proto.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto) || proto.BodyPart != layer)
                    continue;
                foreach (var drawn in proto.Sprites)
                {
                    if (drawn is not SpriteSpecifier.Rsi rsi)
                        continue;
                    var key = $"{proto.ID}-{rsi.RsiState}";
                    if (_sprite.LayerMapTryGet(sprite, key, out var index, false))
                        top = Math.Max(top, index);
                    if (_sprite.LayerMapTryGet(sprite, $"{key}-displacement", out index, false))
                        top = Math.Max(top, index);
                }
            }
        }
        return top + 1;
    }

    private void Peel(Entity<SpriteComponent?> sprite, HumanoidVisualLayers layer)
    {
        _sprite.RemoveLayer(sprite, ResetKey(layer), false);
        _sprite.RemoveLayer(sprite, Key(layer), false);
    }

    private static string Key(HumanoidVisualLayers layer) => $"tattoo-{layer}";

    private static string ResetKey(HumanoidVisualLayers layer) => $"tattoo-{layer}-reset";
}
