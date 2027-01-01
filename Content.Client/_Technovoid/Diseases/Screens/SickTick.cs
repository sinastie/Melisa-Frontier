using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickTick(Action act) : Control
{
    protected override void Draw(DrawingHandleScreen handle)
    {
        act();
    }
}
