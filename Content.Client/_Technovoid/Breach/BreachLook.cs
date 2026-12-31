using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._Technovoid.Breach;

public sealed class BreachLook(int slot)
{
    public readonly int Slot = slot;
    public ShaderInstance? Cutter;
    public RsiDirection Direction = RsiDirection.South;
    public int Signature;
    public TimeSpan HeatStart;
    public bool Hot;
}

public enum BreachLayers : byte
{
    Skin,
    Heat,
}
