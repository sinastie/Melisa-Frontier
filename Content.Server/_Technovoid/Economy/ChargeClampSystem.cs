using Content.Server._Technovoid.Lighting;
using Content.Server._Mono.Radar;
using Content.Server.Electrocution;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._Technovoid.Economy;
using Content.Shared._LuaM.Shuttles;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Economy;

public sealed partial class ChargeClampSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private EnergyCellSystem _cells = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly EntProtoId Sparks = "EffectSparks";
    private static readonly TimeSpan ShockTime = TimeSpan.FromSeconds(1.5);

    private const float JoulesPerUnit = 1000f;
    private const float LowLevel = 0.35f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ChargeClampComponent, AfterInteractEvent>(OnUsed);
        SubscribeLocalEvent<ChargeClampComponent, ChargeClampDoAfterEvent>(OnDrained);
        SubscribeLocalEvent<LeftoverChargeComponent, MapInitEvent>(OnLeftoverInit);
        SubscribeLocalEvent<LeftoverChargeComponent, ChargeChangedEvent>(OnLeftoverChanged);
        SubscribeLocalEvent<LeftoverChargeComponent, ExaminedEvent>(OnLeftoverExamined);
    }

    public bool IsGuarded(EntityUid? grid)
    {
        return HasComp<SectorLandmarkComponent>(grid) || HasComp<SteadyLightComponent>(grid);
    }

    public bool TryGetSpare(EntityUid target, out float spare, out LocId reason)
    {
        spare = 0f;
        reason = default;
        if (!HasComp<LeftoverChargeComponent>(target))
        {
            var grid = Transform(target).GridUid;
            if (IsGuarded(grid))
            {
                reason = "luam-clamp-guarded";
                return false;
            }

            if (HasComp<ShuttleDeedComponent>(grid))
            {
                reason = "luam-clamp-sealed";
                return false;
            }
        }

        var stale = Prototype(target) is { } proto && proto.TryComp<BatteryComponent>(out var fresh, EntityManager.ComponentFactory) ? fresh.CurrentCharge : 0f;
        var taken = CompOrNull<ClampedChargeComponent>(target)?.Taken ?? 0f;
        spare = MathF.Min(Comp<BatteryComponent>(target).CurrentCharge, stale - taken);
        if (spare >= JoulesPerUnit)
            return true;

        reason = "luam-clamp-empty";
        return false;
    }

    private bool TryGetCell(EntityUid user, out EntityUid cell, out LocId reason)
    {
        reason = "luam-clamp-no-cell";
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (!_cells.IsCell(held))
                continue;

            if (_cells.GetRoom(held) > 0)
            {
                cell = held;
                return true;
            }

            reason = "luam-clamp-cell-full";
        }

        cell = default;
        return false;
    }

    private void OnUsed(Entity<ChargeClampComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled
            || !args.CanReach
            || args.Target is not { } target
            || !HasComp<BatteryComponent>(target)
            || !HasComp<PowerNetworkBatteryComponent>(target) && !HasComp<LeftoverChargeComponent>(target))
            return;

        args.Handled = true;
        if (!TryGetSpare(target, out _, out var reason) || !TryGetCell(args.User, out _, out reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), target, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.StepTime, new ChargeClampDoAfterEvent(), ent, target, ent)
        {
            BreakOnMove = true,
            BreakOnWeightlessMove = false,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnDrained(Entity<ChargeClampComponent> ent, ref ChargeClampDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || TerminatingOrDeleted(target) || !HasComp<BatteryComponent>(target))
            return;

        args.Handled = true;
        if (!TryGetSpare(target, out var spare, out var reason) || !TryGetCell(args.User, out var cell, out reason))
        {
            _popup.PopupEntity(Loc.GetString(reason), target, args.User);
            return;
        }

        var room = _cells.GetRoom(cell);
        var drained = MathF.Min(spare, ent.Comp.DrainPerStep);
        var charge = drained * ent.Comp.Efficiency / JoulesPerUnit + ent.Comp.Remainder;
        if (charge > room)
        {
            drained = (room - ent.Comp.Remainder) * JoulesPerUnit / ent.Comp.Efficiency;
            charge = room;
        }

        _battery.UseCharge(target, drained);
        EnsureComp<ClampedChargeComponent>(target).Taken += drained;
        ent.Comp.Remainder = charge - _cells.Fill(cell, (int) charge);

        Spawn(Sparks, Transform(target).Coordinates);
        _audio.PlayPvs(ent.Comp.Sound, target);
        if (_random.Prob(ent.Comp.ShockChance)
            && _electrocution.TryDoElectrocution(args.User, target, ent.Comp.ShockDamage, ShockTime, true))
            return;

        if (!TryGetSpare(target, out _, out _))
            _popup.PopupEntity(Loc.GetString("luam-clamp-done"), target, args.User);
        else if (!TryGetCell(args.User, out _, out reason))
            _popup.PopupEntity(Loc.GetString(reason), target, args.User);
        else
            args.Repeat = true;
    }

    private void OnLeftoverInit(Entity<LeftoverChargeComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<BatteryComponent>(ent, out var battery))
            return;

        _battery.SetCharge(ent, battery.MaxCharge * _random.NextFloat(ent.Comp.Min, ent.Comp.Max), battery);
        UpdateLevel(ent, battery.CurrentCharge, battery.MaxCharge);
    }

    private void OnLeftoverChanged(Entity<LeftoverChargeComponent> ent, ref ChargeChangedEvent args)
    {
        UpdateLevel(ent, args.Charge, args.MaxCharge);
    }

    private void OnLeftoverExamined(Entity<LeftoverChargeComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(TryGetSpare(ent, out var spare, out _)
            ? Loc.GetString("luam-leftover-charge", ("units", (int) (spare / JoulesPerUnit)))
            : Loc.GetString("luam-leftover-empty"));
    }

    private void UpdateLevel(EntityUid uid, float charge, float max)
    {
        var level = charge < JoulesPerUnit ? LeftoverChargeLevel.Empty : charge < max * LowLevel ? LeftoverChargeLevel.Low : LeftoverChargeLevel.High;
        _appearance.SetData(uid, LeftoverChargeVisuals.Level, level);
        if (level != LeftoverChargeLevel.Empty)
            return;

        RemComp<ChargeTraceComponent>(uid);
        if (TryComp<RadarBlipComponent>(uid, out var blip))
            blip.Enabled = false;
    }
}
