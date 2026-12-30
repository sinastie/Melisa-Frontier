using Content.Server._Mono.Radar;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Stack;
using Content.Shared._LuaM.Economy;
using Content.Shared.Audio;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._LuaM.Economy;

public sealed partial class EnergyConverterSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChargeClampSystem _clamp = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private StackSystem _stack = default!;

    private static readonly ProtoId<StackPrototype> Charge = "Credit";
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);

    private const float JoulesPerUnit = 1000f;
    private const float MinShare = 0.02f;

    private TimeSpan _nextStep;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergyConverterComponent, MapInitEvent>(OnMapInit);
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

        var seconds = (float) Step.TotalSeconds;
        ent.Comp.Received = GetReceived(ent);
        if (ent.Comp.Received < ent.Comp.Load * MinShare)
            return;

        if (_atmos.GetContainingMixture(ent.Owner, excite: true) is { } air)
            _atmos.AddHeat(air, ent.Comp.Received * (1f - ent.Comp.Efficiency) * ent.Comp.HeatShare * seconds);

        ent.Comp.Buffer += ent.Comp.Received * ent.Comp.Efficiency * seconds / JoulesPerUnit;
        var units = (int) ent.Comp.Buffer;
        if (units <= 0 || !_slots.TryGetSlot(ent, ent.Comp.Slot, out var slot))
            return;

        if (slot.Item is { } cell)
        {
            if (!TryComp<StackComponent>(cell, out var stack) || stack.StackTypeId != Charge)
                return;

            _stack.SetCount(cell, stack.Count + units, stack);
        }
        else
        {
            var fresh = _stack.Spawn(units, _proto.Index(Charge), Transform(ent).Coordinates);
            if (!_slots.TryInsert(ent, slot, fresh, null))
            {
                Del(fresh);
                return;
            }
        }

        ent.Comp.Buffer -= units;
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

        return null;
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
        args.PushMarkup(Loc.GetString("luam-converter-examine-rate",
            ("load", (int) (ent.Comp.Load / JoulesPerUnit)),
            ("efficiency", (int) (ent.Comp.Efficiency * 100f))));
        if (_slots.GetItemOrNull(ent, ent.Comp.Slot) is { } cell && TryComp<StackComponent>(cell, out var stack))
            args.PushMarkup(Loc.GetString("luam-converter-examine-cell", ("units", stack.Count)));
    }
}
