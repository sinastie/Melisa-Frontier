#nullable enable
using Content.Server._Technovoid.Interference;
using Content.Server.Power.EntitySystems;
using Content.Shared._Lua.SpaceHazards;
using Content.Shared._LuaM.CCVar;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class InterferenceCloudTest
{
    private const string Smes = "SMESBasic";

    [Test]
    public async Task CloudDrainsShipAndLeaves()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var clouds = server.System<InterferenceCloudSystem>();
        var batteries = server.System<BatterySystem>();
        var map = await pair.CreateTestMap();
        EntityUid smes = default;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(LuaMCVars.InterferenceStayMin, 0.2f);
            server.CfgMan.SetCVar(LuaMCVars.InterferenceStayMax, 0.2f);
            smes = entities.SpawnEntity(Smes, map.GridCoords);
            batteries.SetCharge(smes, entities.GetComponent<BatteryComponent>(smes).MaxCharge);
            Assert.That(clouds.TrySend(map.Grid));
            Assert.That(clouds.TrySend(map.Grid), Is.False);
        });
        await pair.RunSeconds(27);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<InterferenceTargetComponent>(map.Grid).Covered);
            Assert.That(entities.HasComponent<NebulaPresenceComponent>(map.Grid));
        });
        await pair.RunSeconds(38);

        await server.WaitAssertion(() =>
        {
            var battery = entities.GetComponent<BatteryComponent>(smes);
            Assert.That(entities.GetComponent<InterferenceTargetComponent>(map.Grid).Covered, Is.False);
            Assert.That(entities.HasComponent<NebulaPresenceComponent>(map.Grid), Is.False);
            Assert.That(entities.Count<InterferenceCloudComponent>(), Is.Zero);
            Assert.That(battery.CurrentCharge, Is.LessThan(battery.MaxCharge * 0.9f));
            Assert.That(battery.CurrentCharge, Is.GreaterThan(battery.MaxCharge * 0.6f));
        });

        await pair.CleanReturnAsync();
    }
}
