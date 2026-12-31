using Content.Shared._Technovoid.HostVeil;
using Robust.Client.GameObjects;

namespace Content.Client._Technovoid.HostVeil;

public sealed partial class HostVeilSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const float Veiled = 0.45f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HostVeilComponent, ComponentShutdown>(OnShutdown);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = AllEntityQuery<HostVeilComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out _, out var sprite))
            _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(Veiled));
    }

    public float Fade(EntityUid uid)
    {
        return HasComp<HostVeilComponent>(uid) ? Veiled : 1f;
    }

    private void OnShutdown(Entity<HostVeilComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp(ent, out SpriteComponent? sprite))
            _sprite.SetColor((ent.Owner, sprite), sprite.Color.WithAlpha(1f));
    }
}
