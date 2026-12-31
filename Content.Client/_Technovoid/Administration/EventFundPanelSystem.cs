using Content.Shared._Technovoid.EventRoles;
using Robust.Shared.Network;

namespace Content.Client._Technovoid.Administration;

public sealed class EventFundPanelSystem : EntitySystem
{
    public event Action<EventFundStateEvent>? StateReceived;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<EventFundStateEvent>(ev => StateReceived?.Invoke(ev));
    }

    public void RequestState()
    {
        RaiseNetworkEvent(new EventFundRequestEvent());
    }

    public void SetLimit(EventUplink kind, int amount)
    {
        RaiseNetworkEvent(new EventFundLimitEvent(kind, amount));
    }

    public void Refill(NetUserId user)
    {
        RaiseNetworkEvent(new EventFundRefillEvent(user));
    }
}
