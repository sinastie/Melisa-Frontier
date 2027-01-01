using System.Numerics;
using Robust.Shared.Audio;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class EchoGlitch(GlitchSystem host, EntityUid player, EntityUid grid, Vector2 spot, SoundSpecifier sound, float delay) : Glitch(host, player)
{
    protected override bool Run(float frameTime)
    {
        if (Age < delay)
            return true;

        Host.PlayAt(Player, sound, grid, spot);
        return false;
    }
}
