using System.Linq;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private AilmentVisionSystem _visions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const int MostGlitches = 3;
    private const float RetryTime = 8f;
    private const float QuietTime = 20f;
    private const float HitDamage = 3f;
    private static readonly ProtoId<TechnovoidGlitchPrototype> TuningId = "Default";
    private static readonly (DiseaseVision Vision, float Least, float Most)[] Kinds =
    [
        (DiseaseVision.Passerby, 45f, 110f),
        (DiseaseVision.Noises, 18f, 50f),
        (DiseaseVision.Gossip, 50f, 130f),
        (DiseaseVision.Litter, 60f, 150f),
        (DiseaseVision.Vermin, 30f, 80f),
        (DiseaseVision.Guest, 25f, 60f),
        (DiseaseVision.Zoo, 45f, 110f),
        (DiseaseVision.Double, 70f, 160f),
        (DiseaseVision.Fray, 100f, 220f),
        (DiseaseVision.Elsewhere, 130f, 280f),
    ];

    private readonly Dictionary<DiseaseVision, float> _waits = new();
    private readonly List<(DiseaseVision Vision, Glitch Glitch)> _running = new();
    private EntityUid? _viewer;
    private float _damage;
    private float _quiet;

    public static IEnumerable<DiseaseVision> Visions => Kinds.Select(kind => kind.Vision);
    public IRobustRandom Random => _random;
    public TechnovoidGlitchPrototype Tuning => _prototypes.Index(TuningId);

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new EyelidOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Clear();
        _overlays.RemoveOverlay<EyelidOverlay>();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateEyelids(frameTime);
        if (_player.LocalEntity != _viewer)
        {
            Clear();
            _viewer = _player.LocalEntity;
        }

        if (_viewer is not { } player || TerminatingOrDeleted(player))
            return;

        if (!IsAwake(player))
        {
            Clear();
            return;
        }

        FeelDamage(player, frameTime);
        for (var i = _running.Count - 1; i >= 0; i--)
        {
            if (_running[i].Glitch.Tick(frameTime))
                continue;

            _running[i].Glitch.Stop();
            _running.RemoveAt(i);
        }

        var ill = false;
        foreach (var (vision, least, most) in Kinds)
        {
            var power = _visions.Power(vision);
            if (power <= 0f)
            {
                _waits.Remove(vision);
                continue;
            }

            ill = true;
            if (!_waits.TryGetValue(vision, out var wait))
                wait = _random.NextFloat(least, most) * 0.4f;

            wait -= frameTime;
            if (wait <= 0f && !IsBusy(vision))
            {
                if (!Survey(player))
                    wait = 0f;
                else
                    wait = Begin(vision, player) ? _random.NextFloat(least, most) / MathF.Max(0.4f, power) : RetryTime;
            }

            _waits[vision] = wait;
        }

        if (ill || _visions.Power(DiseaseVision.Radio) > 0f)
            Remember(player);
        else if (_running.Count == 0)
            ForgetFaces();
    }

    public bool Force(DiseaseVision vision)
    {
        if (_viewer is not { } player || !IsAwake(player) || Kinds.All(kind => kind.Vision != vision))
            return false;

        Remember(player);
        while (!Survey(player))
        {
            if (Transform(player).GridUid == null)
                return false;
        }

        return Begin(vision, player);
    }

    private bool Begin(DiseaseVision vision, EntityUid player)
    {
        if (Transform(player).GridUid is not { } grid)
            return false;

        var glitch = vision switch
        {
            DiseaseVision.Passerby => Passerby(player, grid),
            DiseaseVision.Noises => Noise(player, grid),
            DiseaseVision.Litter => Litter(player, grid),
            DiseaseVision.Vermin => Beast(player, grid, Tuning.Vermin, false),
            DiseaseVision.Zoo => Beast(player, grid, Tuning.Zoo, true),
            DiseaseVision.Guest => Guest(player, grid),
            DiseaseVision.Double => Double(player, grid),
            DiseaseVision.Fray => Fray(player, grid),
            DiseaseVision.Elsewhere => Elsewhere(player),
            _ => null,
        };

        if (glitch == null)
            return vision == DiseaseVision.Gossip && Gossip(player);

        _running.Add((vision, glitch));
        return true;
    }

    private bool IsBusy(DiseaseVision vision)
    {
        return _running.Count >= MostGlitches || _running.Any(entry => entry.Vision == vision || entry.Vision == DiseaseVision.Elsewhere);
    }

    private bool IsAwake(EntityUid player)
    {
        return _mobs.IsAlive(player)
               && !HasComp<SleepingComponent>(player)
               && !_containers.IsEntityInContainer(player)
               && Transform(player).MapID != MapId.Nullspace;
    }

    private bool IsIdle(EntityUid player)
    {
        return _quiet >= QuietTime
               && !_combat.IsInCombatMode(player)
               && !HasComp<PilotComponent>(player)
               && !(TryComp<BuckleComponent>(player, out var buckle) && buckle.Buckled)
               && !(TryComp<PullableComponent>(player, out var pullable) && pullable.BeingPulled);
    }

    private void FeelDamage(EntityUid player, float frameTime)
    {
        var damage = CompOrNull<DamageableComponent>(player)?.TotalDamage.Float() ?? 0f;
        _quiet = damage > _damage + HitDamage ? 0f : _quiet + frameTime;
        _damage = damage;
    }

    public bool IsHit()
    {
        return _quiet <= 0f;
    }

    private void Clear()
    {
        foreach (var (_, glitch) in _running)
            glitch.Stop();

        _running.Clear();
        _waits.Clear();
        _quiet = QuietTime;
        ForgetFaces();
    }
}
