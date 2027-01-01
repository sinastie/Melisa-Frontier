#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent;
using Content.Shared.Inventory;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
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

        await Allow(ConsentGroup.Kisses);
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
            Assert.That(Wears("shoes"));
        });

        await Allow(ConsentGroup.Undressing);
        await server.WaitAssertion(() =>
        {
            Assert.That(Act("UndressShoes"));
            Assert.That(Wears("shoes"), Is.False);
            Assert.That(Wears("gloves"));

            system.StopConsent(target, user);
            Assert.That(Act("UndressGloves"), Is.False);
            Assert.That(Wears("gloves"));

            server.EntMan.GetComponent<RpPanelOwnerComponent>(target).Stopped.Clear();
            Assert.That(Act("UndressShoes"), Is.False);
            Assert.That(Act("UndressOuter"), Is.False);
            Assert.That(Act("Undress"));
            Assert.That(Clothes.Keys.Where(Wears), Is.EqualTo(new[] { "outerClothing" }));
        });

        await pair.CleanReturnAsync();
        return;

        bool Wears(string slot) => inventory.TryGetSlotEntity(target, slot, out _);

        bool Act(string interaction)
        {
            server.EntMan.GetComponent<RpPanelOwnerComponent>(user).LastInteraction = -RpPanelOwnerComponent.Cooldown;
            return system.ProcessInteraction(user, target, interaction);
        }

        async Task Allow(ConsentGroup group)
        {
            await client.WaitPost(() =>
            {
                var cfg = client.ResolveDependency<IConfigurationManager>();
                ErpConsent.Allow(cfg, group, true);
                ErpConsent.Choose(cfg, ConsentMode.Partial);
            });
            await pair.RunTicksSync(10);
        }
    }
}
