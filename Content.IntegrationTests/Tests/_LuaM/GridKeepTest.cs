#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._LuaM.Mapping;
using Content.Server._NF.GameRule;
using Content.Server.GameTicking;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.SmartFridge;
using Content.Shared.VendingMachines;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using Content.Server._Technovoid.Mapping;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class GridKeepTest
{
    private const int Parts = 4;
    private const string Mark = "LuaMGridKeepMarker";
    private const string Wall = "WallSolid";
    private const string Crowbar = "Crowbar";
    private const string Human = "MobHuman";
    private const string Machine = "VendingMachineCola";
    private const string Fridge = "SmartFridge";
    private static readonly Vector2 Spot = new(300f, 40f);
    private static readonly ResPath Central = new("/Maps/_LuaM/Outpost/colossus_central.yml");

    [Test]
    public async Task MarkedGridReturnsNextRound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var kept = server.System<GridKeepSystem>();
        var ticker = server.System<GameTicker>();
        EntityUid grid = default;
        EntityUid marker = default;
        var key = string.Empty;

        await server.WaitAssertion(() =>
        {
            grid = AddGrid(entities, ticker.DefaultMap, Spot);
            marker = Put(entities, Mark, grid, 0);
            Put(entities, Wall, grid, 1);
            Put(entities, Machine, grid, 3);
            entities.EnsureComponent<BankAccountComponent>(Put(entities, Human, grid, 2));
            var fridge = Put(entities, Fridge, grid, 5);
            var shelf = entities.GetComponent<SmartFridgeComponent>(fridge).Container;
            var containers = server.System<SharedContainerSystem>();
            Assert.That(containers.Insert(entities.SpawnEntity(Crowbar, MapCoordinates.Nullspace), containers.GetContainer(fridge, shelf)));
            key = entities.GetComponent<KeptGridComponent>(grid).Key;
            Assert.That(kept.Stored(), Is.Empty);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(kept.Stored(), Is.EqualTo(new[] { key }));
            Put(entities, Wall, grid, 4);
            ticker.RestartRound();
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(grid), Is.False);
            grid = kept.Find(key)?.Owner ?? kept.RestoreLoose(ticker.DefaultMap).Single();
            marker = entities.GetComponent<KeptGridComponent>(grid).Marker!.Value;
            Assert.That(server.System<SharedTransformSystem>().GetWorldPosition(grid).EqualsApprox(Spot, 0.01));
            Assert.That(Count(entities, grid, Wall), Is.EqualTo(2));
            Assert.That(Count(entities, grid, Human), Is.Zero);
            Assert.That(Count(entities, grid, Mark), Is.EqualTo(1));
            Assert.That(On<VendingMachineComponent>(entities, grid).Single().Inventory, Is.Not.Empty);
            Assert.That(On<SmartFridgeComponent>(entities, grid).Single().ContainedEntries.Values.Sum(items => items.Count), Is.EqualTo(1));
            Assert.That(kept.Copies(key), Has.Count.EqualTo(1));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(kept.Undo(key));
            Assert.That(kept.Save((grid, entities.GetComponent<KeptGridComponent>(grid)), true), Is.False);
            entities.DeleteEntity(marker);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<KeptGridComponent>(grid), Is.False);
            Assert.That(kept.Stored(), Is.Empty);
            Assert.That(kept.Copies(key), Is.Not.Empty);
            entities.DeleteEntity(grid);
            Assert.That(kept.Undo(key));
            Assert.That(kept.RestoreLoose(ticker.DefaultMap), Has.Count.EqualTo(1));
            Assert.That(kept.Forget(key));
        });
        await server.WaitRunTicks(3);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MarkerRefusesForeignGrids()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var ticker = server.System<GameTicker>();
        EntityUid ship = default;
        EntityUid other = default;
        EntityUid twin = default;

        await server.WaitPost(() =>
        {
            ship = AddGrid(entities, ticker.DefaultMap, Spot);
            entities.EnsureComponent<ShuttleDeedComponent>(ship);
            Put(entities, Mark, ship, 0);

            server.System<SharedMapSystem>().CreateMap(out var id);
            other = AddGrid(entities, id, Spot);
            Put(entities, Mark, other, 0);

            twin = AddGrid(entities, ticker.DefaultMap, -Spot);
            Put(entities, Mark, twin, 0);
            Put(entities, Mark, twin, 1);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<KeptGridComponent>(ship), Is.False);
            Assert.That(entities.HasComponent<KeptGridComponent>(other), Is.False);
            Assert.That(entities.HasComponent<KeptGridComponent>(twin));
            Assert.That(Count(entities, ship, Mark) + Count(entities, other, Mark), Is.Zero);
            Assert.That(Count(entities, twin, Mark), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationsSurviveSaving([Range(0, Parts - 1)] int part)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loader = server.System<MapLoaderSystem>();
        var kept = server.System<GridKeepSystem>();
        var troubles = new List<string>();
        var paths = server.ProtoMan.EnumeratePrototypes<PointOfInterestPrototype>()
            .Select(proto => proto.GridPath)
            .Append(Central)
            .Distinct()
            .OrderBy(path => path.ToString())
            .Where((_, index) => index % Parts == part)
            .ToArray();

        foreach (var path in paths)
        {
            var key = path.FilenameWithoutExtension;
            EntityUid map = default;
            EntityUid grid = default;
            Dictionary<string, int> before = new();

            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
            await server.WaitPost(() =>
            {
                if (path == Central)
                {
                    if (!loader.TryLoadMap(path, out var world, out var grids, DeserializationOptions.Default with { InitializeMaps = true }))
                        return;

                    map = world.Value;
                    grid = grids.First();
                    return;
                }

                map = maps.CreateMap(out var id);
                if (loader.TryLoadGrid(id, path, out var loaded))
                    grid = loaded.Value;
            });
            await server.WaitRunTicks(3);

            pair.ServerLogHandler.FailureLevel = LogLevel.Error;
            var logged = pair.ServerLogHandler.FailingLogs.Count;
            await server.WaitPost(() =>
            {
                if (!entities.EntityExists(grid))
                {
                    troubles.Add($"{key}: not loaded");
                    entities.DeleteEntity(map);
                    return;
                }

                entities.EnsureComponent<KeptGridComponent>(grid).Key = key;
                before = Census(entities, grid);
                if (!kept.Save((grid, entities.GetComponent<KeptGridComponent>(grid)), true))
                    troubles.Add($"{key}: not saved");

                entities.DeleteEntity(map);
                map = maps.CreateMap(out var id);
                if (!kept.TryRestore(key, id, out var restored))
                {
                    troubles.Add($"{key}: not restored");
                    return;
                }

                var after = Census(entities, restored.Value);
                troubles.AddRange(before
                    .Where(entry => after.GetValueOrDefault(entry.Key) < entry.Value)
                    .Select(entry => $"{key}: {entry.Key} was {entry.Value}, now {after.GetValueOrDefault(entry.Key)}"));
            });
            await server.WaitRunTicks(3);
            await server.WaitPost(() => entities.DeleteEntity(map));
            troubles.AddRange(pair.ServerLogHandler.FailingLogs
                .Skip(logged)
                .Select(line => $"{key}: {line[..Math.Min(line.Length, 400)]}")
                .Distinct()
                .Take(12));
        }

        Assert.That(troubles, Is.Empty, string.Join('\n', troubles));
        await pair.CleanReturnAsync();
    }

    private static Dictionary<string, int> Census(IEntityManager entities, EntityUid grid)
    {
        var found = new Dictionary<string, int>();
        var query = entities.AllEntityQueryEnumerator<TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var xform, out var meta))
        {
            if (xform.GridUid == grid
                && meta.EntityPrototype is { MapSavable: true } proto
                && !entities.HasComponent<PuddleComponent>(uid)
                && !entities.HasComponent<TimedDespawnComponent>(uid))
                found[proto.ID] = found.GetValueOrDefault(proto.ID) + 1;
        }

        return found;
    }

    private static int Count(IEntityManager entities, EntityUid grid, string proto)
    {
        return Census(entities, grid).GetValueOrDefault(proto);
    }

    private static IEnumerable<T> On<T>(IEntityManager entities, EntityUid grid) where T : IComponent
    {
        var query = entities.AllEntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out _, out var comp, out var xform))
        {
            if (xform.GridUid == grid)
                yield return comp;
        }
    }

    private static EntityUid Put(IEntityManager entities, string proto, EntityUid grid, int x)
    {
        return entities.SpawnEntity(proto, new EntityCoordinates(grid, new Vector2(x + 0.5f, 0.5f)));
    }

    private static EntityUid AddGrid(IEntityManager entities, MapId id, Vector2 position)
    {
        var floor = new Tile(IoCManager.Resolve<ITileDefinitionManager>()["Plating"].TileId);
        var maps = entities.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(id);
        for (var x = 0; x < 6; x++)
            maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), floor);

        entities.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, position);
        return grid;
    }
}
