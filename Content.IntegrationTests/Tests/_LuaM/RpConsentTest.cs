#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._LuaM.RpPanel;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Inventory;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RpConsentTest
{
    private static readonly Dictionary<string, EntProtoId> Clothes = new()
    {
        ["jumpsuit"] = "ClothingUniformJumpsuitColorGrey",
        ["belt"] = "ClothingBeltMilitaryWebbingCMO",
        ["shoes"] = "ClothingShoesColorBlack",
        ["gloves"] = "ClothingHandsGlovesColorBlack",
        ["socks"] = "ClothingUnderSocksBee",
        ["outerClothing"] = "ClothingOuterHardsuitEVA",
    };

    [Test]
    public async Task UndressingNeedsConsent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var system = server.System<RpPanelSystem>();
        var inventory = server.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        var dummy = await server.AddDummySession();
        EntityUid user = default;
        EntityUid target = default;

        await client.WaitPost(() => client.ResolveDependency<IConfigurationManager>().SetCVar(LuaMCVars.RpErpEnabled, true));
        await server.WaitAssertion(() =>
        {
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(LuaMCVars.RpErpEnabled, true);
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(-0.4f, 0f)));
            target = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.4f, 0f)));
            server.PlayerMan.SetAttachedEntity(dummy, user);
            server.PlayerMan.SetAttachedEntity(pair.Player!, target);

            foreach (var (slot, id) in Clothes)
                Assert.That(inventory.TryEquip(target, server.EntMan.SpawnEntity(id, map.GridCoords), slot, true, true), slot);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(Act("UndressShoes"), Is.False);
            Assert.That(Act("UndressGloves"), Is.False);
            Assert.That(system.HasConsent(user, target), Is.False);
            Assert.That(Wears("shoes"));
        });
        await pair.RunTicksSync(10);

        await Press("rp-consent-yes");
        await server.WaitAssertion(() =>
        {
            Assert.That(system.HasConsent(user, target));
            Assert.That(system.HasConsent(target, user));
            Assert.That(Wears("shoes"), Is.False);
            Assert.That(Wears("gloves"));

            Assert.That(Act("UndressShoes"), Is.False);
            Assert.That(Act("UndressOuter"), Is.False);
            Assert.That(Act("Undress"));
            Assert.That(Clothes.Keys.Where(Wears), Is.EqualTo(new[] { "outerClothing" }));
        });

        await Press("rp-consent-stop");
        await server.WaitAssertion(() =>
        {
            Assert.That(system.HasConsent(user, target), Is.False);
            Assert.That(system.HasConsent(target, user), Is.False);
            Assert.That(Act("Undress"), Is.False);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Windows(), Is.Empty));

        await server.WaitAssertion(() =>
        {
            Panel(target).Refusals.Clear();
            Assert.That(Act("Undress"), Is.False);
        });
        await pair.RunTicksSync(10);
        await client.WaitPost(() => Windows().Single().Close());
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(system.HasConsent(user, target), Is.False);
            Assert.That(Panel(target).Refusals, Contains.Key(user));
        });

        await pair.CleanReturnAsync();
        return;

        RpPanelOwnerComponent Panel(EntityUid uid) => server.EntMan.GetComponent<RpPanelOwnerComponent>(uid);

        bool Wears(string slot) => inventory.TryGetSlotEntity(target, slot, out _);

        bool Act(string interaction)
        {
            Panel(user).LastInteraction = -RpPanelOwnerComponent.Cooldown;
            return system.ProcessInteraction(user, target, interaction);
        }

        List<RpConsentWindow> Windows() =>
            client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<RpConsentWindow>().ToList();

        async Task Press(string text)
        {
            Button? button = null;
            await client.WaitAssertion(() =>
            {
                var label = Loc.GetString(text);
                button = Descendants(Windows().Single()).OfType<Button>().Single(b => b.Text == label);
                Assert.That(button.VisibleInTree);
            });

            foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                var center = button!.GlobalPixelPosition + button.PixelSize / 2;
                await client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state,
                    new ScreenCoordinates(center, button.Window?.Id ?? default), default, button.Size / 2, button.PixelSize / 2));
            }

            await pair.RunTicksSync(10);
        }
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(c => Descendants(c).Prepend(c));
    }
}
