using System.Linq;
using System.Text;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseLabSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DiseaseSystem _diseases = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StrainSystem _strains = default!;

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidSwabComponent, AfterInteractEvent>(OnSwab);
        SubscribeLocalEvent<TechnovoidSwabComponent, DiseaseSwabDoAfterEvent>(OnSwabbed);
        SubscribeLocalEvent<TechnovoidSwabComponent, ExaminedEvent>(OnSwabExamined);
        SubscribeLocalEvent<TechnovoidAmpouleComponent, AfterInteractEvent>(OnAmpoule);
        SubscribeLocalEvent<TechnovoidAmpouleComponent, DiseaseJabDoAfterEvent>(OnAmpouleUsed);
        SubscribeLocalEvent<TechnovoidVaccineComponent, AfterInteractEvent>(OnVaccine);
        SubscribeLocalEvent<TechnovoidVaccineComponent, DiseaseJabDoAfterEvent>(OnVaccinated);
        SubscribeLocalEvent<TechnovoidVaccineComponent, ExaminedEvent>(OnVaccineExamined);
        SubscribeLocalEvent<TechnovoidDiagnoserComponent, InteractUsingEvent>(OnDiagnoser);
        SubscribeLocalEvent<TechnovoidVaccinatorComponent, InteractUsingEvent>(OnVaccinator);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Step;
        var diagnosers = EntityQueryEnumerator<TechnovoidDiagnoserComponent>();
        while (diagnosers.MoveNext(out var uid, out var diagnoser))
        {
            if (diagnoser.ReadyAt is not { } ready)
                continue;

            if (!_power.IsPowered(uid))
                diagnoser.ReadyAt = ready + Step;
            else if (now >= ready)
                Print((uid, diagnoser));
        }

        var vaccinators = EntityQueryEnumerator<TechnovoidVaccinatorComponent>();
        while (vaccinators.MoveNext(out var uid, out var vaccinator))
        {
            if (vaccinator.ReadyAt is not { } ready)
                continue;

            if (!_power.IsPowered(uid))
                vaccinator.ReadyAt = ready + Step;
            else if (now >= ready)
                Brew((uid, vaccinator));
        }
    }

    public DiseaseSample? GetSample(Entity<TechnovoidAmpouleComponent> ent)
    {
        if (ent.Comp.Sample == null && ent.Comp.Disease is { } id && _diseases.TryGet(id, out var proto))
            ent.Comp.Sample = _diseases.MakeSample(proto);

        return ent.Comp.Sample;
    }

    private void OnSwab(Entity<TechnovoidSwabComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !CanSwab(target))
            return;

        args.Handled = true;
        if (ent.Comp.Used)
        {
            _popup.PopupEntity(Loc.GetString("technovoid-swab-dirty"), ent, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay, new DiseaseSwabDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnSwabbed(Entity<TechnovoidSwabComponent> ent, ref DiseaseSwabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Used || args.Args.Target is not { } target)
            return;

        args.Handled = true;
        ent.Comp.Used = true;
        if (_strains.TryGetSickness(target, out var sickness) && _diseases.TryGet(sickness, out var proto))
            ent.Comp.Samples.Add(_diseases.MakeSample(proto));
        else if (_diseases.IsCarrier(target))
            ent.Comp.Samples.AddRange(_diseases.TakeSamples(target));
        else if (_diseases.TryGetFluid(target, out var probe))
            ent.Comp.Samples.AddRange(probe.Samples);

        _popup.PopupEntity(Loc.GetString("technovoid-swab-taken", ("target", Identity.Entity(target, EntityManager))), args.User, args.User);
    }

    private bool CanSwab(EntityUid target)
    {
        return _diseases.IsCarrier(target) || HasComp<TechnovoidBlightComponent>(target) || _diseases.TryGetFluid(target, out _);
    }

    private void OnSwabExamined(Entity<TechnovoidSwabComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ent.Comp.Used)
            args.PushMarkup(Loc.GetString("technovoid-swab-used"));
    }

    private void OnAmpoule(Entity<TechnovoidAmpouleComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !_diseases.IsCarrier(target))
            return;

        args.Handled = true;
        if (GetSample(ent) is not { } sample || !_diseases.TryGet(sample.Disease, out var proto) || !proto.Beneficial)
        {
            _popup.PopupEntity(Loc.GetString("technovoid-ampoule-refuse"), ent, args.User, PopupType.Medium);
            return;
        }

        Jab(ent, args.User, target, ent.Comp.Delay);
    }

    private void OnAmpouleUsed(Entity<TechnovoidAmpouleComponent> ent, ref DiseaseJabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Args.Target is not { } target || GetSample(ent) is not { } sample)
            return;

        args.Handled = true;
        if (_diseases.TryInfect(target, sample) == null)
        {
            _popup.PopupEntity(Loc.GetString("technovoid-jab-failed"), target, args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("technovoid-jab-done"), target, args.User);
        QueueDel(ent);
    }

    private void OnVaccine(Entity<TechnovoidVaccineComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !_diseases.IsCarrier(target))
            return;

        args.Handled = true;
        Jab(ent, args.User, target, ent.Comp.Delay);
    }

    private void OnVaccinated(Entity<TechnovoidVaccineComponent> ent, ref DiseaseJabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Args.Target is not { } target || ent.Comp.Sample is not { } sample)
            return;

        args.Handled = true;
        if (!_diseases.Vaccinate(target, sample.Disease, sample.Strain))
        {
            _popup.PopupEntity(Loc.GetString("technovoid-vaccine-known"), target, args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("technovoid-jab-done"), target, args.User);
        QueueDel(ent);
    }

    private void OnVaccineExamined(Entity<TechnovoidVaccineComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ent.Comp.Sample is { } sample && _diseases.TryGet(sample.Disease, out var proto) && Knows(args.Examiner, proto))
            args.PushMarkup(Loc.GetString("technovoid-vaccine-label", ("name", proto.LocalizedName), ("strain", sample.Strain)));
    }

    private void Jab(EntityUid item, EntityUid user, EntityUid target, TimeSpan delay)
    {
        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, delay, new DiseaseJabDoAfterEvent(), item, target, item)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        if (started && user != target)
            _popup.PopupEntity(Loc.GetString("technovoid-jab-coming", ("user", Identity.Entity(user, EntityManager))), target, target, PopupType.Medium);
    }

    private void OnDiagnoser(Entity<TechnovoidDiagnoserComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<TechnovoidSwabComponent>(args.Used, out var swab))
        {
            args.Handled = true;
            if (!swab.Used)
            {
                _popup.PopupEntity(Loc.GetString("technovoid-lab-empty-swab"), ent, args.User);
                return;
            }

            if (Analyze(ent, args.User, Loc.GetString("technovoid-report-swab"), swab.Samples))
                QueueDel(args.Used);

            return;
        }

        if (_diseases.TryGetFluid(args.Used, out var probe))
        {
            args.Handled = true;
            if (Analyze(ent, args.User, probe.Name, probe.Samples))
                _solutions.SplitSolution(probe.Solution, ent.Comp.Portion);

            return;
        }

        if (!HasComp<InjectorComponent>(args.Used) && !HasComp<DrainableSolutionComponent>(args.Used))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("technovoid-lab-no-fluid"), ent, args.User);
    }

    private bool Analyze(Entity<TechnovoidDiagnoserComponent> ent, EntityUid user, string source, List<DiseaseSample> samples)
    {
        if (!CanStart(ent, user, ent.Comp.ReadyAt))
            return false;

        ent.Comp.Samples.Clear();
        ent.Comp.Samples.AddRange(samples);
        ent.Comp.Source = source;
        ent.Comp.Open = _diseases.AllowsAdult(user);
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Time;
        Start(ent, "technovoid-lab-started");
        return true;
    }

    private void OnVaccinator(Entity<TechnovoidVaccinatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<TechnovoidAmpouleComponent>(args.Used, out var ampoule))
            return;

        args.Handled = true;
        if (GetSample((args.Used, ampoule)) is not { } sample || sample.Kind == DiseaseKind.Cells)
        {
            _popup.PopupEntity(Loc.GetString("technovoid-lab-no-vaccine"), ent, args.User);
            return;
        }

        if (!CanStart(ent, args.User, ent.Comp.ReadyAt))
            return;

        ent.Comp.Sample = sample;
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Time;
        QueueDel(args.Used);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        Start(ent, "technovoid-lab-brewing");
    }

    private bool CanStart(EntityUid uid, EntityUid user, TimeSpan? ready)
    {
        if (ready != null)
        {
            _popup.PopupEntity(Loc.GetString("technovoid-lab-busy"), uid, user);
            return false;
        }

        if (_power.IsPowered(uid))
            return true;

        _popup.PopupEntity(Loc.GetString("technovoid-lab-no-power"), uid, user);
        return false;
    }

    private void Start(EntityUid uid, string key)
    {
        _appearance.SetData(uid, DiseaseMachineVisuals.Running, true);
        _popup.PopupEntity(Loc.GetString(key), uid);
    }

    private void Brew(Entity<TechnovoidVaccinatorComponent> ent)
    {
        ent.Comp.ReadyAt = null;
        _appearance.SetData(ent, DiseaseMachineVisuals.Running, false);
        if (ent.Comp.Sample is not { } sample)
            return;

        ent.Comp.Sample = null;
        for (var i = 0; i < ent.Comp.Doses; i++)
        {
            var dose = Spawn(ent.Comp.Vaccine, Transform(ent).Coordinates);
            EnsureComp<TechnovoidVaccineComponent>(dose).Sample = sample;
        }
    }

    private void Print(Entity<TechnovoidDiagnoserComponent> ent)
    {
        ent.Comp.ReadyAt = null;
        _appearance.SetData(ent, DiseaseMachineVisuals.Running, false);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        var coords = Transform(ent).Coordinates;
        var text = new StringBuilder();
        text.AppendLine(Loc.GetString("technovoid-report-head", ("number", _random.Next(100, 999))));
        text.AppendLine(Loc.GetString("technovoid-report-source", ("source", ent.Comp.Source)));
        if (ent.Comp.Samples.Count == 0)
        {
            text.AppendLine();
            text.AppendLine(Loc.GetString("technovoid-report-clean"));
        }

        foreach (var sample in ent.Comp.Samples)
        {
            if (!_diseases.TryGet(sample.Disease, out var proto))
                continue;

            text.AppendLine();
            if ((proto.Adult || proto.Dark) && !ent.Comp.Open)
            {
                text.AppendLine(Loc.GetString("technovoid-report-closed", ("kind", KindName(sample.Kind)), ("drug", DrugName(sample.Kind))));
                continue;
            }

            Describe(text, proto, sample);
            if (sample.Kind == DiseaseKind.Cells)
                continue;

            var ampoule = Spawn(proto.Ampoule, coords);
            if (TryComp<TechnovoidAmpouleComponent>(ampoule, out var filled))
                filled.Sample = sample;
            if (proto.Look is { } look)
                Dress(ampoule, proto, look);
        }

        ent.Comp.Samples.Clear();
        var paper = Spawn(ent.Comp.Paper, coords);
        if (TryComp<PaperComponent>(paper, out var sheet))
            _paper.SetContent((paper, sheet), text.ToString().TrimEnd());
    }

    private void Dress(EntityUid ampoule, TechnovoidDiseasePrototype proto, AmpouleLook look)
    {
        var dress = EnsureComp<TechnovoidAmpouleLookComponent>(ampoule);
        dress.Fill = look.Fill;
        dress.One = look.One;
        dress.Two = look.Two;
        Dirty(ampoule, dress);
        _meta.SetEntityName(ampoule, Loc.GetString("technovoid-ampoule-own", ("name", proto.LocalizedName)));
        _meta.SetEntityDescription(ampoule, proto.Line("ampoule"));
    }

    private void Describe(StringBuilder text, TechnovoidDiseasePrototype proto, DiseaseSample sample)
    {
        text.AppendLine(Loc.GetString("technovoid-report-name", ("name", proto.LocalizedName)));
        text.AppendLine(Loc.GetString("technovoid-report-kind", ("kind", KindName(sample.Kind)), ("strain", sample.Strain)));
        if (proto.Ways.Count > 0)
            text.AppendLine(Loc.GetString("technovoid-report-ways", ("ways", string.Join(", ", proto.Ways.OrderBy(way => way).Select(WayName)))));

        text.AppendLine(Loc.GetString(proto.Stay ? "technovoid-report-stay" : "technovoid-report-time", ("hide", proto.Hide), ("all", proto.All)));
        text.AppendLine();
        for (var i = 1; i <= 4; i++)
            text.AppendLine(Loc.GetString("technovoid-report-stage", ("stage", i), ("text", proto.Line(i.ToString()))));

        text.AppendLine();
        text.AppendLine(Loc.GetString("technovoid-report-cure", ("text", proto.Line("cure"))));
    }

    private bool Knows(EntityUid user, TechnovoidDiseasePrototype proto)
    {
        return !proto.Adult && !proto.Dark || _diseases.AllowsAdult(user);
    }

    private string KindName(DiseaseKind kind)
    {
        return Loc.GetString($"technovoid-kind-{kind.ToString().ToLowerInvariant()}");
    }

    private string DrugName(DiseaseKind kind)
    {
        return Loc.GetString($"technovoid-kind-{kind.ToString().ToLowerInvariant()}-drug");
    }

    private string WayName(DiseaseWay way)
    {
        return Loc.GetString($"technovoid-way-{way.ToString().ToLowerInvariant()}");
    }
}
