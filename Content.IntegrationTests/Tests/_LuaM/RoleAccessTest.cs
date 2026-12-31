#nullable enable
using System.Linq;
using System.Net;
using Content.Server._Technovoid.Administration.RoleAccess;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared._Technovoid.Administration.RoleAccess;
using Content.Shared._LuaM.CCVar;
using Content.Shared.Eui;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RoleAccessTest
{
    private static readonly NetUserId Guest = new(new Guid("5f1cdb0c-8f7f-4c61-9a55-7c3f0f6a1101"));
    private static readonly NetUserId Founder = new(new Guid("5f1cdb0c-8f7f-4c61-9a55-7c3f0f6a1102"));

    [Test]
    public async Task HostPicksRolesAndFoundersStay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var founder = server.CfgMan.GetCVar(LuaMCVars.Founders).Split(',')[0];
        await db.UpdatePlayerRecordAsync(Guest, "Guest", IPAddress.Loopback, null);
        await db.UpdatePlayerRecordAsync(Founder, founder, IPAddress.Loopback, null);
        await db.AddAdminAsync(new Admin { UserId = Founder, Flags = [new AdminFlag { Flag = "HOST" }] });

        RoleAccessEui panel = default!;
        await server.WaitPost(() =>
        {
            server.ResolveDependency<IAdminManager>().PromoteHost(pair.Player!);
            panel = new RoleAccessEui();
            server.ResolveDependency<EuiManager>().OpenEui(panel, pair.Player!);
        });
        await pair.RunTicksSync(30);

        await Send(new AccessGrantMessage(Guest, AccessRole.Moderator));
        Assert.That(await Rank(Guest), Is.EqualTo("mod"));
        Assert.That((await Person("Guest")).Role, Is.EqualTo(AccessRole.Moderator));

        await Send(new AccessPauseMessage(Guest, true));
        Assert.That((await db.GetAdminDataForAsync(Guest))?.Suspended, Is.True);

        await Send(new AccessGrantMessage(Guest, AccessRole.Player));
        Assert.That(await db.GetAdminDataForAsync(Guest), Is.Null);

        await Send(new AccessUndoMessage());
        Assert.That(await Rank(Guest), Is.EqualTo("mod"));
        Assert.That((await db.GetAdminDataForAsync(Guest))?.Suspended, Is.True);

        await Send(new AccessGrantMessage(Founder, AccessRole.Player));
        Assert.That(await db.GetAdminDataForAsync(Founder), Is.Not.Null);
        Assert.That((await Person(founder)).Lock, Is.EqualTo(AccessLock.Founder));

        await server.WaitPost(() => panel.Close());
        await pair.CleanReturnAsync();
        return;

        async Task<AccessPerson> Person(string name)
        {
            AccessPerson found = default!;
            await server.WaitPost(() => found = ((RoleAccessEuiState) panel.GetNewState()).People.Single(person => person.Name == name));
            return found;
        }

        async Task<string?> Rank(NetUserId id)
        {
            return (await db.GetAdminDataForAsync(id))?.AdminRank?.ShortName;
        }

        async Task Send(EuiMessageBase message)
        {
            await server.WaitPost(() => panel.HandleMessage(message));
            await pair.RunTicksSync(30);
        }
    }
}
