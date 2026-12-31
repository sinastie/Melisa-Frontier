using System.Linq;
using Content.Server._LuaM.Mapping;
using Content.Shared.Administration;
using Robust.Shared.Player;
using Content.Server._Technovoid.Mapping;

namespace Content.Server.Administration.Managers;

public sealed partial class AdminManager
{
    public IEnumerable<ICommonSession> Mappers => _admins
        .Where(p => p.Value.Data.HasFlag(AdminFlags.Mapping))
        .Select(p => p.Key);

    private static AdminFlags Narrow(AdminFlags flags)
    {
        return new AdminData { Flags = flags }.MapperOnly ? AdminFlags.Mapping : flags;
    }

    private static bool Runs(AdminData data, string command, AdminFlags[] required)
    {
        return data.MapperOnly
            ? data.Active && MapperGuardSystem.Knows(command)
            : required.Any(flag => data.HasFlag(flag));
    }
}
