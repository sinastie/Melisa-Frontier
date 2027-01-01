using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Goobstation.Weapons.SmartGun;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Technovoid;

[TestFixture]
public sealed class TechnovoidTraumaCrewTest
{
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId CarCall = "TechnovoidTraumaCarCall";

    private static readonly EntProtoId[] Guns =
    [
        "TechnovoidTraumaSmg",
        "TechnovoidTraumaSmgSmall",
        "TechnovoidTraumaSmgHeavy",
        "TechnovoidTraumaLaserSmg",
        "TechnovoidTraumaLaserCarbine",
        "TechnovoidTraumaLawbringer",
    ];

    private static readonly Vector2i[] Cabin = [new(0, -3), new(0, -2), new(-1, 1), new(1, -1)];

    [Test]
    [TestCase("TechnovoidEventTraumaGear")]
    [TestCase("TechnovoidEventTraumaLeaderGear")]
    public async Task CrewGetsWholeKit(string id)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, user) = await Arrange(pair);

        await server.WaitAssertion(() =>
        {
            var gear = server.ProtoMan.Index<StartingGearPrototype>(id);
            var inventory = entMan.System<InventorySystem>();
            entMan.System<StationSpawningSystem>().EquipStartingGear(user, gear);

            Assert.Multiple(() =>
            {
                foreach (var (slot, item) in gear.Equipment)
                {
                    Assert.That(inventory.TryGetSlotEntity(user, slot, out var worn), Is.True, slot);
                    Assert.That(Proto(entMan, worn), Is.EqualTo(item.Id), slot);
                }

                foreach (var (slot, items) in gear.Storage)
                {
                    inventory.TryGetSlotEntity(user, slot, out var bag);
                    var inside = entMan.GetComponent<StorageComponent>(bag!.Value).Container.ContainedEntities.Select(e => Proto(entMan, e)).ToList();
                    foreach (var item in items)
                    {
                        Assert.That(inside.Remove(item.Id), Is.True, $"{slot}: {item}");
                    }
                }
            });
        });

        await Clear(pair, map);
    }

    [Test]
    public async Task GunsLightLaserInBothHands()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var (map, user) = await Arrange(pair);

        foreach (var id in Guns)
        {
            EntityUid gun = default;
            NetEntity net = default;
            await server.WaitAssertion(() =>
            {
                gun = entMan.SpawnEntity(id, entMan.GetComponent<TransformComponent>(user).Coordinates);
                net = entMan.GetNetEntity(gun);
                Assert.That(hands.TryForcePickupAnyHand(user, gun), Is.True, id.Id);
                Assert.That(hands.TryUseItemInHand(user), Is.True, id.Id);
                Assert.That(entMan.GetComponent<WieldableComponent>(gun).Wielded, Is.True, id.Id);
            });
            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                Assert.That(HasLine(entMan, net), Is.True, id.Id);
                entMan.DeleteEntity(gun);
            });
            await pair.RunTicksSync(2);
            await server.WaitAssertion(() => Assert.That(HasLine(entMan, net), Is.False, id.Id));
        }

        await Clear(pair, map);
    }

    [Test]
    public async Task CommanderCallsCar()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var (map, user) = await Arrange(pair);
        EntityUid call = default;
        EntityUid ship = default;
        EntityUid gate = default;

        await server.WaitAssertion(() =>
        {
            call = entMan.SpawnEntity(CarCall, entMan.GetComponent<TransformComponent>(user).Coordinates);
            Assert.That(hands.TryForcePickupAnyHand(user, call), Is.True);
            hands.TryUseItemInHand(user);
            Assert.That(entMan.GetComponent<RescueCarCallComponent>(call).Called, Is.Null);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<EventRoleComponent>(user).Uplinks.Add(EventUplink.TraumaLeader);
            hands.TryUseItemInHand(user);
            var car = entMan.GetComponent<RescueCarCallComponent>(call).Called;
            Assert.That(car, Is.Not.Null);
            Assert.That(entMan.TryGetComponent(car, out RescueCarComponent ride), Is.True);
            Assert.That(ride.Body, Is.Not.Null);
            Assert.That(ride.Port, Is.Not.Null);
            var hull = entMan.GetComponent<TransformComponent>(ride.Body!.Value).LocalPosition;
            var port = entMan.GetComponent<TransformComponent>(ride.Port!.Value).LocalPosition;
            Assert.That(hull.X, Is.EqualTo(port.X).Within(0.01f));
            Assert.That(hull.Y - port.Y, Is.EqualTo(2.46875f).Within(0.01f));
            ship = car!.Value;
            gate = ride.Port!.Value;
        });
        await pair.RunSeconds(3);

        await server.WaitPost(() => entMan.System<SharedDoorSystem>().StartOpening(gate));
        await pair.RunSeconds(2);
        for (var i = 0; i < 3; i++)
        {
            await pair.RunSeconds(1);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<DoorComponent>(gate).State, Is.Not.EqualTo(DoorState.Closed));
                foreach (var spot in Cabin)
                {
                    var air = entMan.System<AtmosphereSystem>().GetTileMixture(ship, null, spot);
                    Assert.That(air?.Pressure, Is.EqualTo(Atmospherics.OneAtmosphere).Within(5f), $"{i}: {spot}");
                }
            });
        }

        await Clear(pair, map);
    }

    private static string Proto(IEntityManager entMan, EntityUid? uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid!.Value).EntityPrototype?.ID;
    }

    private static bool HasLine(IEntityManager entMan, NetEntity net)
    {
        var query = entMan.EntityQueryEnumerator<LaserPointerManagerComponent>();
        while (query.MoveNext(out var manager))
        {
            if (manager.Data.ContainsKey(net))
                return true;
        }

        return false;
    }

    private static async Task<(EntityUid Map, EntityUid User)> Arrange(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        EntityUid map = default;
        EntityUid user = default;
        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            for (var x = 0; x < 5; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    maps.SetTile(grid, new Vector2i(x, y), floor);
                }
            }

            user = entMan.SpawnEntity(Human, new EntityCoordinates(grid.Owner, new Vector2(2.5f, 2.5f)));
        });
        await pair.RunTicksSync(2);
        return (map, user);
    }

    private static async Task Clear(TestPair pair, EntityUid map)
    {
        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(map));
        await pair.CleanReturnAsync();
    }
}
