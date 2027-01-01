using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Body.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.GameTicking;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem
{
    private readonly Dictionary<int, List<DiseaseSample>> _germs = new();

    public bool TryGetFluid(EntityUid uid, [NotNullWhen(true)] out FluidProbe? probe)
    {
        foreach (var (_, solution) in _solutions.EnumerateSolutions(uid))
        {
            var names = new List<string>();
            var samples = new List<DiseaseSample>();
            foreach (var (reagent, _) in solution.Comp.Solution.Contents)
            {
                if (reagent.Data == null || !reagent.Data.Any(data => data is DnaData))
                    continue;

                if (_prototypes.TryIndex(reagent.Prototype, out var fluid) && !names.Contains(fluid.LocalizedName))
                    names.Add(fluid.LocalizedName);

                foreach (var germ in reagent.Data.OfType<TechnovoidGermData>())
                    Collect(germ, samples);
            }

            if (names.Count == 0)
                continue;

            probe = new FluidProbe(solution, string.Join(", ", names), samples);
            return true;
        }

        probe = null;
        return false;
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _germs.Clear();
    }

    private void Collect(TechnovoidGermData germ, List<DiseaseSample> samples)
    {
        if (!_germs.TryGetValue(germ.Germ, out var found))
            return;

        foreach (var sample in found)
        {
            if (!samples.Any(known => known.Disease == sample.Disease && known.Strain == sample.Strain))
                samples.Add(sample);
        }
    }

    private void Stain(Entity<TechnovoidDiseaseCarrierComponent> ent)
    {
        ent.Comp.Germ = null;
        if (ent.Comp.Diseases.Count > 0)
        {
            var germ = _random.Next();
            _germs[germ] = TakeSamples(ent);
            ent.Comp.Germ = germ;
        }

        if (!TryComp<BloodstreamComponent>(ent, out var blood)
            || !_solutions.ResolveSolution(ent.Owner, blood.BloodSolutionName, ref blood.BloodSolution, out var solution))
        {
            return;
        }

        var amount = solution.RemoveReagent(blood.BloodReagent, solution.Volume, ignoreReagentData: true);
        if (amount > 0)
            _solutions.TryAddReagent(blood.BloodSolution.Value, blood.BloodReagent, amount, null, _bloodstream.GetEntityBloodData(ent));
    }
}

public sealed record FluidProbe(Entity<SolutionComponent> Solution, string Name, List<DiseaseSample> Samples);
