using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Wardrobe;

public static class WardrobeLimits
{
    public const int MaxCount = 10;
    public const int MaxOutfit = 20;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class TechnovoidWardrobeComponent : Component
{
    [DataField]
    public EntProtoId Bag = "TechnovoidWardrobeBag";

    [DataField]
    public EntProtoId Parcel = "TechnovoidDecorParcel";

    [DataField]
    public TimeSpan Gap = TimeSpan.FromSeconds(0.7);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/packetrip.ogg", AudioParams.Default.WithVolume(-4f));

    [ViewVariables]
    public TimeSpan Next;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidDecorParcelComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId? Item;

    [DataField, AutoNetworkedField]
    public int Left = 1;

    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(1);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/unwrap.ogg");
}

[RegisterComponent]
public sealed partial class TechnovoidWardrobeGiftComponent : Component;

[RegisterComponent]
public sealed partial class TechnovoidWardrobePlaceComponent : Component
{
    [DataField(required: true)]
    public string Shelf = string.Empty;
}

[Prototype]
public sealed partial class TechnovoidWardrobeShelfPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Order;

    [DataField(required: true)]
    public List<EntProtoId> Items = new();
}

[Serializable, NetSerializable]
public enum WardrobeUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum WardrobeResult : byte
{
    Bag,
    BagOnFloor,
    Worn,
    WornAndBag,
    Taken,
}

[Serializable, NetSerializable]
public sealed class WardrobeOutfitMessage(List<EntProtoId> items, bool wear) : BoundUserInterfaceMessage
{
    public readonly List<EntProtoId> Items = items;
    public readonly bool Wear = wear;
}

[Serializable, NetSerializable]
public sealed class WardrobeTakeMessage(EntProtoId item, int count) : BoundUserInterfaceMessage
{
    public readonly EntProtoId Item = item;
    public readonly int Count = count;
}

[Serializable, NetSerializable]
public sealed class WardrobeResultMessage(WardrobeResult result, int count) : BoundUserInterfaceMessage
{
    public readonly WardrobeResult Result = result;
    public readonly int Count = count;
}

[Serializable, NetSerializable]
public sealed partial class DecorPlaceDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public NetCoordinates Spot;

    private DecorPlaceDoAfterEvent()
    {
    }

    public DecorPlaceDoAfterEvent(NetCoordinates spot)
    {
        Spot = spot;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }
}
