using System.Linq;
using Content.Server.Body.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._Technovoid.BodyFluids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Toilet.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.BodyFluids;

public sealed partial class TechnovoidBodyFluidsSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(10);
    private static readonly SoundSpecifier Flush = new SoundPathSpecifier("/Audio/Effects/Fluids/flush.ogg");
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/drop.svg.192dpi.png"));

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<TechnovoidBladderComponent, GetVerbsEvent<Verb>>(OnSelfVerbs);
        SubscribeLocalEvent<ToiletComponent, GetVerbsEvent<Verb>>(OnToiletVerbs);
        SubscribeLocalEvent<RefillableSolutionComponent, GetVerbsEvent<Verb>>(OnCupVerbs);
        SubscribeLocalEvent<TechnovoidBladderComponent, TechnovoidRelieveDoAfterEvent>(OnRelieved);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Step;
        var query = EntityQueryEnumerator<TechnovoidBladderComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var bladder, out _))
        {
            if (!_mobState.IsDead(uid))
                FillUp((uid, bladder), bladder.FillPerSecond * (float) Step.TotalSeconds * GetHydration(uid));
        }
    }

    public TechnovoidBodyFluidsPrototype? GetFluids(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid)
            ? _prototype.EnumeratePrototypes<TechnovoidBodyFluidsPrototype>().FirstOrDefault(f => f.Species.Contains(humanoid.Species))
            : null;
    }

    public bool Spill(EntityUid uid, ProtoId<ReagentPrototype>? reagent, FixedPoint2 amount)
    {
        return reagent is { } id && _puddle.TrySpillAt(uid, new Solution(id, amount, _bloodstream.GetEntityBloodData(uid)), out _, false);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<TechnovoidBladderComponent>(args.Entity) || GetFluids(args.Entity)?.Urine == null)
            return;

        AddComp<TechnovoidBladderComponent>(args.Entity).Fill = _random.NextFloat(0f, TechnovoidBladderComponent.Urge / 2f);
    }

    private void OnSelfVerbs(Entity<TechnovoidBladderComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.User == ent.Owner)
            AddVerb(ent, null, "technovoid-relieve-verb-floor", args);
    }

    private void OnToiletVerbs(Entity<ToiletComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.CanAccess && TryComp<TechnovoidBladderComponent>(args.User, out var bladder))
            AddVerb((args.User, bladder), ent, "technovoid-relieve-verb", args);
    }

    private void OnCupVerbs(Entity<RefillableSolutionComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (args.CanAccess
            && HasComp<ItemComponent>(ent)
            && TryComp<TechnovoidBladderComponent>(args.User, out var bladder)
            && bladder.Fill >= TechnovoidBladderComponent.Least)
        {
            AddVerb((args.User, bladder), ent, "technovoid-relieve-verb-cup", args);
        }
    }

    private void AddVerb(Entity<TechnovoidBladderComponent> user, EntityUid? place, string text, GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(text),
            Icon = VerbIcon,
            Priority = -5,
            Act = () => Relieve(user, place),
        });
    }

    private void Relieve(Entity<TechnovoidBladderComponent> user, EntityUid? place)
    {
        if (user.Comp.Fill < TechnovoidBladderComponent.Least)
        {
            _popup.PopupEntity(Loc.GetString("technovoid-relieve-empty"), user, user);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, user.Comp.Duration, new TechnovoidRelieveDoAfterEvent(), user, place)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        });
    }

    private void OnRelieved(Entity<TechnovoidBladderComponent> ent, ref TechnovoidRelieveDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        var amount = FixedPoint2.New(ent.Comp.Volume * ent.Comp.Fill / TechnovoidBladderComponent.Capacity);
        if (args.Target is { } cup && !HasComp<ToiletComponent>(cup))
        {
            FillCup(ent, cup, amount);
            return;
        }

        ent.Comp.Fill = 0f;
        if (args.Target is { } toilet)
        {
            _audio.PlayPvs(Flush, toilet);
            return;
        }

        Spill(ent, GetFluids(ent)?.Urine, amount);
    }

    private void FillCup(Entity<TechnovoidBladderComponent> ent, EntityUid cup, FixedPoint2 amount)
    {
        if (GetFluids(ent)?.Urine is not { } urine || !_solutions.TryGetRefillableSolution(cup, out var soln, out _))
            return;

        _solutions.TryAddReagent(soln.Value, urine, amount, out var poured, data: _bloodstream.GetEntityBloodData(ent));
        ent.Comp.Fill = MathF.Max(0f, ent.Comp.Fill - poured.Float() / ent.Comp.Volume * TechnovoidBladderComponent.Capacity);
        _popup.PopupEntity(Loc.GetString(poured > 0 ? "technovoid-relieve-cup" : "technovoid-relieve-cup-full"), cup, ent);
    }

    private void FillUp(Entity<TechnovoidBladderComponent> ent, float amount)
    {
        var before = ent.Comp.Fill;
        ent.Comp.Fill = Math.Min(TechnovoidBladderComponent.Capacity, before + amount);

        if (before < TechnovoidBladderComponent.Urge && ent.Comp.Fill >= TechnovoidBladderComponent.Urge)
            _popup.PopupEntity(Loc.GetString("technovoid-relieve-urge"), ent, ent);
        else if (before < TechnovoidBladderComponent.Capacity && ent.Comp.Fill >= TechnovoidBladderComponent.Capacity)
            _popup.PopupEntity(Loc.GetString("technovoid-relieve-full"), ent, ent, PopupType.MediumCaution);
    }

    private float GetHydration(EntityUid uid)
    {
        return TryComp<ThirstComponent>(uid, out var thirst)
            ? thirst.CurrentThirstThreshold switch
            {
                ThirstThreshold.OverHydrated => 1.6f,
                ThirstThreshold.Okay => 1f,
                ThirstThreshold.Thirsty => 0.6f,
                _ => 0.25f,
            }
            : 1f;
    }
}
