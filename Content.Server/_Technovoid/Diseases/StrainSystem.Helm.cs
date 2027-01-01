using System.Linq;
using System.Numerics;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private MoverController _movers = default!;

    private const float OpenSpace = 250f;
    private const float SteerSpeed = 14f;
    private static readonly TimeSpan SteerTime = TimeSpan.FromSeconds(20);

    private List<Entity<MapGridComponent>> _around = new();

    private void Steer(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        if (colony.Helm != null || !_cfg.GetCVar(DiseaseCVars.StrainsHelm))
            return;

        if (colony.NextDeed == TimeSpan.Zero)
            colony.NextDeed = now + TimeSpan.FromSeconds(_random.NextFloat(20f, 90f));

        if (now < colony.NextDeed)
            return;

        var query = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ent.Owner || !Touches(colony, _map.TileIndicesFor(ent, grid, xform.Coordinates), Reach) || !CanSteer(ent, uid))
                continue;

            colony.NextDeed = now + TimeSpan.FromMinutes(_random.NextFloat(2f, 5f));
            colony.HelmUntil = now + SteerTime;
            colony.Helm = uid;
            EnsureComp<TechnovoidPossessedHelmComponent>(uid).Input = new ShuttleInput(_random.NextAngle().ToVec() * 0.6f, _random.NextFloat(0.15f, 0.4f) * (_random.Prob(0.5f) ? 1f : -1f), 0f);
            EnsureComp<TechnovoidTakenShuttleComponent>(ent);
            _movers.AddPilot(ent, uid);
            _popup.PopupEntity(Loc.GetString("technovoid-strain-helm-takes"), uid);
            return;
        }
    }

    private void LetGo(EntityUid ship, StrainColony colony)
    {
        if (colony.Helm is not { } helm)
            return;

        colony.Helm = null;
        RemComp<TechnovoidPossessedHelmComponent>(helm);
        RemComp<TechnovoidTakenShuttleComponent>(ship);
    }

    private bool CanSteer(EntityUid ship, EntityUid helm)
    {
        return !TerminatingOrDeleted(helm)
               && Transform(helm).GridUid == ship
               && _receivers.IsPowered(helm)
               && !HasComp<FTLComponent>(ship)
               && _docking.GetDocks(ship).All(dock => dock.Comp.DockedWith == null)
               && IsFarOut(ship);
    }

    private bool IsFarOut(EntityUid ship)
    {
        _around.Clear();
        _map.FindGridsIntersecting(Transform(ship).MapID, Box2.CenteredAround(_transform.GetWorldPosition(ship), new Vector2(OpenSpace * 2f)), ref _around, includeMap: false);
        return _around.All(other => other.Owner == ship || !IsBase(other) && !HasComp<ShuttleDeedComponent>(other));
    }

    private void OnSteer(Entity<TechnovoidPossessedHelmComponent> ent, ref GetShuttleInputsEvent args)
    {
        args.GotInput = true;
        args.Input = ent.Comp.Input;
        args.SetMaxVelocity = SteerSpeed;
    }
}
