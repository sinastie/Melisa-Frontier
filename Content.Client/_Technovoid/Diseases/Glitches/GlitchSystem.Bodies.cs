using System.Numerics;
using Content.Shared.Movement.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchSystem
{
    [Dependency] private MetaDataSystem _meta = default!;

    private const float RunSpeed = 3.5f;
    private const float RunStride = 2f;
    private const float WalkStride = 1.5f;
    private const float StepVariation = 0.05f;
    private const float LungeReach = 0.35f;
    private static readonly Color HurtColor = Color.FromHex("#FF8080");

    public bool IsGone(GlitchBody body)
    {
        return TerminatingOrDeleted(body.Grid) || body.Uid is { } uid && TerminatingOrDeleted(uid);
    }

    public void Erase(GlitchBody body)
    {
        if (body.Uid is { } uid && !TerminatingOrDeleted(uid))
            QueueDel(uid);
    }

    public GlitchBody Raise(GlitchFace face, EntityUid grid, Vector2 spot)
    {
        return Raise(face.Portrait, face.Label, face.About, grid, spot);
    }

    public GlitchBody Raise(Entity<SpriteComponent?> look, string label, string about, EntityUid grid, Vector2 spot)
    {
        var uid = Spawn(BodyId, new EntityCoordinates(grid, spot));
        _sprites.CopySprite(look, uid);
        _sprites.ClearPostShaders(uid);
        _sprites.SetVisible(uid, true);
        _sprites.SetRotation(uid, Angle.Zero);
        _meta.SetEntityName(uid, label);
        _meta.SetEntityDescription(uid, about);
        return new GlitchBody(uid, grid, spot, label) { Loud = true };
    }

    public GlitchBody Raise(EntProtoId id, EntityUid grid, Vector2 spot)
    {
        var model = Spawn(id, MapCoordinates.Nullspace);
        var body = Raise(model, Name(model), Description(model), grid, spot);
        body.Loud = false;
        Del(model);
        return body;
    }

    public void Place(GlitchBody body, Vector2 spot)
    {
        body.Spot = spot;
        if (body.Uid is { } uid)
            _transform.SetLocalPositionNoLerp(uid, spot);
    }

    public bool Walk(EntityUid player, GlitchBody body, float frameTime)
    {
        var reach = body.Speed * frameTime;
        while (body.Route.Count > 0 && reach > 0f)
        {
            var gap = body.Route[0] - body.Spot;
            var left = gap.Length();
            if (left > reach)
            {
                Move(player, body, gap / left * reach);
                return true;
            }

            Place(body, body.Route[0]);
            body.Route.RemoveAt(0);
            reach -= left;
        }

        return body.Route.Count > 0;
    }

    public void Shift(EntityUid player, GlitchBody body, Vector2 step)
    {
        var next = _ground.Slide(body.Spot, step);
        if (next == body.Spot)
            Face(body, body.Spot + step);
        else
            Move(player, body, next - body.Spot);
    }

    public void Move(EntityUid player, GlitchBody body, Vector2 step)
    {
        Place(body, body.Spot + step);
        Face(body, body.Spot + step);
        body.Walked += step.Length();
        var running = body.Speed > RunSpeed;
        if (!body.Loud || body.Walked < (running ? RunStride : WalkStride))
            return;

        body.Walked = 0f;
        Tread(player, body, running);
    }

    public void Face(GlitchBody body, Vector2 target)
    {
        var look = target - body.Spot;
        if (body.Uid is { } uid && look.LengthSquared() > 0.00001f)
            _transform.SetLocalRotationNoLerp(uid, look.ToWorldAngle());
    }

    public void FacePlayer(EntityUid player, GlitchBody body)
    {
        Face(body, Here(player, body.Grid));
    }

    public void Hide(GlitchBody body)
    {
        if (body.Uid is { } uid)
            _sprites.SetVisible(uid, false);
    }

    public void Topple(GlitchBody body)
    {
        if (body.Uid is not { } uid)
            return;

        _sprites.SetColor(uid, Color.White);
        _sprites.SetRotation(uid, Angle.FromDegrees(90));
    }

    public void Lunge(GlitchBody brawler, GlitchBody victim, float share)
    {
        if (brawler.Uid is not { } uid || victim.Uid is not { } hurt)
            return;

        var gap = victim.Spot - brawler.Spot;
        if (gap.LengthSquared() > 0.00001f)
        {
            var turn = _transform.GetWorldRotation(brawler.Grid) + _eyes.CurrentEye.Rotation;
            _sprites.SetOffset(uid, turn.RotateVec(Vector2.Normalize(gap)) * LungeReach * share);
        }

        _sprites.SetColor(hurt, Color.InterpolateBetween(Color.White, HurtColor, share));
    }

    public void PlayAt(EntityUid player, SoundSpecifier sound, EntityUid grid, Vector2 spot)
    {
        _audio.PlayStatic(sound, player, new EntityCoordinates(grid, spot), sound.Params.WithVariation(sound.Params.Variation ?? StepVariation));
    }

    private void Tread(EntityUid player, GlitchBody body, bool running)
    {
        if (!TryComp<MapGridComponent>(body.Grid, out var map)
            || !_map.TryGetTileRef(body.Grid, map, GlitchGround.Cell(body.Spot), out var tile)
            || _turf.GetContentTileDefinition(tile).FootstepSounds is not { } sound)
        {
            return;
        }

        var volume = sound.Params.Volume + (running ? InputMoverComponent.SprintingSoundModifier : InputMoverComponent.WalkingSoundModifier);
        _audio.PlayStatic(sound, player, new EntityCoordinates(body.Grid, body.Spot), sound.Params.WithVolume(volume).WithVariation(StepVariation));
    }
}
