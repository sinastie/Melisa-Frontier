using System.Numerics;
using Content.Shared._LuaM.Gore;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Random;

namespace Content.Client._LuaM.Fluids.Liquid;

public sealed partial class LiquidSystem
{
    private const float StillSpeed = 0.3f;
    private const float SplashSpeed = 3.5f;
    private const float MaxJump = 1.5f;
    private const float Stride = 0.42f;
    private const float DragStep = 0.09f;
    private const int MaxDragSteps = 6;
    private const float StepWidth = 0.085f;
    private const float WetLoss = 0.93f;
    private const float DriestSole = 0.12f;
    private const float FullBleed = 5f;
    private const float MaxBleed = 1.1f;
    private const float DeadBleed = 0.25f;
    private const float JetBleed = 0.15f;

    private readonly Dictionary<EntityUid, LiquidWalker> _walkers = new();
    private readonly List<(EntityUid Frame, Vector2 Feet)> _bleeders = new();
    private readonly List<EntityUid> _forgotten = new();

    private void UpdateWalkers(float delta)
    {
        _bleeders.Clear();
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var mob, out var xform, out var sprite))
        {
            if (!sprite.Visible
                || !TryLocate(uid, xform, out var frame, out var spot)
                || TryComp<StealthComponent>(uid, out var stealth) && stealth.Enabled)
                continue;

            var walker = Follow(uid, frame, spot, delta, out var moved);
            var alive = mob.CurrentState == MobState.Alive;
            var standing = alive && IsStanding(uid);
            var feet = standing ? spot - UpIn(frame) * FootDrop : spot;
            var bleed = 0f;
            var material = walker.Soaked;
            if (TryComp<LuaMBleedingComponent>(uid, out var bleeding) && bleeding.Amount > 0f)
            {
                bleed = MathF.Min(alive ? MaxBleed : DeadBleed, bleeding.Amount / FullBleed);
                material = MaterialOf(bleeding.Reagent);
                _bleeders.Add((frame, feet));
                Bleed(new LiquidSource(frame, feet, walker.Velocity, standing ? StandRaise : 0f, material),
                    walker, bleed, standing, delta);
            }

            if (moved <= 0f || walker.Velocity.LengthSquared() < StillSpeed * StillSpeed)
                continue;

            walker.Distance += moved;
            if (!standing)
                Drag(walker, frame, spot, bleed, material);
            else if (HasComp<HumanoidAppearanceComponent>(uid))
                Step(walker, frame, feet);
            else
                walker.Distance = 0f;
        }
    }

    private LiquidWalker Follow(EntityUid uid, EntityUid frame, Vector2 spot, float delta, out float moved)
    {
        if (!_walkers.TryGetValue(uid, out var walker))
        {
            walker = new LiquidWalker { Heading = Between(0f, MathF.Tau), NextBeat = 0.4f };
            for (var i = 0; i < walker.Lanes.Length; i++)
                walker.Lanes[i] = new Vector2(Between(-0.2f, 0.2f), Between(0.6f, 1f));

            _walkers[uid] = walker;
        }

        var shift = spot - walker.Last;
        moved = shift.Length();
        if (walker.Frame != frame || _frame - walker.Seen > 1 || moved > MaxJump)
        {
            walker.Velocity = Vector2.Zero;
            moved = 0f;
        }
        else
        {
            walker.Velocity = Vector2.Lerp(walker.Velocity, shift / delta, 0.35f);
        }

        walker.Frame = frame;
        walker.Last = spot;
        walker.Seen = _frame;
        return walker;
    }

    private void Bleed(in LiquidSource source, LiquidWalker walker, float bleed, bool standing, float delta)
    {
        walker.NextDrip -= delta;
        if (walker.NextDrip <= 0f)
        {
            walker.NextDrip = Between(0.5f, 1.3f) / (0.35f + bleed) / MathF.Max(0.3f, _share);
            Toss(source, Jitter(0.08f), Jitter(0.15f), Between(0.15f, 0.3f), 0f, Between(0.026f, 0.04f));
        }

        if (!standing)
            return;

        walker.NextBeat -= delta;
        if (walker.NextBeat <= 0f && bleed > JetBleed)
        {
            walker.NextBeat = (1.25f - 0.7f * MathF.Min(1f, bleed)) * Between(0.7f, 1.35f);
            walker.Heading += Between(-0.6f, 0.6f);
            Jet(source, walker.Heading, 0.6f + bleed * 2f, 2f + bleed * 4f, Speck(bleed * 0.5f));
        }

        var speed = walker.Velocity.Length();
        if (speed < StillSpeed || !_random.Prob(Math.Clamp(delta * (0.8f + bleed * 2.6f) * MathF.Min(1f, bleed * 4f), 0f, 1f)))
            return;

        var spot = source.Position + Jitter(0.08f);
        if (IsFloor(source.Frame, spot))
        {
            Smear(Mark(source.Frame, spot, walker.Velocity / speed, source.Material, Between(1.1f, 1.9f)),
                Between(0.25f, 0.5f), Between(0.04f, 0.065f));
        }
    }

    private void Step(LiquidWalker walker, EntityUid frame, Vector2 feet)
    {
        if (walker.Distance < Stride)
            return;

        walker.Distance %= Stride;
        walker.Left = !walker.Left;
        var speed = walker.Velocity.Length();
        var forward = walker.Velocity / speed;
        var side = walker.Left ? -1f : 1f;
        var spot = feet + new Vector2(-forward.Y, forward.X) * (StepWidth * side);
        if (!IsFloor(frame, spot))
            return;

        if (IsWet(frame, spot, out var material))
        {
            walker.Wet = 1f;
            walker.Soaked = material;
            Ripple(frame, spot, 1f);
            if (speed < SplashSpeed)
                return;

            var heading = MathF.Atan2(forward.Y, forward.X);
            var source = new LiquidSource(frame, spot, Vector2.Zero, 0f, material);
            for (var i = 0; i < 3; i++)
            {
                Toss(source, Vector2.Zero, Direction(heading + Between(-1.2f, 1.2f)) * Between(0.4f, 1.6f),
                    0.05f, Between(0.5f, 1.2f), Between(0.014f, 0.026f));
            }

            return;
        }

        if (walker.Wet <= DriestSole)
            return;

        var size = 0.85f + 0.3f * walker.Wet;
        var stain = Mark(frame, spot, forward, walker.Soaked, Between(0.9f, 1.4f));
        stain.Track = true;
        stain.Faint = MathF.Max(0f, 1f - walker.Wet * 1.25f) * 0.85f;
        stain.Add(0.085f, 0.012f * side, 0.044f * size);
        stain.Add(0.045f, 0.008f * side, 0.046f * size);
        stain.Add(0.005f, 0f, 0.036f * size);
        stain.Add(-0.075f, 0f, 0.04f * size);
        walker.Wet *= WetLoss;
    }

    private void Drag(LiquidWalker walker, EntityUid frame, Vector2 spot, float bleed, LiquidMaterial material)
    {
        if (walker.Distance < DragStep)
            return;

        if (IsWet(frame, spot, out var soaked))
        {
            walker.Wet = 1f;
            walker.Soaked = soaked;
        }

        var forward = Vector2.Normalize(walker.Velocity);
        walker.Distance = MathF.Min(walker.Distance, DragStep * MaxDragSteps);
        while (walker.Distance >= DragStep)
        {
            walker.Distance -= DragStep;
            var trail = spot - forward * walker.Distance;
            if (bleed <= 0f && walker.Wet <= DriestSole || !IsFloor(frame, trail))
                continue;

            var force = bleed > walker.Wet * 0.6f ? bleed : walker.Wet * 0.6f;
            DragMark(walker, frame, trail, forward, force, bleed > 0f ? material : walker.Soaked);
            walker.Wet *= 0.985f;
        }
    }

    private void DragMark(LiquidWalker walker, EntityUid frame, Vector2 spot, Vector2 forward, float bleed, in LiquidMaterial material)
    {
        walker.Flow = _random.Prob(0.04f) ? _random.NextFloat() : Math.Clamp(walker.Flow + Between(-0.12f, 0.12f), 0f, 1f);
        var flow = walker.Flow;
        var width = 0.052f * (0.55f + 0.6f * bleed);
        var gap = 2.3f - 1.3f * flow;
        var body = 0.6f + 0.75f * flow;
        var thin = MathF.Max(0f, 0.4f - flow) / 0.4f;
        var stain = Mark(frame, spot, forward, material, Between(1.2f, 1.8f));
        stain.Track = true;
        stain.Faint = MathF.Max(0f, 0.55f - bleed * 0.5f) + thin * 0.25f;
        for (var i = 0; i < walker.Lanes.Length; i++)
        {
            var side = i - 1;
            var lane = walker.Lanes[i];
            lane.X = Math.Clamp(lane.X + Between(-0.07f, 0.07f), -0.4f, 0.4f);
            lane.Y = Math.Clamp(lane.Y + Between(-0.08f, 0.08f), side == 0 ? 0.8f : 0.5f, 1f);
            walker.Lanes[i] = lane;
            if (side != 0 && _random.Prob(thin * 0.5f))
                continue;

            for (var j = 0; j < 5; j++)
            {
                stain.Add(-0.06f + j * 0.032f,
                    (side * gap + lane.X) * width + Between(-0.003f, 0.003f),
                    width * (side == 0 ? 1.05f : 0.85f) * lane.Y * body * Between(0.85f, 1f));
            }
        }

        if (flow > 0.6f && _random.Prob(0.35f))
        {
            stain.Add(Between(-0.04f, 0.04f), width * Between(1.6f, 2.8f) * (_random.Prob(0.5f) ? -1f : 1f),
                width * Between(0.8f, 1.5f));
        }
    }

    private bool IsWet(EntityUid frame, Vector2 spot, out LiquidMaterial material)
    {
        if (TryGetPool(frame, spot.Floored(), out var pool) && pool.Dry < 0.55f && pool.Shown > 0.1f)
        {
            var reach = 0.15f + 0.62f * MathF.Pow(MathF.Min(1f, pool.Shown), 0.75f);
            if (Vector2.DistanceSquared(spot, pool.Position) < reach * reach)
            {
                material = pool.Material;
                return true;
            }
        }

        foreach (var stain in _stains)
        {
            if (stain.Track
                || stain.Wall
                || stain.Count <= 6
                || stain.Frame != frame
                || stain.Age >= stain.Life * 0.4f
                || Vector2.DistanceSquared(spot, stain.Position) >= 0.35f * 0.35f)
                continue;

            material = stain.Material;
            return true;
        }

        material = default;
        return false;
    }
}
