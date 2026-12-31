using System.Numerics;
using Content.Client._Technovoid.HostVeil;
using Content.Client.Camera;
using Content.Shared._Technovoid.AdminArrival;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class AdminArrivalSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private CameraRecoilSystem _recoil = default!;
    [Dependency] private HostVeilSystem _veil = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private TransformSystem _transform = default!;

    private const float FreshWindow = 1f;
    private const float ShakeReach = 10f;
    private static readonly ProtoId<ShaderPrototype> AddShader = "LuaMAdminArrivalAdd";
    private static readonly ProtoId<ShaderPrototype> MixShader = "unshaded";
    private static readonly ResPath Art = new("/Textures/_LuaM/Interface/AdminArrival");
    private static readonly ResPath PodRsi = new("/Textures/_WG/DecorImport/Structures/Decoration/droppod.rsi");

    public readonly List<ArrivalFrame> Frames = new();

    private readonly Dictionary<EntityUid, ArrivalRun> _runs = new();
    private readonly Dictionary<EntityUid, (Color Color, bool Visible)> _covered = new();
    private readonly HashSet<EntityUid> _touched = new();
    private readonly List<EntityUid> _finished = new();
    private AdminArrivalBackOverlay _back = default!;
    private AdminArrivalFrontOverlay _front = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(HostVeilSystem));
        SubscribeLocalEvent<AdminArrivalEffectComponent, ComponentShutdown>(OnShutdown);

        var brush = new ArrivalBrush(
            _prototypes.Index(AddShader).Instance(),
            _prototypes.Index(MixShader).Instance(),
            _resources.GetResource<TextureResource>(Art / "glow.png").Texture,
            _resources.GetResource<TextureResource>(Art / "puff.png").Texture);
        var painter = new ArrivalPainter(
            brush,
            _sprites.Frame0(new SpriteSpecifier.Rsi(PodRsi, "pod")),
            _sprites.Frame0(new SpriteSpecifier.Rsi(PodRsi, "pod_open")));
        _back = new AdminArrivalBackOverlay(this, painter);
        _front = new AdminArrivalFrontOverlay(this, painter);
        _overlays.AddOverlay(_back);
        _overlays.AddOverlay(_front);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_back);
        _overlays.RemoveOverlay(_front);
    }

    public bool TryPlace(EntityUid uid, MapId map, out Vector2 position)
    {
        position = default;
        if (!TryComp(uid, out TransformComponent? xform) || xform.MapID != map)
            return false;

        position = _transform.GetWorldPosition(xform);
        return true;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Frames.Clear();
        _touched.Clear();
        var query = AllEntityQuery<AdminArrivalEffectComponent>();
        while (query.MoveNext(out var uid, out var effect))
        {
            if (!_prototypes.TryIndex(effect.Effect, out var proto))
                continue;

            var run = GetRun(uid, effect);
            var elapsed = (float) (_timing.RealTime - run.Began).TotalSeconds;
            var moment = effect.Leaving ? effect.From - elapsed * AdminArrivalEffectComponent.LeaveSpeed : elapsed;
            if (moment >= 0f && moment <= proto.Life)
                Frames.Add(new ArrivalFrame(uid, proto.Look, moment, uid.Id % 89 + 1));

            Shine(uid, proto, moment);
            if (!effect.Leaving && !run.Shaken && moment >= proto.Hit)
            {
                run.Shaken = true;
                Shake(uid, proto);
            }

            if (effect.Target is { } target && moment <= proto.Life)
                Cover(target, proto.Look, moment);
        }

        Uncover();
    }

    private ArrivalRun GetRun(EntityUid uid, AdminArrivalEffectComponent effect)
    {
        if (_runs.TryGetValue(uid, out var run))
            return run;

        var elapsed = _timing.CurTime - effect.Start;
        if (elapsed.TotalSeconds < FreshWindow)
            elapsed = TimeSpan.Zero;
        run = new ArrivalRun { Began = _timing.RealTime - elapsed };
        _runs[uid] = run;
        return run;
    }

    private void Shine(EntityUid uid, AdminArrivalPrototype proto, float moment)
    {
        if (!TryComp(uid, out PointLightComponent? light))
            return;

        _lights.SetColor(uid, proto.Light, light);
        _lights.SetEnergy(uid, proto.LightEnergy * ArrivalPainter.Bump(moment, 0f, proto.Reveal, proto.Reveal + 0.15f, proto.Life), light);
    }

    private void Shake(EntityUid uid, AdminArrivalPrototype proto)
    {
        if (proto.Shake <= 0f
            || _player.LocalEntity is not { } self
            || !TryPlace(self, Transform(uid).MapID, out var here))
        {
            return;
        }

        var delta = here - _transform.GetWorldPosition(uid);
        var distance = delta.Length();
        if (distance >= ShakeReach)
            return;

        var direction = distance < 0.1f ? Vector2.UnitY : delta / distance;
        _recoil.KickCamera(self, direction * proto.Shake * (1f - distance / ShakeReach));
    }

    private void Cover(EntityUid target, AdminArrivalLook look, float moment)
    {
        if (!TryComp(target, out SpriteComponent? sprite))
            return;

        var fade = _veil.Fade(target);
        if (!_covered.TryGetValue(target, out var before))
        {
            before = (fade < 1f ? sprite.Color.WithAlpha(1f) : sprite.Color, sprite.Visible);
            _covered[target] = before;
        }

        _touched.Add(target);
        var (alpha, tint) = ArrivalPainter.Body(look, moment);
        var color = before.Color * tint;
        _sprites.SetColor((target, sprite), color.WithAlpha(before.Color.A * alpha * fade));
        _sprites.SetVisible((target, sprite), before.Visible && alpha > 0f);
    }

    private void Uncover()
    {
        _finished.Clear();
        foreach (var (target, before) in _covered)
        {
            if (_touched.Contains(target))
                continue;

            _finished.Add(target);
            if (TerminatingOrDeleted(target) || !TryComp(target, out SpriteComponent? sprite))
                continue;

            _sprites.SetColor((target, sprite), before.Color.WithAlpha(before.Color.A * _veil.Fade(target)));
            _sprites.SetVisible((target, sprite), before.Visible);
        }

        foreach (var target in _finished)
            _covered.Remove(target);
    }

    private void OnShutdown(Entity<AdminArrivalEffectComponent> ent, ref ComponentShutdown args)
    {
        _runs.Remove(ent.Owner);
    }

    private sealed class ArrivalRun
    {
        public TimeSpan Began;
        public bool Shaken;
    }
}

public readonly record struct ArrivalFrame(EntityUid Uid, AdminArrivalLook Look, float Moment, int Seed);
