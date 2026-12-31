using System.Numerics;

namespace Content.Client._Technovoid.Explosion;

public sealed partial class Blast
{
    public const float Pixel = 1f / 32f;
    private const float Gravity = 15f;
    private const float VacuumDrag = 0.06f;
    private const float VeilLayer = 0.86f;
    private const float RestingLife = 9f;
    private const float EscapeMargin = 6f;
    private const int LitterLimit = 160;
    private const int GlassShards = 22;
    private const int WallShards = 20;
    private const int WallPuffs = 4;
    private static readonly Vector3 TrailColor = new(0.165f, 0.149f, 0.141f);
    private static readonly Vector3 GlassLight = new(0.812f, 0.918f, 0.949f);
    private static readonly Vector3 GlassDark = new(0.561f, 0.722f, 0.776f);
    private static readonly Vector3 WallLight = new(0.416f, 0.447f, 0.463f);
    private static readonly Vector3 WallDark = new(0.294f, 0.325f, 0.341f);

    private readonly System.Random _random;
    private readonly Vector3 _smokeDark;
    private readonly Vector3 _smokeLight;
    private readonly Vector3 _dust;
    private readonly List<(float Angle, float Spread, float Power)> _jets = new();

    public void Emit(float share)
    {
        if (share <= 0f)
            return;

        _jets.Clear();
        for (var i = 4 + (int) (Roll() * 4f); i > 0; i--)
            _jets.Add((Roll() * MathF.Tau, 0.10f + Roll() * 0.30f, 0.6f + Roll() * 0.8f));

        EmitSparks(share);
        EmitChunks(share);
        EmitSmoke(share);
        if (!Vacuum)
        {
            EmitDust(share);
            EmitTrails(share);
        }

        Puffs.SortByLayer();
    }

    private void EmitSparks(float share)
    {
        var life = MathF.Sqrt(Stretch);
        for (var i = Style.Sparks * share * (16f + Reach * 13f); i > 0f; i--)
        {
            var (direction, power) = Aim(0.62f);
            Pieces.Add(new BlastParticle
            {
                Kind = BlastParticleKind.Spark,
                Position = Center,
                Velocity = direction * (Reach * (1.2f + MathF.Pow(Roll(), 1.8f) * 8f) * power),
                Drag = 2.6f + Roll() * 1.8f,
                Life = (0.14f + MathF.Pow(Roll(), 1.5f) * 0.75f) * life,
                Size = Roll() < 0.3f ? 2f : 1f,
            });
        }

        for (var i = Style.Sparks * share * (7f + Reach * 6f); i > 0f; i--)
        {
            var (direction, power) = Aim(0.35f);
            Pieces.Add(new BlastParticle
            {
                Kind = BlastParticleKind.Ember,
                Position = Center + Scatter(Reach * 0.4f),
                Velocity = direction * (Reach * (0.3f + MathF.Pow(Roll(), 1.4f) * 3f) * power),
                Drag = 2.4f + Roll() * 1.8f,
                Life = (0.4f + MathF.Pow(Roll(), 1.6f) * 2.4f) * life,
                Size = 1f,
                Phase = Roll() * 9f,
            });
        }
    }

    private void EmitChunks(float share)
    {
        var push = MathF.Sqrt(Reach);
        for (var i = Style.Chunks * share * (9f + Reach * 6.5f); i > 0f; i--)
        {
            var (direction, power) = Aim(0.55f);
            var weight = MathF.Pow(Roll(), 3f);
            var chunk = Tumbling(Center + Scatter(Reach * 0.25f),
                direction * (push * (0.7f + MathF.Pow(Roll(), 1.6f) * 5.2f) * power * (1.15f - 0.6f * weight)),
                1.2f + Roll() * 6.5f * (1f - 0.4f * weight),
                0.4f + Roll() * 0.8f,
                2f + weight * 9f + Roll() * 1.5f,
                Rgb(Style.ChunkColors[_random.Next(Style.ChunkColors.Length)]) * (0.75f + Roll() * 0.45f));
            chunk.Hot = !Style.Frost && Roll() < 0.55f ? 0.25f + Roll() * 0.9f : 0f;
            Pieces.Add(chunk);
        }
    }

    private void EmitSmoke(float share)
    {
        var right = new Vector2(Up.Y, -Up.X);
        var amount = MathF.Min(300f, Style.Smoke * (26f + Reach * Reach * 3.4f + Reach * 9f)) * (Vacuum ? 0.3f : 1f) * share;
        for (var i = 0; i < amount; i++)
        {
            var direction = new Angle(Roll() * MathF.Tau).ToVec();
            var far = MathF.Pow(Roll(), 0.78f);
            var distance = Reach * Style.Size * (0.12f + 0.92f * far);
            var layer = 0.2f + 0.8f * (1f - far) * (0.5f + 0.5f * Roll()) + 0.12f * Roll();
            var drag = 2.6f + Roll() * 1.6f;
            var tone = 0.30f + 0.50f * layer + 0.26f * Roll()
                - 0.16f * (Vector2.Dot(direction, right) * 0.5f - Vector2.Dot(direction, Up) * 0.8f) * far;
            var veil = layer > VeilLayer;
            var delay = (veil ? Style.Burn * 0.6f * Stretch : 0f)
                + (0.02f + 0.16f * Roll() * (1.1f - far)) * Stretch / MathF.Max(0.4f, Style.Speed);
            (veil ? Veil : Puffs).Add(new BlastParticle
            {
                Layer = layer,
                Position = Center + direction * (distance * 0.16f),
                Velocity = direction * (distance * 0.84f * drag),
                Drag = drag,
                Rise = 0.10f + Roll() * 0.30f,
                Phase = Roll() * MathF.Tau,
                Age = -delay,
                Life = Style.SmokeLife * Stretch * (0.50f + 0.62f * Roll()) * (1.05f - 0.25f * far) * (Vacuum ? 0.4f : 1f),
                Size = 32f * (0.42f + 0.135f * Reach) * (0.62f + Roll() * 0.65f) * (1f - 0.30f * far) * Style.Puff,
                Seed = 1.6f + Roll() * 90f,
                Color = Vector3.Lerp(_smokeDark, _smokeLight, Math.Clamp(tone, 0f, 1f)),
                Alpha = (0.62f + 0.30f * Roll()) * (Style.Frost ? 0.55f : 1f) * MathF.Min(1f, 0.35f + Style.Smoke),
                Glow = Style.Frost ? 0f : (1.15f - far) * (0.5f + 0.6f * Roll()),
                GlowLife = Style.Burn * Stretch * (0.55f + 0.5f * Roll()),
            });
        }
    }

    private void EmitDust(float share)
    {
        for (var i = MathF.Min(110f, Style.Dust * (10f + Reach * 8f)) * share; i > 0f; i--)
        {
            var direction = new Angle(Roll() * MathF.Tau).ToVec();
            var distance = Reach * (0.80f + 0.62f * Roll());
            var drag = 3.6f + Roll() * 2f;
            Puffs.Add(new BlastParticle
            {
                Layer = 0.05f + 0.1f * Roll(),
                Position = Center + direction * (distance * 0.2f),
                Velocity = direction * (distance * 0.8f * drag),
                Drag = drag,
                Rise = 0.03f,
                Phase = Roll() * MathF.Tau,
                Age = -0.02f * Roll(),
                Life = (0.45f + Roll()) * Stretch,
                Size = 32f * (0.26f + 0.07f * Reach) * (0.6f + Roll() * 0.8f),
                Seed = 1.6f + Roll() * 90f,
                Color = Vector3.Lerp(_smokeDark, _dust, 0.55f + 0.45f * Roll()),
                Alpha = 0.16f + 0.34f * Roll(),
                GlowLife = 1f,
            });
        }
    }

    private void EmitTrails(float share)
    {
        var push = MathF.Sqrt(Reach);
        for (var i = Style.Trails * share; i > 0f; i--)
        {
            var (direction, _) = Aim(0.5f);
            var chunk = Tumbling(Center,
                direction * (push * (1.8f + MathF.Pow(Roll(), 1.5f) * 4.4f)),
                2.2f + Roll() * 4.8f,
                0.6f + Roll() * 0.7f,
                3f + Roll() * 4f,
                TrailColor);
            chunk.Hot = 1.4f;
            chunk.Trail = 0.25f + Roll() * 0.6f;
            chunk.TrailScale = 0.55f + Roll() * 0.9f;
            Pieces.Add(chunk);
        }
    }

    public void Shatter(Vector2i tile, bool glass, float share)
    {
        var spot = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        var away = spot - Center;
        away = away.LengthSquared() > 0.01f ? Vector2.Normalize(away) : new Angle(Roll() * MathF.Tau).ToVec();
        for (var i = (glass ? GlassShards : WallShards) * share; i > 0f; i--)
        {
            Pieces.Add(Tumbling(spot + Scatter(0.8f),
                away * (glass ? 3f + Roll() * 8f : 1.5f + Roll() * 5f) + Scatter(4f),
                1.5f + Roll() * 4f,
                0.7f,
                glass ? 2f + MathF.Pow(Roll(), 2f) * 6f : 3f + MathF.Pow(Roll(), 2.2f) * 13f,
                Roll() < 0.5f ? glass ? GlassLight : WallLight : glass ? GlassDark : WallDark));
        }

        if (glass || Vacuum)
            return;

        for (var i = WallPuffs * share; i > 0f; i--)
        {
            Trails.Add(new BlastParticle
            {
                Position = spot + Scatter(1f),
                Velocity = away * 2f + Scatter(2f),
                Drag = 3f,
                Rise = 0.1f,
                Phase = Roll() * 6f,
                Life = 1f + Roll() * 0.9f,
                Size = 13f + Roll() * 9f,
                Seed = 1.6f + Roll() * 90f,
                Color = _dust,
                Alpha = 0.6f,
                GlowLife = 1f,
            });
        }
    }

    public void Step(float delta)
    {
        StepPuffs(Puffs, delta);
        StepPuffs(Veil, delta);
        StepPieces(delta);
        StepPuffs(Trails, delta);
    }

    private void StepPuffs(BlastPool pool, float delta)
    {
        var kept = 0;
        for (var i = 0; i < pool.Count; i++)
        {
            ref var puff = ref pool.Items[i];
            puff.Age += delta;
            if (puff.Age >= 0f)
            {
                var vacuum = Slow(ref puff, delta);
                if (!vacuum)
                {
                    var blend = MathF.Min(1f, puff.Age * 1.5f) * delta;
                    var spot = puff.Position;
                    puff.Velocity += Up * (puff.Rise * 3.2f * blend) + new Vector2(
                        (MathF.Sin(spot.Y * 1.7f + puff.Age * 1.3f + puff.Phase) + 0.5f * MathF.Sin(spot.Y * 3.9f - puff.Age * 2.1f)) * 0.85f,
                        MathF.Cos(spot.X * 1.7f - puff.Age * 1.1f + puff.Phase) * 0.8f + 0.5f * MathF.Sin(spot.X * 3.7f + puff.Age * 1.9f)) * blend;
                }

                Travel(ref puff, delta, 0.12f, 1.02f);
            }

            if (puff.Age < puff.Life && Inside(puff.Position))
                pool.Items[kept++] = puff;
        }

        pool.Count = kept;
    }

    private void StepPieces(float delta)
    {
        var kept = 0;
        for (var i = 0; i < Pieces.Count; i++)
        {
            ref var piece = ref Pieces.Items[i];
            piece.Age += delta;
            var vacuum = Slow(ref piece, delta);
            if (piece.Kind == BlastParticleKind.Ember && !vacuum)
            {
                piece.Velocity += new Vector2(
                    MathF.Sin(piece.Age * 7f + piece.Phase),
                    MathF.Cos(piece.Age * 6f + piece.Phase * 2f)) * (delta * 3f);
            }

            Travel(ref piece, delta, 0.38f, 0.7f);
            if (piece.Kind == BlastParticleKind.Chunk && !vacuum && Fall(ref piece, delta))
                continue;

            if (piece.Age < piece.Life && Inside(piece.Position))
                Pieces.Items[kept++] = piece;
        }

        Pieces.Count = kept;
    }

    private bool Fall(ref BlastParticle chunk, float delta)
    {
        chunk.Angle += chunk.Spin * delta;
        if (chunk.Height <= 0f)
            chunk.Spin *= MathF.Exp(-10f * delta);

        chunk.Lift -= Gravity * delta;
        chunk.Height += chunk.Lift * delta;
        if (chunk.Height < 0f)
        {
            chunk.Height = 0f;
            if (MathF.Abs(chunk.Lift) > 1.4f)
            {
                chunk.Lift *= -0.36f;
                chunk.Velocity *= 0.55f;
            }
            else
            {
                chunk.Lift = 0f;
                chunk.Velocity *= MathF.Exp(-9f * delta);
                if (chunk.Velocity.LengthSquared() < 0.0144f && chunk.Age > chunk.Hot * 2f + 0.2f)
                {
                    if (Litter.Count < LitterLimit)
                        Litter.Add(new BlastLitter(chunk.Position, chunk.Color, chunk.Size, chunk.Seed, chunk.Angle));
                    return true;
                }
            }
        }

        if (chunk.Trail > 0f && chunk.Age < chunk.Trail)
            Smolder(ref chunk, delta);

        return false;
    }

    private void Smolder(ref BlastParticle chunk, float delta)
    {
        var used = chunk.Age / chunk.Trail;
        chunk.TrailClock -= delta;
        while (chunk.TrailClock <= 0f)
        {
            chunk.TrailClock += 0.012f + Roll() * 0.022f;
            if (used < 0.12f)
                continue;

            Trails.Add(new BlastParticle
            {
                Position = chunk.Position + Up * (chunk.Height * 0.55f) + Scatter(0.16f),
                Velocity = chunk.Velocity * 0.10f + Scatter(0.7f),
                Drag = 1.6f,
                Rise = 0.12f,
                Phase = Roll() * 6f,
                Life = 0.35f + Roll() * 0.75f,
                Size = (1.4f + Roll() * 2.4f) * (1.25f - used) * chunk.TrailScale,
                Seed = 1.6f + Roll() * 90f,
                Color = Vector3.Lerp(_smokeDark, _smokeLight, 0.35f + Roll() * 0.65f),
                Alpha = 0.35f + Roll() * 0.4f,
                Glow = Style.Frost ? 0f : MathF.Max(0f, 1f - used * 1.8f),
                GlowLife = 0.14f,
            });
        }
    }

    private bool Slow(ref BlastParticle particle, float delta)
    {
        var vacuum = (CellAt(particle.Position) & BlastCell.Space) != 0;
        particle.Velocity *= MathF.Exp(-particle.Drag * (vacuum ? VacuumDrag : 1f) * delta);
        if (vacuum)
            particle.Angle += particle.Spin * delta;
        return vacuum;
    }

    private void Travel(ref BlastParticle particle, float delta, float bounce, float slide)
    {
        var next = particle.Position + particle.Velocity * delta;
        if (Blocked(new Vector2(next.X, particle.Position.Y)))
        {
            particle.Velocity = new Vector2(particle.Velocity.X * -bounce, particle.Velocity.Y * slide);
            next.X = particle.Position.X;
        }

        if (Blocked(next))
        {
            particle.Velocity = new Vector2(particle.Velocity.X * slide, particle.Velocity.Y * -bounce);
            next.Y = particle.Position.Y;
        }

        particle.Position = next;
    }

    public BlastCell CellAt(Vector2 position)
    {
        var index = Field.Index((int) MathF.Floor(position.X), (int) MathF.Floor(position.Y));
        if (index >= 0)
            return Look(index);

        return Vacuum ? BlastCell.Space : BlastCell.None;
    }

    private bool Blocked(Vector2 position)
    {
        return (CellAt(position) & BlastCell.Solid) != 0;
    }

    private bool Inside(Vector2 position)
    {
        var limit = Field.Span + EscapeMargin;
        return MathF.Abs(position.X) < limit && MathF.Abs(position.Y) < limit;
    }

    private BlastParticle Tumbling(Vector2 position, Vector2 velocity, float lift, float drag, float size, Vector3 color)
    {
        return new BlastParticle
        {
            Kind = BlastParticleKind.Chunk,
            Position = position,
            Velocity = velocity,
            Lift = lift,
            Drag = drag,
            Life = RestingLife,
            Size = size,
            Color = color,
            Seed = 1f + Roll() * 200f,
            Angle = Roll() * MathF.Tau,
            Spin = (Roll() - 0.5f) * 26f,
        };
    }

    private (Vector2 Direction, float Power) Aim(float focus)
    {
        if (Roll() >= focus)
            return (new Angle(Roll() * MathF.Tau).ToVec(), 0.55f + Roll() * 0.6f);

        var (angle, spread, power) = _jets[_random.Next(_jets.Count)];
        return (new Angle(angle + (Roll() + Roll() + Roll() - 1.5f) * spread).ToVec(), power);
    }

    private Vector2 Scatter(float width)
    {
        return new Vector2(Roll() - 0.5f, Roll() - 0.5f) * width;
    }

    private float Roll()
    {
        return _random.NextSingle();
    }
}
