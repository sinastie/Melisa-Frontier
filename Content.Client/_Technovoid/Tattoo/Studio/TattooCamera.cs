using System.Numerics;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooCamera
{
    private const float Flight = 0.32f;
    private const float Farthest = 2f;
    private const float Nearest = 28f;

    private (Vector2 At, float Zoom) _from;
    private (Vector2 At, float Zoom) _to;
    private float _flown = Flight;

    public Vector2 At { get; private set; }
    public float Zoom { get; private set; } = Farthest;
    public bool Flying => _flown < Flight;

    public void Fly(Vector2 at, float zoom, bool now)
    {
        _from = (At, Zoom);
        _to = (at, zoom);
        _flown = now ? Flight : 0f;
        if (now)
            (At, Zoom) = _to;
    }

    public void Move(Vector2 step)
    {
        _flown = Flight;
        At += step;
    }

    public void Magnify(float times, Vector2 pivot)
    {
        var zoom = Math.Clamp(Zoom * times, Farthest, Nearest);
        Move(pivot / Zoom - pivot / zoom);
        Zoom = zoom;
    }

    public void Update(float seconds)
    {
        if (!Flying)
            return;
        _flown = MathF.Min(Flight, _flown + seconds);
        var left = 1f - _flown / Flight;
        var share = 1f - left * left * left;
        At = _from.At + (_to.At - _from.At) * share;
        Zoom = _from.Zoom + (_to.Zoom - _from.Zoom) * share;
    }
}
