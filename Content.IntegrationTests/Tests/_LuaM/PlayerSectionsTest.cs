#nullable enable
using System.Linq;
using Content.Client._Technovoid.Lore;
using Content.Server._Technovoid.Lore;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._Technovoid.Lore;
using Content.Shared._LuaM.Roadmap;
using Content.Shared._Technovoid.Sections;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using ClientRoadmap = Content.Client._LuaM.Roadmap.RoadmapSystem;
using ClientSections = Content.Client._Technovoid.Sections.PlayerSectionsSystem;
using GuidebookWindow = Content.Client.Guidebook.Controls.GuidebookWindow;
using ServerEui = Content.Server._Technovoid.Lore.LoreEditorEui;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class PlayerSectionsTest
{
    [Test]
    public async Task HostHidesSectionsAndPlayersGetOwnLore()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var admin = server.ResolveDependency<IAdminManager>();
        var lore = server.System<LoreSystem>();
        var changes = server.System<LoreChangesSystem>();
        var sections = client.System<ClientSections>();
        var roadmap = client.System<ClientRoadmap>();
        var guide = PlayerSections.OfGuide("LuaMLore");
        var eui = default(ServerEui)!;
        var full = 0;

        await server.WaitAssertion(() =>
        {
            Assert.That(lore.GetPlayerBlocks(), Has.Count.EqualTo(lore.Blocks.Count));
            admin.PromoteHost(pair.Player!);
            admin.DeAdmin(pair.Player!);
        });
        await pair.RunTicksSync(10);
        full = roadmap.Items.Count;
        await client.WaitPost(() => sections.Set(PlayerSections.Of(RoadmapStage.Later), false));
        await pair.RunTicksSync(10);
        Assert.That(sections.IsShown(PlayerSections.Of(RoadmapStage.Later)), "Игрок не может выключать разделы");

        await server.WaitAssertion(() =>
        {
            admin.ReAdmin(pair.Player!);
            eui = new ServerEui();
            server.ResolveDependency<EuiManager>().OpenEui(eui, pair.Player!);
            var block = lore.Blocks.First(b => b.Kind == LoreBlockKind.Faction);
            eui.HandleMessage(new LoreEditorSaveMessage { Id = block.Id, Kind = block.Kind, Title = "Проба", Text = "Полная сводка", PlayerText = "Коротко" });
            Assert.That(lore.GetPlayerBlocks().Single(b => b.Id == block.Id) is { Text: "Коротко", PlayerText: null });

            eui.HandleMessage(new LoreEditorSaveMessage { Id = block.Id, Kind = block.Kind, Title = "Проба", Text = "Полная сводка" });
            Assert.That(lore.GetPlayerBlocks().Any(b => b.Id == block.Id), Is.False);
        });
        await pair.RunTicksSync(10);
        await client.WaitPost(() =>
        {
            Assert.That(client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<LoreEditorWindow>().Count(), Is.EqualTo(1));
            sections.Set(PlayerSections.Of(RoadmapStage.Later), false);
            sections.Set(PlayerSections.Of(LoreBlockKind.World), false);
            sections.Set(PlayerSections.ChangesQueue, false);
            sections.Set(guide, false);
        });
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items, Has.Count.EqualTo(full), "Админ видит и выключенное");
        await client.WaitAssertion(() => Assert.That(HasLoreGuide(client.ResolveDependency<IPrototypeManager>())));

        await server.WaitAssertion(() =>
        {
            Assert.That(lore.GetPlayerBlocks().Any(b => b.Kind == LoreBlockKind.World), Is.False);
            Assert.That(changes.GetPlayerChanges(), Has.All.Matches<LoreChange>(c => c.Done));
            admin.DeAdmin(pair.Player!);
        });
        await pair.RunTicksSync(10);
        Assert.That(roadmap.Items.Any(i => i.Stage == RoadmapStage.Later), Is.False);
        Assert.That(sections.CanSee(guide), Is.False);
        await client.WaitAssertion(() => Assert.That(HasLoreGuide(client.ResolveDependency<IPrototypeManager>()), Is.False));

        await pair.CleanReturnAsync();
    }

    private static bool HasLoreGuide(IPrototypeManager prototypes)
    {
        var guides = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
            .ToDictionary(p => new ProtoId<GuideEntryPrototype>(p.ID), p => (GuideEntry) p);
        using var window = new GuidebookWindow();
        window.UpdateGuides(guides);
        return window.Tree.Items.Any(i => i.Metadata is GuideEntry { Id: "LuaMLore" });
    }
}
