using System.Linq;
using System.Numerics;
using Content.Server.Power.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiGunSystem : EntitySystem
{
    [Dependency] private TechnovoidAiArmsSystem _arms = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedWieldableSystem _wield = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float RangeSlack = 1.5f;

    public bool Armed(EntityUid uid)
    {
        return HasComp<TechnovoidAiGunComponent>(uid) && _gun.TryGetGun(uid, out var gun, out _) &&
            (Rounds(gun) > 0 || Recharges(gun) || _arms.Carries(uid, gun)) && Grippable(uid, gun);
    }

    public bool Engage(EntityUid uid, EntityUid target, float distance)
    {
        if (!TryComp<TechnovoidAiGunComponent>(uid, out var aim))
            return false;

        if (aim.Target == target && distance <= aim.Range + RangeSlack)
            return true;

        if (distance > aim.Range)
        {
            Disengage(uid);
            return false;
        }

        var now = _timing.CurTime;
        aim.Target = target;
        aim.Clear = Open(uid, _transform.GetMapCoordinates(uid), target);
        aim.ReadyAt = now + aim.Reaction;
        aim.NextGlance = now + aim.Glance;
        return true;
    }

    public void Disengage(EntityUid uid)
    {
        if (!TryComp<TechnovoidAiGunComponent>(uid, out var aim) || aim.Target == null)
            return;

        aim.Target = null;
        if (TryComp<CombatModeComponent>(uid, out var mode))
            _combat.SetInCombatMode(uid, false, mode);
    }

    public bool Blocked(EntityUid uid)
    {
        return TryComp<TechnovoidAiGunComponent>(uid, out var aim) && aim.Target != null && !aim.Clear;
    }

    public float Range(EntityUid uid)
    {
        return TryComp<TechnovoidAiGunComponent>(uid, out var aim) ? aim.Range : 0f;
    }

    public float Near(EntityUid uid)
    {
        return TryComp<TechnovoidAiGunComponent>(uid, out var aim) ? aim.Near : 0f;
    }

    public bool Open(EntityUid shooter, MapCoordinates from, EntityUid target, float margin = 0f)
    {
        var to = _transform.GetMapCoordinates(target);
        if (from.MapId != to.MapId)
            return false;

        var path = to.Position - from.Position;
        var length = path.Length();
        if (length < 0.01f)
            return true;

        var direction = path / length;
        if (margin <= 0f)
            return Lane(shooter, from.MapId, from.Position, direction, length, target);

        var side = new Vector2(-direction.Y, direction.X) * margin;
        return Lane(shooter, from.MapId, from.Position + side, direction, length, target) &&
            Lane(shooter, from.MapId, from.Position - side, direction, length, target);
    }

    private bool Lane(EntityUid shooter, MapId map, Vector2 from, Vector2 direction, float length, EntityUid target)
    {
        var mask = _gun.TryGetGun(shooter, out var gun, out _) && HasComp<HitscanBatteryAmmoProviderComponent>(gun)
            ? CollisionGroup.Opaque | CollisionGroup.LaserImpassable
            : CollisionGroup.BulletImpassable;
        var ray = new CollisionRay(from, direction, (int) mask);
        foreach (var hit in _physics.IntersectRay(map, ray, length, shooter, false))
        {
            if (hit.HitEntity != target && !Passable(shooter, hit.HitEntity))
                return false;
        }

        return true;
    }

    private bool Passable(EntityUid shooter, EntityUid hit)
    {
        if (TryComp<RequireProjectileTargetComponent>(hit, out var lying) && lying.Active)
            return true;

        return HasComp<MobStateComponent>(hit) && (!_mobs.IsAlive(hit) || Enemy(shooter, hit));
    }

    private bool Enemy(EntityUid shooter, EntityUid other)
    {
        if (_factions.GetHostiles(shooter).Contains(other))
            return true;

        if (!TryComp<NpcFactionMemberComponent>(shooter, out var mine) || !TryComp<NpcFactionMemberComponent>(other, out var theirs) ||
            _factions.IsEntityFriendly((shooter, mine), (other, theirs)))
            return false;

        var hostile = mine.HostileFactions;
        var factions = theirs.Factions;
        return hostile.Overlaps(factions);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidAiGunComponent, TechnovoidAiComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var aim, out var ai, out var xform))
        {
            if (aim.Target is not { } target)
                continue;

            if (!ai.Controlled || !_mobs.IsAlive(uid) || TerminatingOrDeleted(target) || !_mobs.IsAlive(target) ||
                Transform(target).MapID != xform.MapID)
            {
                Disengage(uid);
                continue;
            }

            if (now >= aim.NextGlance)
            {
                aim.NextGlance = now + aim.Glance;
                aim.Clear = _examine.InRangeUnOccluded(uid, target, aim.Range + RangeSlack) &&
                    Open(uid, _transform.GetMapCoordinates(xform), target);
            }

            if (!aim.Clear || now < aim.ReadyAt || !_gun.TryGetGun(uid, out var gunUid, out var gun) || !_gun.CanShoot(gun))
                continue;

            if (Rounds(gunUid) <= 0)
            {
                if (!Recharges(gunUid) && !_arms.Carries(uid, gunUid))
                    Disengage(uid);
                continue;
            }

            if (Gripped(uid, gunUid))
                Shoot((uid, aim, xform), (gunUid, gun), target);
        }
    }

    private void Shoot(Entity<TechnovoidAiGunComponent, TransformComponent> ent, Entity<GunComponent> gun, EntityUid target)
    {
        var (uid, aim, xform) = ent;
        var from = _transform.GetWorldPosition(xform);
        var to = _transform.GetWorldPosition(target);
        if (gun.Comp.ProjectileSpeedModified > 0f && !HasComp<HitscanBatteryAmmoProviderComponent>(gun) &&
            TryComp<PhysicsComponent>(target, out var body))
            to += body.LinearVelocity * Vector2.Distance(from, to) / gun.Comp.ProjectileSpeedModified;

        to = Scatter(aim, from, to);
        var path = to - from;
        var length = path.Length();
        if (length > 0.01f && !Lane(uid, xform.MapID, from, path / length, length, target))
        {
            aim.Clear = false;
            return;
        }

        _transform.SetWorldRotation(uid, path.ToWorldAngle());
        if (TryComp<CombatModeComponent>(uid, out var mode))
            _combat.SetInCombatMode(uid, true, mode);
        _gun.SetTarget(gun.Comp, target);
        _gun.AttemptShoot(uid, gun, gun.Comp, _transform.ToCoordinates(new MapCoordinates(to, xform.MapID)));
    }

    private Vector2 Scatter(TechnovoidAiGunComponent aim, Vector2 origin, Vector2 target)
    {
        var deviation = _random.Prob(aim.MissChance)
            ? _random.NextFloat(aim.MissMin, aim.MissMax) * (_random.Prob(0.5f) ? 1f : -1f)
            : _random.NextFloat(-aim.Spread, aim.Spread);
        return origin + Angle.FromDegrees(deviation).RotateVec(target - origin);
    }

    private bool Gripped(EntityUid uid, EntityUid gun)
    {
        if (!HasComp<GunRequiresWieldComponent>(gun) || !TryComp<WieldableComponent>(gun, out var wieldable) || wieldable.Wielded)
            return true;

        return _wield.TryWield(gun, wieldable, uid);
    }

    private bool Grippable(EntityUid uid, EntityUid gun)
    {
        return !HasComp<GunRequiresWieldComponent>(gun) || !TryComp<WieldableComponent>(gun, out var wieldable) || wieldable.Wielded ||
            _wield.CanWield(gun, wieldable, uid, true);
    }

    public bool Recharges(EntityUid gun)
    {
        return HasComp<RechargeBasicEntityAmmoComponent>(gun) || HasComp<BatterySelfRechargerComponent>(gun);
    }

    public int Rounds(EntityUid gun)
    {
        var ev = new GetAmmoCountEvent();
        RaiseLocalEvent(gun, ref ev);
        return ev.Count;
    }
}
