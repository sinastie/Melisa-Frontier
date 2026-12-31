using System.Numerics;
using Content.Client._LuaM.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._Technovoid.Explosion;

public sealed class BlastOverlay : Overlay
{
    private const float ChunkScale = 0.62f * Blast.Pixel;
    private const float HeightShift = 0.55f;
    private const float GlowSteps = 15f;
    private const float MinWear = 0.002f;
    private const int MaxTail = 12;

    private readonly BlastSystem _system;
    private readonly BlastBatch _batch = new();
    private readonly List<Blast> _visible = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    public BlastOverlay(BlastSystem system)
    {
        _system = system;
        ZIndex = 500;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _visible.Clear();
        foreach (var blast in _system.Blasts)
        {
            if (blast.Map == args.MapId && args.WorldAABB.Enlarged(blast.Reach * 2f + 6f).Contains(blast.WorldCenter))
                _visible.Add(blast);
        }

        return _visible.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var art = PixelArt.Size(args.Viewport);
        if (args.Space == OverlaySpace.WorldSpaceBelowEntities)
            DrawGround(handle, art);
        else
            DrawAir(handle, art);

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void DrawGround(DrawingHandleWorld handle, float art)
    {
        foreach (var blast in _visible)
        {
            var fade = blast.ScorchFade;
            if (fade <= 0f || blast.Field.FloorIndices.Length == 0)
                continue;

            blast.Scorch.SetParameter("artPixel", art);
            blast.Scorch.SetParameter("age", blast.Age);
            blast.Scorch.SetParameter("fade", fade);
            handle.SetTransform(blast.World);
            handle.UseShader(blast.Scorch);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, blast.Field.FloorIndices, blast.Field.Vertices);
        }

        foreach (var blast in _visible)
        {
            var fade = blast.ScorchFade;
            var shift = new Vector2(blast.Up.Y, -blast.Up.X) * Blast.Pixel - blast.Up * (Blast.Pixel * 1.5f);
            foreach (var litter in blast.Litter)
            {
                var half = litter.Size * ChunkScale;
                var data = new Vector2(-litter.Seed, litter.Angle);
                _batch.Add(litter.Position + shift, half, data, Vector3.Zero, 0.38f * fade);
                _batch.Add(litter.Position, half, data, litter.Color * 0.62f, fade);
            }

            for (var i = 0; i < blast.Pieces.Count; i++)
            {
                ref var piece = ref blast.Pieces.Items[i];
                if (piece.Kind == BlastParticleKind.Chunk
                    && piece.Height > 0.05f
                    && (blast.CellAt(piece.Position) & BlastCell.Space) == 0)
                {
                    _batch.Add(piece.Position, piece.Size * ChunkScale, new Vector2(-piece.Seed, piece.Angle), Vector3.Zero,
                        0.4f / (1f + piece.Height * 0.5f));
                }
            }

            FlushBits(handle, blast);
        }
    }

    private void DrawAir(DrawingHandleWorld handle, float art)
    {
        foreach (var blast in _visible)
        {
            AddPuffs(blast, blast.Trails, 14f);
            AddPuffs(blast, blast.Puffs, 14f);
            FlushSmoke(handle, blast, art);
        }

        foreach (var blast in _visible)
        {
            if (blast.Age > blast.FireTime)
                continue;

            blast.Fire.SetParameter("artPixel", art);
            blast.Fire.SetParameter("age", blast.Age);
            handle.SetTransform(blast.World);
            handle.UseShader(blast.Fire);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, blast.Field.Indices, blast.Field.Vertices);
        }

        foreach (var blast in _visible)
        {
            AddPuffs(blast, blast.Veil, 3.2f);
            FlushSmoke(handle, blast, art);
        }

        foreach (var blast in _visible)
        {
            for (var i = 0; i < blast.Pieces.Count; i++)
            {
                ref var piece = ref blast.Pieces.Items[i];
                if (piece.Kind == BlastParticleKind.Chunk)
                    AddChunk(blast, piece);
                else
                    AddSpark(blast, piece, art);
            }

            FlushBits(handle, blast);
        }
    }

    private void AddPuffs(Blast blast, BlastPool pool, float appear)
    {
        for (var i = 0; i < pool.Count; i++)
        {
            ref var puff = ref pool.Items[i];
            if (puff.Age < 0f)
                continue;

            var used = Math.Clamp(puff.Age / puff.Life, 0f, 1f);
            var half = puff.Size * Blast.Pixel * (0.42f + 0.58f * (1f - MathF.Exp(-puff.Age * 6f)) + 0.60f * MathF.Sqrt(used));
            var glow = MathF.Min(1f, puff.Glow * MathF.Exp(-puff.Age / puff.GlowLife * 1.9f));
            var color = puff.Color * (1f - 0.35f * glow) + blast.Ramp(0.30f + 0.34f * glow) * (glow * 0.75f);
            var wear = MathF.Max(MinWear, MathF.Pow(used, 1.25f) * 1.02f);
            var alpha = puff.Alpha * MathF.Min(1f, puff.Age * appear) * (1f - used * used * used * used);
            _batch.Add(puff.Position, half, new Vector2(puff.Seed, MathF.Floor(glow * GlowSteps) * 2f + wear), color, alpha);
        }
    }

    private void AddChunk(Blast blast, in BlastParticle chunk)
    {
        var heat = chunk.Hot > 0f ? MathF.Exp(-chunk.Age / chunk.Hot * 1.6f) : 0f;
        var color = Vector3.Lerp(chunk.Color, blast.Ramp(0.30f + 0.5f * heat) * 1.25f, MathF.Min(1f, heat * 1.5f));
        _batch.Add(chunk.Position + blast.Up * (chunk.Height * HeightShift),
            chunk.Size * ChunkScale * (1f + chunk.Height * 0.10f),
            new Vector2(-chunk.Seed, chunk.Angle), color, 1f + heat);
    }

    private void AddSpark(Blast blast, in BlastParticle spark, float art)
    {
        var ember = spark.Kind == BlastParticleKind.Ember;
        var used = spark.Age / spark.Life;
        var color = blast.Ramp(1f - used * 0.72f);
        var alpha = (used > 0.7f ? (1f - used) / 0.3f : 1f)
            * (ember ? 0.55f + 0.45f * MathF.Sin(spark.Age * 31f + spark.Phase * 7f) : 1f);
        var speed = spark.Velocity.Length();
        var size = spark.Size * Blast.Pixel;
        var length = ember ? MathF.Min(0.22f, speed * 0.05f) : MathF.Min(0.8f, speed * 0.028f);
        var count = Math.Clamp((int) MathF.Round(length / size), 1, MaxTail);
        var back = speed > 0.001f ? spark.Velocity / speed * length : Vector2.Zero;
        for (var i = 0; i < count; i++)
        {
            var part = i / (float) count;
            var spot = spark.Position - back * part;
            spot = new Vector2(MathF.Floor(spot.X / art), MathF.Floor(spot.Y / art)) * art;
            _batch.Add(spot + new Vector2(size * 0.5f), size * 0.5f, Vector2.One,
                Vector3.Lerp(color, blast.Palette[1], part * 0.75f), alpha * (1f - part * 0.8f));
        }
    }

    private void FlushSmoke(DrawingHandleWorld handle, Blast blast, float art)
    {
        blast.Smoke.SetParameter("artPixel", art);
        blast.Smoke.SetParameter("up", blast.Up);
        handle.SetTransform(blast.World);
        handle.UseShader(blast.Smoke);
        _batch.Flush(handle, blast.Field.Walls ?? Texture.Black);
    }

    private void FlushBits(DrawingHandleWorld handle, Blast blast)
    {
        blast.Bits.SetParameter("up", blast.Up);
        handle.SetTransform(blast.World);
        handle.UseShader(blast.Bits);
        _batch.Flush(handle, Texture.White);
    }
}
