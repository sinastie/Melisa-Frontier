using System.Numerics;
using Content.Shared._LuaM.Gore;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Standing;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using Content.Shared._Technovoid.Gore;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed partial class LiquidSystem
{
    private const int MaxDrops = 900;
    private const int MaxStains = 900;
    private const int MaxArteries = 8;
    public const int MaxRipples = 16;
    private const float Gravity = 9.5f;
    private const float DryTime = 120f;
    private const float RippleTime = 1.4f;
    private const float AdriftTime = 4f;
    private const float ArteryTime = 5f;
    private const float FootDrop = 0.3f;
    private const float StandRaise = 0.25f;
    private const float FineDrop = 0.02f;

    private static readonly Vector2i[] Sides = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1)];

    private readonly List<LiquidDrop> _drops = new();
    private readonly List<LiquidStain> _stains = new();
    private readonly Stack<LiquidStain> _spare = new();
    private readonly List<LiquidRipple> _ripples = new();
    private uint _serial;
    private readonly List<LiquidArtery> _arteries = new();

    public List<LiquidDrop> Drops => _drops;
    public List<LiquidStain> Stains => _stains;
    public List<LiquidRipple> Ripples => _ripples;

    private void OnSpray(TechnovoidBloodSprayEvent args)
    {
        if (_share <= 0f || _blood <= 0f || !TryGetEntity(args.Target, out var target))
            return;

        var material = MaterialOf(args.Reagent) with { Blood = true };
        if (!TrySource(target.Value, material, out var source))
            return;

        var heading = (float) (args.Direction.Theta - _transforms.GetWorldRotation(source.Frame).Theta);
        if (args.Through)
            Pierce(source, heading, args.Power);
        else
            Hurt(source, heading, args.Power);

        if (args.Artery && _arteries.Count < MaxArteries)
        {
            _arteries.Add(new LiquidArtery
            {
                Target = target.Value,
                Material = material,
                Heading = heading,
                Power = MathF.Min(1f, 0.6f + args.Power * 0.4f),
                Left = ArteryTime,
                Next = 0.2f,
            });
        }
    }

    private bool TrySource(EntityUid uid, in LiquidMaterial material, out LiquidSource source)
    {
        source = default;
        if (!_xforms.TryComp(uid, out var xform) || !TryLocate(uid, xform, out var frame, out var spot))
            return false;

        var velocity = _walkers.TryGetValue(uid, out var walker) && walker.Frame == frame ? walker.Velocity : Vector2.Zero;
        var standing = IsStanding(uid);
        source = new LiquidSource(frame,
            standing ? spot - UpIn(frame) * FootDrop : spot,
            velocity,
            standing ? StandRaise : 0f,
            material);
        return true;
    }

    private bool IsStanding(EntityUid uid)
    {
        return (!TryComp<StandingStateComponent>(uid, out var standing) || standing.Standing)
            && (!TryComp<MobStateComponent>(uid, out var mob) || mob.CurrentState == MobState.Alive);
    }

    private void Toss(in LiquidSource source, Vector2 offset, Vector2 velocity, float height, float lift, float size)
    {
        if (_drops.Count >= MaxDrops * _share)
            return;

        _drops.Add(new LiquidDrop
        {
            Frame = source.Frame,
            Position = source.Position + offset,
            Velocity = source.Velocity + velocity,
            Height = height + source.Raise,
            Lift = lift,
            Size = size,
            Material = source.Material,
        });
    }

    private void Jet(in LiquidSource source, float heading, float power, float count, float size)
    {
        var drops = Math.Max(1, (int) MathF.Round(count * _share * AmountOf(source.Material)));
        var start = Direction(heading) * 0.05f;
        var lift = Between(0.7f, 1.3f);
        for (var i = 0; i < drops; i++)
        {
            var part = drops > 1 ? i / (drops - 1f) : 0f;
            var speed = power * (1f - 0.6f * part) * Between(0.94f, 1.06f);
            Toss(source, start, Direction(heading + Between(-0.07f, 0.07f)) * speed,
                Between(0.2f, 0.27f), lift * (1f - 0.35f * part), size * (1f - 0.35f * part));
        }

        for (var i = drops + _random.Next(drops + 1); i > 0; i--)
        {
            Toss(source, Vector2.Zero, Direction(heading + Between(-0.45f, 0.45f)) * (power * Between(0.25f, 0.95f)),
                Between(0.18f, 0.28f), Between(0.4f, 1.4f), Between(0.012f, 0.018f));
        }
    }

    private int Count(in LiquidSource source, int min, int max)
    {
        return (int) MathF.Round(_random.Next(min, max) * AmountOf(source.Material));
    }

    private float Speck(float force)
    {
        return Between(0.02f, 0.027f) + force * 0.012f;
    }

    private void Hurt(in LiquidSource source, float heading, float power)
    {
        var heavy = Math.Clamp((power - 0.1f) / 0.6f, 0f, 1f);
        var jets = 1 + (int) MathF.Round(heavy * 2f + Between(0f, 0.7f));
        for (var i = 0; i < jets; i++)
        {
            Jet(source, i == 0 ? heading : heading + Between(-1.5f, 1.5f),
                (1.3f + power * 3.2f) * Between(0.8f, 1.1f),
                3f + power * 8f + heavy * 5f,
                Speck(heavy));
        }

        for (var i = Count(source, 2, 5); i > 0; i--)
        {
            Toss(source, Jitter(0.08f), Direction(Between(0f, MathF.Tau)) * Between(0.1f, 0.5f),
                Between(0.15f, 0.35f), 0f, Between(0.03f, 0.045f));
        }

        if (heavy < 0.6f)
            return;

        for (var i = Count(source, 2, 5); i > 0; i--)
        {
            Toss(source, Vector2.Zero, Direction(heading + Between(-1.3f, 1.3f)) * Between(0.6f, 1.6f),
                Between(0.18f, 0.3f), Between(1.2f, 2.2f), Between(0.055f, 0.075f));
        }

        var spot = source.Position + Jitter(0.12f);
        if (IsFloor(source.Frame, spot) && _random.Prob(MathF.Min(1f, AmountOf(source.Material))))
        {
            Splat(Mark(source.Frame, spot, Direction(Between(0f, MathF.Tau)), source.Material, Between(1.1f, 1.9f)),
                Between(0.08f, 0.13f) * (0.6f + 0.4f * heavy), _random.Next(4, 8));
        }
    }

    private void Pierce(in LiquidSource source, float heading, float power)
    {
        for (var i = Count(source, 4, 8); i > 0; i--)
        {
            Jet(source, heading + (Between(-1f, 1f) + Between(-1f, 1f)) * 0.28f,
                Between(3.4f, 8.2f) * power, Between(8f, 13f), Between(0.026f, 0.042f));
        }

        for (var i = 0; i < 2; i++)
            Jet(source, heading + MathF.PI + Between(-1.1f, 1.1f), Between(1f, 2f) * power, 4f, Between(0.024f, 0.03f));

        for (var i = Count(source, 4, 8); i > 0; i--)
        {
            Toss(source, Vector2.Zero, Direction(heading + Between(-0.7f, 0.7f)) * (Between(1f, 4f) * power),
                Between(0.3f, 0.45f), Between(1.4f, 2.6f), Between(0.055f, 0.085f));
        }

        for (var i = (int) MathF.Round(30f * MathF.Min(1f, power) * _share * AmountOf(source.Material)); i > 0; i--)
        {
            Toss(source, Vector2.Zero,
                Direction(heading + (Between(-1f, 1f) + Between(-1f, 1f)) * 0.45f) * (Between(1f, 8f) * power),
                Between(0.25f, 0.5f), Between(0.3f, 1.5f), Between(0.012f, 0.018f));
        }

        var forward = Direction(heading);
        var spot = source.Position + forward * 0.14f;
        if (IsFloor(source.Frame, spot) && _random.Prob(MathF.Min(1f, AmountOf(source.Material))))
        {
            Splat(Mark(source.Frame, spot, forward, source.Material, Between(1.1f, 1.9f)),
                Between(0.12f, 0.17f) * power, 7);
        }
    }

    private void Splash(in LiquidSource source, float volume)
    {
        for (var i = (int) MathF.Round(MathF.Min(24f, 4f + volume * 20f) * _share * AmountOf(source.Material)); i > 0; i--)
        {
            Toss(source, Vector2.Zero, Direction(Between(0f, MathF.Tau)) * Between(0.4f, 2.2f),
                Between(0.05f, 0.15f), Between(0.5f, 1.6f), Between(0.014f, 0.04f));
        }
    }

    private void UpdateArteries(float delta)
    {
        for (var i = _arteries.Count - 1; i >= 0; i--)
        {
            var artery = _arteries[i];
            artery.Left -= delta;
            artery.Next -= delta;
            if (artery.Left <= 0f || !TrySource(artery.Target, artery.Material, out var source))
            {
                _arteries.RemoveSwap(i);
                continue;
            }

            if (artery.Next <= 0f)
            {
                var force = artery.Left / ArteryTime;
                artery.Next = Between(0.28f, 0.42f);
                Jet(source, artery.Heading + Between(-0.25f, 0.25f),
                    (2.4f + 2.8f * force) * artery.Power * Between(0.9f, 1.1f),
                    7f + 7f * force,
                    Speck(0.3f * force));
            }

            _arteries[i] = artery;
        }
    }

    private void UpdateDrops(float delta)
    {
        var drag = MathF.Max(0f, 1f - delta * 0.6f);
        for (var i = _drops.Count - 1; i >= 0; i--)
        {
            var drop = _drops[i];
            drop.Position += drop.Velocity * delta;
            drop.Velocity *= drag;
            drop.Lift -= Gravity * delta;
            drop.Height += drop.Lift * delta;
            var tile = drop.Position.Floored();
            var cell = CellAt(drop.Frame, tile);
            if (cell == LiquidCell.Solid)
            {
                _drops.RemoveSwap(i);
                Hit(drop);
                continue;
            }

            if (cell == LiquidCell.Space)
            {
                drop.Height = MathF.Max(drop.Height, 0.2f);
                drop.Lift = 0f;
                drop.Adrift += delta;
                if (drop.Adrift > AdriftTime)
                    _drops.RemoveSwap(i);
                else
                    _drops[i] = drop;
                continue;
            }

            if (drop.Height > 0f)
            {
                _drops[i] = drop;
                continue;
            }

            _drops.RemoveSwap(i);
            Land(drop, tile);
        }
    }

    private void Hit(in LiquidDrop drop)
    {
        var up = UpIn(drop.Frame);
        var spot = FindFace(drop.Frame, drop.Position, out var face);
        var stain = Mark(drop.Frame, spot, new Vector2(up.Y, -up.X), drop.Material, Between(1.6f, 2.6f));
        var size = drop.Size;
        stain.Wall = true;
        stain.Face = face;
        stain.Depth = Between(0.02f, 0.34f);
        stain.Lift = MathF.Min(0.3f, drop.Height * 0.35f);
        if (size < FineDrop)
        {
            stain.Add(0f, 0f, size * 1.3f);
            return;
        }

        Splat(stain, size * Between(0.8f, 1.15f), _random.Next(2, 5));
        if (size <= 0.021f || !_random.Prob(0.6f))
            return;

        for (var i = _random.Prob(0.25f) ? 2 : 1; i > 0; i--)
        {
            stain.AddDrip(Between(-size, size), Between(0.12f, 0.62f) * MathF.Pow(size / 0.03f, 0.8f),
                Between(0.25f, 0.9f), size * Between(0.5f, 0.72f));
        }
    }

    private Vector2 FindFace(EntityUid frame, Vector2 position, out Vector2 face)
    {
        var tile = position.Floored();
        var offset = position - Center(tile);
        var nearest = float.MaxValue;
        face = Vector2.Zero;
        foreach (var side in Sides)
        {
            var gap = 0.5f - Vector2.Dot(offset, side);
            if (gap >= nearest || CellAt(frame, tile + side) == LiquidCell.Solid)
                continue;

            nearest = gap;
            face = side;
        }

        return face == Vector2.Zero ? position : position + face * nearest;
    }

    private void Land(in LiquidDrop drop, Vector2i tile)
    {
        if (TryGetPool(drop.Frame, tile, out var pool) && pool.Dry < 0.5f && pool.Shown > 0.35f)
        {
            if (drop.Size > FineDrop)
                Ripple(drop.Frame, drop.Position, 0.5f + drop.Size * 8f);
            return;
        }

        var speed = drop.Velocity.Length();
        var axis = speed > 0.01f ? drop.Velocity / speed : Vector2.UnitX;
        if (drop.Size <= FineDrop)
        {
            if (_random.Prob(0.6f))
                Mark(drop.Frame, drop.Position, axis, drop.Material, Between(0.5f, 1f)).Add(0f, 0f, FineDrop);
            return;
        }

        var stain = Mark(drop.Frame, drop.Position, axis, drop.Material, Between(1.1f, 1.9f));
        if (speed > 2f && _random.Prob(0.62f))
        {
            Smear(stain, Between(0.14f, 0.3f) * (1f + speed * 0.04f), drop.Size * 0.8f, 1f);
            return;
        }

        var size = drop.Size * Between(0.95f, 1.3f);
        stain.Add(0f, 0f, size);
        if (_random.Prob(0.4f))
            stain.Add(Between(-size, size) * 1.4f, Between(-size, size) * 1.4f, size * Between(0.35f, 0.6f));
    }

    private void Smear(LiquidStain stain, float length, float width, float ink)
    {
        const int count = 5;
        var heading = MathF.Atan2(stain.Axis.Y, stain.Axis.X);
        var curve = Between(-0.35f, 0.35f);
        var along = Between(0f, 90f);
        var spot = stain.Position - stain.Axis * (length * 0.3f);
        for (var i = 0; i < count; i++)
        {
            var part = i / (count - 1f);
            var forward = Direction(heading + curve * (part - 0.5f));
            stain.AddStroke(new LiquidStroke(spot, new Vector2(-forward.Y, forward.X),
                width * 1.5f * (i == 0 ? 0.55f : 1f - 0.75f * part), ink * (1f - 0.55f * part), along + length * part));
            spot += forward * (length / (count - 1f));
        }
    }

    private void Splat(LiquidStain stain, float size, int rays)
    {
        stain.Add(0f, 0f, size);
        stain.Add(Between(-size, size) * 0.5f, Between(-size, size) * 0.5f, size * 0.8f);
        for (var i = 0; i < rays; i++)
        {
            var ray = Direction(MathF.Tau * i / rays + Between(-0.35f, 0.35f));
            var length = size * Between(1.6f, 3.2f);
            var count = _random.Next(3, 6);
            for (var j = 1; j <= count; j++)
            {
                var part = j / (float) count;
                stain.Add(ray.X * length * part, ray.Y * length * part, size * MathF.Max(0.18f, 0.5f - part * 0.32f));
            }

            if (!_random.Prob(0.6f))
                continue;

            var far = length * Between(1.25f, 1.6f);
            stain.Add(ray.X * far, ray.Y * far, size * Between(0.18f, 0.3f));
        }
    }

    private LiquidStain Mark(EntityUid frame, Vector2 position, Vector2 axis, in LiquidMaterial material, float life)
    {
        if (_stains.Count >= MaxStains * _share)
            Evict();

        var stain = _spare.Count > 0 ? _spare.Pop() : new LiquidStain();
        stain.Frame = frame;
        stain.Position = position;
        stain.Axis = axis;
        stain.Face = Vector2.Zero;
        stain.Depth = 0f;
        stain.Lift = 0f;
        stain.Material = material;
        stain.Age = 0f;
        stain.Life = life;
        stain.Time = 0f;
        stain.Faint = 0f;
        stain.Wall = false;
        stain.Track = false;
        stain.Count = 0;
        stain.DripCount = 0;
        stain.StrokeCount = 0;
        stain.Serial = ++_serial;
        _stains.Add(stain);
        return stain;
    }

    private void Evict()
    {
        var worst = -1;
        var most = -1f;
        for (var i = 0; i < _stains.Count; i++)
        {
            var stain = _stains[i];
            var score = stain.Age / stain.Life + (stain.Count < 3 ? 0.5f : 0f);
            if (score <= most)
                continue;

            most = score;
            worst = i;
        }

        if (worst >= 0)
            RemoveStain(worst);
    }

    private void RemoveStain(int index)
    {
        _stains[index].Serial = 0;
        _spare.Push(_stains[index]);
        _stains.RemoveSwap(index);
    }

    private void UpdateStains(float delta)
    {
        for (var i = _stains.Count - 1; i >= 0; i--)
        {
            var stain = _stains[i];
            stain.Age += delta / DryTime / (stain.Wall ? 1.6f : 1f);
            stain.Time += delta;
            if (stain.Age >= stain.Life * (stain.Material.Drying > 0f ? 1f : 0.6f))
                RemoveStain(i);
        }

        for (var i = _ripples.Count - 1; i >= 0; i--)
        {
            var ripple = _ripples[i];
            ripple.Age += delta;
            if (ripple.Age > RippleTime)
                _ripples.RemoveSwap(i);
            else
                _ripples[i] = ripple;
        }
    }

    private void Ripple(EntityUid frame, Vector2 position, float power)
    {
        if (_ripples.Count < MaxRipples)
            _ripples.Add(new LiquidRipple { Frame = frame, Position = position, Power = power });
    }

    private bool IsFloor(EntityUid frame, Vector2 spot)
    {
        return CellAt(frame, spot.Floored()) == LiquidCell.Floor;
    }
}
