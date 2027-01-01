#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Technovoid.RescueCar;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._LuaM;
using Content.Server._Technovoid.RescueCar;
using Content.Shared._LuaM.Shuttles;
using Content.Shared._Mono.Ships;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Technovoid;

[TestFixture]
public sealed class TechnovoidTraumaNavTest
{
    private const float Slack = 1.5f;
    private const float HalfSide = 10.5f;
    private static readonly EntProtoId MapButton = "ActionTechnovoidTraumaCarRadar";
    private static readonly EntProtoId Gate = "TechnovoidTraumaCarAirlock";
    private static readonly ResPath Ship = new("/Maps/_Technovoid/Shuttles/trauma_car.yml");
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public async Task CarFliesDocksAndJumps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var drive = entMan.System<RescueCarDriveSystem>();
        var user = await VehicleClientTests.PlaceRiderOnTestGrid(pair);
        var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
        var far = new Vector2(-300f, 0f);
        var car = new Entity<RescueCarComponent>(default, default!);
        EntityUid map = default;
        EntityUid rock = default;
        EntityUid station = default;
        EntityUid seat = default;

        await server.WaitAssertion(() =>
        {
            map = entMan.GetComponent<TransformComponent>(user).MapUid!.Value;
            var mapId = entMan.GetComponent<MapComponent>(map).MapId;
            rock = Build(maps, xforms, mapId, floor, new Vector2(150f, 0f));
            station = Build(maps, xforms, mapId, floor, new Vector2(280f, 0f));
            entMan.EnsureComponent<SectorLandmarkComponent>(station);
            var gate = entMan.SpawnEntity(Gate, new EntityCoordinates(station, new Vector2(10.5f, 0.5f)));
            xforms.SetLocalRotation(gate, Angle.FromDegrees(90));

            Assert.That(entMan.System<MapLoaderSystem>().TryLoadGrid(mapId, Ship, out var grid, offset: new Vector2(40f, 0f)), Is.True);
            car = (grid!.Value.Owner, entMan.GetComponent<RescueCarComponent>(grid.Value.Owner));
            var engines = entMan.EntityQueryEnumerator<FTLDriveComponent>();
            while (engines.MoveNext(out var engine))
            {
                engine.StartupTime = 3f;
                engine.HyperSpaceTime = 1f;
            }

            var seats = entMan.EntityQueryEnumerator<RescueCarSeatComponent>();
            Assert.That(seats.MoveNext(out seat, out _), Is.True);
            xforms.SetCoordinates(user, entMan.GetComponent<TransformComponent>(seat).Coordinates);
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(user, user, seat), Is.True);
            Assert.That(car.Comp.Driver, Is.EqualTo(user));
        });
        await pair.RunSeconds(1);

        await client.WaitAssertion(() =>
        {
            var local = client.EntMan.GetEntity(entMan.GetNetEntity(user));
            var button = client.System<SharedActionsSystem>()
                .GetActions(local)
                .Single(action => client.EntMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == MapButton.Id);
            client.EntMan.RaisePredictiveEvent(new RequestPerformActionEvent(client.EntMan.GetNetEntity(button.Id)));
        });
        await pair.RunSeconds(1);

        var middle = drive.GetMiddle(car);
        await client.WaitAssertion(() =>
        {
            var window = client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<RescueCarNavWindow>().Single();
            var view = Every(window).OfType<RescueCarNavView>().Single();
            Assert.That(view.Places.Any(place => place.Grid == entMan.GetNetEntity(station) && !place.Ship), Is.True);
            Assert.That((view.Me - middle).Length(), Is.LessThan(3f));
        });

        await server.WaitPost(() => entMan.GetComponent<InputMoverComponent>(user).HeldMoveButtons = MoveButtons.Up);
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PhysicsComponent>(car).LinearVelocity.Length(), Is.GreaterThan(1f));
            entMan.GetComponent<InputMoverComponent>(user).HeldMoveButtons = MoveButtons.None;
        });
        await pair.RunSeconds(2);

        await Send(pair, seat, new RescueCarGoalMessage(entMan.GetNetEntity(station), Vector2.Zero));
        Assert.That(car.Comp.Goal, Is.EqualTo(station));
        await Send(pair, seat, new RescueCarOrderMessage(RescueCarOrder.Fly));
        Assert.That(car.Comp.Auto, Is.True);
        await Wait(pair, 40, () => !car.Comp.Auto, () => KeepClear(xforms, drive, car, rock, station));
        await server.WaitAssertion(() =>
        {
            var (centre, reach) = drive.GetRing(station);
            Assert.That((drive.GetMiddle(car) - centre).Length(), Is.LessThan(reach + car.Comp.Clearance + 5f));
        });

        await Send(pair, seat, new RescueCarOrderMessage(RescueCarOrder.Dock));
        await Wait(pair, 40, () => drive.IsDocked(car.Comp));
        Assert.That(drive.IsDocked(car.Comp), Is.True);

        await Send(pair, seat, new RescueCarOrderMessage(RescueCarOrder.Undock));
        await pair.RunSeconds(2);
        Assert.That(drive.IsDocked(car.Comp), Is.False);

        await Send(pair, seat, new RescueCarGoalMessage(null, far));
        Assert.That(car.Comp.Spot, Is.EqualTo(far));
        await Send(pair, seat, new RescueCarOrderMessage(RescueCarOrder.Jump));
        Assert.That(State(entMan, car), Is.EqualTo(FTLState.Starting));
        await Send(pair, seat, new RescueCarOrderMessage(RescueCarOrder.Cancel));
        Assert.That(State(entMan, car), Is.Null);

        await Send(pair, seat, new RescueCarOrderMessage(RescueCarOrder.Jump));
        Assert.That(State(entMan, car), Is.EqualTo(FTLState.Starting));
        await Wait(pair, 30, () => State(entMan, car) == FTLState.Cooldown);
        await server.WaitAssertion(() =>
        {
            Assert.That(State(entMan, car), Is.EqualTo(FTLState.Cooldown));
            Assert.That(entMan.GetComponent<TransformComponent>(car).MapUid, Is.EqualTo(map));
            Assert.That((drive.GetMiddle(car) - far).Length(), Is.LessThan(5f));
            entMan.System<SharedBuckleSystem>().TryUnbuckle(user, user);
            Assert.That(car.Comp.Driver, Is.Null);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<RescueCarNavWindow>(), Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WindowFitsEveryScale()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var faults = new List<string>();
        RescueCarNavWindow window = default!;
        await client.WaitPost(() =>
        {
            window = new RescueCarNavWindow();
            window.Open();
        });

        foreach (var scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            foreach (var size in new[] { new Vector2(400f, 380f), new Vector2(440f, 480f), new Vector2(640f, 600f) })
            {
                await client.WaitPost(() =>
                {
                    client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                    window.SetSize = size;
                });
                foreach (var (name, state) in States(client.ResolveDependency<IGameTiming>().CurTime))
                {
                    foreach (var open in new[] { false, true })
                    {
                        await client.WaitPost(() =>
                        {
                            window.Load(state);
                            typeof(RescueCarNavWindow).GetMethod("Toggle", Hidden)!.Invoke(window, [open]);
                        });
                        await pair.RunTicksSync(3);
                        await client.WaitPost(() => Check(window, $"x{scale} {size} {name} {open}", faults));
                    }
                }
            }
        }

        await client.WaitPost(window.Close);
        Assert.That(faults, Is.Empty, string.Join('\n', faults));
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<(string Name, RescueCarNavMessage State)> States(TimeSpan now)
    {
        var near = new NetEntity(900001);
        var away = new NetEntity(900002);
        var ship = new NetEntity(900003);
        var places = new List<RescueCarPlace>
        {
            new(near, "Последняя капля", new Vector2(40f, 0f), 120f, Color.White, false),
            new(away, "Тихая гавань", new Vector2(-18200f, 9400f), 120f, Color.White, false),
            new(ship, string.Empty, new Vector2(700f, 300f), 80f, Color.White, true),
        };

        foreach (var phase in Enum.GetValues<RescueCarPhase>())
        {
            foreach (var goal in new NetEntity?[] { near, away, null })
            {
                yield return ($"{phase} {goal}", new RescueCarNavMessage(
                    places,
                    default,
                    Vector2.Zero,
                    phase,
                    goal,
                    null,
                    near,
                    "Последняя капля",
                    now + TimeSpan.FromSeconds(60),
                    phase == RescueCarPhase.Idle ? now + TimeSpan.FromSeconds(60) : TimeSpan.Zero,
                    5000f,
                    40f));
            }
        }

        yield return ("point", new RescueCarNavMessage(
            places, default, Vector2.Zero, RescueCarPhase.Idle, null, new Vector2(3000f, 0f), null, string.Empty, TimeSpan.Zero, TimeSpan.Zero, 5000f, 40f));
    }

    private static void Check(RescueCarNavWindow window, string where, List<string> faults)
    {
        foreach (var control in Every(window).Where(control => control.VisibleInTree && control != window))
        {
            if (control.Parent is { } parent and not ScrollContainer
                && (control.Position.X < -Slack
                    || control.Position.Y < -Slack
                    || control.Position.X + control.Size.X > parent.Size.X + Slack
                    || control.Position.Y + control.Size.Y > parent.Size.Y + Slack))
            {
                faults.Add($"{where}: {control.GetType().Name} {control.Position} {control.Size} в {parent.GetType().Name} {parent.Size}");
            }

            if (control is not Label label || string.IsNullOrEmpty(label.Text))
                continue;

            var clip = label.ClipText;
            label.ClipText = false;
            label.Measure(new Vector2(float.PositiveInfinity));
            var want = label.DesiredSize;
            label.ClipText = clip;
            if (want.X > label.Size.X + Slack || want.Y > label.Size.Y + Slack)
                faults.Add($"{where}: \"{label.Text}\" просит {want}, дали {label.Size}");
        }
    }

    private static IEnumerable<Control> Every(Control control)
    {
        yield return control;
        foreach (var child in control.Children.ToArray())
        {
            foreach (var deeper in Every(child))
            {
                yield return deeper;
            }
        }
    }

    private static EntityUid Build(SharedMapSystem maps, SharedTransformSystem xforms, MapId map, Tile floor, Vector2 at)
    {
        var grid = maps.CreateGridEntity(map);
        for (var x = -10; x <= 10; x++)
        {
            for (var y = -10; y <= 10; y++)
            {
                maps.SetTile(grid, new Vector2i(x, y), floor);
            }
        }

        xforms.SetWorldPosition(grid, at);
        return grid;
    }

    private static void KeepClear(SharedTransformSystem xforms, RescueCarDriveSystem drive, Entity<RescueCarComponent> car, params EntityUid[] grids)
    {
        foreach (var grid in grids)
        {
            var off = Vector2.Transform(drive.GetMiddle(car), xforms.GetInvWorldMatrix(grid)) - new Vector2(0.5f);
            Assert.That(MathF.Abs(off.X) < HalfSide && MathF.Abs(off.Y) < HalfSide, Is.False, $"{off}");
        }
    }

    private static FTLState? State(IEntityManager entMan, EntityUid car)
    {
        return entMan.TryGetComponent(car, out FTLComponent? jump) ? jump.State : null;
    }

    private static async Task Send(TestPair pair, EntityUid seat, BoundUserInterfaceMessage message)
    {
        await pair.Client.WaitAssertion(() =>
        {
            var local = pair.Client.EntMan.GetEntity(pair.Server.EntMan.GetNetEntity(seat));
            Assert.That(pair.Client.System<SharedUserInterfaceSystem>().TryGetOpenUi(local, RescueCarNavUiKey.Key, out var bui), Is.True);
            bui!.SendMessage(message);
        });
        await pair.RunTicksSync(15);
    }

    private static async Task Wait(TestPair pair, int seconds, Func<bool> done, Action? each = null)
    {
        for (var i = 0; i < seconds * 2; i++)
        {
            await pair.RunSeconds(0.5f);
            var over = false;
            await pair.Server.WaitAssertion(() =>
            {
                each?.Invoke();
                over = done();
            });
            if (over)
                return;
        }

        Assert.Fail($"{seconds}");
    }
}
