#nullable enable
using System.Linq;
using Content.Server._NF.Bank;
using Content.Server.Stack;
using Content.Shared._Technovoid.Economy;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class EnergyCellsTest
{
    private static readonly ProtoId<StackPrototype> Charge = "Credit";
    private static readonly EntProtoId Small1000 = "SpaceCash1000";
    private static readonly EntProtoId Small5000 = "SpaceCash5000";
    private static readonly EntProtoId Medium = "LuaMEnergyCellMedium";
    private static readonly EntProtoId Human = "MobHuman";

    [Test]
    public async Task EveryChargeStackIsCell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var factory = server.EntMan.ComponentFactory;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (proto.Abstract || !proto.TryComp<StackComponent>(out var stack, factory) || stack.StackTypeId != Charge)
                        continue;

                    Assert.That(proto.HasComp<EnergyCellComponent>(factory), proto.ID);
                    Assert.That(stack.Lingering, proto.ID);
                    Assert.That(stack.MaxCountOverride, Is.Not.Null.And.AtLeast(stack.Count), proto.ID);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmptyCellStays()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var energy = server.System<EnergyCellSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var cell = entities.SpawnEntity(Small1000, map.GridCoords);
            var stack = entities.GetComponent<StackComponent>(cell);
            Assert.That(energy.Drain(cell, 1000), Is.EqualTo(1000));
            Assert.That(entities.IsQueuedForDeletion(cell), Is.False);
            Assert.That(stack.Count, Is.Zero);

            Assert.That(energy.Fill(cell, 20000), Is.EqualTo(10000));
            Assert.That(stack.Count, Is.EqualTo(10000));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SplitMakesNoCell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var stacks = server.System<StackSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var cell = entities.SpawnEntity(Small1000, map.GridCoords);
            Assert.That(stacks.Split(cell, 400, map.GridCoords), Is.Null);
            Assert.That(entities.GetComponent<StackComponent>(cell).Count, Is.EqualTo(1000));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PouringLeavesEmptyDonor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entities.SpawnEntity(Human, map.GridCoords);
            var donor = entities.SpawnEntity(Small5000, map.GridCoords);
            var medium = entities.SpawnEntity(Medium, map.GridCoords);
            entities.EventBus.RaiseLocalEvent(medium, new InteractUsingEvent(user, donor, medium, map.GridCoords));

            Assert.That(entities.GetComponent<StackComponent>(medium).Count, Is.EqualTo(5000));
            Assert.That(entities.IsQueuedForDeletion(donor), Is.False);
            Assert.That(entities.GetComponent<StackComponent>(donor).Count, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PayoutTakesFewestCells()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var bank = server.System<BankSystem>();
        var energy = server.System<EnergyCellSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var (amount, capacity) in new[] { (250000, 1000000), (15000, 100000), (5000, 10000) })
            {
                var cells = bank.SpawnCells(amount, map.GridCoords);
                Assert.That(cells, Has.Count.EqualTo(1));
                Assert.That(energy.GetCapacity(cells[0]), Is.EqualTo(capacity));
                Assert.That(cells.Sum(cell => energy.GetCharge(cell)), Is.EqualTo(amount));
                Assert.That(cells.All(cell => energy.GetCharge(cell) <= energy.GetCapacity(cell)));
            }
        });

        await pair.CleanReturnAsync();
    }
}
