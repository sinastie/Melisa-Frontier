#nullable enable
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server._LuaM.Mapping;
using Content.Server.Decals;
using Content.Shared._NF.Shipyard.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Placement;
using Content.Server._Technovoid.Mapping;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class GridGlueTest
{
    [Test]
    public async Task GluesPlacedTilesOnMappingMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        EntityUid map = default;

        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out var id, false);
            AddGrid(server.EntMan, id, Vector2.Zero, Angle.Zero, 3);
            Place(server.EntMan, map, id, 5);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            var host = Grids(server.EntMan, map).Single();
            Assert.That(maps.GetAllTiles(host, host.Comp).Select(tile => tile.GridIndices),
                Is.EquivalentTo(new Vector2i[] { new(0, 0), new(1, 0), new(2, 0), new(5, 0) }));
            Assert.That(host.Comp.CanSplit, Is.False);

            var saved = new StringWriter();
            Assert.That(server.System<MapLoaderSystem>().TrySaveGrid(host, saved));
            Assert.That(saved.ToString(), Does.Not.Contain("canSplit"));
            Assert.That(host.Comp.CanSplit, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GluesBuildingsOnLiveMapButNotShips()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        EntityUid map = default;
        MapId id = default;
        Entity<MapGridComponent> ship = default;

        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out id);
            ship = AddGrid(server.EntMan, id, Vector2.Zero, Angle.Zero, 3);
            server.EntMan.EnsureComponent<ShuttleDeedComponent>(ship);
            Place(server.EntMan, map, id, 10);
        });
        await server.WaitRunTicks(3);
        await server.WaitPost(() =>
        {
            AddGrid(server.EntMan, id, new Vector2(18f, 0f), Angle.Zero, 2);
            var wreck = AddGrid(server.EntMan, id, new Vector2(24f, 0f), Angle.Zero, 1);
            server.System<MetaDataSystem>().SetEntityName(wreck, "Wreck");
            Place(server.EntMan, map, id, 14);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(Grids(server.EntMan, map), Has.Length.EqualTo(3));
            var built = Grids(server.EntMan, map).Single(grid => server.EntMan.HasComponent<GluedGridComponent>(grid));
            Assert.That(maps.GetAllTiles(built, built.Comp).Select(tile => tile.GridIndices),
                Is.EquivalentTo(new Vector2i[] { new(0, 0), new(4, 0), new(8, 0), new(9, 0) }));

            Assert.That(server.System<GridGlueSystem>().JoinAll(map, new Vector2(24f, 0f)), Is.EqualTo((1, 0)));

            built = Grids(server.EntMan, map).Single(grid => grid.Owner != ship.Owner);
            Assert.That(maps.GetFilledTileCount(built), Is.EqualTo(5));
            Assert.That(maps.GetFilledTileCount(ship), Is.EqualTo(3));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JoinKeepsEntitiesAndDecals()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var decals = server.System<DecalSystem>();

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var id, false);
            var host = AddGrid(server.EntMan, id, Vector2.Zero, Angle.Zero, 5);
            var turned = AddGrid(server.EntMan, id, new Vector2(10f, 0f), Angle.FromDegrees(90), 3);
            AddGrid(server.EntMan, id, new Vector2(20f, 0f), Angle.FromDegrees(30), 3);

            var wall = server.EntMan.SpawnEntity("WallSolid", new EntityCoordinates(turned, 2.5f, 0.5f));
            Assert.That(decals.TryAddDecal("Bot", new EntityCoordinates(turned, 1f, 0f), out _));

            Assert.That(server.System<GridGlueSystem>().JoinAll(map), Is.EqualTo((1, 1)));
            Assert.That(Grids(server.EntMan, map), Has.Length.EqualTo(2));

            var xform = server.EntMan.GetComponent<TransformComponent>(wall);
            Assert.That(xform.ParentUid, Is.EqualTo(host.Owner));
            Assert.That(xform.Anchored);
            Assert.That((xform.LocalPosition - new Vector2(9.5f, 2.5f)).Length(), Is.LessThan(0.01f));
            Assert.That(decals.GetDecalsInRange(host, new Vector2(9.5f, 1.5f), 0.1f), Has.Count.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    private static void Place(IEntityManager entities, EntityUid map, MapId id, int x)
    {
        AddGrid(entities, id, new Vector2(x + 0.3f, 0.2f), Angle.Zero, 1);
        entities.EventBus.RaiseEvent(EventSource.Local,
            new PlacementTileEvent(1, new EntityCoordinates(map, new Vector2(x + 0.8f, 0.7f)), null));
    }

    private static Entity<MapGridComponent> AddGrid(IEntityManager entities, MapId id, Vector2 position, Angle rotation, int length)
    {
        var floor = new Tile(IoCManager.Resolve<ITileDefinitionManager>()["Plating"].TileId);
        var maps = entities.System<SharedMapSystem>();
        var transform = entities.System<SharedTransformSystem>();
        var grid = maps.CreateGridEntity(id);
        for (var x = 0; x < length; x++)
            maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), floor);

        transform.SetWorldPosition(grid.Owner, position);
        transform.SetWorldRotation(grid.Owner, rotation);
        return grid;
    }

    private static Entity<MapGridComponent>[] Grids(IEntityManager entities, EntityUid map)
    {
        return entities.AllEntities<MapGridComponent>()
            .Where(grid => entities.GetComponent<TransformComponent>(grid).MapUid == map && !entities.Deleted(grid))
            .ToArray();
    }
}
