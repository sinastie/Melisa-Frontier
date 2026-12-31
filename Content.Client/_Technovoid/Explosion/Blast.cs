using System.Numerics;
using Content.Shared._LuaM.Explosion;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Content.Shared._Technovoid.Explosion;

namespace Content.Client._Technovoid.Explosion;

public sealed partial class Blast
{
    private const int SmokeLimit = 420;
    private const int TrailLimit = 480;
    private const int VeilLimit = 64;
    private const int BitLimit = 900;
    private const float ScorchLife = 120f;
    private const float ScorchFadeTime = 15f;
    private const float FrostLife = 22f;

    public readonly BlastStylePrototype Style;
    public readonly Vector3[] Palette;
    public readonly MapId Map;
    public readonly EntityUid Frame;
    public readonly Vector2i Origin;
    public readonly Matrix3x2 ToFrame;
    public readonly Vector2 Center;
    public readonly float Reach;
    public readonly float Stretch;
    public readonly float Seed;
    public readonly BlastField Field;
    public readonly ShaderInstance Fire;
    public readonly ShaderInstance Scorch;
    public readonly ShaderInstance Smoke;
    public readonly ShaderInstance Bits;
    public readonly BlastPool Puffs = new(SmokeLimit);
    public readonly BlastPool Trails = new(TrailLimit);
    public readonly BlastPool Veil = new(VeilLimit);
    public readonly BlastPool Pieces = new(BitLimit);
    public readonly List<BlastLitter> Litter = new();
    public readonly List<EntityUid> Neighbours = new();

    public Matrix3x2 World;
    public Vector2 Up = Vector2.UnitY;
    public float Age;
    public float NextCheck;
    public float Share;
    public bool Vacuum;
    public EntityUid Light;
    public GameTick FloorTick;
    public Func<int, BlastCell> Look = static _ => BlastCell.None;

    public Blast(BlastStylePrototype style, Vector3[] palette, MapId map, EntityUid frame, Vector2i origin, ushort tileSize, Vector2 center, float reach, float seed, ShaderInstance fire, ShaderInstance scorch, ShaderInstance smoke, ShaderInstance bits)
    {
        Style = style;
        Palette = palette;
        Map = map;
        Frame = frame;
        Origin = origin;
        ToFrame = Matrix3x2.CreateScale(tileSize) * Matrix3x2.CreateTranslation((Vector2) origin * tileSize);
        Center = center;
        Reach = reach;
        Stretch = MathF.Sqrt(reach / 4f);
        Seed = seed;
        _random = new System.Random((int) (seed * 1000f));
        _smokeDark = Rgb(style.SmokeDark);
        _smokeLight = Rgb(style.SmokeLight);
        _dust = Rgb(style.DustColor);
        Field = new BlastField(reach * MathF.Max(1f, style.Size) * 1.3f + 1.5f);
        Fire = fire;
        Scorch = scorch;
        Smoke = smoke;
        Bits = bits;
    }

    public Vector2 WorldCenter => Vector2.Transform(Center, World);
    public float Time => Age / Stretch;
    public float FireTime => MathF.Max(2.6f * Style.Burn, 1.8f) * Stretch;
    public bool HasParticles => Puffs.Count + Trails.Count + Veil.Count + Pieces.Count > 0;
    public bool Settled => Age > FireTime && !HasParticles;

    public float ScorchFade => Style.Frost
        ? MathF.Max(0f, 1f - Age / FrostLife)
        : Math.Clamp((ScorchLife - Age) / ScorchFadeTime, 0f, 1f);
    public float LightPower
    {
        get
        {
            var time = Time;
            if (time > 4f)
                return 0f;

            var cool = time / Style.Burn * (Vacuum ? 1.9f : 1f);
            var beat = (time - 0.34f) / 0.13f;
            return 1.5f * Style.Flash * MathF.Exp(-time * 13f)
                + 1.25f * MathF.Exp(-cool * 1.5f) * (1f - MathF.Exp(-time * 30f))
                    * (0.86f + 0.14f * MathF.Sin(Age * 43f + Seed) * MathF.Sin(Age * 27f))
                + Style.Pulse * 1.3f * MathF.Exp(-beat * beat);
        }
    }
    public bool Finished => Settled
        && (ScorchFade <= 0f || Litter.Count == 0 && Field.Floors.Count == 0);

    public static Vector3 Rgb(Color color)
    {
        return new Vector3(color.R, color.G, color.B);
    }

    public Vector3 Ramp(float value)
    {
        var scaled = Math.Clamp(value, 0f, 0.9999f) * (Palette.Length - 1);
        var index = (int) scaled;
        return Vector3.Lerp(Palette[index], Palette[index + 1], scaled - index);
    }

    public void Prepare()
    {
        Fire.SetParameter("center", Center);
        Fire.SetParameter("reach", Reach);
        Fire.SetParameter("seed", Seed);
        Fire.SetParameter("size", Style.Size);
        Fire.SetParameter("speed", Style.Speed);
        Fire.SetParameter("burn", Style.Burn);
        Fire.SetParameter("tear", Style.Tear);
        Fire.SetParameter("puff", Style.Puff);
        Fire.SetParameter("spike", Style.Spike);
        Fire.SetParameter("dust", Style.Dust);
        Fire.SetParameter("flash", Style.Flash);
        Fire.SetParameter("pulse", Style.Pulse);
        Fire.SetParameter("arc", Style.Arc);
        Fire.SetParameter("pal0", Palette[0]);
        Fire.SetParameter("pal1", Palette[1]);
        Fire.SetParameter("pal2", Palette[2]);
        Fire.SetParameter("pal3", Palette[3]);
        Fire.SetParameter("pal4", Palette[4]);
        Fire.SetParameter("dustColor", _dust);
        Scorch.SetParameter("center", Center);
        Scorch.SetParameter("reach", Reach);
        Scorch.SetParameter("seed", Seed);
        Scorch.SetParameter("burn", Style.Burn);
        Scorch.SetParameter("scorch", Style.Scorch);
        Scorch.SetParameter("frost", Style.Frost ? 1f : 0f);
        Scorch.SetParameter("hotColor", Rgb(Style.HotColor));
        Smoke.SetParameter("span", (float) Field.Span);
    }

    public void Hurry(float step)
    {
        Age = (Style.Frost ? Age : MathF.Max(Age, ScorchLife - ScorchFadeTime)) + step;
    }

    public void Settle()
    {
        if (Field.Walls == null)
            return;

        Field.Dispose();
        Puffs.Release();
        Trails.Release();
        Veil.Release();
        Pieces.Release();
    }

    public void Dispose()
    {
        Fire.Dispose();
        Scorch.Dispose();
        Smoke.Dispose();
        Bits.Dispose();
        Field.Dispose();
    }
}
