#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._LuaM.RpPanel;
using Content.Client._Technovoid.Consent;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class TechnovoidConsentTest
{
    [Test]
    public async Task ChosenConsentSkipsRequests()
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
        await Check("KissNeck", false, 0);

        await Choose(ConsentMode.Partial, ConsentGroup.Kisses);
        await Check("KissNeck", true, 0);

        await Choose(ConsentMode.Full);
        await Check("SpankPlayful", true, 0);
        await Check("Undress", false, 0);
        await server.WaitAssertion(() =>
        {
            Assert.That(system.IsWilling(user, target));
            Assert.That(system.IsWilling(target, user), Is.False);
            Assert.That(system.HasConsent(user, target), Is.False);
            system.StopConsent(target, user);
            Assert.That(system.IsWilling(user, target), Is.False);
        });
        await Check("KissNeck", false, 0);

        await server.WaitPost(() => server.EntMan.GetComponent<RpPanelOwnerComponent>(target).Refusals.Clear());
        await Check("KissNeck", true, 0);

        await Choose(ConsentMode.Partial);
        await client.WaitAssertion(() => Assert.That(cfg.GetCVar(ConsentCVars.Groups), Is.EqualTo((int) ConsentGroup.Kisses)));
        await Check("KissNeck", true, 0);
        await Check("SpankPlayful", false, 1);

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

        async Task Check(string interaction, bool ran, int windows)
        {
            await server.WaitAssertion(() =>
            {
                server.EntMan.GetComponent<RpPanelOwnerComponent>(user).LastInteraction = -RpPanelOwnerComponent.Cooldown;
                Assert.That(system.ProcessInteraction(user, target, interaction), Is.EqualTo(ran), interaction);
            });
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() =>
            {
                var root = client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
                Assert.That(root.Children.OfType<RpConsentWindow>().Count(), Is.EqualTo(windows), interaction);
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
            ErpConsent.Choose(cfg, ConsentMode.None);
            var picker = new ConsentPicker();
            client.ResolveDependency<IUserInterfaceManager>().WindowRoot.AddChild(picker);
            Assert.That(Boxes().Any(box => box.VisibleInTree), Is.False);

            ErpConsent.Allow(cfg, ConsentGroup.Toys, true);
            ErpConsent.Choose(cfg, ConsentMode.Partial);
            Assert.That(Boxes().All(box => box.VisibleInTree));
            Assert.That(Boxes().Single(box => box.Pressed).Text, Is.EqualTo(ConsentPicker.GetName(ConsentGroup.Toys)));

            ErpConsent.Choose(cfg, ConsentMode.Full);
            Assert.That(Boxes().Any(box => box.VisibleInTree), Is.False);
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
