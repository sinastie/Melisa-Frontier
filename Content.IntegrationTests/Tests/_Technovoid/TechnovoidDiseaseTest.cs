using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Technovoid.Diseases.Screens;
using Content.Client.Power;
using Content.Client.Shuttles.UI;
using Content.IntegrationTests.Pair;
using Content.Server._Technovoid.BodyFluids;
using Content.Server._Technovoid.Diseases;
using Content.Server.Body.Components;
using Content.Server.Physics.Controllers;
using Content.Server.Power.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Paper;
using Content.Shared.Power;
using Content.Shared.SubFloor;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Technovoid;

[TestFixture]
public sealed class TechnovoidDiseaseTest
{
    private const string Illness = "TechnovoidDiseaseJam";
    private const int Deck = 16;
    private const int CableRow = 8;
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId Beaker = "Beaker";
    private static readonly EntProtoId Diagnoser = "DiseaseDiagnoser";
    private static readonly EntProtoId Cable = "CableApcExtension";
    private static readonly EntProtoId Lamp = "Poweredlight";
    private static readonly EntProtoId Wrench = "Wrench";
    private static readonly EntProtoId Gun = "WeaponPistolMk58";
    private static readonly EntProtoId Helm = "ComputerShuttle";
    private static readonly (EntProtoId Thing, int X, int Y)[] Furniture =
    [
        (Lamp, 4, 4),
        (Lamp, 11, 11),
        (Wrench, 7, 8),
        (Wrench, 9, 9),
        (Helm, 5, 9),
        ("AirlockGlass", 8, 10),
        ("VendingMachineCola", 10, 8),
        ("GasVentPump", 6, 6),
        ("APCBasic", 9, 7),
        ("SMESBasic", 12, 8),
    ];

    [Test]
    public async Task FluidsRememberDisease()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var diseases = entMan.System<DiseaseSystem>();
        var fluids = entMan.System<TechnovoidBodyFluidsSystem>();
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity(Human, testMap.GridCoords);
            var healthy = Draw(entMan, human, testMap.GridCoords);
            Assert.That(diseases.TryInfect(human, Illness, true), Is.True);
            var sick = Draw(entMan, human, testMap.GridCoords);
            Assert.That(fluids.Spill(human, fluids.GetFluids(human)?.Urine, 10), Is.True);
            Assert.That(diseases.Cure(human), Is.EqualTo(1));
            var cured = Draw(entMan, human, testMap.GridCoords);

            var puddles = entMan.AllEntities<PuddleComponent>().ToArray();
            Assert.That(puddles, Has.Length.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(Read(diseases, healthy), Is.Empty);
                Assert.That(Read(diseases, sick), Is.EqualTo(new[] { Illness }));
                Assert.That(Read(diseases, cured), Is.Empty);
                Assert.That(Read(diseases, puddles[0].Owner), Is.EqualTo(new[] { Illness }));
                Assert.That(diseases.TryGetFluid(entMan.SpawnEntity(Beaker, testMap.GridCoords), out _), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DiagnoserReadsBlood()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var diseases = entMan.System<DiseaseSystem>();
        var testMap = await pair.CreateTestMap();
        EntityUid human = default;
        EntityUid machine = default;
        EntityUid beaker = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity(Human, testMap.GridCoords);
            machine = entMan.SpawnEntity(Diagnoser, testMap.GridCoords);
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).NeedsPower = false;
            Assert.That(diseases.TryInfect(human, Illness, true), Is.True);
            beaker = Draw(entMan, human, testMap.GridCoords);
        });

        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            var used = new InteractUsingEvent(human, beaker, machine, testMap.GridCoords);
            entMan.EventBus.RaiseLocalEvent(machine, used);
            Assert.That(used.Handled, Is.True);
            Assert.That(entMan.GetComponent<TechnovoidDiagnoserComponent>(machine).ReadyAt, Is.Not.Null);
        });

        await pair.RunSeconds(23);
        await server.WaitAssertion(() =>
        {
            var name = server.ProtoMan.Index<TechnovoidDiseasePrototype>(Illness).LocalizedName;
            var sheets = entMan.AllEntities<PaperComponent>().Select(sheet => sheet.Comp.Content).ToArray();
            Assert.That(sheets, Has.Some.Contains(name));
            Assert.That(entMan.AllEntities<TechnovoidAmpouleComponent>().Any(ampoule => ampoule.Comp.Sample?.Disease == Illness), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CupTakesUrine()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var diseases = entMan.System<DiseaseSystem>();
        var testMap = await pair.CreateTestMap();
        EntityUid human = default;
        EntityUid beaker = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity(Human, testMap.GridCoords);
            beaker = entMan.SpawnEntity(Beaker, testMap.GridCoords);
            entMan.EnsureComponent<TechnovoidBladderComponent>(human).Fill = TechnovoidBladderComponent.Capacity;
            Assert.That(diseases.TryInfect(human, Illness, true), Is.True);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var text = Loc.GetString("technovoid-relieve-verb-cup");
            var verb = entMan.System<SharedVerbSystem>().GetLocalVerbs(beaker, human, typeof(Verb)).FirstOrDefault(found => found.Text == text);
            Assert.That(verb, Is.Not.Null);
            verb.Act?.Invoke();
        });

        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(Read(diseases, beaker), Is.EqualTo(new[] { Illness }));
            Assert.That(entMan.GetComponent<TechnovoidBladderComponent>(human).Fill, Is.LessThan(TechnovoidBladderComponent.Least));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryStrainSpreads()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);

        await server.WaitAssertion(() =>
        {
            foreach (var strain in server.ProtoMan.EnumeratePrototypes<TechnovoidStrainPrototype>())
            {
                Assert.That(strains.TrySeed(ship, strain.ID, null, true, "test", DiseaseStage.Peak), Is.Null, strain.ID);
                var colony = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single();
                Assert.That(colony.Cells, Has.Count.GreaterThan(colony.Cap / 2), strain.ID);
                Assert.That(strains.Clear(ship), Is.True);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrainHidesUnderTiles()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            var grid = entMan.GetComponent<MapGridComponent>(ship);
            for (var x = 0; x < Deck; x++)
            {
                for (var y = 0; y < Deck; y++)
                    Lay(new Vector2i(x, y), "FloorSteel");
            }

            Assert.That(strains.TrySeed(ship, "TechnovoidStrainInk", null, true, "test", DiseaseStage.Onset), Is.Null);
            var colony = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single();
            Assert.That(colony.Cells.Values.All(cell => IsHidden(cell.Uid)), Is.True);
            Assert.That(IsHidden(colony.Source!.Value), Is.True);

            var (spot, opened) = colony.Cells.First();
            Lay(spot, "Plating");
            Assert.That(colony.Cells.ContainsKey(spot), Is.True);
            Assert.That(IsHidden(opened.Uid), Is.False);
            Lay(spot, "Lattice");
            Assert.That(colony.Cells.ContainsKey(spot), Is.False);

            void Lay(Vector2i at, string tile) => maps.SetTile(ship, grid, at, new Tile(tiles[tile].TileId));
            bool IsHidden(EntityUid uid) => entMan.GetComponent<SubFloorHideComponent>(uid).IsUnderCover;
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrainSeepsThroughTiles()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        StrainColony colony = default;
        var before = 0;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            var grid = entMan.GetComponent<MapGridComponent>(ship);
            for (var x = 0; x < Deck; x++)
            {
                for (var y = 0; y < Deck; y++)
                    maps.SetTile(ship, grid, new Vector2i(x, y), new Tile(tiles["FloorSteel"].TileId));
            }

            Assert.That(strains.TrySeed(ship, "TechnovoidStrainHelm", null, true, "test", DiseaseStage.Peak), Is.Null);
            colony = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single();
            Assert.That(colony.Cells.Values.All(cell => cell.Surface <= 0f && entMan.HasComponent<SubFloorHideComponent>(cell.Uid)), Is.True);
            Assert.That(strains.Clear(ship), Is.True);

            Assert.That(strains.TrySeed(ship, "TechnovoidStrainMycelium", null, true, "test", DiseaseStage.Peak), Is.Null);
            colony = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single();
            before = colony.Cells.Count;
            Assert.Multiple(() =>
            {
                Assert.That(colony.Cells.Values.Count(cell => cell.Surface > 0f), Is.GreaterThan(2));
                Assert.That(colony.Cells.Values.Any(cell => cell.Surface <= 0f), Is.True);
                Assert.That(colony.Cells.Values.All(cell => cell.Surface > 0f != entMan.HasComponent<SubFloorHideComponent>(cell.Uid)), Is.True);
            });

            foreach (var cell in colony.Cells.Values)
                cell.Fire = 9f;
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(colony.Cells, Has.Count.InRange(1, before * 3 / 4));
            Assert.That(colony.Cells.Values.All(cell => cell.Surface <= 0f && cell.Fire <= 0f), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VacuumBoilsBlood()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);

        foreach (var (strain, stains) in new[] { ("TechnovoidStrainBlood", true), ("TechnovoidStrainGills", false) })
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(strains.TrySeed(ship, strain, null, true, "test", DiseaseStage.Growth), Is.Null);
                foreach (var cell in entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single().Cells.Values)
                    cell.Parch = 0.99f;
            });

            await pair.RunSeconds(5);
            await server.WaitAssertion(() =>
            {
                var left = entMan.AllEntities<TechnovoidBlightComponent>().Select(ent => ent.Comp).ToArray();
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<TechnovoidStrainGridComponent>(ship), Is.False, strain);
                    Assert.That(left.Where(blight => blight.Strain == strain).All(blight => blight.Stale), Is.True, strain);
                    Assert.That(left.Any(blight => blight.Strain == strain), Is.EqualTo(stains), strain);
                });
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HelmsmanHuntsRocks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        EntityUid helm = default;
        EntityUid rock = default;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            var deck = entMan.GetComponent<MapGridComponent>(ship);
            var tile = maps.GetTileRef(ship, deck, Vector2i.Zero).Tile;
            var made = maps.CreateGridEntity(entMan.GetComponent<TransformComponent>(ship).MapID);
            rock = made.Owner;
            for (var x = 0; x < Deck; x++)
            {
                for (var y = 0; y < Deck; y++)
                    maps.SetTile(made.Owner, made.Comp, new Vector2i(x, y), tile);
            }

            entMan.System<SharedTransformSystem>().SetWorldPosition(rock, new Vector2(90f, 0f));
            helm = Put(entMan, ship, Helm, Deck / 2, CableRow + 1);
            entMan.GetComponent<ApcPowerReceiverComponent>(helm).NeedsPower = false;
            Assert.That(strains.TrySeed(ship, "TechnovoidStrainHelm", new Vector2i(Deck / 2, CableRow), true, "test", DiseaseStage.Peak), Is.Null);
            entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single().NextDeed = TimeSpan.FromTicks(1);
        });

        await pair.RunSeconds(9);
        await server.WaitAssertion(() =>
        {
            var possessed = entMan.GetComponent<TechnovoidPossessedHelmComponent>(helm);
            Assert.That(possessed.Prey, Is.EqualTo(rock));
            possessed.Move = HelmMove.Ram;
            var steer = new GetShuttleInputsEvent(0f, ship);
            entMan.EventBus.RaiseLocalEvent(helm, ref steer);
            Assert.That(steer.Input, Is.Not.Null);
            Assert.That(steer.Input.Value.Strafe.X, Is.GreaterThan(0.5f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StaticFollowsCable()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(strains.TrySeed(ship, "TechnovoidStrainNoise", null, true, "test", DiseaseStage.Onset), Is.Null);
            var cells = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single().Cells;
            Assert.That(cells.Keys.Count(spot => spot.Y == CableRow), Is.GreaterThan(cells.Count / 3));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryStrainActsAndLeavesClean()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        await server.WaitPost(() =>
        {
            foreach (var (thing, x, y) in Furniture)
                Put(entMan, ship, thing, x, y);

            Put(entMan, ship, Human, 8, 7);
        });

        foreach (var strain in server.ProtoMan.EnumeratePrototypes<TechnovoidStrainPrototype>().ToArray())
        {
            await server.WaitAssertion(() => Assert.That(strains.TrySeed(ship, strain.ID, null, true, "test", DiseaseStage.Peak), Is.Null, strain.ID));
            await pair.RunSeconds(9);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.TryGetComponent(ship, out TechnovoidSickShipComponent sick), Is.True, strain.ID);
                Assert.Multiple(() =>
                {
                    Assert.That(sick.Strain.Id, Is.EqualTo(strain.ID));
                    Assert.That(sick.Force, Is.GreaterThan(0), strain.ID);
                    Assert.That(sick.Spots, Is.Not.Empty, strain.ID);
                });
                Assert.That(strains.Clear(ship), Is.True);
            });
            await pair.RunTicksSync(3);
            await server.WaitAssertion(() => Assert.That(entMan.HasComponent<TechnovoidSickShipComponent>(ship), Is.False, strain.ID));
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MothGivesLightBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        var lamps = new List<EntityUid>();
        int Lit() => lamps.Count(lamp => entMan.GetComponent<PoweredLightComponent>(lamp).On);

        await server.WaitAssertion(() =>
        {
            for (var x = 1; x < Deck; x += 5)
            {
                for (var y = 1; y < Deck; y += 5)
                    lamps.Add(Put(entMan, ship, Lamp, x, y));
            }

            Assert.That(Lit(), Is.EqualTo(lamps.Count));
            Assert.That(strains.TrySeed(ship, "TechnovoidStrainMoth", null, true, "test", DiseaseStage.Peak), Is.Null);
        });

        for (var i = 0; i < 40 && Lit() == lamps.Count; i++)
            await pair.RunSeconds(4);

        await pair.RunSeconds(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(Lit(), Is.LessThan(lamps.Count).And.GreaterThanOrEqualTo(lamps.Count / 3));
            Assert.That(strains.Clear(ship), Is.True);
            Assert.That(Lit(), Is.EqualTo(lamps.Count));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChangelingGivesThingsBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        var wrenches = new List<EntityUid>();
        int Fakes() => entMan.AllEntities<TechnovoidChangelingComponent>().Count();

        await server.WaitAssertion(() =>
        {
            for (var x = 0; x < Deck; x += 2)
            {
                for (var y = 0; y < Deck; y += 2)
                    wrenches.Add(Put(entMan, ship, Wrench, x, y));
            }

            Assert.That(strains.TrySeed(ship, "TechnovoidStrainSwap", null, true, "test", DiseaseStage.Peak), Is.Null);
        });

        for (var i = 0; i < 90 && Fakes() < 2; i++)
            await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(Fakes(), Is.GreaterThan(1));
            entMan.DeleteEntity(entMan.AllEntities<TechnovoidChangelingComponent>().First().Owner);
            Assert.That(strains.Clear(ship), Is.True);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Fakes(), Is.Zero);
            Assert.That(wrenches.All(wrench => entMan.EntityExists(wrench) && entMan.GetComponent<TransformComponent>(wrench).ParentUid == ship), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BloodMeltsForgottenThings()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        var spot = new Vector2i(Deck / 2, Deck / 2);
        EntityUid wrench = default;
        EntityUid gun = default;
        StrainColony colony = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(strains.TrySeed(ship, "TechnovoidStrainBlood", spot, true, "test", DiseaseStage.Peak), Is.Null);
            colony = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single();
            wrench = Put(entMan, ship, Wrench, spot.X, spot.Y);
            gun = Put(entMan, ship, Gun, spot.X, spot.Y);
        });

        await pair.RunSeconds(9);
        await server.WaitAssertion(() =>
        {
            Assert.That(colony.Soaked.Keys, Is.EqualTo(new[] { wrench }));
            colony.Soaked[wrench] = TimeSpan.FromMinutes(-10);
        });

        await pair.RunSeconds(9);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(wrench), Is.False);
            Assert.That(entMan.EntityExists(gun), Is.True);
            Assert.That(entMan.AllEntities<PuddleComponent>(), Is.Not.Empty);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HelmsmanLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var strains = entMan.System<StrainSystem>();
        var ship = await Build(pair);
        EntityUid helm = default;
        StrainColony colony = default;

        await server.WaitAssertion(() =>
        {
            helm = Put(entMan, ship, Helm, Deck / 2, CableRow + 1);
            entMan.GetComponent<ApcPowerReceiverComponent>(helm).NeedsPower = false;
            Assert.That(strains.TrySeed(ship, "TechnovoidStrainHelm", new Vector2i(Deck / 2, CableRow), true, "test", DiseaseStage.Peak), Is.Null);
            colony = entMan.GetComponent<TechnovoidStrainGridComponent>(ship).Colonies.Single();
            colony.NextDeed = TimeSpan.FromTicks(1);
        });

        await pair.RunSeconds(9);
        await server.WaitAssertion(() =>
        {
            Assert.That(colony.Helm, Is.EqualTo(helm));
            var steer = new GetShuttleInputsEvent(0f, ship);
            entMan.EventBus.RaiseLocalEvent(helm, ref steer);
            Assert.Multiple(() =>
            {
                Assert.That(steer.GotInput, Is.True);
                Assert.That(entMan.HasComponent<TechnovoidTakenShuttleComponent>(ship), Is.True);
                Assert.That(entMan.GetComponent<TechnovoidSickShipComponent>(ship).Taken, Is.True);
            });
        });

        await pair.RunSeconds(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(colony.Helm, Is.Null);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<TechnovoidPossessedHelmComponent>(helm), Is.False);
                Assert.That(entMan.HasComponent<TechnovoidTakenShuttleComponent>(ship), Is.False);
                Assert.That(entMan.GetComponent<TechnovoidSickShipComponent>(ship).Taken, Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScreensGetWell()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        PowerMonitoringWindow window = default!;
        SickScreen screen = default!;
        string[] before = [];

        await client.WaitPost(() =>
        {
            window = new PowerMonitoringWindow();
            window.Open();
            before = Describe(window);
            screen = new SickScreen(window, EntityUid.Invalid);
        });

        foreach (var look in Enum.GetValues<StrainLook>())
        {
            var changed = false;
            for (var beat = 0; beat < 200; beat += 9)
            {
                var sick = new ScreenSickness(look, 1f, Color.Red, beat, look == StrainLook.Helm, 900);
                await client.WaitPost(() =>
                {
                    screen.Spoil(sick, EntityUid.Invalid, new Box2(0f, 0f, Deck, Deck), new List<Vector2i> { new(1, 1), new(2, 1) });
                    new SickGlass().Make(sick, new Vector2i(1120, 750));
                    changed |= !Describe(window).SequenceEqual(before);
                });
                await pair.RunTicksSync(1);
            }

            await client.WaitAssertion(() =>
            {
                screen.Heal();
                Assert.That(changed || look is not (StrainLook.Helm or StrainLook.Blood or StrainLook.Noise or StrainLook.Swap or StrainLook.Gills), Is.True, look.ToString());
                Assert.That(Describe(window), Is.EqualTo(before), look.ToString());
            });
        }

        await client.WaitPost(window.Close);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SickScreensFit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var flight = typeof(SickScreen).GetMethod("SpoilFlight", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var faults = new List<string>();
        foreach (var helm in new[] { false, true })
        {
            BaseWindow window = default!;
            SickScreen screen = default!;
            await client.WaitPost(() =>
            {
                window = helm ? new ShuttleConsoleWindow() : new PowerMonitoringWindow();
                window.Open();
                if (window is PowerMonitoringWindow power)
                {
                    var line = new PowerMonitoringWindowEntry(new PowerMonitoringConsoleEntry(NetEntity.Invalid, PowerMonitoringConsoleGroup.Generator, 200000d));
                    line.Button.NameLocalized.Text = "ДГ";
                    power.FindControl<BoxContainer>("SourcesList").AddChild(line);
                }

                screen = new SickScreen(window, EntityUid.Invalid);
            });

            foreach (var scale in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                HashSet<string> usual = new();
                await client.WaitPost(() => client.CfgMan.SetCVar(CVars.DisplayUIScale, scale));
                await pair.RunTicksSync(3);
                await client.WaitPost(() => usual = Overflows(window).Select(fault => fault.Where).ToHashSet());

                foreach (var look in Enum.GetValues<StrainLook>())
                {
                    for (var beat = 33; beat < 140; beat += 34)
                    {
                        var sick = new ScreenSickness(look, 1f, Color.Red, beat, look == StrainLook.Helm, 123456);
                        await client.WaitPost(() =>
                        {
                            screen.Spoil(sick, EntityUid.Invalid, new Box2(0f, 0f, Deck, Deck), new List<Vector2i> { new(1, 1) });
                            flight.Invoke(screen, null);
                        });
                        await pair.RunTicksSync(2);
                        await client.WaitPost(() => faults.AddRange(Overflows(window).Where(fault => !usual.Contains(fault.Where)).Select(fault => $"{window.GetType().Name} x{scale} {look} {beat}: {fault.Where} {fault.What}")));
                    }
                }

                await client.WaitPost(screen.Heal);
            }

            await client.WaitPost(window.Close);
        }

        Assert.That(faults, Is.Empty, string.Join('\n', faults.Take(60)));
        await pair.CleanReturnAsync();
    }

    private static IEnumerable<(string Where, string What)> Overflows(Control window)
    {
        var left = new Queue<(Control Control, string Where)>();
        left.Enqueue((window, string.Empty));
        while (left.TryDequeue(out var next))
        {
            var (control, where) = next;
            var number = 0;
            foreach (var child in control.Children)
            {
                if (child.Visible)
                    left.Enqueue((child, $"{where}/{number}{child.GetType().Name}"));

                number++;
            }

            if (control.Parent is { } parent and not ScrollContainer && control != window && parent != window
                && (control.Position.X < -1f || control.Position.Y < -1f || control.Position.X + control.Size.X > parent.Size.X + 1f || control.Position.Y + control.Size.Y > parent.Size.Y + 1f))
            {
                yield return (where, $"{control.Position} {control.Size} в {parent.Size}");
            }

            if (control is not Label label || string.IsNullOrEmpty(label.Text))
                continue;

            var clip = label.ClipText;
            label.ClipText = false;
            label.Measure(new Vector2(float.PositiveInfinity));
            var want = label.DesiredSize;
            label.ClipText = clip;
            if (want.X > label.Size.X + label.Margin.Left + label.Margin.Right + 1f)
                yield return (where, $"\"{label.Text}\" просит {want}, дали {label.Size}");
        }
    }

    private static string[] Describe(PowerMonitoringWindow window)
    {
        var tabs = window.FindControl<TabContainer>("MasterTabContainer");
        var words = new List<string>();
        var left = new Queue<Control>();
        left.Enqueue(window);
        while (left.TryDequeue(out var control))
        {
            if (control is SickVeil or SickRow)
                continue;

            words.Add(control switch
            {
                Label label => $"{label.Text} {label.FontColorOverride}",
                CheckBox check => check.Pressed.ToString(),
                _ => control.Margin.ToString(),
            });
            foreach (var child in control.Children)
                left.Enqueue(child);
        }

        for (var i = 0; i < tabs.ChildCount; i++)
            words.Add(tabs.GetActualTabTitle(i));

        return words.ToArray();
    }

    private static EntityUid Put(IEntityManager entMan, EntityUid ship, EntProtoId thing, int x, int y)
    {
        return entMan.SpawnEntity(thing, entMan.System<SharedMapSystem>().GridTileToLocal(ship, entMan.GetComponent<MapGridComponent>(ship), new Vector2i(x, y)));
    }

    private static async Task<EntityUid> Build(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var testMap = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < Deck; x++)
            {
                for (var y = 0; y < Deck; y++)
                    maps.SetTile(testMap.Grid.Owner, testMap.Grid.Comp, new Vector2i(x, y), testMap.Tile.Tile);

                entMan.SpawnEntity(Cable, maps.GridTileToLocal(testMap.Grid.Owner, testMap.Grid.Comp, new Vector2i(x, CableRow)));
            }
        });

        return testMap.Grid.Owner;
    }

    private static EntityUid Draw(IEntityManager entMan, EntityUid human, EntityCoordinates coords)
    {
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var blood = entMan.GetComponent<BloodstreamComponent>(human);
        Assert.That(solutions.TryGetSolution(human, blood.BloodSolutionName, out var vein, out _), Is.True);
        var beaker = entMan.SpawnEntity(Beaker, coords);
        Assert.That(solutions.TryGetRefillableSolution(beaker, out var glass, out _), Is.True);
        Assert.That(solutions.TryAddSolution(glass.Value, solutions.SplitSolution(vein.Value, 5)), Is.True);
        return beaker;
    }

    private static string[] Read(DiseaseSystem diseases, EntityUid uid)
    {
        Assert.That(diseases.TryGetFluid(uid, out var probe), Is.True);
        return probe.Samples.Select(sample => sample.Disease).ToArray();
    }
}
