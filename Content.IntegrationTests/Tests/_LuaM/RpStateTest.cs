#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._LuaM.RpPanel;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Buckle;
using Content.Shared.Climbing.Systems;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RpStateTest
{
    [Test]
    public async Task StateFollowsClothesAndPose()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var states = server.System<RpStateSystem>();
        var inventory = server.System<InventorySystem>();
        var buckle = server.System<SharedBuckleSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        EntityUid thing = default;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            foreach (var state in Enum.GetValues<RpState>().Where(state => state != RpState.None))
                Assert.That(loc.HasString($"rp-state-{RpPanelCatalogSystem.ToKebabCase(state.ToString())}"), state.ToString());

            foreach (var broken in new[] { "flying", "3", "naked,", "|naked", "none", "!!naked" })
                Assert.That(RpStateRule.TryParse(broken, out _), Is.False, broken);

            Assert.That(RpStateRule.TryParse(" ", out var empty));
            Assert.That(empty, Is.Null);

            var tiles = server.System<SharedMapSystem>();
            for (var x = 0; x < 5; x++)
                tiles.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            mob = Spawn("MobHuman", 2.5f);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
        });

        await Check("undressed, naked, bareTop, bareBottom, bareHands, barefoot, freeMouth, standing, !nearWall, !nearTable, !nearBed");

        await Equip("bra", "ClothingBraNekoWhite");
        await Check("underwear, undressed, !naked, !bareTop, bareBottom");

        await Equip("jumpsuit", "ClothingUniformJumpsuitColorGrey");
        await Equip("mask", "ClothingMaskGas");
        await Check("dressed, !undressed, !underwear, !bareBottom, !freeMouth");

        await Put("WallSolid", 3.5f);
        await Check("nearWall, standing");

        await Put("Table", 3.5f);
        await Check("nearTable, !onTable, !nearWall");
        await server.WaitPost(() =>
        {
            server.System<SharedTransformSystem>().SetCoordinates(mob, map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            server.System<ClimbSystem>().ForciblySetClimbing(mob, thing);
        });
        await Check("onTable, standing");

        await Put("Bed", 3.5f);
        await Check("nearBed, !onBed, !onTable");
        await server.WaitAssertion(() => Assert.That(buckle.TryBuckle(mob, mob, thing)));
        await Check("onBed, lying, !onFloor, !standing");

        await server.WaitPost(() => buckle.Unbuckle(mob, mob));
        await Put("Chair", 3.5f);
        await server.WaitAssertion(() => Assert.That(buckle.TryBuckle(mob, mob, thing)));
        await Check("sitting, !lying, !standing");

        await server.WaitAssertion(() =>
        {
            buckle.Unbuckle(mob, mob);
            server.System<StandingStateSystem>().Down(mob);
            AssertFits("lying, onFloor, !onBed, !sitting");
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Spawn(string id, float x) => server.EntMan.SpawnEntity(id, map.GridCoords.Offset(new Vector2(x, 0.5f)));

        async Task Put(string id, float x)
        {
            await server.WaitPost(() =>
            {
                server.EntMan.DeleteEntity(thing);
                thing = Spawn(id, x);
            });
            await pair.RunTicksSync(5);
        }

        async Task Equip(string slot, string id)
        {
            await server.WaitAssertion(() => Assert.That(inventory.TryEquip(mob, Spawn(id, 2.5f), slot, true, true), slot));
        }

        void AssertFits(string text)
        {
            Assert.That(RpStateRule.TryParse(text, out var rule));
            var state = states.GetState(mob);
            Assert.That(rule!.Fits(state), $"{text}: {state}");
        }

        async Task Check(string text)
        {
            await server.WaitAssertion(() => AssertFits(text));
            await pair.RunTicksSync(10);

            var state = RpState.None;
            await server.WaitPost(() => state = states.GetState(mob));
            await client.WaitAssertion(() =>
                Assert.That(client.System<RpStateSystem>().GetState(pair.ToClientUid(mob)), Is.EqualTo(state), text));
        }
    }

    [Test]
    public async Task ButtonsFollowState()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var system = server.System<RpPanelSystem>();
        var map = await pair.CreateTestMap();
        var dummy = await server.AddDummySession();
        EntityUid user = default;
        EntityUid target = default;
        RpPanelWindow? window = null;

        await server.WaitPost(() =>
        {
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.1f, 0.5f)));
            target = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.9f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(dummy, user);
            server.PlayerMan.SetAttachedEntity(pair.Player!, target);
        });
        await pair.RunTicksSync(10);

        await CheckButtons(false);
        await server.WaitAssertion(() => Assert.That(server.System<InventorySystem>().TryEquip(target,
            server.EntMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", map.GridCoords), "jumpsuit", true, true)));
        await pair.RunTicksSync(10);
        await CheckButtons(true);

        await client.WaitPost(() => window!.Close());
        await pair.CleanReturnAsync();
        return;

        async Task CheckButtons(bool dressed)
        {
            await server.WaitAssertion(() =>
            {
                server.EntMan.GetComponent<RpPanelOwnerComponent>(user).LastInteraction = -RpPanelOwnerComponent.Cooldown;
                Assert.That(system.ProcessInteraction(user, target, "AdjustCollar"), Is.EqualTo(dressed));
            });

            await client.WaitAssertion(() =>
            {
                window ??= new RpPanelWindow();
                var net = server.EntMan.GetNetEntity(target);
                window.SetTarget(net, net, false);
                Assert.That(HasLabel(window, Loc.GetString("rp-panel-interaction-fix-clothes-name")), Is.EqualTo(dressed));
                Assert.That(HasLabel(window, Loc.GetString(dressed ? "rp-state-dressed" : "rp-state-naked")));
                Assert.That(HasLabel(window, Loc.GetString("rp-state-standing")));
            });
        }
    }

    private static bool HasLabel(Control control, string text)
    {
        return control is Label label && label.Text?.Contains(text) == true || control.Children.Any(child => HasLabel(child, text));
    }
}
