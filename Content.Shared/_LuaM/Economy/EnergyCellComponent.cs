using Content.Shared.Item;
using Robust.Shared.Prototypes;

namespace Content.Shared._LuaM.Economy;

[RegisterComponent]
[Access(typeof(EnergyCellSystem))]
public sealed partial class EnergyCellComponent : Component
{
    [DataField(required: true)]
    public List<EnergyCellTier> Tiers = new();

    [DataField]
    public int DragOnly = 100000;
}

[DataDefinition]
public sealed partial class EnergyCellTier
{
    [DataField]
    public int Charge;

    [DataField(required: true)]
    public ProtoId<ItemSizePrototype> Size;

    [DataField]
    public List<Box2i>? Shape;
}
