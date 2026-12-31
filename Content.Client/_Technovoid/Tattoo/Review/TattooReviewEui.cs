using Content.Client.Eui;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._Technovoid.Tattoo.Review;

[UsedImplicitly]
public sealed class TattooReviewEui : BaseEui
{
    private TattooReviewWindow? _window;

    public override void HandleState(EuiStateBase state)
    {
        if (_window != null || state is not TattooReviewState review)
            return;
        _window = new TattooReviewWindow(review);
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnJudged += verdict => SendMessage(new TattooReviewMsg(verdict));
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _window?.Close();
    }
}
