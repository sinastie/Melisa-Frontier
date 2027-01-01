using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[Serializable, NetSerializable]
public enum InfectorUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum InfectorMode : byte
{
    Inject,
    Air,
    Thing,
    Cure,
}

[Serializable, NetSerializable]
public sealed class InfectorSettings
{
    public string Pick = string.Empty;
    public bool Strain;
    public InfectorMode Mode;
    public byte Range = 3;
    public DiseaseStage Stage = DiseaseStage.Onset;
    public bool Contagious;
    public bool Pierce = true;
}

[Serializable, NetSerializable]
public sealed class InfectorState(InfectorSettings settings, List<string> log, List<InfectorOwn> own, HashSet<string> off) : BoundUserInterfaceState
{
    public readonly InfectorSettings Settings = settings;
    public readonly List<string> Log = log;
    public readonly List<InfectorOwn> Own = own;
    public readonly HashSet<string> Off = off;
}

[Serializable, NetSerializable]
public readonly record struct InfectorOwn(string Id, string Label, string About, DiseaseGroup Group, AmpouleLook Look);

[Serializable, NetSerializable]
public sealed class InfectorSetMessage(InfectorSettings settings) : BoundUserInterfaceMessage
{
    public readonly InfectorSettings Settings = settings;
}
