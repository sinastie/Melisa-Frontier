#nullable enable
using System.Linq;
using Content.Server._Technovoid.Mapping.Assist;
using Content.Shared._Technovoid.Mapping.Assist;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class MapAssistTest
{
    private const int GridWidth = 9;
    private const int GridHeight = 7;
    private static readonly Vector2i Hole = new(8, 3);
    private static readonly Vector2i Gap = new(3, 2);

    [Test]
    public async Task FindsProblemsAndClearsThemAfterRepair()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var assist = server.System<MapAssistSystem>();
        Entity<MapGridComponent> grid = default;

        await server.WaitPost(() =>
        {
            maps.CreateMap(out var id, false);
            grid = maps.CreateGridEntity(id);
            var floor = new Tile(IoCManager.Resolve<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < GridWidth; x++)
            {
                for (var y = 0; y < GridHeight; y++)
                {
                    var tile = new Vector2i(x, y);
                    maps.SetTile(grid.Owner, grid.Comp, tile, floor);
                    if ((x == 0 || y == 0 || x == GridWidth - 1 || y == GridHeight - 1) && tile != Hole)
                        Place(server.EntMan, grid, "WallSolid", tile);
                }
            }

            Place(server.EntMan, grid, "CableHV", new Vector2i(2, 2));
            Place(server.EntMan, grid, "CableHV", new Vector2i(4, 2));
            Place(server.EntMan, grid, "GeneratorBasic", new Vector2i(2, 2));
            Place(server.EntMan, grid, "SubstationBasic", new Vector2i(4, 2));
            for (var y = 2; y < GridHeight; y++)
                Place(server.EntMan, grid, "CableMV", new Vector2i(4, y));
            Place(server.EntMan, grid, "APCBasic", new Vector2i(4, 6));
            Place(server.EntMan, grid, "CableApcExtension", new Vector2i(4, 6));
            Place(server.EntMan, grid, "CableApcExtension", new Vector2i(4, 5));
            Place(server.EntMan, grid, "Poweredlight", new Vector2i(6, 3));
        });
        await server.WaitRunTicks(10);

        await server.WaitAssertion(() =>
        {
            var report = assist.Check(grid);
            var power = Issues(report.Power);
            Assert.That(power.Select(issue => issue.Problem), Is.EquivalentTo(new[]
            {
                MapAssistProblem.SubstationNoInput,
                MapAssistProblem.ApcNoInput,
                MapAssistProblem.DevicesUnpowered,
            }));
            Assert.That(power.Single(issue => issue.Problem == MapAssistProblem.SubstationNoInput).Missing, Is.EqualTo(1));

            var leak = Issues(report.Atmos).Single(issue => issue.Problem == MapAssistProblem.HullLeak);
            Assert.That(leak.Cells, Does.Contain(Hole + Vector2i.Right));
            Assert.That(report.Rooms, Has.Length.EqualTo(1));

            Place(server.EntMan, grid, "CableHV", Gap);
            Place(server.EntMan, grid, "WallSolid", Hole);
        });
        await server.WaitRunTicks(10);

        await server.WaitAssertion(() =>
        {
            var report = assist.Check(grid);
            Assert.That(Issues(report.Power), Is.Empty);
            Assert.That(report.Power.All(step => step.Done >= step.Total));
            Assert.That(report.Load, Is.GreaterThan(0));
            Assert.That(report.Supply, Is.GreaterThan(report.Load));
            Assert.That(Issues(report.Atmos).Select(issue => issue.Problem), Does.Not.Contain(MapAssistProblem.HullLeak));
        });

        await pair.CleanReturnAsync();
    }

    private static MapAssistIssue[] Issues(MapAssistStep[] steps)
    {
        return steps.SelectMany(step => step.Issues).ToArray();
    }

    private static void Place(IEntityManager entities, EntityUid grid, string id, Vector2i tile)
    {
        entities.SpawnEntity(id, new EntityCoordinates(grid, tile.X + 0.5f, tile.Y + 0.5f));
    }
}
