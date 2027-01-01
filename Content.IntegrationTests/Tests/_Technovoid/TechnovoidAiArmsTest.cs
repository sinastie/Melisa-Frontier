using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Technovoid.NPC.Combat;
using Content.Shared._Technovoid.Weapons;
using Content.Shared.CCVar;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Technovoid;

[TestFixture]
public sealed class TechnovoidAiArmsTest
{
    private static readonly EntProtoId Soldier = "MobTSFMCBaseA";
    private static readonly EntProtoId Prey = "MobHuman";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    [Test]
    public async Task EmptyGunGetsNewMagazine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var slots = entMan.System<ItemSlotsSystem>();
        var guns = entMan.System<TechnovoidAiGunSystem>();
        var (map, soldier, _) = await Arrange(pair, Soldier, Prey);
        EntityUid gun = default;
        EntityUid? spent = null;

        await server.WaitAssertion(() =>
        {
            gun = entMan.GetComponent<TechnovoidAiArmsComponent>(soldier).Gun!.Value;
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(soldier, gun), Is.True);
            Assert.That(slots.TryGetSlot(gun, "gun_magazine", out var slot) && slot.HasItem, Is.True);
            spent = slot!.Item;
            entMan.System<SharedGunSystem>().SetBallisticUnspawned((spent!.Value, entMan.GetComponent<BallisticAmmoProviderComponent>(spent.Value)), 0);
        });

        var reloaded = false;
        for (var i = 0; i < 40 && !reloaded; i++)
        {
            await pair.RunSeconds(0.25f);
            await server.WaitPost(() =>
                reloaded = slots.TryGetSlot(gun, "gun_magazine", out var slot) && slot.HasItem && slot.Item != spent && guns.Rounds(gun) > 1);
        }

        Assert.That(reloaded, Is.True);
        await Clear(pair, map);
    }

    [Test]
    public async Task DeadSoldierLeavesBrokenGun()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, soldier, _) = await Arrange(pair, Soldier, Soldier);
        EntityUid gun = default;

        await server.WaitPost(() =>
        {
            gun = entMan.GetComponent<TechnovoidAiArmsComponent>(soldier).Gun!.Value;
            entMan.System<MobStateSystem>().ChangeMobState(soldier, MobState.Dead);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.System<SharedHandsSystem>().IsHolding(soldier, gun), Is.False);
                Assert.That(entMan.HasComponent<TechnovoidBrokenWeaponComponent>(gun), Is.True);
                Assert.That(entMan.System<TechnovoidAiGunSystem>().Rounds(gun), Is.Zero);
            });
        });
        await Clear(pair, map);
    }

    [Test]
    public async Task SoldierHelpsFallenMate()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var (map, soldier, mate) = await Arrange(pair, Soldier, Soldier);
        var supplies = 0;

        await server.WaitAssertion(() =>
        {
            var blunt = server.ProtoMan.Index(Blunt);
            entMan.System<DamageableSystem>().TryChangeDamage(mate, new DamageSpecifier(blunt, 165), true);
            Assert.That(entMan.System<MobStateSystem>().IsCritical(mate), Is.True);
            supplies = Supplies(entMan, soldier);
        });

        var helped = false;
        for (var i = 0; i < 60 && !helped; i++)
        {
            await pair.RunSeconds(0.25f);
            await server.WaitPost(() => helped = Supplies(entMan, soldier) < supplies && entMan.System<TechnovoidAiRescueSystem>().Busy(soldier));
        }

        Assert.That(helped, Is.True);
        await Clear(pair, map);
    }

    private static int Supplies(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<TechnovoidAiMedicComponent>(uid).Supplies.Values.Sum();
    }

    private static async Task<(EntityUid Map, EntityUid First, EntityUid Second)> Arrange(TestPair pair, EntProtoId first, EntProtoId second)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        EntityUid map = default;
        EntityUid left = default;
        EntityUid right = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, false);
            map = maps.CreateMap(out var mapId);
            var grid = maps.CreateGridEntity(mapId);
            for (var x = 0; x < 10; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    maps.SetTile(grid, new Vector2i(x, y), floor);
                }
            }

            left = entMan.SpawnEntity(first, new EntityCoordinates(grid.Owner, new Vector2(1.5f, 2.5f)));
            right = entMan.SpawnEntity(second, new EntityCoordinates(grid.Owner, new Vector2(6.5f, 2.5f)));
        });
        await pair.RunTicksSync(2);
        return (map, left, right);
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
