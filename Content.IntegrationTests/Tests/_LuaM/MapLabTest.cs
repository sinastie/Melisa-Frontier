#nullable enable
using System.Linq;
using Content.Server._LuaM.Mapping;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.Mind;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared.CCVar;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using ClientLab = Content.Client._Technovoid.Mapping.Lab.MapLabSystem;
using ServerLab = Content.Server._Technovoid.Mapping.Lab.MapLabSystem;
using Content.Server._Technovoid.Mapping;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class MapLabTest
{
    private const string First = "Рыбацкий борт";
    private const string Second = "Причал";

    [Test]
    public async Task MapperSavesOnlyIntoOwnFolder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var player = pair.Player!;
        var entities = server.EntMan;
        var lab = client.System<ClientLab>();
        var guard = server.System<MapperGuardSystem>();
        var files = server.ResolveDependency<IResourceManager>().UserData;
        var live = await pair.CreateTestMap();

        await server.ResolveDependency<IServerDbManager>().AddAdminAsync(new Admin
        {
            UserId = player.UserId,
            Flags = [new AdminFlag { Flag = "MAPPING" }],
        });
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false);
            server.ResolveDependency<IAdminManager>().ReloadAdmin(player);
            var minds = server.System<MindSystem>();
            minds.TransferTo(minds.CreateMind(player.UserId, player.Name), entities.SpawnEntity("MobObserver", live.GridCoords));
        });
        await pair.RunTicksSync(20);

        await Send(new MapLabGridEvent(entities.GetNetEntity(live.Grid.Owner), MapLabAction.Save));
        Assert.That(files.Exists(ServerLab.Folder) && files.DirectoryEntries(ServerLab.Folder).Any(), Is.False);

        await Send(new MapLabCreateEvent("Полигон"));
        await client.WaitAssertion(() =>
        {
            Assert.That(lab.Room?.Label, Is.EqualTo("Полигон"));
            Assert.That(lab.Room!.Grids, Is.Empty);
        });
        Assert.That(guard.Frozen(player.AttachedEntity));

        await Send(new MapLabNewGridEvent());
        await Send(new MapLabGridEvent(Grid(), MapLabAction.Save));
        await client.WaitAssertion(() => Assert.That(lab.Files, Is.Empty));

        await Send(new MapLabRenameEvent(Grid(), First, MapLabKind.Ship));
        await Send(new MapLabGridEvent(Grid(), MapLabAction.Save));
        await client.WaitAssertion(() =>
        {
            Assert.That(lab.Room!.Grids[0].Status, Is.EqualTo(MapLabStatus.Saved));
            Assert.That(lab.Files.Select(file => (file.Label, file.Mine, file.Versions.Count)), Is.EqualTo(new[] { (First, true, 1) }));
        });
        var owner = files.DirectoryEntries(ServerLab.Folder).Single();
        Assert.That(owner, Does.StartWith(player.Name.ToLowerInvariant()).IgnoreCase);

        await Send(new MapLabGridEvent(Grid(), MapLabAction.Rotate));
        await Send(new MapLabGridEvent(Grid(), MapLabAction.Save));
        await client.WaitAssertion(() => Assert.That(lab.Files.Single().Versions.Select(version => version.Number), Is.EqualTo(new[] { 2, 1 })));

        await Send(new MapLabPlaceEvent(lab.Files.Single().Id, 1, false));
        await client.WaitAssertion(() =>
        {
            Assert.That(lab.Room!.Grids, Has.Count.EqualTo(2));
            Assert.That(lab.Room.Grids.Select(grid => grid.Label).Distinct().Count(), Is.EqualTo(2));
        });

        var placed = lab.Room!.Grids[1].Grid;
        await Send(new MapLabRenameEvent(placed, First, MapLabKind.Ship));
        await client.WaitAssertion(() => Assert.That(lab.Room!.Grids.Count(grid => grid.Label == First), Is.EqualTo(1)));
        await Send(new MapLabRenameEvent(placed, Second, MapLabKind.Station));
        await client.WaitAssertion(() => Assert.That(lab.Room!.Grids.Select(grid => grid.Label), Is.EquivalentTo(new[] { First, Second })));

        await Send(new MapLabGridEvent(placed, MapLabAction.Delete));
        await client.WaitAssertion(() => Assert.That(lab.Room!.Grids, Has.Count.EqualTo(1)));
        await Send(new MapLabUndoEvent());
        await client.WaitAssertion(() => Assert.That(lab.Room!.Grids, Has.Count.EqualTo(2)));

        await server.WaitPost(() =>
        {
            files.Delete(ServerLab.Folder);
            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, true);
        });
        await pair.CleanReturnAsync();
        return;

        NetEntity Grid()
        {
            return lab.Room!.Grids[0].Grid;
        }

        async Task Send(EntityEventArgs message)
        {
            await client.WaitPost(() => client.EntMan.EntityNetManager!.SendSystemNetworkMessage(message));
            await pair.RunTicksSync(90);
        }
    }
}
