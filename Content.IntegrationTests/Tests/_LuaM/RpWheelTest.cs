#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._LuaM.RpPanel;
using Content.Server._LuaM.RpPanel;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.DoAfter;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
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
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.1f, 0.5f)));
            target = server.EntMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.9f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            server.PlayerMan.SetAttachedEntity(dummy, target);
        });
        await pair.RunTicksSync(10);

        await OpenWheel();
        var categories = 0;
        await client.WaitAssertion(() =>
        {
            categories = Menu().Items.Count;
            Assert.That(categories, Is.GreaterThan(2));
            Assert.That(Menu().Items.All(item => item.Ready));
            Assert.That(Menu().Items[^1].Category, Is.Null);
        });

        await Click(menu => menu.GetPoint(0));
        await client.WaitAssertion(() => Assert.That(Menu().Items.All(item => item.Actions.Count == 1)));
        await Click(menu => menu.GetPoint(0));
        await AssertClosed();
        await server.WaitAssertion(() => Assert.That(Panel().LastInteraction, Is.GreaterThan(TimeSpan.Zero)));
        await ResetCooldown();

        await OpenWheel();
        await Click(menu => menu.IntimatePoint);
        await Click(menu => menu.GetPoint(0));
        await client.WaitAssertion(() => Assert.That(Menu().Items.Any(item => item.Ready)));
        await Click(menu => menu.GetPoint(menu.Items.TakeWhile(item => !item.Ready).Count()));
        await client.WaitAssertion(() => Assert.That(Menu().Items.All(item => !item.Ready)));
        await server.WaitAssertion(() => Assert.That(server.System<RpPanelSystem>().HasConsent(user, target), Is.False));

        await Click(menu => menu.NormalPoint);
        await client.WaitAssertion(() => Assert.That(Menu().Items, Has.Count.EqualTo(categories)));
        await Click(menu => menu.GetPoint(categories - 1));
        await AssertClosed();
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<DoAfterComponent>(user).DoAfters, Has.Count.EqualTo(1));
            Assert.That(Panel().Target, Is.Null);
        });

        await OpenWheel();
        await Click(_ => new Vector2(-5f, -5f));
        await AssertClosed();
        await pair.CleanReturnAsync();
        return;

        RpPanelOwnerComponent Panel() => server.EntMan.GetComponent<RpPanelOwnerComponent>(user);

        RpWheelMenu Menu() => Menus().Single();

        RpWheelMenu[] Menus() =>
            client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<RpWheelMenu>().ToArray();

        async Task AssertClosed() => await client.WaitAssertion(() => Assert.That(Menus(), Is.Empty));

        async Task ResetCooldown()
        {
            await server.WaitPost(() => Panel().LastInteraction = -RpPanelOwnerComponent.Cooldown);
            await client.WaitPost(() => client.System<RpWheelSystem>().CooldownEnd = TimeSpan.Zero);
        }

        async Task OpenWheel()
        {
            await client.WaitAssertion(() =>
            {
                var timing = client.ResolveDependency<IGameTiming>();
                var function = client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(ContentKeyFunctions.RpWheel);
                var uid = pair.ToClientUid(target);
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
            await client.WaitAssertion(() => Assert.That(Menus(), Has.Length.EqualTo(1)));
        }

        async Task Click(Func<RpWheelMenu, Vector2> getPoint)
        {
            RpWheelMenu? menu = null;
            var point = Vector2.Zero;
            await client.WaitPost(() =>
            {
                menu = Menu();
                point = getPoint(menu);
            });
            await client.DoGuiEvent(menu!, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down,
                new ScreenCoordinates(menu!.GlobalPixelPosition + point * menu.UIScale, default), default, point, point * menu.UIScale));
            await pair.RunTicksSync(10);
        }
    }
}
