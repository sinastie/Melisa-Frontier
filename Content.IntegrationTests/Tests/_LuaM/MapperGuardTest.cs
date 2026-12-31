#nullable enable
using System.Linq;
using Content.Server._LuaM.Mapping;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.Mind;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Console;
using Robust.Server.Console;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Content.Server._Technovoid.Mapping;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class MapperGuardTest
{
    private const string Tool = "Crowbar";
    private const string Wall = "WallSolid";
    private static readonly string[] Rank = ["DEBUG", "FUN", "SPAWN", "VAREDIT", "MAPPING", "EDITNOTES"];
    private static readonly MapId Bench = new(770);

    [Test]
    public async Task MapperOnlyWorksOnFrozenMaps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var player = pair.Player!;
        var entities = server.EntMan;
        var admin = server.ResolveDependency<IAdminManager>();
        var commands = server.ResolveDependency<IConGroupController>();
        var guard = server.System<MapperGuardSystem>();
        var maps = server.System<SharedMapSystem>();
        var live = await pair.CreateTestMap();
        EntityUid body = default;
        EntityUid wall = default;
        MapId service = default;

        await server.ResolveDependency<IServerDbManager>().AddAdminAsync(new Admin
        {
            UserId = player.UserId,
            Flags = Rank.Select(flag => new AdminFlag { Flag = flag }).ToList(),
        });
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false);
            admin.ReloadAdmin(player);
            body = entities.SpawnEntity("MobHuman", live.GridCoords);
            wall = entities.SpawnEntity(Wall, live.GridCoords);
            maps.CreateMap(out service, runMapInit: false);
            var minds = server.System<MindSystem>();
            minds.TransferTo(minds.CreateMind(player.UserId, "Mapper"), body);
        });
        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(admin.GetAdminData(player)?.Flags, Is.EqualTo(AdminFlags.Mapping));
            Assert.That(admin.IsAdmin(player), Is.False);
            Assert.That(admin.ActiveAdmins, Does.Not.Contain(player));
            Assert.That(admin.Mappers, Does.Contain(player));
            Assert.That(commands.CanCommand(player, "mapping"));
            Assert.That(commands.CanCommand(player, "msay"));
            foreach (var command in new[] { "rejuvenate", "spawn", "delete", "vv", "mapinit", "asay", "gridkeep" })
                Assert.That(commands.CanCommand(player, command), Is.False, command);
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
        });

        await Erase(wall);
        Assert.That(entities.EntityExists(wall));

        await Type("aghost");
        await Type($"tp 0 0 {service}");
        await Type($"tp 0 0 {live.MapId}");
        Assert.That(player.AttachedEntity, Is.EqualTo(body));

        await Type($"mapping {Bench}");
        await server.WaitAssertion(() =>
        {
            Assert.That(guard.Frozen(Bench));
            Assert.That(guard.Frozen(service), Is.False);
            Assert.That(entities.HasComponent<MapperGhostComponent>(player.AttachedEntity));
            Assert.That(entities.GetComponent<TransformComponent>(player.AttachedEntity!.Value).MapID, Is.EqualTo(Bench));
            wall = entities.SpawnEntity(Wall, new MapCoordinates(default, Bench));
        });
        await pair.RunTicksSync(5);

        await Erase(wall);
        Assert.That(entities.EntityExists(wall), Is.False);

        EntityUid held = default;
        EntityUid smuggled = default;
        await server.WaitAssertion(() =>
        {
            var ghost = player.AttachedEntity!.Value;
            held = entities.SpawnEntity(Tool, new MapCoordinates(default, Bench));
            smuggled = entities.SpawnEntity(Tool, new MapCoordinates(default, Bench));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(ghost, held));
            server.System<SharedTransformSystem>().SetCoordinates(smuggled, live.GridCoords);
        });
        await pair.RunTicksSync(5);
        Assert.That(entities.EntityExists(held));
        Assert.That(entities.EntityExists(smuggled), Is.False);

        await server.WaitPost(() => maps.InitializeMap(Bench));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(guard.Frozen(Bench), Is.False);
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
            Assert.That(entities.Count<MapperGhostComponent>(), Is.Zero);
            Assert.That(entities.EntityExists(held), Is.False);
        });

        await pair.CleanReturnAsync();
        return;

        async Task Type(string text)
        {
            await client.WaitPost(() => client.ResolveDependency<IClientConsoleHost>().RemoteExecuteCommand(null, text));
            await pair.RunTicksSync(5);
        }

        async Task Erase(EntityUid uid)
        {
            var message = new MsgPlacement
            {
                PlaceType = PlacementManagerMessage.RequestEntRemove,
                EntityUid = entities.GetNetEntity(uid),
            };
            await client.WaitPost(() => client.ResolveDependency<IClientNetManager>().ClientSendMessage(message));
            await pair.RunTicksSync(5);
        }
    }
}
