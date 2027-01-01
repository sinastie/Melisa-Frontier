#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._LuaM.RpPanel;
using Content.IntegrationTests.Pair;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent; // Technovoid
using Content.Shared.Buckle;
using Content.Shared.Climbing.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Input;
using Content.Shared.Mobs.Components;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using InputSystem = Robust.Client.GameObjects.InputSystem;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class RpWheelTest
{
    [Test]
    public async Task WheelRunsActionsAndCarry()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var dummy = await server.AddDummySession();
        EntityUid user = default;
        EntityUid target = default;

        await client.WaitPost(() => client.ResolveDependency<IConfigurationManager>().SetCVar(LuaMCVars.RpErpEnabled, true));
        await server.WaitPost(() =>
        {
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(LuaMCVars.RpErpEnabled, true);
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(ConsentCVars.Groups, (int) ConsentGroup.Full); // Technovoid
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.1f, 0.5f)));
            target = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.9f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            server.PlayerMan.SetAttachedEntity(dummy, target);
        });
        await pair.RunTicksSync(10);

        await OpenWheel(pair, target);
        var categories = 0;
        await client.WaitAssertion(() =>
        {
            categories = Menu(pair).Items.Count;
            Assert.That(categories, Is.GreaterThan(2));
            Assert.That(Menu(pair).Items.All(item => item.Ready));
            Assert.That(Menu(pair).Items[^1].Category, Is.Null);
        });

        await Click(pair, menu => menu.GetPoint(0));
        await client.WaitAssertion(() => Assert.That(Menu(pair).Items.All(item => item.Actions.Count == 1)));
        await Click(pair, menu => menu.GetPoint(0));
        await AssertClosed(pair);
        await server.WaitAssertion(() => Assert.That(Panel().LastInteraction, Is.GreaterThan(TimeSpan.Zero)));
        await ResetCooldown();

        await OpenWheel(pair, target);
        await Click(pair, menu => menu.IntimatePoint);
        await Click(pair, menu => menu.GetPoint(0));
        await client.WaitAssertion(() => Assert.That(Menu(pair).Items.Any(item => item.Ready)));
        await Click(pair, menu => menu.GetPoint(menu.Items.TakeWhile(item => !item.Ready).Count()));
        // Technovoid-start
        await AssertClosed(pair);
        await server.WaitAssertion(() => Assert.That(Panel().LastInteraction, Is.GreaterThan(TimeSpan.Zero)));
        await ResetCooldown();

        await server.WaitPost(() => server.System<RpPanelSystem>().StopConsent(target, user));
        await OpenWheel(pair, target);
        await client.WaitAssertion(() => Assert.That(Menu(pair).Items.All(item => !item.Ready)));
        // Technovoid-end

        await Click(pair, menu => menu.NormalPoint);
        await client.WaitAssertion(() => Assert.That(Menu(pair).Items, Has.Count.EqualTo(categories)));
        await Click(pair, menu => menu.GetPoint(categories - 1));
        await AssertClosed(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<DoAfterComponent>(user).DoAfters, Has.Count.EqualTo(1));
            Assert.That(Panel().Target, Is.Null);
        });

        await OpenWheel(pair, target);
        await Click(pair, _ => new Vector2(-5f, -5f));
        await AssertClosed(pair);
        await pair.CleanReturnAsync();
        return;

        RpPanelOwnerComponent Panel() => server.EntMan.GetComponent<RpPanelOwnerComponent>(user);

        async Task ResetCooldown()
        {
            await server.WaitPost(() => Panel().LastInteraction = -RpPanelOwnerComponent.Cooldown);
            await client.WaitPost(() => client.System<RpWheelSystem>().CooldownEnd = TimeSpan.Zero);
        }
    }

    [Test]
    public async Task FurnitureOpensWheelAndSeats()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var states = server.System<RpStateSystem>();
        var buckle = server.System<SharedBuckleSystem>();
        var map = await pair.CreateTestMap();
        EntityUid user = default;
        EntityUid thing = default;

        await client.WaitPost(() => client.ResolveDependency<IConfigurationManager>().SetCVar(LuaMCVars.RpErpEnabled, true));
        await server.WaitPost(() =>
        {
            server.ResolveDependency<IConfigurationManager>().OverrideDefault(LuaMCVars.RpErpEnabled, true);
            var tiles = server.System<SharedMapSystem>();
            for (var x = 0; x < 5; x++)
                tiles.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            user = Spawn("MobHuman", 2.5f);
            server.System<SharedGodmodeSystem>().EnableGodmode(user);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
        });

        await Put("Bed");
        EntityUid sheet = default;
        await server.WaitPost(() => sheet = Spawn("BedsheetBlack", 3.5f));
        await pair.RunTicksSync(10);
        await Use(sheet, false, "BedLieSelf", RpState.OnBed);
        await Reset();
        await Use(thing, true, "BedSpreadSelf", RpState.OnBed);
        await Reset();
        await server.WaitPost(() => server.EntMan.DeleteEntity(sheet));

        await Put("Chair");
        await Use(thing, true, "ChairSpreadSelf", RpState.Sitting);
        await Reset();

        await Put("Table");
        await Use(thing, true, "TableSpreadSelf", RpState.OnTable | RpState.Standing);
        await Reset();
        await Use(thing, true, "TableArchSelf", RpState.OnTable | RpState.Lying);

        await pair.CleanReturnAsync();
        return;

        EntityUid Spawn(string id, float x) => server.EntMan.SpawnEntity(id, map.GridCoords.Offset(new Vector2(x, 0.5f)));

        async Task Put(string id)
        {
            await server.WaitPost(() =>
            {
                server.EntMan.DeleteEntity(thing);
                thing = Spawn(id, 3.5f);
            });
            await pair.RunTicksSync(10);
        }

        async Task Reset()
        {
            await server.WaitPost(() =>
            {
                buckle.Unbuckle(user, user);
                server.System<SharedPhysicsSystem>().WakeBody(user);
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                server.System<SharedTransformSystem>().SetCoordinates(user, map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
                server.System<SharedPhysicsSystem>().WakeBody(user);
                server.EntMan.GetComponent<RpPanelOwnerComponent>(user).LastInteraction = -RpPanelOwnerComponent.Cooldown;
            });
            await client.WaitPost(() => client.System<RpWheelSystem>().CooldownEnd = TimeSpan.Zero);
            await pair.RunTicksSync(30);
            await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<ClimbingComponent>(user).IsClimbing, Is.False));
        }

        async Task Use(EntityUid clicked, bool intimate, string action, RpState expected)
        {
            await OpenWheel(pair, clicked);
            await Click(pair, menu => intimate ? menu.IntimatePoint : menu.NormalPoint);
            var index = 0;
            await client.WaitAssertion(() =>
            {
                var items = Menu(pair).Items.ToList();
                index = items.FindIndex(item => item.Actions.Single().ID == action);
                Assert.That(index, Is.InRange(0, RpWheelMenu.PageSize - 1), action);
                Assert.That(items[index].Ready, action);
            });
            await Click(pair, menu => menu.GetPoint(index));
            await AssertClosed(pair);
            await pair.RunTicksSync(180);
            await server.WaitAssertion(() =>
            {
                var state = states.GetState(user);
                Assert.That(state & expected, Is.EqualTo(expected), $"{action}: {state}, {server.EntMan.GetComponent<MobStateComponent>(user).CurrentState}");
                Assert.That(server.EntMan.GetComponent<RpPanelOwnerComponent>(user).LastInteraction, Is.GreaterThan(TimeSpan.Zero), action);
            });
        }
    }

    [Test]
    public async Task NamesFitSectors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var menu = new RpWheelMenu();
            var names = client.System<RpPanelCatalogSystem>().Interactions.Select(action => action.Name).Distinct().ToList();
            Assert.That(names, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var count in new[] { 3, 6, RpWheelMenu.PageSize })
                {
                    var angle = MathF.Tau / count;
                    for (var slot = 0; slot < count; slot++)
                    {
                        var from = slot * angle - (MathF.PI + angle) / 2f;
                        foreach (var name in names)
                            Assert.That(menu.Layout.Fit(name, from, from + angle, 0f).Cut, Is.False, $"{name}: {slot} из {count}");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    private static RpWheelMenu Menu(TestPair pair) => Menus(pair).Single();

    private static RpWheelMenu[] Menus(TestPair pair) =>
        pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<RpWheelMenu>().ToArray();

    private static async Task AssertClosed(TestPair pair)
    {
        await pair.Client.WaitAssertion(() => Assert.That(Menus(pair), Is.Empty));
    }

    private static async Task OpenWheel(TestPair pair, EntityUid clicked)
    {
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var timing = client.ResolveDependency<IGameTiming>();
            var function = client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(ContentKeyFunctions.RpWheel);
            var uid = pair.ToClientUid(clicked);
            Assert.That(Send(BoundKeyState.Down));
            Send(BoundKeyState.Up);

            bool Send(BoundKeyState state)
            {
                var message = new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction, function)
                {
                    State = state,
                    Coordinates = client.EntMan.GetComponent<TransformComponent>(uid).Coordinates,
                    ScreenCoordinates = new ScreenCoordinates(new Vector2(300f, 300f), default),
                    Uid = uid,
                };
                return client.System<InputSystem>().HandleInputCommand(client.Session, ContentKeyFunctions.RpWheel, message);
            }
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Menus(pair), Has.Length.EqualTo(1)));
    }

    private static async Task Click(TestPair pair, Func<RpWheelMenu, Vector2> getPoint)
    {
        RpWheelMenu? menu = null;
        var point = Vector2.Zero;
        await pair.Client.WaitPost(() =>
        {
            menu = Menu(pair);
            point = getPoint(menu);
        });
        await pair.Client.DoGuiEvent(menu!, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down,
            new ScreenCoordinates(menu!.GlobalPixelPosition + point * menu.UIScale, default), default, point, point * menu.UIScale));
        await pair.RunTicksSync(10);
    }
}
