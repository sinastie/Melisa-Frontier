#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Technovoid.Lighting;
using Content.Shared._LuaM.Shuttles;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class UnstableLightTest
{
    private const string Lamp = "Poweredlight";

    [Test]
    public async Task StationGoesDarkAndCellBringsLightBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var system = server.System<UnstableLightSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        var lamps = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            entities.EnsureComponent<SectorLandmarkComponent>(map.Grid);
            for (var i = 0; i < 12; i++)
            {
                lamps.Add(entities.SpawnEntity(Lamp, map.GridCoords));
            }
        });
        await pair.RunSeconds(2);
        await server.WaitPost(() => entities.GetComponent<UnstableLightComponent>(map.Grid).NextStage = timing.CurTime);
        await pair.RunSeconds(20);

        await server.WaitAssertion(() =>
        {
            var light = entities.GetComponent<UnstableLightComponent>(map.Grid);
            Assert.That(light.Stage, Is.EqualTo(UnstableLightStage.Dark));
            Assert.That(lamps.Count(lamp => entities.HasComponent<UnstableLampComponent>(lamp)), Is.GreaterThan(8));
            Assert.That(system.Feed((map.Grid.Owner, light), 100, out var used));
            Assert.That(used, Is.EqualTo(100));
            Assert.That(light.Stage, Is.EqualTo(UnstableLightStage.Lit));
        });
        await pair.RunSeconds(25);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<UnstableLightComponent>(map.Grid).Stage, Is.EqualTo(UnstableLightStage.Lit));
            Assert.That(lamps.Any(lamp => entities.HasComponent<UnstableLampComponent>(lamp)), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
