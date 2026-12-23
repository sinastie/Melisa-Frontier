#nullable enable
using System.IO;
using System.Linq;
using Content.Client._LuaM.RpPanel;
using Content.Server._LuaM.RpPanel;
using Content.Server.Administration.Managers;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._LuaM.RpPanel.Requirements;
using Content.Shared.Humanoid;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RpPanelCatalogTest
{
    private const string Phrases = """
        {
          "$categories": {
            "Massage": { "name": "Массаж", "icon": "shoulder_massage", "order": 17 },
            "Spanks": { "name": "Шлёпы", "order": 5 },
            "Nameless": { "order": 1 }
          },
          "$buttons": {
            "OilMassage": { "name": "Массаж с маслом", "category": "Massage", "sound": "Pat", "moan": 0.4, "quick": true, "targetSex": "female", "userState": "!sitting", "targetState": "undressed, onBed|onTable" },
            "TailStroke": { "copy": "TailPat", "name": "Гладить хвост", "category": "Massage", "icon": "Objects/Fun/toys.rsi:plushie_h" },
            "Afterglow": { "name": "Нежиться", "erp": false, "targetState": "flying" },
            "WarmHug": { "name": "Обнять себя", "category": "Torso", "erp": false },
            "TailPat": { "hidden": true },
            "Lost": { "name": "Нет категории", "category": "Nameless" }
          },
          "OilMassage:target": ["разминает {target} спину."],
          "TailStroke:target": ["гладит хвост {target}."],
          "Afterglow:self": ["нежится в одиночестве."],
          "WarmHug:self": ["обнимает себя за плечи.", { "text": "зябко обнимает себя.", "userState": "naked" }],
          "Lost:target": ["теряется."],
          "RpAfterglowMessages": ["обнимает {target}."]
        }
        """;

    [Test]
    public async Task FileChangesButtonsOnServerAndClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;

        await server.WaitPost(() =>
        {
            server.ResolveDependency<IResourceManager>().UserData.WriteAllText(new ResPath("/rp_phrases.json"), Phrases);
            server.System<RpPanelSystem>().ReloadPhrases();
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() => CheckCatalog(server.System<RpPanelCatalogSystem>()));
        await client.WaitAssertion(() => CheckCatalog(client.System<RpPanelCatalogSystem>()));

        await server.WaitAssertion(() =>
        {
            var serializer = server.ResolveDependency<IRobustSerializer>();
            var patch = server.System<RpPanelCatalogSystem>().Patch;
            using var stream = new MemoryStream();
            serializer.Serialize(stream, new RpCatalogEvent(patch));
            stream.Position = 0;
            var copy = serializer.Deserialize<RpCatalogEvent>(stream).Patch;
            Assert.That(copy.Interactions, Is.EquivalentTo(patch.Interactions));
            Assert.That(copy.Categories, Is.EquivalentTo(patch.Categories));
            Assert.That(copy.Sets, Is.EquivalentTo(patch.Sets));
        });

        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var window = new RpPanelWindow();
            var netMob = server.EntMan.GetNetEntity(mob);
            window.SetTarget(netMob, netMob, false);
            Assert.That(HasLabel(window, "Обнять себя"));
            window.Close();
        });
        await pair.RunSeconds((float) RpPanelOwnerComponent.Cooldown.TotalSeconds + 1f);
        await server.WaitAssertion(() =>
            Assert.That(server.System<RpPanelSystem>().ProcessInteraction(mob, mob, "WarmHug")));

        await server.WaitPost(() => server.ResolveDependency<IAdminManager>().PromoteHost(pair.Player!));
        await client.WaitPost(() => client.System<RpPhraseEditorSystem>()
            .Save("OilMassage:self", [new RpPhrase("растирает плечи маслом.", RpPhraseSex.Female)]));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var file = server.ResolveDependency<IResourceManager>().UserData.ReadAllText(new ResPath("/rp_phrases.json"));
            Assert.That(file, Does.Contain("\"userState\": \"naked\""));
            Assert.That(file, Does.Contain("\"targetState\": \"undressed, onBed|onTable\""));
            server.System<RpPanelSystem>().ReloadPhrases();
        });
        await pair.RunTicksSync(10);

        var editor = default(RpPhraseEditorTab);
        await client.WaitPost(() =>
        {
            editor = new RpPhraseEditorTab();
            client.ResolveDependency<IUserInterfaceManager>().StateRoot.AddChild(editor);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(HasItem(editor!, "Массаж с маслом"));
            Assert.That(HasItem(editor!, "Нежиться"));
            editor!.Orphan();
        });

        var name = pair.Player!.Name;
        var net = client.ResolveDependency<IClientNetManager>();
        await client.WaitPost(() => net.ClientDisconnect("test"));
        await pair.RunTicksSync(10);
        await client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await pair.RunTicksSync(30);

        await client.WaitAssertion(() =>
        {
            var catalog = client.System<RpPanelCatalogSystem>();
            CheckCatalog(catalog);
            Assert.That(catalog.TryGetInteraction("OilMassage", out var massage));
            Assert.That(massage!.ForSelf);
        });

        await pair.CleanReturnAsync();
    }

    private static bool HasLabel(Control control, string text)
    {
        return control is Label label && label.Text == text || control.Children.Any(child => HasLabel(child, text));
    }

    private static bool HasItem(Control control, string text)
    {
        return control is ItemList list && list.Any(item => item.Text?.Contains(text) == true)
               || control.Children.Any(child => HasItem(child, text));
    }

    private static void CheckCatalog(RpPanelCatalogSystem catalog)
    {
        Assert.Multiple(() =>
        {
            Assert.That(catalog.TryGetCategory("Massage", out var massages));
            Assert.That(massages?.Name, Is.EqualTo("Массаж"));
            Assert.That(massages?.Order, Is.EqualTo(17));
            Assert.That(catalog.TryGetCategory("Spanks", out var spanks));
            Assert.That(spanks?.Name, Is.EqualTo("Шлёпы"));
            Assert.That(catalog.TryGetCategory("Nameless", out _), Is.False);

            Assert.That(catalog.TryGetInteraction("OilMassage", out var massage));
            Assert.That(massage?.Name, Is.EqualTo("Массаж с маслом"));
            Assert.That(massage?.Category, Is.EqualTo(massages));
            Assert.That(massage is { Custom: true, Erp: true, Quick: true, ForTarget: true, Hidden: false });
            Assert.That(massage?.Sound, Is.Not.Null);
            Assert.That(massage?.TargetRequirements, Has.One.Matches<RpRequirement>(r => r is SexRequirement { Sex: Sex.Female }));
            Assert.That(massage?.FitsScene(new RpScene(RpState.Standing, RpState.Undressed | RpState.OnTable)), Is.True);
            Assert.That(massage?.FitsScene(new RpScene(RpState.Sitting, RpState.Undressed | RpState.OnTable)), Is.False);
            Assert.That(massage?.FitsScene(new RpScene(RpState.Standing, RpState.Dressed | RpState.OnTable)), Is.False);
            Assert.That(massage?.FitsScene(new RpScene(RpState.Standing, RpState.Undressed | RpState.Standing)), Is.False);

            Assert.That(catalog.TryGetInteraction("TailStroke", out var tail));
            Assert.That(tail is { Custom: true, Erp: false, ForTarget: true, ForSelf: false });
            Assert.That(tail?.Icon, Is.TypeOf<SpriteSpecifier.Rsi>());
            Assert.That(tail?.TargetRequirements, Has.One.TypeOf<MarkingCategoryRequirement>());

            Assert.That(catalog.TryGetInteraction("Afterglow", out var afterglow));
            Assert.That(afterglow?.Name, Is.EqualTo("Нежиться"));
            Assert.That(afterglow is { Custom: false, Erp: true, ForTarget: true, ForSelf: true, TargetRule: null });

            Assert.That(catalog.TryGetInteraction("TailPat", out var hidden));
            Assert.That(hidden is { Hidden: true });
            Assert.That(catalog.TryGetInteraction("Lost", out _), Is.False);

            Assert.That(catalog.IsEditable("OilMassage:self"));
            Assert.That(catalog.IsEditable("RpAfterglowMessages"));
            Assert.That(catalog.IsEditable("Lost:target"), Is.False);
        });
    }
}
