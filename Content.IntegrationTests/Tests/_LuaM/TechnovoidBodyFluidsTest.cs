using System.Linq;
using Content.Server._Technovoid.BodyFluids;
using Content.Shared._Technovoid.BodyFluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._LuaM;

[TestFixture]
public sealed class TechnovoidBodyFluidsTest
{
    private static readonly string[] Dry = ["IPC", "Skeleton", "Cyborg", "Gingerbread"];
    private static readonly EntProtoId Human = "MobHuman";

    [Test]
    public async Task EverySpeciesHasFluidsAndTheySpill()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var fluids = entMan.System<TechnovoidBodyFluidsSystem>();
        var testMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var covered = server.ProtoMan.EnumeratePrototypes<TechnovoidBodyFluidsPrototype>()
                .SelectMany(f => f.Species)
                .Select(s => s.Id)
                .ToArray();
            var species = server.ProtoMan.EnumeratePrototypes<SpeciesPrototype>()
                .Where(s => s.RoundStart)
                .Select(s => s.ID)
                .Except(Dry);

            Assert.That(covered, Is.Unique);
            Assert.That(species.Except(covered), Is.Empty);

            var human = entMan.SpawnEntity(Human, testMap.GridCoords);
            var puddles = entMan.Count<PuddleComponent>();
            Assert.That(fluids.Spill(human, fluids.GetFluids(human)?.Urine, 10), Is.True);
            Assert.That(entMan.Count<PuddleComponent>(), Is.EqualTo(puddles + 1));
            entMan.DeleteEntity(human);
        });

        await pair.CleanReturnAsync();
    }
}
