namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class GlitchFace(EntityUid portrait, string label, string about, EntityUid? source)
{
    public readonly EntityUid Portrait = portrait;
    public readonly string Label = label;
    public readonly string About = about;
    public readonly EntityUid? Source = source;
}
