#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Client._Technovoid.Lore;
using Content.Client.UserInterface.Controls;
using Content.Server._Technovoid.Lore;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._Technovoid.Lore;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;
using ServerEui = Content.Server._Technovoid.Lore.LoreChangesEui;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class LoreChangesTest
{
    [Test]
    public async Task PlayersReadAndAdminsEdit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var system = server.System<LoreChangesSystem>();
        var admin = server.ResolveDependency<IAdminManager>();
        var player = pair.Player!;
        var eui = default(ServerEui);
        var seeded = 0;

        await server.WaitAssertion(() =>
        {
            seeded = system.Changes.Count;
            Assert.That(seeded, Is.GreaterThan(0));
            Assert.That(system.Changes.Select(c => c.Id), Is.Unique);
            Assert.That(system.Changes, Has.All.Matches<LoreChange>(c =>
                c.From.Length is > 0 and <= LoreChange.MaxNameLength &&
                c.To.Length <= LoreChange.MaxNameLength &&
                c.Note.Length <= LoreChange.MaxNoteLength &&
                (!c.Done || c.To.Length > 0)));

            var serializer = server.ResolveDependency<IRobustSerializer>();
            using var stream = new MemoryStream();
            serializer.Serialize(stream, new LoreChangesEuiState { Changes = system.Changes.ToList(), CanEdit = true });
            stream.Position = 0;
            var copy = serializer.Deserialize<LoreChangesEuiState>(stream);
            Assert.That(copy.CanEdit);
            Assert.That(copy.Changes.Select(c => c.From), Is.EqualTo(system.Changes.Select(c => c.From)));

            admin.PromoteHost(player);
            admin.DeAdmin(player);
            eui = new ServerEui();
            server.ResolveDependency<EuiManager>().OpenEui(eui, player);
            eui.HandleMessage(new LoreChangesSaveMessage { From = "Чужая правка" });
            eui.HandleMessage(new LoreChangesDeleteMessage { Id = system.Changes[0].Id });
            Assert.That(system.Changes, Has.Count.EqualTo(seeded));
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckRows(client.ResolveDependency<IUserInterfaceManager>(), seeded, false));

        await server.WaitAssertion(() =>
        {
            admin.ReAdmin(player);
            eui!.HandleMessage(new LoreChangesSaveMessage { From = "   " });
            eui.HandleMessage(new LoreChangesSaveMessage { From = new string('а', LoreChange.MaxNameLength + 1) });
            Assert.That(system.Changes, Has.Count.EqualTo(seeded));

            eui.HandleMessage(new LoreChangesSaveMessage { Kind = LoreChangeKind.Term, From = " Старое \u2014 имя " });
            var change = system.Changes.Last();
            Assert.That(change.From, Is.EqualTo("Старое - имя"));
            Assert.That(change.Author, Is.EqualTo(player.Name));

            eui.HandleMessage(new LoreChangesDoneMessage { Id = change.Id, Done = true });
            Assert.That(change.Done, Is.False);

            eui.HandleMessage(new LoreChangesSaveMessage { Id = change.Id, Kind = LoreChangeKind.Term, From = change.From, To = "Новое имя" });
            eui.HandleMessage(new LoreChangesDoneMessage { Id = change.Id, Done = true });
            Assert.That(change.Done);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckRows(client.ResolveDependency<IUserInterfaceManager>(), seeded + 1, true));

        await server.WaitAssertion(() =>
        {
            system.Reload();
            Assert.That(system.Changes, Has.Count.EqualTo(seeded + 1));
            Assert.That(system.Changes.Last() is { Done: true, Kind: LoreChangeKind.Term, To: "Новое имя" });

            foreach (var id in system.Changes.Select(c => c.Id).ToArray())
            {
                eui!.HandleMessage(new LoreChangesDeleteMessage { Id = id });
            }

            system.Reload();
            Assert.That(system.Changes, Is.Empty);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => CheckRows(client.ResolveDependency<IUserInterfaceManager>(), 0, true));

        await pair.CleanReturnAsync();
    }

    private static void CheckRows(IUserInterfaceManager ui, int count, bool canEdit)
    {
        var window = ui.WindowRoot.Children.OfType<LoreChangesWindow>().Single();
        var rows = Descendants(window).OfType<LoreChangeRow>().ToList();
        Assert.That(rows, Has.Count.EqualTo(count));
        Assert.That(rows.Select(r => Descendants(r).OfType<ConfirmButton>().Single().VisibleInTree), Has.All.EqualTo(canEdit));
        Assert.That(Descendants(window).OfType<OptionButton>().Single().VisibleInTree, Is.EqualTo(canEdit));
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(c => Descendants(c).Prepend(c));
    }
}
