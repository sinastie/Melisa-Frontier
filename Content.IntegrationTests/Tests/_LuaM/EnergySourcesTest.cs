#nullable enable
using Content.Server._LuaM.Economy;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Atmos;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Power.Components;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Content.Server._Technovoid.Economy;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class EnergySourcesTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: LuaMTestHighVoltageSource
  components:
  - type: Transform
    anchored: true
  - type: NodeContainer
    nodes:
      output:
        !type:CableDeviceNode
        nodeGroupID: HVPower
  - type: PowerSupplier
    voltage: High
    supplyRate: 50000
    supplyRampTolerance: 50000
    supplyRampRate: 50000

- type: entity
  parent: LuaMTestHighVoltageSource
  id: LuaMTestFuelSource
  components:
  - type: FuelGenerator
";

    [Test]
    public async Task ClampTakesOnlyOldCharge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var clamp = server.System<ChargeClampSystem>();
        var battery = server.System<BatterySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var dead = entities.SpawnEntity("LuaMDeadStorage", map.GridCoords);
            var full = entities.SpawnEntity("SMESBasic", map.GridCoords);
            var built = entities.SpawnEntity("SMESBasicEmpty", map.GridCoords);
            battery.SetCharge(built, 5000000);

            var left = entities.GetComponent<BatteryComponent>(dead);
            Assert.That(left.CurrentCharge / left.MaxCharge, Is.InRange(0.14f, 0.76f));
            Assert.That(clamp.TryGetSpare(dead, out var deadSpare, out _));
            Assert.That(deadSpare, Is.EqualTo(left.CurrentCharge));
            Assert.That(clamp.TryGetSpare(full, out var fullSpare, out _));
            Assert.That(fullSpare, Is.EqualTo(8000000f));
            Assert.That(clamp.TryGetSpare(built, out _, out _), Is.False);

            entities.EnsureComponent<ClampedChargeComponent>(full).Taken = 8000000f;
            Assert.That(clamp.TryGetSpare(full, out _, out _), Is.False);

            entities.RemoveComponent<ClampedChargeComponent>(full);
            entities.EnsureComponent<ShuttleDeedComponent>(map.Grid);
            Assert.That(clamp.TryGetSpare(full, out _, out _), Is.False);
            Assert.That(clamp.TryGetSpare(dead, out _, out _));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConverterFillsCell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var converters = server.System<EnergyConverterSystem>();
        var atmosphere = server.System<AtmosphereSystem>();
        var slots = server.System<ItemSlotsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid converter = default;

        await server.WaitAssertion(() =>
        {
            entities.SpawnEntity("CableHV", map.GridCoords);
            var eternal = entities.SpawnEntity("LuaMTestHighVoltageSource", map.GridCoords);
            converter = entities.SpawnEntity("LuaMEnergyConverterIndustrial", map.GridCoords);
            var comp = entities.GetComponent<EnergyConverterComponent>(converter);
            Assert.That(converters.TryStart((converter, comp), out LocId? reason), Is.False);
            Assert.That(reason?.Id, Is.EqualTo("luam-converter-vacuum"));

            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
            atmosphere.SetMapAtmosphere(map.MapUid, false, air);
            Assert.That(converters.TryStart((converter, comp), out reason), Is.False);
            Assert.That(reason?.Id, Is.EqualTo("luam-converter-eternal"));

            entities.DeleteEntity(eternal);
            entities.SpawnEntity("LuaMTestFuelSource", map.GridCoords);
            Assert.That(converters.TryStart((converter, comp), out reason), Is.False);
            Assert.That(reason?.Id, Is.EqualTo("luam-converter-no-cell"));

            var empty = entities.SpawnEntity("LuaMEnergyCellSmall", map.GridCoords);
            Assert.That(slots.TryInsert(converter, "cell", empty, null));
            Assert.That(converters.TryStart((converter, comp), out _));

            var rival = entities.SpawnEntity("LuaMEnergyConverterMakeshift", map.GridCoords);
            Assert.That(converters.TryStart((rival, entities.GetComponent<EnergyConverterComponent>(rival)), out reason), Is.False);
            Assert.That(reason?.Id, Is.EqualTo("luam-converter-rival"));
        });
        await pair.RunSeconds(40);

        await server.WaitAssertion(() =>
        {
            var cell = slots.GetItemOrNull(converter, "cell");
            Assert.That(cell, Is.Not.Null);
            Assert.That(entities.GetComponent<StackComponent>(cell!.Value).Count, Is.InRange(150, 330));
        });

        await pair.CleanReturnAsync();
    }
}
