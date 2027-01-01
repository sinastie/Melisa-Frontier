using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._Technovoid.BodyFluids;
using Content.Server._Technovoid.Diseases;
using Content.Server.Body.Components;
using Content.Server.Power.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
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

        await pair.RunTicksSync(10);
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
