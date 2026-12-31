namespace Content.Shared._Technovoid.Tattoo;

public abstract partial class SharedTattooSystem : EntitySystem
{
    public string GetInk(EntityUid uid)
    {
        return TryComp<TattooComponent>(uid, out var tattoo) ? tattoo.Ink : string.Empty;
    }

    public void SetInk(EntityUid uid, string ink)
    {
        if (ink.Length == 0)
        {
            RemComp<TattooComponent>(uid);
            return;
        }

        var tattoo = EnsureComp<TattooComponent>(uid);
        if (tattoo.Ink == ink)
            return;
        tattoo.Ink = ink;
        Dirty(uid, tattoo);
    }
}
