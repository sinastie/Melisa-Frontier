using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.IdentityManagement;
using Robust.Shared.Audio;
using Robust.Shared.Graphics;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using WorldEye = Robust.Shared.Graphics.Eye;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchSystem
{
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private GlitchAwaySystem _away = default!;

    private const int PlaceLines = 10;
    private const float CloseTime = 0.18f;
    private const float ShutTime = 0.12f;
    private const float OpenTime = 0.3f;

    private ProtoId<TechnovoidGlitchPlacePrototype>? _lastPlace;
    private float _blink = float.MaxValue;

    public float Lids { get; private set; }

    public bool IsOwn(IEye? eye)
    {
        return _visions.IsOwn(eye);
    }

    public void Blink()
    {
        _blink = 0f;
    }

    private void UpdateEyelids(float frameTime)
    {
        _blink = MathF.Min(_blink + frameTime, CloseTime + ShutTime + OpenTime);
        Lids = _blink < CloseTime ? _blink / CloseTime : Math.Clamp(1f - (_blink - CloseTime - ShutTime) / OpenTime, 0f, 1f);
    }

    private Glitch? Elsewhere(EntityUid player)
    {
        if (!IsIdle(player) || Transform(player).GridUid is not { } grid)
            return null;

        var places = Tuning.Places.FindAll(place => place != _lastPlace);
        if (places.Count == 0)
            places = Tuning.Places;

        var pick = _random.Pick(places);
        _lastPlace = pick;
        return new PlaceGlitch(this, player, grid, _prototypes.Index(pick));
    }

    public GlitchStage Build(TechnovoidGlitchPlacePrototype place)
    {
        return new GlitchStage(EntityManager, _random, _tiles, place);
    }

    public WorldEye? Leave(EntityUid player, MapCoordinates to)
    {
        return _away.Leave(player, to);
    }

    public void Return()
    {
        _away.Return();
    }

    public Vector2 Heading()
    {
        return _away.Heading();
    }

    public bool IsHeld(BoundKeyFunction function)
    {
        return _away.IsHeld(function);
    }

    public bool IsMoved(EntityUid player, EntityUid grid, Vector2 spot, float stray)
    {
        return TerminatingOrDeleted(grid) || Transform(player).GridUid != grid || Vector2.Distance(Here(player, grid), spot) > stray;
    }

    public GlitchBody RaiseSelf(EntityUid player, EntityUid grid, Vector2 spot)
    {
        return Raise(player, Identity.Name(player, EntityManager), Description(player), grid, spot);
    }

    public GlitchBody RaiseSomeone(EntityUid grid, Vector2 spot)
    {
        return Raise(Someone(), grid, spot);
    }

    public void SayPlace(GlitchBody body)
    {
        Say(body, Line("place", PlaceLines));
    }

    public EntityUid? Hum(SoundSpecifier? sound)
    {
        return sound == null || _viewer is not { } player ? null : _audio.PlayGlobal(sound, player, sound.Params.WithLoop(true))?.Entity;
    }

    public void Silence(EntityUid? sound)
    {
        if (sound is { } uid && !TerminatingOrDeleted(uid))
            _audio.Stop(uid);
    }
}
