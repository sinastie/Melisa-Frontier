#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._Technovoid.Lore;
using Content.Client._Technovoid.Names;
using Content.Server._Technovoid.Lore;
using Content.Server._NF.GameRule;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._Technovoid.Names;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ServerEui = Content.Server._Technovoid.Lore.LoreChangesEui;
using ServerNames = Content.Server._Technovoid.Names.GameNameSystem;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class GameNamesTest
{
    private static readonly ProtoId<JobPrototype> Job = "Captain";

    [Test]
    public async Task HostRenamesForEveryoneAndForLater()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var names = server.System<ServerNames>();
        var lore = server.System<LoreChangesSystem>();
        var admin = server.ResolveDependency<IAdminManager>();
        var player = pair.Player!;
        var eui = default(ServerEui)!;
        var original = string.Empty;
        var station = default(PointOfInterestPrototype)!;
        var stationName = string.Empty;
        var grid = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            foreach (var kind in Enum.GetValues<GameNameKind>())
            {
                Assert.That(names.GetNames().Any(n => n.Kind == kind), $"{kind}");
            }

            original = server.ProtoMan.Index(Job).LocalizedName;
            station = server.ProtoMan.EnumeratePrototypes<PointOfInterestPrototype>().First();
            stationName = station.Name;
            var maps = server.System<SharedMapSystem>();
            maps.CreateMap(out var map);
            var made = maps.CreateGridEntity(map);
            maps.SetTile(made, made.Comp, Vector2i.Zero, new Tile(1));
            grid = made;
            server.System<MetaDataSystem>().SetEntityName(grid, stationName);

            admin.PromoteHost(player);
            admin.DeAdmin(player);
            eui = new ServerEui(true);
            server.ResolveDependency<EuiManager>().OpenEui(eui, player);
            eui.HandleMessage(new GameNameSaveMessage { Kind = GameNameKind.Job, Id = Job, Name = "Чужая правка" });
            Assert.That(server.ProtoMan.Index(Job).LocalizedName, Is.EqualTo(original));

            admin.ReAdmin(player);
            eui.HandleMessage(new GameNameSaveMessage { Kind = GameNameKind.Job, Id = Job, Name = " Ст. [b]смотрящий " });
            eui.HandleMessage(new GameNameSaveMessage { Kind = GameNameKind.Station, Id = station.ID, Name = "Станция «Проба»" });
            Assert.That(server.ProtoMan.Index(Job).LocalizedName, Is.EqualTo("Ст. bсмотрящий"));
            Assert.That(names.GetOriginal(GameNameKind.Job, "Ст. bсмотрящий"), Is.EqualTo(original));
            Assert.That(station.Name, Is.EqualTo("Станция «Проба»"));
            Assert.That(server.EntMan.GetComponent<MetaDataComponent>(grid).EntityName, Is.EqualTo("Станция «Проба»"));
            Assert.That(lore.Changes.Any(c => c.Done && c.To == "Станция «Проба»"));
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(client.ProtoMan.Index(Job).LocalizedName, Is.EqualTo("Ст. bсмотрящий"));

            var window = client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<LoreChangesWindow>().Single();
            var rows = Descendants(window).OfType<GameNameRow>().ToList();
            Assert.That(rows, Is.Not.Empty);
            Assert.That(rows.All(r => r.VisibleInTree));
        });

        await server.WaitAssertion(() =>
        {
            names.Reload();
            Assert.That(server.ProtoMan.Index(Job).LocalizedName, Is.EqualTo("Ст. bсмотрящий"));

            eui.HandleMessage(new GameNameSaveMessage { Kind = GameNameKind.Job, Id = Job });
            eui.HandleMessage(new GameNameSaveMessage { Kind = GameNameKind.Station, Id = station.ID });
            names.Reload();
            Assert.That(server.ProtoMan.Index(Job).LocalizedName, Is.EqualTo(original));
            Assert.That(station.Name, Is.EqualTo(stationName));
            Assert.That(server.EntMan.GetComponent<MetaDataComponent>(grid).EntityName, Is.EqualTo(stationName));
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(client.ProtoMan.Index(Job).LocalizedName, Is.EqualTo(original)));

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(c => Descendants(c).Prepend(c));
    }
}
