#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._Technovoid.Consent;
using Content.Server._LuaM.RpPanel;
using Content.Server.Examine;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class TechnovoidConsentTest
{
    [Test]
    public async Task LobbyConsentDecides()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var system = server.System<RpPanelSystem>();
        var cfg = client.ResolveDependency<IConfigurationManager>();
        var map = await pair.CreateTestMap();
        var dummy = await server.AddDummySession();
        EntityUid user = default;
        EntityUid target = default;

        await server.WaitPost(() =>
        {
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(LuaMCVars.RpErpEnabled, true);
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(-0.4f, 0f)));
            target = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.4f, 0f)));
            server.PlayerMan.SetAttachedEntity(dummy, user);
            server.PlayerMan.SetAttachedEntity(pair.Player!, target);
        });

        await Choose(ConsentMode.None);
        await Check("KissNeck", false);
        await Examine("technovoid-consent-examine-none");

        await Choose(ConsentMode.Partial);
        await Check("KissNeck", false);

        await Choose(ConsentMode.Partial, ConsentGroup.Kisses);
        await Check("KissNeck", true);
        await Check("SpankPlayful", false);
        await Examine("technovoid-consent-examine-partial", "technovoid-consent-examine-no-dark");

        await Choose(ConsentMode.Full);
        await client.WaitPost(() => cfg.SetCVar(DiseaseCVars.DarkConsent, true));
        await pair.RunTicksSync(10);
        await Check("SpankPlayful", true);
        await Check("Undress", false);
        await Examine("technovoid-consent-examine-full", "technovoid-consent-examine-dark");
        await server.WaitAssertion(() =>
        {
            Assert.That(system.IsWilling(user, target));
            Assert.That(system.IsWilling(target, user), Is.False);
            system.StopConsent(target, user);
            Assert.That(system.IsWilling(user, target), Is.False);
        });
        await Check("KissNeck", false);

        await server.WaitAssertion(() =>
        {
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(ConsentCVars.Groups, (int) ConsentGroup.Kisses);
            Assert.That(Act(target, user, "KissNeck"));
        });
        await Check("KissNeck", true);

        await Choose(ConsentMode.Partial);
        await client.WaitAssertion(() => Assert.That(cfg.GetCVar(ConsentCVars.Groups), Is.EqualTo((int) ConsentGroup.Kisses)));
        await Check("KissNeck", true);
        await Check("SpankPlayful", false);

        await pair.CleanReturnAsync();
        return;

        async Task Choose(ConsentMode mode, ConsentGroup group = ConsentGroup.None)
        {
            await client.WaitPost(() =>
            {
                ErpConsent.Allow(cfg, group, true);
                ErpConsent.Choose(cfg, mode);
            });
            await pair.RunTicksSync(10);
        }

        bool Act(EntityUid from, EntityUid to, string interaction)
        {
            server.EntMan.GetComponent<RpPanelOwnerComponent>(from).LastInteraction = -RpPanelOwnerComponent.Cooldown;
            return system.ProcessInteraction(from, to, interaction);
        }

        async Task Check(string interaction, bool ran)
        {
            await server.WaitAssertion(() => Assert.That(Act(user, target, interaction), Is.EqualTo(ran), interaction));
            await pair.RunTicksSync(10);
        }

        async Task Examine(params string[] keys)
        {
            await server.WaitAssertion(() =>
            {
                var loc = server.ResolveDependency<ILocalizationManager>();
                var text = server.System<ExamineSystem>().GetExamineText(target, user).ToString();
                foreach (var key in keys)
                    Assert.That(text, Does.Contain(FormattedMessage.RemoveMarkupOrThrow(loc.GetString(key))));
            });
        }
    }

    [Test]
    public async Task PickerShowsChoice()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var cfg = client.ResolveDependency<IConfigurationManager>();

        await client.WaitAssertion(() =>
        {
            cfg.SetCVar(DiseaseCVars.DarkConsent, false);
            ErpConsent.Choose(cfg, ConsentMode.None);
            var picker = new ConsentPicker();
            client.ResolveDependency<IUserInterfaceManager>().WindowRoot.AddChild(picker);
            Assert.That(Boxes().Any(box => box.VisibleInTree), Is.False);

            ErpConsent.Allow(cfg, ConsentGroup.Toys, true);
            ErpConsent.Choose(cfg, ConsentMode.Partial);
            Assert.That(Boxes().All(box => box.VisibleInTree));
            Assert.That(Boxes().Single(box => box.Pressed).Text, Is.EqualTo(ErpConsent.GetName(ConsentGroup.Toys)));

            ErpConsent.Choose(cfg, ConsentMode.Full);
            Assert.That(Boxes().Count(box => box.VisibleInTree), Is.EqualTo(1));
            Assert.That(Modes().Count(button => button.Pressed), Is.EqualTo(1));

            picker.SetAge(17);
            Assert.That(Modes().All(button => button.Disabled));
            Assert.That(ErpConsent.GetMode(cfg), Is.EqualTo(ConsentMode.Full));
            picker.Orphan();
            return;

            CheckBox[] Boxes() => Find<CheckBox>(picker);
            Button[] Modes() => Find<Button>(picker);
        });

        await pair.CleanReturnAsync();
    }

    private static T[] Find<T>(Control control) where T : Control
    {
        return control.Children.SelectMany(child => child is T found ? Find<T>(child).Prepend(found) : Find<T>(child)).ToArray();
    }
}
