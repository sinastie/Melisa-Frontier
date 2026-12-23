using Content.Server.EUI;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Eui;
using Robust.Shared.Network;

namespace Content.Server._LuaM.RpPanel;

public sealed class RpConsentEui(
    RpPanelSystem system,
    EntityUid user,
    NetUserId userId,
    EntityUid target,
    string interaction,
    bool privateMode,
    int dominance,
    RpErpMood mood,
    TimeSpan until) : BaseEui
{
    public readonly EntityUid User = user;
    public readonly NetUserId UserId = userId;
    public readonly EntityUid Target = target;
    public readonly string Interaction = interaction;
    public readonly bool PrivateMode = privateMode;
    public readonly int Dominance = dominance;
    public readonly RpErpMood Mood = mood;
    public readonly TimeSpan Until = until;
    public bool Waiting = true;

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        return system.GetConsentWindowState(this);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        switch (msg)
        {
            case RpConsentAcceptMessage:
                system.AcceptConsent(this);
                break;
            case RpConsentStopMessage when !Waiting:
                system.StopConsent(Target, User);
                break;
        }
    }

    public override void Closed()
    {
        base.Closed();
        system.OnConsentClosed(this);
    }
}
