using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[Serializable, NetSerializable]
public record struct DiseaseReadout(DiseaseKind Kind, DiseaseStage Stage);
