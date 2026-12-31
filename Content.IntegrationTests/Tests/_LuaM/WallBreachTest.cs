using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Technovoid.Breach;
using Content.Server.Atmos.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Technovoid.Breach;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class WallBreachTest
{
    private const string Charge = "DemolitionCharge";
    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId Pane = "Window";

    [Test]
    public async Task ChargeLeavesHoleThatCanBeWelded()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var breaches = entMan.System<BreachSystem>();
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        var walls = new List<EntityUid>();
        EntityUid pane = default;
        EntityUid map = default;

        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            for (var x = 0; x < 9; x++)
            {
                for (var y = 0; y < 7; y++)
                    maps.SetTile(grid, new Vector2i(x, y), floor);
            }

            for (var x = 0; x < 9; x++)
                walls.Add(entMan.SpawnEntity(Wall, new EntityCoordinates(grid.Owner, new Vector2(x + 0.5f, 3.5f))));

            pane = entMan.SpawnEntity(Pane, new EntityCoordinates(grid.Owner, new Vector2(6.5f, 1.5f)));
            entMan.System<ExplosionSystem>().QueueExplosion(new EntityCoordinates(grid.Owner, new Vector2(4.5f, 2.5f)), Charge, 325, 50, 175, null);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var left = walls.Where(wall => entMan.EntityExists(wall)).ToList();
            var open = left.Where(wall => entMan.TryGetComponent<TechnovoidBreachComponent>(wall, out var breach) && breach.Open).ToList();
            Assert.That(left, Has.Count.GreaterThan(5));
            Assert.That(open, Is.Not.Empty);
            Assert.That(entMan.EntityExists(pane), Is.False);
            Assert.Multiple(() =>
            {
                foreach (var wall in open)
                {
                    Assert.That(entMan.GetComponent<AirtightComponent>(wall).AirBlocked, Is.False);
                    Assert.That(entMan.GetComponent<FixturesComponent>(wall).Fixtures.Keys, Has.All.StartsWith("breach"));
                }
            });

            foreach (var wall in open)
                breaches.Patch((wall, entMan.GetComponent<TechnovoidBreachComponent>(wall)));

            walls = open;
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var wall in walls)
                {
                    Assert.That(entMan.HasComponent<TechnovoidBreachComponent>(wall), Is.False);
                    Assert.That(entMan.GetComponent<AirtightComponent>(wall).AirBlocked, Is.True);
                    Assert.That(entMan.GetComponent<FixturesComponent>(wall).Fixtures.Keys, Is.EquivalentTo(new[] { "fix1" }));
                }
            });
            entMan.DeleteEntity(map);
        });
        await pair.CleanReturnAsync();
    }
}
