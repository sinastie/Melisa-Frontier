using System.Linq;
using Content.Client.Lobby;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Preferences;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchSystem
{
    private const int MostFaces = 8;
    private const int MostStrangers = 2;
    private const float FaceRange = 14f;
    private static readonly EntProtoId BodyId = "TechnovoidGlitchBody";

    private readonly List<GlitchFace> _faces = new();
    private readonly List<GlitchFace> _strangers = new();
    private TimeSpan _nextFaces;

    public string? Acquaintance()
    {
        return _faces.Count > 0 ? _random.Pick(_faces).Label : null;
    }

    private void Remember(EntityUid player)
    {
        if (_timing.RealTime < _nextFaces)
            return;

        _nextFaces = _timing.RealTime + TimeSpan.FromSeconds(4);
        var here = _transform.GetMapCoordinates(player);
        var query = EntityQueryEnumerator<HumanoidAppearanceComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite, out var xform))
        {
            if (uid == player
                || IsClientSide(uid)
                || xform.MapID != here.MapId
                || (_transform.GetWorldPosition(xform) - here.Position).Length() > FaceRange
                || !IsPresentable((uid, sprite)))
            {
                continue;
            }

            if (_faces.Find(face => face.Source == uid) is { } known)
            {
                Del(known.Portrait);
                _faces.Remove(known);
            }

            _faces.Add(new GlitchFace(Paint((uid, sprite)), Identity.Name(uid, EntityManager), Description(uid), uid));
            if (_faces.Count <= MostFaces)
                continue;

            Del(_faces[0].Portrait);
            _faces.RemoveAt(0);
        }
    }

    private void ForgetFaces()
    {
        foreach (var face in _faces.Concat(_strangers))
            Del(face.Portrait);

        _faces.Clear();
        _strangers.Clear();
    }

    private bool IsPresentable(Entity<SpriteComponent> person)
    {
        return person.Comp.Visible
               && person.Comp.Rotation == Angle.Zero
               && !HasComp<StealthComponent>(person)
               && !_containers.IsEntityInContainer(person)
               && _mobs.IsAlive(person);
    }

    private GlitchFace Someone()
    {
        var away = _faces.Where(face => face.Source is not { } source || TerminatingOrDeleted(source) || !IsNear(source)).ToList();
        return away.Count > 0 && _random.Prob(0.75f) ? _random.Pick(away) : Stranger();

        bool IsNear(EntityUid source)
        {
            return Transform(source).GridUid is { } grid && IsSeen(grid, Here(source, grid));
        }
    }

    private GlitchFace Stranger()
    {
        if (_strangers.Count >= MostStrangers || _strangers.Count > 0 && _random.Prob(0.5f))
            return _random.Pick(_strangers);

        var profile = HumanoidCharacterProfile.RandomWithSpecies();
        var job = _prototypes.Index(_random.Pick(Tuning.Strangers));
        var doll = _ui.GetUIController<LobbyUIController>().LoadProfileEntity(profile, job, true);
        var face = new GlitchFace(Paint(doll), profile.Name, string.Empty, null);
        Del(doll);
        _strangers.Add(face);
        return face;
    }

    private EntityUid Paint(Entity<SpriteComponent?> model)
    {
        var portrait = Spawn(BodyId, MapCoordinates.Nullspace);
        _sprites.CopySprite(model, portrait);
        _sprites.ClearPostShaders(portrait);
        return portrait;
    }

    private string Description(EntityUid uid)
    {
        return MetaData(uid).EntityDescription;
    }
}
