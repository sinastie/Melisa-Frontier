using System.Linq;
using Content.Server._Technovoid.NPC.Combat;
using Content.Server.IdentityManagement;
using Content.Shared.Body.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class TechnovoidFighterTest
{
    [Test]
    public async Task HumanBotsWearRealClothesAndCarrySupplies()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var identity = entMan.System<IdentitySystem>();
        var inventory = entMan.System<InventorySystem>();
        var prototypes = server.ProtoMan;
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var bots = prototypes.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.Components.ContainsKey("TechnovoidOutfit"))
                .ToArray();
            Assert.That(bots.Count(p => p.ID.StartsWith("TechnovoidFighter")), Is.EqualTo(28));

            Assert.Multiple(() =>
            {
                foreach (var bot in bots)
                {
                    var uid = entMan.SpawnEntity(bot.ID, testMap.GridCoords);
                    var outfit = entMan.GetComponent<TechnovoidOutfitComponent>(uid);

                    Assert.That(entMan.HasComponent<BodyComponent>(uid), Is.True, $"{bot.ID}: body");
                    Assert.That(entMan.GetComponent<HandsComponent>(uid).Count, Is.GreaterThanOrEqualTo(2), $"{bot.ID}: hands");
                    Assert.That(entMan.GetComponent<TechnovoidAiMedicComponent>(uid).Supplies, Is.Not.Empty, $"{bot.ID}: supplies");
                    Assert.That(identity.GetEntityIdentity(uid), Is.EqualTo(entMan.GetComponent<MetaDataComponent>(uid).EntityName), $"{bot.ID}: name");

                    foreach (var slot in outfit.Slots.Keys.Where(slot => !outfit.Chances.ContainsKey(slot)))
                    {
                        Assert.That(inventory.TryGetSlotEntity(uid, slot, out _), Is.True, $"{bot.ID}: {slot}");
                    }

                    entMan.DeleteEntity(uid);
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
