#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Technovoid.Command;
using Content.Server._Technovoid.NPC.Combat;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._Technovoid.Command;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Technovoid;

[TestFixture]
public sealed class TechnovoidCommandTest
{
    private static readonly EntProtoId Soldier = "MobTSFMCBaseA";
    private static readonly EntProtoId Prey = "MobHuman";

    [Test]
    public async Task WalksThroughQueuedPoints()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var transform = entMan.System<SharedTransformSystem>();
        var command = entMan.System<TechnovoidCommandSystem>();
        var (map, grid, units) = await Arrange(pair, Soldier);
        var unit = units[0];
        var near = new EntityCoordinates(grid, new Vector2(4.5f, 4.5f));
        var far = new EntityCoordinates(grid, new Vector2(8.5f, 0.5f));

        await server.WaitAssertion(() =>
        {
            command.Order(units, CommandOrder.Go, place: near);
            command.Order(units, CommandOrder.Go, place: far, queue: true);
            Assert.That(entMan.GetComponent<TechnovoidCommandedComponent>(unit).Queue, Has.Count.EqualTo(2));
        });

        var passed = false;
        var arrived = await Until(pair, 15f, () =>
        {
            passed |= transform.InRange(entMan.GetComponent<TransformComponent>(unit).Coordinates, near, 1f);
            return entMan.GetComponent<TechnovoidCommandedComponent>(unit).Queue.Count == 0;
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(arrived, Is.True);
                Assert.That(passed, Is.True);
                Assert.That(transform.InRange(entMan.GetComponent<TransformComponent>(unit).Coordinates, far, 1f), Is.True);
            });
        });
        await Clear(pair, map);
    }

    [Test]
    public async Task HoldsFireUntilAllowed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var transform = entMan.System<SharedTransformSystem>();
        var (map, _, units) = await Arrange(pair, Soldier, Prey);
        var unit = units[0];
        EntityCoordinates post = default;

        await server.WaitPost(() =>
        {
            post = entMan.GetComponent<TransformComponent>(unit).Coordinates;
            entMan.System<TechnovoidCommandedSystem>().Take(unit)!.Fire = CommandFire.None;
            entMan.System<TechnovoidCommandSystem>().Order(new List<EntityUid> { unit }, CommandOrder.Hold);
        });
        var early = await Until(pair, 4f, () => Hurt(entMan, units[1]));
        await server.WaitPost(() => entMan.GetComponent<TechnovoidCommandedComponent>(unit).Fire = CommandFire.Free);
        var late = await Until(pair, 12f, () => Hurt(entMan, units[1]));

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(early, Is.False);
                Assert.That(late, Is.True);
                Assert.That(transform.InRange(entMan.GetComponent<TransformComponent>(unit).Coordinates, post, 1f), Is.True);
            });
        });
        await Clear(pair, map);
    }

    [Test]
    public async Task AttacksOwnFactionAndForgives()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var factions = entMan.System<NpcFactionSystem>();
        var (map, _, units) = await Arrange(pair, Soldier, Soldier);
        Assert.That(await Until(pair, 2f, () => units.Any(unit => Hurt(entMan, unit))), Is.False);

        await server.WaitAssertion(() =>
        {
            Assert.That(factions.IsEntityFriendly(units[0], units[1]), Is.True);
            entMan.System<TechnovoidCommandSystem>().Order(new List<EntityUid> { units[0] }, CommandOrder.Attack, target: units[1]);
        });
        var hit = await Until(pair, 15f, () => Hurt(entMan, units[1]));

        await server.WaitAssertion(() =>
        {
            Assert.That(hit, Is.True);
            entMan.System<TechnovoidCommandedSystem>().Free(units[0]);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<TechnovoidCommandedComponent>(units[0]), Is.False);
                Assert.That(entMan.GetComponent<TechnovoidAiComponent>(units[0]).Commanded, Is.False);
                Assert.That(factions.GetHostiles(units[0]), Does.Not.Contain(units[1]));
                Assert.That(factions.GetHostiles(units[1]), Does.Not.Contain(units[0]));
            });
        });
        await Clear(pair, map);
    }

    [Test]
    public async Task CrowdFightsItself()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, _, units) = await Arrange(pair, Soldier, Soldier);
        Assert.That(await Until(pair, 2f, () => units.Any(unit => Hurt(entMan, unit))), Is.False);

        await server.WaitPost(() => entMan.System<TechnovoidCommandSystem>().Order(units, CommandOrder.Versus));
        var both = await Until(pair, 20f, () => units.All(unit => Hurt(entMan, unit)));

        Assert.That(both, Is.True);
        await Clear(pair, map);
    }

    [Test]
    public async Task ReportListsOrders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var command = entMan.System<TechnovoidCommandSystem>();
        var (map, grid, units) = await Arrange(pair, Soldier, Prey);

        await server.WaitAssertion(() =>
        {
            command.Order(new List<EntityUid> { units[0] }, CommandOrder.Guard, target: units[1]);
            var eye = entMan.SpawnEntity(TechnovoidCommandSystem.EyeProto, new EntityCoordinates(grid, new Vector2(5f, 2.5f)));
            var report = command.Report(eye);
            var unit = report.Units.Single(entry => entry.Uid == entMan.GetNetEntity(units[0]));
            var prey = report.Units.Single(entry => entry.Uid == entMan.GetNetEntity(units[1]));
            Assert.Multiple(() =>
            {
                Assert.That(unit.Kind, Is.EqualTo(CommandKind.Unit));
                Assert.That(unit.Ordered, Is.True);
                Assert.That(prey.Kind, Is.EqualTo(CommandKind.Other));
                Assert.That(report.Steps.Single().Order, Is.EqualTo(CommandOrder.Guard));
                Assert.That(report.Steps.Single().Target, Is.EqualTo(prey.Uid));
                Assert.That(unit.Tasks.Single().Step, Is.EqualTo(report.Steps.Single().Id));
            });
        });
        await Clear(pair, map);
    }

    private static bool Hurt(IEntityManager entMan, EntityUid uid)
    {
        return entMan.Deleted(uid) || entMan.GetComponent<DamageableComponent>(uid).TotalDamage > 0;
    }

    private static async Task<bool> Until(TestPair pair, float seconds, Func<bool> done)
    {
        var ready = false;
        for (var i = 0f; i < seconds && !ready; i += 0.25f)
        {
            await pair.RunSeconds(0.25f);
            await pair.Server.WaitPost(() => ready = done());
        }

        return ready;
    }

    private static async Task<(EntityUid Map, EntityUid Grid, List<EntityUid> Units)> Arrange(TestPair pair, params EntProtoId[] protos)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        var units = new List<EntityUid>();
        EntityUid map = default;
        EntityUid floorGrid = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, false);
            map = maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            floorGrid = grid.Owner;
            for (var x = 0; x < 10; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    maps.SetTile(grid, new Vector2i(x, y), floor);
                }
            }

            for (var i = 0; i < protos.Length; i++)
            {
                var unit = entMan.SpawnEntity(protos[i], new EntityCoordinates(grid.Owner, new Vector2(1.5f + i * 5f, 2.5f)));
                entMan.RemoveComponent<BarotraumaComponent>(unit);
                entMan.RemoveComponent<RespiratorComponent>(unit);
                entMan.RemoveComponent<AtmosExposedComponent>(unit);
                units.Add(unit);
            }
        });
        await pair.RunTicksSync(2);
        return (map, floorGrid, units);
    }

    private static async Task Clear(TestPair pair, EntityUid map)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.EntMan.DeleteEntity(map);
            pair.Server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, CCVars.NPCPauseWhenNoPlayersInRange.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }
}
