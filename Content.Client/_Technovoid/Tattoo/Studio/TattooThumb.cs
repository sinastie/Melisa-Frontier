using Content.Shared._Technovoid.Tattoo;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooThumb(TattooDoll doll) : Control
{
    public TattooSide Side;

    protected override void Draw(IRenderHandle renderHandle)
    {
        base.Draw(renderHandle);
        doll.Draw(renderHandle, PixelSize / 2f, MathF.Min(PixelSize.X, PixelSize.Y) / TattooBody.Pixels, Side);
    }
}
