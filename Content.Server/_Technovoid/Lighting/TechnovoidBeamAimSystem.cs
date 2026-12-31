using Content.Shared._Technovoid.Lighting;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Lighting;

public sealed partial class TechnovoidBeamAimSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(0.04);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<TechnovoidBeamAimEvent>(OnAim);
    }

    private void OnAim(TechnovoidBeamAimEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } body || !double.IsFinite(args.Aim.Theta))
            return;

        var aim = EnsureComp<TechnovoidBeamAimComponent>(body);
        if (aim.NextUpdate > _timing.CurTime)
            return;

        aim.NextUpdate = _timing.CurTime + Gap;
        aim.Aim = args.Aim.Reduced();
        Dirty(body, aim);
    }
}
