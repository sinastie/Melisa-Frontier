using Content.Shared._Technovoid.Diseases;

namespace Content.Client._Technovoid.Diseases.Screens;

public readonly record struct ScreenSickness(StrainLook Look, float Force, Color Tint, int Beat, bool Taken, int Drain)
{
    public const float BeatTime = 0.16f;

    public bool Shows => Force > 0.05f;

    public bool Pulse(int every, int length)
    {
        return Beat % every < length;
    }

    public float GetLight()
    {
        switch (Look)
        {
            case StrainLook.Leech:
                return 1f - Force * 0.5f * (0.55f + 0.45f * MathF.Sin(Beat * 0.3f));
            case StrainLook.Moth:
                return 1f - Force * 0.62f;
            case StrainLook.Ink:
                return 1f - Force * 0.25f;
            case StrainLook.Gills:
                return 1f - Force * 0.28f * (0.5f - 0.5f * MathF.Sin(Beat * 0.24f));
            case StrainLook.Noise:
                return Force > 0.5f && Pulse(190, 2) ? 0.12f : 1f;
            default:
                return 1f;
        }
    }

    public Vector2i GetShift()
    {
        if (Look == StrainLook.Iron)
            return new Vector2i(-(int) MathF.Round(Force * 11f), (int) MathF.Round(Force * 9f));

        if (Look == StrainLook.Wires && Force > 0.45f && Pulse(78, 2))
            return new Vector2i((int) ((BlightNoise.Hash(Beat, 1, 72) - 0.5f) * 16f), (int) ((BlightNoise.Hash(Beat, 2, 72) - 0.5f) * 10f));

        return Vector2i.Zero;
    }
}
