using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class InfectorSystem : EntitySystem
{
    [Dependency] private DiseaseSystem _diseases = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StrainSystem _strains = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly EntProtoId Cloud = "TechnovoidDiseaseCloud";
    private const int LogLines = 30;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidInfectorComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<TechnovoidInfectorComponent, BeforeRangedInteractEvent>(OnUsed);
        Subs.BuiEvents<TechnovoidInfectorComponent>(InfectorUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<InfectorSetMessage>(OnSet);
        });
    }

    private bool IsAllowed(EntityUid user)
    {
        return _admin.HasAdminFlag(user, AdminFlags.Fun);
    }

    private void OnOpenAttempt(Entity<TechnovoidInfectorComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (IsAllowed(args.User))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("technovoid-infector-locked"), args.User, args.User);
    }

    private void OnOpened(Entity<TechnovoidInfectorComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (ent.Comp.Settings.Pick.Length == 0)
            ent.Comp.Settings.Pick = _diseases.GetAll().OrderBy(proto => proto.Group).ThenBy(proto => proto.Strain).First().ID;

        Refresh(ent);
    }

    private void OnSet(Entity<TechnovoidInfectorComponent> ent, ref InfectorSetMessage args)
    {
        if (!IsAllowed(args.Actor))
            return;

        var wanted = args.Settings;
        var known = wanted.Strain ? _prototypes.HasIndex<TechnovoidStrainPrototype>(wanted.Pick) : _diseases.TryGet(wanted.Pick, out _);
        if (!known || !Enum.IsDefined(wanted.Mode) || !Enum.IsDefined(wanted.Stage))
            return;

        ent.Comp.Settings = new InfectorSettings
        {
            Pick = wanted.Pick,
            Strain = wanted.Strain,
            Mode = wanted.Mode,
            Range = Math.Clamp(wanted.Range, (byte) 1, (byte) 5),
            Stage = wanted.Stage,
            Contagious = wanted.Contagious,
            Pierce = wanted.Pierce,
        };
        Refresh(ent);
    }

    private void OnUsed(Entity<TechnovoidInfectorComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || args.Target == ent.Owner)
            return;

        args.Handled = true;
        if (!IsAllowed(args.User))
        {
            _popup.PopupEntity(Loc.GetString("technovoid-infector-locked"), args.User, args.User);
            return;
        }

        var settings = ent.Comp.Settings;
        var line = settings.Mode == InfectorMode.Cure
            ? Heal(args.Target, args.ClickLocation)
            : settings.Strain
                ? Plant(settings, args.ClickLocation, args.User)
                : Infect(settings, args.Target, args.ClickLocation);

        _popup.PopupCoordinates(line, args.ClickLocation, args.User);
        _log.Add(LogType.AdminCommands, LogImpact.High, $"{ToPrettyString(args.User):player} used the infector: {settings.Mode} {settings.Pick} stage {settings.Stage} on {ToPrettyString(args.Target):target}, {line}");
        ent.Comp.Log.Insert(0, $"{_ticker.RoundDuration():hh\\:mm} {line}");
        if (ent.Comp.Log.Count > LogLines)
            ent.Comp.Log.RemoveAt(LogLines);

        Refresh(ent);
    }

    private string Heal(EntityUid? target, EntityCoordinates place)
    {
        if (target is { } uid && _diseases.IsCarrier(uid))
            return Loc.GetString("technovoid-infector-healed", ("target", Name(uid)), ("count", _diseases.Cure(uid)));

        if (target is { } item && HasComp<TechnovoidDiseaseSmearComponent>(item))
        {
            _diseases.Clean(item);
            return Loc.GetString("technovoid-infector-cleaned", ("target", Name(item)));
        }

        return _transform.GetGrid(place) is { } ship && _strains.Clear(ship)
            ? Loc.GetString("technovoid-infector-cleared", ("target", Name(ship)))
            : Loc.GetString("technovoid-infector-nothing");
    }

    private string Plant(InfectorSettings settings, EntityCoordinates place, EntityUid user)
    {
        if (_transform.GetGrid(place) is not { } ship || !TryComp<MapGridComponent>(ship, out var grid) || !_prototypes.TryIndex<TechnovoidStrainPrototype>(settings.Pick, out var strain))
            return Loc.GetString("technovoid-strain-no-grid");

        var spot = _map.TileIndicesFor(ship, grid, place);
        return _strains.TrySeed(ship, strain.ID, spot, true, ToPrettyString(user).ToString(), settings.Stage) is { } refusal
            ? Loc.GetString(refusal)
            : Loc.GetString("technovoid-infector-seeded", ("name", strain.LocalizedName), ("target", Name(ship)));
    }

    private string Infect(InfectorSettings settings, EntityUid? target, EntityCoordinates place)
    {
        if (!_diseases.TryGet(settings.Pick, out var proto))
            return Loc.GetString("technovoid-infector-nothing");

        var sample = _diseases.MakeSample(proto);
        var name = ("name", (object) proto.LocalizedName);
        switch (settings.Mode)
        {
            case InfectorMode.Air:
                var cloud = Spawn(Cloud, place);
                var look = EnsureComp<TechnovoidDiseaseCloudComponent>(cloud);
                look.Tint = proto.Tint;
                look.Range = settings.Range;
                Dirty(cloud, look);
                var caught = new List<EntityUid>();
                _diseases.SpreadCloud(cloud, sample, settings.Range, settings.Pierce, settings.Stage, !settings.Contagious, caught);
                return caught.Count == 0
                    ? Loc.GetString("technovoid-infector-air-none", name)
                    : Loc.GetString("technovoid-infector-air", name, ("people", string.Join(", ", caught.Select(uid => Name(uid)))));
            case InfectorMode.Thing:
                if (target is not { } item || !HasComp<ItemComponent>(item))
                    return Loc.GetString("technovoid-infector-need-item");

                _diseases.Smear(item, sample);
                return Loc.GetString("technovoid-infector-smeared", name, ("target", Name(item)));
            default:
                if (target is not { } person || !_diseases.IsCarrier(person))
                    return Loc.GetString("technovoid-infector-need-person");

                if (_diseases.TryInfect(person, sample, settings.Pierce) is not { } disease)
                    return Loc.GetString("technovoid-infector-refused", name, ("target", Name(person)), ("why", Loc.GetString(_diseases.WhyNot(person, proto, sample.Strain, sample.Kind, settings.Pierce) ?? "technovoid-refusal-body")));

                disease.Sealed = !settings.Contagious;
                _diseases.SetStage(person, disease, settings.Stage);
                return Loc.GetString("technovoid-infector-jabbed", name, ("target", Name(person)));
        }
    }

    private void Refresh(Entity<TechnovoidInfectorComponent> ent)
    {
        _ui.SetUiState(ent.Owner, InfectorUiKey.Key, new InfectorState(ent.Comp.Settings, new List<string>(ent.Comp.Log), _diseases.GetOwn(), _diseases.GetOff()));
    }
}
