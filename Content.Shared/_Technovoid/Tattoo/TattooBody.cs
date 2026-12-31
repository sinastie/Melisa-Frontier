using Content.Shared.Humanoid;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Tattoo;

[Serializable, NetSerializable]
public enum TattooSide : byte
{
    South,
    North,
    East,
    West,
}

public static class TattooBody
{
    public const int Pixels = 32;
    public const int Sides = 4;

    private const int FrontAxis = 31;
    private const int ProfileAxis = 32;

    public static readonly HumanoidVisualLayers[] Layers =
    {
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LFoot,
    };

    public static HumanoidVisualLayers Pair(HumanoidVisualLayers layer) => layer switch
    {
        HumanoidVisualLayers.RArm => HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.LArm => HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.RHand => HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.LHand => HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.RLeg => HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.LLeg => HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.RFoot => HumanoidVisualLayers.LFoot,
        HumanoidVisualLayers.LFoot => HumanoidVisualLayers.RFoot,
        _ => layer,
    };

    public static bool Profile(TattooSide side) => side is TattooSide.East or TattooSide.West;

    public static TattooSide Opposite(TattooSide side) => side switch
    {
        TattooSide.East => TattooSide.West,
        TattooSide.West => TattooSide.East,
        _ => side,
    };

    public static int Mirror(TattooSide side, int x, int grid)
    {
        return (Profile(side) ? ProfileAxis : FrontAxis) * grid / Pixels - 1 - x;
    }
}
