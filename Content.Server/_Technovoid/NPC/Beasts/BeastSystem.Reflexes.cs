using System.Numerics;
using Content.Server._Technovoid.NPC.Combat;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.NPC.Beasts;

public sealed partial class BeastSystem
{
    private const float Step = 0.05f;
    private const float Probe = 0.8f;
    private const float Personal = 1.1f;
    private const float PounceMin = 1.9f;
    private const float PounceSpeed = 9f;
    private const float RunningPrey = 1.6f;
    private static readonly float[] Turns = [0f, 25f, -25f, 50f, -50f, 80f, -80f, 115f, -115f];

    private float _elapsed;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < Step)
            return;

        _elapsed %= Step;
        for (var i = _hunting.Count - 1; i >= 0; i--)
        {
            if (i < _hunting.Count)
                React(_hunting[i]);
        }
    }

    private void React(Entity<BeastComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<TechnovoidAiComponent>(ent, out var ai) || !ai.Controlled)
        {
            Forget(ent);
            return;
        }

        var beast = ent.Comp;
        if (Paused(ent) || !_mobs.IsAlive(ent) || HasComp<StunnedComponent>(ent) || HasComp<KnockedDownComponent>(ent)
            || HasComp<ThrownItemComponent>(ent)
            || beast.Phase is BeastPhase.Calm or BeastPhase.Track
            || beast.Prey is not { } prey || TerminatingOrDeleted(prey)
            || Transform(ent).GridUid is not { } gridUid || Transform(prey).GridUid != gridUid
            || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var here = _navigation.LocalPosition(grid, ent);
        var there = _navigation.LocalPosition(grid, prey);
        var toward = there - here;
        var distance = toward.Length();
        if (distance > beast.Mind.Sight)
            return;

        var forward = distance > 0.01f ? toward / distance : Vector2.UnitY;
        if (beast.Phase == BeastPhase.Flee)
        {
            if (distance < 1.3f)
                Bite(ent, prey, distance);
            return;
        }

        if (!_navigation.IsClear(grid, here, there))
        {
            Bite(ent, prey, distance);
            return;
        }

        var speed = VelocityOf(prey, grid);
        Shift(ent, prey, distance, Vector2.Dot(speed, forward));
        var heading = beast.Phase switch
        {
            BeastPhase.Stalk => Creep(ent, ai, prey, grid, here, there, forward),
            BeastPhase.Prowl => Circle(ent, ai, distance, forward),
            BeastPhase.Recoil => Back(ent, ai, forward),
            _ => Rush(ent, ai, prey, distance, forward, toward, speed, grid),
        };

        heading += Shove(ent, grid, here);
        if (heading.LengthSquared() < 0.01f)
        {
            _navigation.Lead(ent, grid, Vector2.Zero);
            return;
        }

        var power = MathF.Min(1f, heading.Length());
        _navigation.Lead(ent, grid, FindWay(grid, here, Vector2.Normalize(heading)) * power);
    }

    private void Shift(Entity<BeastComponent> ent, EntityUid prey, float distance, float escaping)
    {
        var beast = ent.Comp;
        var now = _timing.CurTime;
        switch (beast.Phase)
        {
            case BeastPhase.Stalk:
                if (distance < beast.Mind.Near * 0.7f || now >= beast.PhaseUntil || now - beast.HurtAt < Smarting
                    || distance < beast.Mind.Near && IsWatching(prey, ent))
                    Enter(beast, BeastPhase.Prowl, 0f, 0.5f);
                break;
            case BeastPhase.Prowl:
                if (escaping > RunningPrey || distance < beast.Mind.Ring + 2f && CanClaim(ent, prey)
                    && (now >= beast.PhaseUntil || !IsWatching(prey, ent)))
                {
                    beast.BitesLeft = beast.Mind.Bites > 0 ? _random.Next(1, beast.Mind.Bites + 1) : int.MaxValue;
                    Enter(beast, BeastPhase.Charge, 3f, 5f);
                }
                else if (_random.Prob(0.01f))
                {
                    beast.Side = -beast.Side;
                }

                break;
            case BeastPhase.Charge:
                if (beast.BitesLeft <= 0)
                    Enter(beast, BeastPhase.Recoil, 0.45f, 0.9f);
                else if (now >= beast.PhaseUntil && beast.Mind.Bites > 0)
                    Enter(beast, BeastPhase.Prowl, 0.3f, 1f);
                break;
            case BeastPhase.Recoil:
                if (now >= beast.PhaseUntil)
                    Enter(beast, BeastPhase.Prowl, 0.3f, 1.3f);
                break;
        }
    }

    private bool CanClaim(Entity<BeastComponent> ent, EntityUid prey)
    {
        var claimed = 0;
        foreach (var other in _hunting)
        {
            if (other.Owner != ent.Owner && other.Comp.Prey == prey && other.Comp.Phase == BeastPhase.Charge)
                claimed++;
        }

        return claimed < ent.Comp.Mind.Attackers;
    }

    private Vector2 Creep(EntityUid uid, TechnovoidAiComponent ai, EntityUid prey, EntityUid grid, Vector2 here, Vector2 there, Vector2 forward)
    {
        ai.Sprint = false;
        var gaze = (_transform.GetWorldRotation(prey) - _transform.GetWorldRotation(grid)).ToWorldVec();
        var behind = there - gaze * 2.5f - here;
        return behind.LengthSquared() > 0.25f ? Vector2.Normalize(behind) : forward;
    }

    private static Vector2 Circle(Entity<BeastComponent> ent, TechnovoidAiComponent ai, float distance, Vector2 forward)
    {
        var gap = distance - ent.Comp.Mind.Ring;
        ai.Sprint = MathF.Abs(gap) > 1.2f;
        var around = new Vector2(-forward.Y, forward.X) * ent.Comp.Side;
        return forward * Math.Clamp(gap, -1f, 1.5f) + around * 0.85f;
    }

    private static Vector2 Back(Entity<BeastComponent> ent, TechnovoidAiComponent ai, Vector2 forward)
    {
        ai.Sprint = true;
        return new Vector2(-forward.Y, forward.X) * (ent.Comp.Side * 0.8f) - forward;
    }

    private Vector2 Rush(Entity<BeastComponent> ent, TechnovoidAiComponent ai, EntityUid prey, float distance, Vector2 forward,
        Vector2 toward, Vector2 speed, EntityUid grid)
    {
        ai.Sprint = true;
        if (Bite(ent, prey, distance))
            ent.Comp.BitesLeft--;

        if (TryPounce(ent, toward, speed, distance, grid))
            return Vector2.Zero;

        var across = new Vector2(-forward.Y, forward.X);
        var aim = toward + speed * MathF.Min(0.6f, distance / 5f);
        if (distance > 2.5f)
        {
            aim += across * (ent.Comp.Side * MathF.Min(1.5f, distance * 0.3f));
            if (_timing.CurTime - ent.Comp.HurtAt < Smarting)
                aim += across * (MathF.Sin((float) _timing.CurTime.TotalSeconds * 5f + ent.Owner.Id) * distance * 0.45f);
        }

        return distance < 0.6f || aim.LengthSquared() < 0.01f ? Vector2.Zero : Vector2.Normalize(aim);
    }

    private bool Bite(Entity<BeastComponent> ent, EntityUid prey, float distance)
    {
        if (!_melee.TryGetWeapon(ent, out var weaponUid, out var weapon) || distance > weapon.Range
            || weapon.NextAttack > _timing.CurTime)
            return false;

        if (!_random.Prob(MissChance) || !TryComp<PhysicsComponent>(prey, out var body) || body.LinearVelocity.LengthSquared() < 0.1f)
            return _melee.AttemptLightAttack(ent, weaponUid, weapon, prey);

        _melee.AttemptLightAttackMiss(ent, weaponUid, weapon, Transform(prey).Coordinates.Offset(_random.NextVector2(0.5f)));
        return true;
    }

    private bool TryPounce(Entity<BeastComponent> ent, Vector2 toward, Vector2 speed, float distance, EntityUid grid)
    {
        var beast = ent.Comp;
        var now = _timing.CurTime;
        if (distance < PounceMin || distance > beast.Mind.Pounce || now < beast.NextPounce || _gravity.IsWeightless(ent.Owner))
            return false;

        beast.NextPounce = now + TimeSpan.FromSeconds(_random.NextFloat(4f, 7f));
        var leap = toward + speed * (distance / PounceSpeed);
        leap *= MathF.Max(0.1f, 1f - 0.6f / distance);
        _throwing.TryThrow(ent, _transform.GetWorldRotation(grid).RotateVec(leap), PounceSpeed, recoil: false, playSound: false, doSpin: false);
        return true;
    }

    private Vector2 Shove(EntityUid uid, EntityUid grid, Vector2 here)
    {
        var shove = Vector2.Zero;
        foreach (var other in _hunting)
        {
            if (other.Owner == uid || TerminatingOrDeleted(other) || Transform(other).GridUid != grid)
                continue;

            var gap = here - _navigation.LocalPosition(grid, other);
            var distance = gap.Length();
            if (distance > 0.01f && distance < Personal)
                shove += gap / distance * (1f - distance / Personal);
        }

        return shove;
    }

    private Vector2 FindWay(Entity<MapGridComponent> grid, Vector2 here, Vector2 heading)
    {
        foreach (var turn in Turns)
        {
            var way = Angle.FromDegrees(turn).RotateVec(heading);
            if (_navigation.IsClear(grid, here, here + way * Probe))
                return way;
        }

        return Vector2.Zero;
    }

    private Vector2 VelocityOf(EntityUid uid, EntityUid grid)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body))
            return Vector2.Zero;

        return (-_transform.GetWorldRotation(grid)).RotateVec(body.LinearVelocity);
    }
}
