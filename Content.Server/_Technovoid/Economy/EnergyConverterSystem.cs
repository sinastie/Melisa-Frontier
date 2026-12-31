using Content.Server._Mono.Radar;
using Content.Server.Ame.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.Generation.Teg;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Content.Shared._Technovoid.Economy;
using Content.Shared.Audio;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.Generator;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Economy;

public sealed partial class EnergyConverterSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChargeClampSystem _clamp = default!;
    [Dependency] private EnergyCellSystem _cells = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);

    private const float JoulesPerUnit = 1000f;
    private const float MinShare = 0.02f;

    private readonly HashSet<EntityUid> _lying = new();
    private TimeSpan _nextStep;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergyConverterComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<EnergyConverterComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<EnergyConverterComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<EnergyConverterComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<EnergyConverterComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextStep)
            return;

        _nextStep = now + Step;
        var query = EntityQueryEnumerator<EnergyConverterComponent>();
        while (query.MoveNext(out var uid, out var converter))
        {
            if (converter.On)
                Convert((uid, converter));
        }
    }

    public bool TryStart(Entity<EnergyConverterComponent> ent, out LocId? reason)
    {
        reason = GetObstacle(ent);
        if (reason != null)
            return false;

        SetOn(ent, true);
        return true;
    }

    private void Convert(Entity<EnergyConverterComponent> ent)
    {
        if (GetObstacle(ent) is { } reason)
        {
            SetOn(ent, false);
            _popup.PopupEntity(Loc.GetString(reason), ent, PopupType.Medium);
            return;
        }

        var cell = GetCell(ent, out var platform);
        SetPlatform(ent, platform);
        var seconds = (float) Step.TotalSeconds;
        var received = GetReceived(ent);
        TryGetFuelPower(Transform(ent).GridUid, out var fuel);
        ent.Comp.Received = MathF.Min(received, fuel);
        ent.Comp.Rejected = received - ent.Comp.Received;
        if (ent.Comp.Received < ent.Comp.Load * MinShare)
            return;

        if (_atmos.GetContainingMixture(ent.Owner, excite: true) is { } air)
            _atmos.AddHeat(air, ent.Comp.Received * (1f - ent.Comp.Efficiency) * ent.Comp.HeatShare * seconds);

        ent.Comp.Buffer += ent.Comp.Received * ent.Comp.Efficiency * seconds / JoulesPerUnit;
        var units = (int) ent.Comp.Buffer;
        if (units > 0 && cell != null)
            ent.Comp.Buffer -= _cells.Fill(cell.Value, units);
    }

    private LocId? GetObstacle(Entity<EnergyConverterComponent> ent)
    {
        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } grid)
            return "luam-converter-loose";

        if (_clamp.IsGuarded(grid))
            return "luam-converter-guarded";

        var query = EntityQueryEnumerator<EnergyConverterComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var other, out var otherXform))
        {
            if (other.On && uid != ent.Owner && otherXform.GridUid == grid)
                return "luam-converter-rival";
        }

        var air = _atmos.GetContainingMixture(ent.Owner);
        if (air == null || air.Pressure < ent.Comp.MinPressure)
            return "luam-converter-vacuum";

        if (air.Temperature > ent.Comp.MaxTemperature)
            return "luam-converter-hot";

        if (!TryGetFuelPower(grid, out _))
            return "luam-converter-eternal";

        if (GetCell(ent, out _) is not { } cell)
            return "luam-converter-no-cell";

        if (_cells.GetRoom(cell) <= 0)
            return "luam-converter-full";

        return null;
    }

    private EntityUid? GetCell(Entity<EnergyConverterComponent> ent, out EntityUid? platform)
    {
        platform = null;
        EntityUid? full = null;
        if (_slots.GetItemOrNull(ent, ent.Comp.Slot) is { } slotted && _cells.IsCell(slotted))
        {
            if (_cells.GetRoom(slotted) > 0)
                return slotted;

            full = slotted;
        }

        if (!ent.Comp.UsesPlatform)
            return full;

        var xform = Transform(ent);
        var spot = Vector2Helpers.Floored(xform.LocalPosition);
        var query = EntityQueryEnumerator<TechnovoidChargePlatformComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var other))
        {
            var tile = Vector2Helpers.Floored(other.LocalPosition);
            if (!other.Anchored
                || other.ParentUid != xform.ParentUid
                || Math.Abs(tile.X - spot.X) + Math.Abs(tile.Y - spot.Y) != 1)
                continue;

            _lying.Clear();
            _lookup.GetEntitiesIntersecting(uid, _lying, LookupFlags.Dynamic | LookupFlags.Sundries);
            foreach (var lying in _lying)
            {
                var place = Transform(lying);
                if (!_cells.IsCell(lying) || place.ParentUid != other.ParentUid || Vector2Helpers.Floored(place.LocalPosition) != tile)
                    continue;

                if (_cells.GetRoom(lying) > 0)
                {
                    platform = uid;
                    return lying;
                }

                full ??= lying;
            }
        }

        return full;
    }

    private void SetPlatform(Entity<EnergyConverterComponent> ent, EntityUid? platform)
    {
        if (ent.Comp.Platform == platform)
            return;

        if (ent.Comp.Platform is { } old && !TerminatingOrDeleted(old))
            _appearance.SetData(old, EnergyConverterVisuals.Running, false);

        ent.Comp.Platform = platform;
        if (platform != null)
            _appearance.SetData(platform.Value, EnergyConverterVisuals.Running, true);
    }

    public bool TryGetFuelPower(EntityUid? grid, out float power)
    {
        power = 0f;
        var running = false;
        var query = EntityQueryEnumerator<PowerSupplierComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var supplier, out var xform))
        {
            if (xform.GridUid != grid || !supplier.Enabled || supplier.MaxSupply <= 0f || !BurnsFuel(uid))
                continue;

            running = true;
            power += supplier.CurrentSupply;
        }

        return running;
    }

    private bool BurnsFuel(EntityUid uid)
    {
        return HasComp<FuelGeneratorComponent>(uid)
            || HasComp<AmeControllerComponent>(uid)
            || HasComp<TegGeneratorComponent>(uid)
            || HasComp<TurbineComponent>(uid);
    }

    private float GetReceived(EntityUid uid)
    {
        return TryComp<PowerConsumerComponent>(uid, out var consumer)
            ? consumer.ReceivedPower
            : CompOrNull<ApcPowerReceiverComponent>(uid)?.PowerReceived ?? 0f;
    }

    private void SetOn(Entity<EnergyConverterComponent> ent, bool on, bool silent = false)
    {
        ent.Comp.On = on;
        ent.Comp.Received = 0f;
        ent.Comp.Rejected = 0f;
        if (!on)
            SetPlatform(ent, null);

        var load = on ? ent.Comp.Load : 0f;
        if (TryComp<PowerConsumerComponent>(ent, out var consumer))
            consumer.DrawRate = load;
        else if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            receiver.Load = load;

        if (TryComp<RadarBlipComponent>(ent, out var blip))
            blip.Enabled = on;

        _light.SetEnabled(ent, on);
        _ambient.SetAmbience(ent, on);
        _appearance.SetData(ent, EnergyConverterVisuals.Running, on);
        if (!silent)
            _audio.PlayPvs(on ? ent.Comp.StartSound : ent.Comp.StopSound, ent);
    }

    private void OnMapInit(Entity<EnergyConverterComponent> ent, ref MapInitEvent args)
    {
        SetOn(ent, false, true);
    }

    private void OnShutdown(Entity<EnergyConverterComponent> ent, ref ComponentShutdown args)
    {
        SetPlatform(ent, null);
    }

    private void OnActivate(Entity<EnergyConverterComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        if (ent.Comp.On)
            SetOn(ent, false);
        else if (!TryStart(ent, out var reason))
            _popup.PopupEntity(Loc.GetString(reason!.Value), ent, args.User);
    }

    private void OnAnchorChanged(Entity<EnergyConverterComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && ent.Comp.On && !args.Detaching)
            SetOn(ent, false);
    }

    private void OnExamined(Entity<EnergyConverterComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(ent.Comp.On
            ? Loc.GetString("luam-converter-examine-on",
                ("input", (int) (ent.Comp.Received / JoulesPerUnit * 10f) / 10f),
                ("output", (int) (ent.Comp.Received * ent.Comp.Efficiency * 60f / JoulesPerUnit)))
            : Loc.GetString("luam-converter-examine-off"));
        if (ent.Comp.Rejected > ent.Comp.Load * MinShare)
            args.PushMarkup(Loc.GetString("luam-converter-examine-rejected", ("power", (int) (ent.Comp.Rejected / JoulesPerUnit * 10f) / 10f)));
        args.PushMarkup(Loc.GetString("luam-converter-examine-rate",
            ("load", (int) (ent.Comp.Load / JoulesPerUnit)),
            ("efficiency", (int) (ent.Comp.Efficiency * 100f))));
        if (GetCell(ent, out _) is { } cell)
            args.PushMarkup(Loc.GetString("luam-converter-examine-cell", ("units", _cells.GetCharge(cell)), ("capacity", _cells.GetCapacity(cell))));
    }
}
