using System.Numerics;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed partial class LiquidSystem
{
    private static readonly Vector3 FleshTone = new(0.55f, 0.094f, 0.106f);
    private static readonly Vector3 BoneTone = new(0.906f, 0.867f, 0.757f);

    public void Crumble(EntityUid uid, Angle direction, float power, int count, Vector3? dye)
    {
        if (_share <= 0f || _blood <= 0f)
            return;

        var flesh = new LiquidMaterial(dye is { } tone ? tone / 255f * 0.7f : FleshTone, 3f, 0f, 0f, 0.7f, true);
        if (!TrySource(uid, flesh, out var meat))
            return;

        var bone = meat with { Material = flesh with { Color = BoneTone, Drying = 0f } };
        var heading = (float) (direction.Theta - _transforms.GetWorldRotation(meat.Frame).Theta);
        for (var i = (int) MathF.Round(count * _share * AmountOf(flesh)); i > 0; i--)
        {
            var hard = i % 4 == 0;
            Toss(hard ? bone : meat, Jitter(0.05f),
                Direction(heading + Between(-0.8f, 0.8f)) * (Between(0.8f, 4f) * (0.5f + power)),
                Between(0.2f, 0.4f), Between(0.8f, 2.4f), hard ? Between(0.016f, 0.024f) : Between(0.026f, 0.05f));
        }
    }

    public void Trail(EntityUid uid, string reagent, float height)
    {
        if (_share <= 0f || _blood <= 0f)
            return;

        var material = MaterialOf(reagent) with { Blood = true };
        if (TrySource(uid, material, out var source))
            Toss(source with { Raise = 0f }, Jitter(0.04f), Jitter(0.3f), height, 0f, Between(0.018f, 0.036f));
    }
}
