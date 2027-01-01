using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[Serializable, NetSerializable]
public enum DiseaseKind : byte
{
    Virus,
    Bacteria,
    Fungus,
    Static,
    Cells,
}

[Serializable, NetSerializable]
public enum DiseaseGroup : byte
{
    Common,
    Fever,
    Vision,
    Void,
    Rare,
    Charm,
    Intimate,
    Dark,
    Doom,
}

[Serializable, NetSerializable]
public enum DiseaseWay : byte
{
    Air,
    Touch,
    Blood,
    Things,
    Food,
    Wound,
    Bite,
    Ship,
    Kiss,
    Intimacy,
}

[Serializable, NetSerializable]
public enum DiseaseStage : byte
{
    Hidden,
    Onset,
    Growth,
    Peak,
    Decline,
}

[Serializable, NetSerializable]
public enum DiseaseVision : byte
{
    Radio,
    Guest,
    Bloom,
    Gauge,
    Swarm,
    Dreams,
    Sway,
    Heat,
    Cold,
    Ink,
    Grey,
    Dusk,
    Flash,
    Blush,
    Passerby,
    Noises,
    Gossip,
    Litter,
    Vermin,
    Zoo,
    Double,
    Fray,
    Elsewhere,
    Ache,
    Twin,
}

[Serializable, NetSerializable]
public enum DiseaseMachineVisuals : byte
{
    Running,
}
