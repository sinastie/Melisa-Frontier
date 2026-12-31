using Content.Server.EUI;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Eui;
using Robust.Shared.Network;

namespace Content.Server._Technovoid.Tattoo;

public sealed partial class TattooReviewEui : BaseEui
{
    [Dependency] private IEntityManager _entities = default!;

    private readonly NetUserId _owner;
    private readonly TattooReviewState _state;

    public TattooReviewEui(NetUserId owner, TattooReviewState state)
    {
        IoCManager.InjectDependencies(this);
        _owner = owner;
        _state = state;
    }

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => _state;

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is not TattooReviewMsg review)
            return;
        var tattoos = _entities.System<TattooSystem>();
        if (tattoos.CanReview(Player))
            tattoos.Judge(_owner, review.Verdict, Player.Name);
        Close();
    }
}
