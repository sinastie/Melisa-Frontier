namespace Content.Client._Technovoid.Diseases.Glitches;

public abstract class Glitch(GlitchSystem host, EntityUid player)
{
    protected readonly GlitchSystem Host = host;
    protected readonly EntityUid Player = player;
    protected float Age;
    private readonly List<GlitchBody> _bodies = new();

    public bool Tick(float frameTime)
    {
        Age += frameTime;
        foreach (var body in _bodies)
        {
            if (Host.IsGone(body))
                return false;
        }

        return Run(frameTime);
    }

    public virtual void Stop()
    {
        foreach (var body in _bodies)
            Host.Erase(body);

        _bodies.Clear();
    }

    protected abstract bool Run(float frameTime);

    protected GlitchBody Keep(GlitchBody body)
    {
        _bodies.Add(body);
        return body;
    }
}
