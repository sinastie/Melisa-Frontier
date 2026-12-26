using Robust.Shared.Player;

namespace Content.Server.Administration.Systems
{
    public sealed partial class BwoinkSystem
    {
        public void ReportTattoo(ICommonSession from, string text, string details)
        {
            OnBwoinkInternal(new BwoinkTextMessage(from.UserId, from.UserId, text), from.UserId, null, from.Name, from.Channel, false, true, false);
            OnBwoinkInternal(new BwoinkTextMessage(from.UserId, SystemUserId, details, adminOnly: true), SystemUserId, null, Loc.GetString("tattoo-report-system"), null, false, false, false);
        }
    }
}
