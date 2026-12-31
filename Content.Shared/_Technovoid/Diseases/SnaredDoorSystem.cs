using Content.Shared.Doors;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared._Technovoid.Diseases;

public sealed partial class SnaredDoorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan TugTime = TimeSpan.FromSeconds(0.8);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidSnaredDoorComponent, BeforeDoorOpenedEvent>(OnBeforeOpened);
    }

    private void OnBeforeOpened(Entity<TechnovoidSnaredDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (args.Cancelled || ent.Comp.Strands <= 0)
            return;

        args.Cancel();
        if (args.User is not { } user || _timing.CurTime < ent.Comp.NextTug)
            return;

        ent.Comp.NextTug = _timing.CurTime + TugTime;
        ent.Comp.Strands--;
        Dirty(ent);
        _popup.PopupClient(Loc.GetString(ent.Comp.Strands > 0 ? "technovoid-snare-tug" : "technovoid-snare-snap"), ent, user);
    }
}
