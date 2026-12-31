using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._LuaM.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Server._Technovoid.Administration.RoleAccess;

public static class Founders
{
    private const StringSplitOptions Clean = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;

    public static bool Has(string? name)
    {
        return name != null && IoCManager.Resolve<IConfigurationManager>()
            .GetCVar(LuaMCVars.Founders)
            .Split(',', Clean)
            .Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<bool> Has(IServerDbManager db, NetUserId id)
    {
        return Has((await db.GetPlayerRecordByUserId(id))?.LastSeenUserName);
    }

    public static async Task<bool> Hold(IServerDbManager db, int rank)
    {
        var (admins, _) = await db.GetAllAdminAndRanksAsync();
        return admins.Any(row => row.Item1.AdminRankId == rank && Has(row.lastUserName));
    }
}
