using System.Numerics;
using Content.Shared._LuaM.Gore;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Random;
using Content.Shared._Technovoid.Gore;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed partial class LiquidSystem
{
    private const float StillSpeed = 0.3f;
    private const float SplashSpeed = 3.5f;
    private const float MaxJump = 1.5f;
    private const float Stride = 0.42f;
    private const float DragStep = 0.09f;
    private const int MaxDragSteps = 6;
    private const int TrailStrokes = 12;
    private const float TrailPause = 0.25f;
    private const float DragLoss = 0.982f;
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
            var soak = 0f;
            var material = walker.Soaked;
            if (_blood > 0f && TryComp<TechnovoidBleedingComponent>(uid, out var bleeding) && bleeding.Amount > 0f)
            {
                soak = MathF.Min(1f, bleeding.Amount / FullBleed * 0.9f);
                bleed = MathF.Min(alive ? MaxBleed : DeadBleed, bleeding.Amount / FullBleed);
                material = MaterialOf(bleeding.Reagent) with { Blood = true };
                _bleeders.Add((frame, feet));
                Bleed(new LiquidSource(frame, feet, walker.Velocity, standing ? StandRaise : 0f, material),
                    walker, bleed, standing, delta);
            }

            if (moved <= 0f || walker.Velocity.LengthSquared() < StillSpeed * StillSpeed)
            {
                walker.Idle += delta;
                if (walker.Idle > TrailPause)
                    walker.Run = 0f;

                continue;
            }

            walker.Idle = 0f;

            walker.Distance += moved;
            if (!standing)
                Drag(walker, frame, spot, soak, material);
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
            walker = new LiquidWalker
            {
                Heading = Between(0f, MathF.Tau),
                NextBeat = 0.4f,
                Along = Between(0f, 90f),
                Seed = (uint) _random.Next(1, int.MaxValue),
            };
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
            walker.NextDrip = Between(0.5f, 1.3f) / (0.35f + bleed) / MathF.Max(0.1f, _share * _blood);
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
        if (speed < StillSpeed || !_random.Prob(Math.Clamp(delta * (0.8f + bleed * 2.6f) * MathF.Min(1f, bleed * 4f) * _blood, 0f, 1f)))
            return;

        var spot = source.Position + Jitter(0.08f);
        if (IsFloor(source.Frame, spot))
        {
            Smear(Mark(source.Frame, spot, walker.Velocity / speed, source.Material, Between(1.1f, 1.9f)),
                Between(0.25f, 0.5f), Between(0.04f, 0.065f), 0.9f);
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

        if (IsWet(frame, spot, out var material, out var depth))
        {
            walker.Wet = MathF.Max(walker.Wet, depth);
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
        stain.Faint = MathF.Max(0f, 1f - walker.Wet * MathF.Min(1f, AmountOf(walker.Soaked)) * 1.25f) * 0.85f;
        stain.Add(0.085f, 0.012f * side, 0.044f * size);
        stain.Add(0.045f, 0.008f * side, 0.046f * size);
        stain.Add(0.005f, 0f, 0.036f * size);
        stain.Add(-0.075f, 0f, 0.04f * size);
        walker.Wet *= WetLoss;
    }

    private void Drag(LiquidWalker walker, EntityUid frame, Vector2 spot, float soak, LiquidMaterial material)
    {
        if (walker.Distance < DragStep)
            return;

        if (IsWet(frame, spot, out var soaked, out var depth) && depth > walker.Wet)
        {
            walker.Wet = depth;
            walker.Soaked = soaked;
        }

        if (soak > walker.Wet)
        {
            walker.Wet = soak;
            walker.Soaked = material;
        }

        var forward = Vector2.Normalize(walker.Velocity);
        walker.Distance = MathF.Min(walker.Distance, DragStep * MaxDragSteps);
        while (walker.Distance >= DragStep)
        {
            walker.Distance -= DragStep;
            var trail = spot - forward * walker.Distance;
            if (walker.Wet <= DriestSole || !IsFloor(frame, trail))
            {
                walker.Trail = null;
                walker.Run = 0f;
                continue;
            }

            DragMark(walker, frame, trail, forward);
            walker.Wet *= DragLoss;
        }
    }

    private void DragMark(LiquidWalker walker, EntityUid frame, Vector2 spot, Vector2 forward)
    {
        var fresh = walker.Run <= 0f || walker.Trail is not { } old || old.Serial != walker.TrailSerial || old.Frame != frame;
        var side = new Vector2(-forward.Y, forward.X);
        var normal = fresh ? side : walker.Normal * 0.6f + side * 0.4f;
        walker.Normal = normal.LengthSquared() > 0.01f ? Vector2.Normalize(normal) : side;
        walker.Along += DragStep;
        walker.Run += DragStep;

        var load = MathF.Min(1f, walker.Wet * AmountOf(walker.Soaked));
        var ink = MathF.Min(1f, load * (0.42f + 0.62f * Sway(walker.Along * 0.9f, walker.Seed))) * MathF.Min(1f, walker.Run * 4f);
        var width = (0.12f + 0.09f * MathF.Abs(Vector2.Dot(forward, UpIn(frame))))
            * (0.55f + 0.45f * MathF.Sqrt(load))
            * (0.75f + 0.5f * Sway(walker.Along * 1.3f, walker.Seed + 7919u))
            * MathF.Min(1f, 0.4f + walker.Run * 2f);
        var stroke = new LiquidStroke(spot, walker.Normal, width, ink, walker.Along);
        var trail = walker.Trail;
        if (fresh || trail == null || trail.StrokeCount >= TrailStrokes)
        {
            var next = Mark(frame, spot, forward, walker.Soaked, Between(1.2f, 1.8f));
            next.Track = true;
            if (!fresh && trail is { StrokeCount: > 0 })
                next.AddStroke(trail.Strokes[trail.StrokeCount - 1]);

            trail = next;
            walker.Trail = trail;
            walker.TrailSerial = trail.Serial;
        }

        trail.AddStroke(stroke);
        if (!_random.Prob(0.1f * load))
            return;

        var beside = spot + walker.Normal * (width * Between(1.1f, 1.7f) * (_random.Prob(0.5f) ? -1f : 1f));
        if (!IsFloor(frame, beside))
            return;

        var drop = Mark(frame, beside, forward, walker.Soaked, Between(0.9f, 1.3f));
        drop.Track = true;
        drop.Add(0f, 0f, Between(0.014f, 0.034f));
    }

    private static float Sway(float along, uint seed)
    {
        var cell = MathF.Floor(along);
        var part = along - cell;
        part = part * part * (3f - 2f * part);
        var index = seed + (uint) (int) cell;
        return MathHelper.Lerp(Scatter(index), Scatter(index + 1u), part);
    }

    private static float Scatter(uint value)
    {
        value *= 668265261u;
        value ^= value >> 15;
        value *= 2246822519u;
        value ^= value >> 13;
        return (value >> 8) / 16777216f;
    }

    private bool IsWet(EntityUid frame, Vector2 spot, out LiquidMaterial material, out float depth)
    {
        var tile = spot.Floored();
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (!TryGetPool(frame, tile + new Vector2i(x, y), out var pool) || pool.Dry >= 0.55f || pool.Shown <= 0.1f)
                    continue;

                var reach = 0.08f + 0.55f * MathF.Pow(MathF.Min(1f, pool.Shown), 0.75f);
                if (Vector2.DistanceSquared(spot, pool.Position) >= reach * reach)
                    continue;

                material = pool.Material;
                depth = MathF.Min(1f, 0.35f + pool.Shown);
                return true;
            }
        }

        depth = 0.6f;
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
