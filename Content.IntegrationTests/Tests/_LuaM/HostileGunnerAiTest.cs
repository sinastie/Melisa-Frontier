using System.Numerics;
using Content.Server._Technovoid.NPC.Combat;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.CCVar;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class HostileGunnerAiTest
{
    private static readonly EntProtoId Gunner = "MobPDVBaseA";
    private static readonly EntProtoId Prey = "MobHuman";

    [Test]
    public async Task GunnerFightsAwakeAndIdlesAsleep()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var npcs = entMan.System<NPCSystem>();
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        EntityUid map = default;
        EntityUid gunner = default;
        EntityUid prey = default;
        ulong decisions = 0;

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

            gunner = entMan.SpawnEntity(Gunner, new EntityCoordinates(grid.Owner, new Vector2(1.5f, 2.5f)));
            prey = entMan.SpawnEntity(Prey, new EntityCoordinates(grid.Owner, new Vector2(7.5f, 2.5f)));
        });

        var engaged = false;
        var fired = false;
        for (var i = 0; i < 16 && !(engaged && fired); i++)
        {
            await pair.RunSeconds(0.25f);
            await server.WaitPost(() =>
            {
                engaged |= entMan.GetComponent<TechnovoidAiCombatComponent>(gunner).Target == prey;
                fired |= entMan.System<SharedGunSystem>().TryGetGun(gunner, out _, out var gun) && gun.NextFire > TimeSpan.Zero;
            });
        }

        await server.WaitAssertion(() =>
        {
            var ai = entMan.GetComponent<TechnovoidAiComponent>(gunner);
            Assert.Multiple(() =>
            {
                Assert.That(ai.Controlled, Is.True);
                Assert.That(entMan.GetComponent<HTNComponent>(gunner).Enabled, Is.False);
                Assert.That(engaged, Is.True);
                Assert.That(fired, Is.True);
            });
            npcs.SleepNPC(gunner);
            decisions = ai.Decisions;
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var ai = entMan.GetComponent<TechnovoidAiComponent>(gunner);
            Assert.That(ai.Decisions, Is.EqualTo(decisions));
            Assert.That(ai.Controlled, Is.False);
            npcs.WakeNPC(gunner);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TechnovoidAiComponent>(gunner).Controlled, Is.True);
            entMan.DeleteEntity(map);
            server.CfgMan.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, CCVars.NPCPauseWhenNoPlayersInRange.DefaultValue);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryGunnerHasWorkingGun()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var guns = entMan.System<TechnovoidAiGunSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (proto, _) in pair.GetPrototypesWithComponent<TechnovoidAiGunComponent>())
                {
                    var uid = entMan.SpawnEntity(proto.ID, map.GridCoords);
                    Assert.That(entMan.HasComponent<HTNComponent>(uid), Is.True, proto.ID);
                    Assert.That(guns.Armed(uid), Is.True, proto.ID);
                    entMan.DeleteEntity(uid);
                }
            });
        });
        await pair.CleanReturnAsync();
    }
}
