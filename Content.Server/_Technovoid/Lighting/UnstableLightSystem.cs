using Content.Server.Light.Components;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Economy;
using Content.Shared._LuaM.SectorAnomaly;
using Content.Shared._LuaM.Shuttles;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Lighting;

public sealed partial class UnstableLightSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _receiver = default!;
    [Dependency] private SharedStackSystem _stack = default!;

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FailingTime = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan BlinkTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MaxFed = TimeSpan.FromMinutes(45);
    private static readonly SoundSpecifier FailingSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_failing.ogg");
    private static readonly SoundSpecifier DownSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_down.ogg");
    private static readonly SoundSpecifier UpSound = new SoundPathSpecifier("/Audio/_LuaM/Effects/grid_up.ogg");

    private const float LampStepChance = 0.45f;
    private const float AliveChance = 0.08f;

    private readonly Dictionary<EntityUid, UnstableLightStage> _stages = new();
    private TimeSpan _nextStep;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergyCellComponent, AfterInteractEvent>(OnCellUsed);
        SubscribeLocalEvent<ApcComponent, ExaminedEvent>(OnApcExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextStep)
            return;

        _nextStep = now + Step;
        _stages.Clear();
        if (_cfg.GetCVar(LuaMCVars.UnstableLight))
        {
            FindGrids(now);
            UpdateGrids(now);
        }

        UpdateLamps(now);
    }

    public bool Feed(Entity<UnstableLightComponent> grid, int units, out int used)
    {
        var now = _timing.CurTime;
        var perUnit = Math.Max(0.01f, _cfg.GetCVar(LuaMCVars.UnstableLightSecondsPerUnit));
        var until = grid.Comp.Stage == UnstableLightStage.Lit && grid.Comp.Fed && grid.Comp.NextStage > now ? grid.Comp.NextStage : now;
        used = Math.Min(units, (int) ((now + MaxFed - until).TotalSeconds / perUnit));
        if (used <= 0)
            return false;

        var wasDark = grid.Comp.Stage == UnstableLightStage.Dark;
        until += TimeSpan.FromSeconds(used * perUnit);
        grid.Comp.NextStage = grid.Comp.Stage == UnstableLightStage.Lit && grid.Comp.NextStage > until ? grid.Comp.NextStage : until;
        grid.Comp.Stage = UnstableLightStage.Lit;
        grid.Comp.Fed = true;
        if (wasDark)
            Play(UpSound, grid);

        return true;
    }

    private void FindGrids(TimeSpan now)
    {
        var query = EntityQueryEnumerator<SectorLandmarkComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (HasComp<SteadyLightComponent>(uid) || HasComp<UnstableLightComponent>(uid))
                continue;

            AddComp<UnstableLightComponent>(uid).NextStage = now + LitTime();
        }
    }

    private void UpdateGrids(TimeSpan now)
    {
        var query = EntityQueryEnumerator<UnstableLightComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var light, out var xform))
        {
            var sectorDark = HasComp<SectorDarknessComponent>(xform.MapUid);
            switch (light.Stage)
            {
                case UnstableLightStage.Lit when now >= light.NextStage || sectorDark && !light.Fed:
                    light.Stage = UnstableLightStage.Failing;
                    light.NextStage = now + FailingTime;
                    light.Fed = false;
                    Play(FailingSound, uid);
                    Warn(uid);
                    break;
                case UnstableLightStage.Failing when now >= light.NextStage:
                    light.Stage = UnstableLightStage.Dark;
                    light.NextStage = now + Minutes(LuaMCVars.UnstableLightDarkMin, LuaMCVars.UnstableLightDarkMax);
                    Play(DownSound, uid);
                    break;
                case UnstableLightStage.Dark when now >= light.NextStage && !sectorDark:
                    light.Stage = UnstableLightStage.Lit;
                    light.NextStage = now + LitTime();
                    Play(UpSound, uid);
                    break;
            }

            _stages[uid] = light.Stage;
        }
    }

    private void UpdateLamps(TimeSpan now)
    {
        var lamps = EntityQueryEnumerator<PoweredLightComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (lamps.MoveNext(out var uid, out _, out var receiver, out var xform))
        {
            UpdateLamp(uid, receiver, xform, now, true);
        }

        var emergency = EntityQueryEnumerator<EmergencyLightComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (emergency.MoveNext(out var uid, out _, out var receiver, out var xform))
        {
            UpdateLamp(uid, receiver, xform, now, false);
        }
    }

    private void UpdateLamp(EntityUid uid, ApcPowerReceiverComponent receiver, TransformComponent xform, TimeSpan now, bool blinks)
    {
        var stage = xform.GridUid is { } grid ? _stages.GetValueOrDefault(grid) : UnstableLightStage.Lit;
        if (!TryComp<UnstableLampComponent>(uid, out var lamp))
        {
            if (stage == UnstableLightStage.Lit || receiver.PowerDisabled || !_random.Prob(LampStepChance))
                return;

            if (stage == UnstableLightStage.Failing)
            {
                if (blinks)
                    Blink(uid, now + BlinkTime);
                return;
            }

            lamp = AddComp<UnstableLampComponent>(uid);
            lamp.Alive = blinks && _random.Prob(AliveChance);
            if (lamp.Alive)
                Blink(uid, null);
            else
                _receiver.SetPowerDisabled(uid, true, receiver);
            return;
        }

        if (stage == UnstableLightStage.Dark || !_random.Prob(LampStepChance))
            return;

        if (lamp.Alive)
            RemComp<BlinkingPoweredLightComponent>(uid);
        else
            _receiver.SetPowerDisabled(uid, false, receiver);

        RemComp<UnstableLampComponent>(uid);
    }

    private void Blink(EntityUid uid, TimeSpan? until)
    {
        var blinking = EnsureComp<BlinkingPoweredLightComponent>(uid);
        blinking.StopBlinkingTime = until;
        Dirty(uid, blinking);
    }

    private void OnCellUsed(Entity<EnergyCellComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled
            || !args.CanReach
            || args.Target is not { } target
            || !HasComp<ApcComponent>(target)
            || !_cfg.GetCVar(LuaMCVars.UnstableLight)
            || Transform(target).GridUid is not { } grid
            || !TryComp<UnstableLightComponent>(grid, out var light)
            || !TryComp<StackComponent>(ent, out var stack)
            || stack.Count <= 0)
            return;

        args.Handled = true;
        if (!Feed((grid, light), stack.Count, out var used))
        {
            _popup.PopupEntity(Loc.GetString("luam-unstable-light-full"), target, args.User);
            return;
        }

        _stack.Use(ent, used, stack);
        _popup.PopupEntity(Loc.GetString("luam-unstable-light-fed", ("minutes", MinutesLeft(light))), target, args.User, PopupType.Medium);
    }

    private void OnApcExamined(Entity<ApcComponent> ent, ref ExaminedEvent args)
    {
        if (!_cfg.GetCVar(LuaMCVars.UnstableLight)
            || Transform(ent).GridUid is not { } grid
            || !TryComp<UnstableLightComponent>(grid, out var light))
            return;

        args.PushMarkup(light.Stage == UnstableLightStage.Lit && light.Fed
            ? Loc.GetString("luam-unstable-light-examine-fed", ("minutes", MinutesLeft(light)))
            : Loc.GetString(light.Stage == UnstableLightStage.Dark ? "luam-unstable-light-examine-dark" : "luam-unstable-light-examine-lit"));
        args.PushMarkup(Loc.GetString("luam-unstable-light-examine-hint",
            ("units", (int) Math.Ceiling(60 / Math.Max(0.01f, _cfg.GetCVar(LuaMCVars.UnstableLightSecondsPerUnit))))));
    }

    private int MinutesLeft(UnstableLightComponent light)
    {
        return Math.Max(1, (int) Math.Round((light.NextStage - _timing.CurTime).TotalMinutes));
    }

    private void Warn(EntityUid grid)
    {
        foreach (var session in Filter.Empty().AddInGrid(grid, EntityManager).Recipients)
        {
            if (session.AttachedEntity is { } player)
                _popup.PopupEntity(Loc.GetString("luam-unstable-light-failing"), player, player, PopupType.Medium);
        }
    }

    private void Play(SoundSpecifier sound, EntityUid grid)
    {
        _audio.PlayGlobal(sound, Filter.Empty().AddInGrid(grid, EntityManager), true, AudioParams.Default.WithVolume(-4f));
    }

    private TimeSpan LitTime()
    {
        return Minutes(LuaMCVars.UnstableLightLitMin, LuaMCVars.UnstableLightLitMax);
    }

    private TimeSpan Minutes(CVarDef<float> min, CVarDef<float> max)
    {
        var from = _cfg.GetCVar(min);
        return TimeSpan.FromMinutes(_random.NextFloat(from, Math.Max(from, _cfg.GetCVar(max))));
    }
}
