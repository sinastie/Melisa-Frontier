using Content.Shared._Technovoid.Toys;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Containers;

namespace Content.Server._Technovoid.Toys;

public sealed partial class ToySystem
{
    private const float ShiverAmplitude = 3f;
    private const float ShiverFrequency = 6f;
    private const float WaveHigh = 1.7f;
    private const float WaveLow = 0.3f;

    private static readonly TimeSpan BuzzShiver = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan FirstPulse = TimeSpan.FromSeconds(1);

    private void InitializeVibro()
    {
        SubscribeLocalEvent<TechnovoidVibratorComponent, EntGotRemovedFromContainerMessage>(OnTaken);
        SubscribeLocalEvent<TechnovoidVibratorComponent, ComponentShutdown>(OnVibroShutdown);
        SubscribeNetworkEvent<ToyModeEvent>(OnModeRequest);
    }

    private void UpdateVibro()
    {
        var query = EntityQueryEnumerator<TechnovoidVibratorComponent>();
        while (query.MoveNext(out var uid, out var vibro))
        {
            if (vibro.Mode == 0)
                continue;

            var wearer = GetWearer(uid);
            if ((wearer ?? vibro.Contact) is not { } target)
                continue;

            if (!IsRunning((uid, vibro), target, wearer != null))
            {
                vibro.Contact = null;
                if (wearer != null)
                    SetMode((uid, vibro), 0);

                continue;
            }

            if (_timing.CurTime < vibro.Next)
                continue;

            vibro.Next = _timing.CurTime + vibro.Gap;
            vibro.Crest = !vibro.Crest;
            var mode = vibro.Modes[vibro.Mode - 1];
            var swing = !mode.Wave ? 1f : vibro.Crest ? WaveHigh : WaveLow;
            _jitter.DoJitter(target, BuzzShiver, true, ShiverAmplitude, ShiverFrequency);
            _panel.Thrill(target, mode.Heat * swing, mode.Lines, vibro.Private ? vibro.Controller : null);
        }
    }

    private bool IsRunning(Entity<TechnovoidVibratorComponent> ent, EntityUid target, bool worn)
    {
        return ent.Comp.Controller is { } user
               && _panel.AllowsToy(user, target)
               && (worn || _hands.IsHolding(user, ent.Owner))
               && _transform.InRange(user, target, worn ? ent.Comp.RemoteReach : ent.Comp.Reach);
    }

    private void OnTaken(Entity<TechnovoidVibratorComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        ent.Comp.Contact = null;
        if (ent.Comp.Mode != 0)
            SetMode(ent, 0);

        if (args.Container.ID == CapsuleSlot && !TerminatingOrDeleted(args.Container.Owner))
            RemCompDeferred<TechnovoidToyWearerComponent>(args.Container.Owner);
    }

    private void OnVibroShutdown(Entity<TechnovoidVibratorComponent> ent, ref ComponentShutdown args)
    {
        _audio.Stop(ent.Comp.Stream);

        var query = EntityQueryEnumerator<TechnovoidToyRemoteComponent>();
        while (query.MoveNext(out var uid, out var remote))
        {
            if (remote.Linked != ent.Owner)
                continue;

            remote.Linked = null;
            Dirty(uid, remote);
        }
    }

    private void OnModeRequest(ToyModeEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } user
            || !TryGetEntity(args.Toy, out var held)
            || !_hands.IsHolding(user, held)
            || _rateLimit.CountAction(session.SenderSession, SharedInteractionSystem.RateLimitKey) != RateLimitStatus.Allowed
            || !_blocker.CanInteract(user, held))
        {
            return;
        }

        if (TryComp(held, out TechnovoidToyRemoteComponent? remote))
            Press((held.Value, remote), user, args.Mode);
        else if (TryComp(held, out TechnovoidVibratorComponent? vibro) && vibro.Handheld && IsMode(vibro, args.Mode))
            Switch((held.Value, vibro), user, args.Mode);
    }

    private static bool IsMode(TechnovoidVibratorComponent vibro, int mode)
    {
        return mode >= 0 && mode <= vibro.Modes.Count;
    }

    private EntityUid? GetWearer(EntityUid toy)
    {
        return _containers.TryGetContainingContainer((toy, null, null), out var container)
               && (container.ID == CapsuleSlot || container.ID == PantsSlot && HasComp<InventoryComponent>(container.Owner))
            ? container.Owner
            : null;
    }

    private List<EntityUid> GetWorn(EntityUid wearer)
    {
        var worn = new List<EntityUid>();
        if (GetCapsule(wearer) is { } capsule)
            worn.Add(capsule);

        if (_inventory.TryGetSlotEntity(wearer, PantsSlot, out var pants) && HasComp<TechnovoidVibratorComponent>(pants))
            worn.Add(pants.Value);

        return worn;
    }

    private void SetMode(Entity<TechnovoidVibratorComponent> ent, int mode)
    {
        ent.Comp.Stream = _audio.Stop(ent.Comp.Stream);
        ent.Comp.Mode = mode;
        Dirty(ent);
        if (mode == 0)
            return;

        var level = ent.Comp.Modes[mode - 1];
        var sound = AudioParams.Default
            .WithLoop(true)
            .WithVolume(level.Volume)
            .WithPitchScale(level.Pitch)
            .WithMaxDistance(ent.Comp.Heard);
        ent.Comp.Next = _timing.CurTime + FirstPulse;
        ent.Comp.Stream = _audio.PlayPvs(ent.Comp.Sound, GetWearer(ent) ?? ent.Owner, sound)?.Entity;
    }

    private void Hold(EntityUid toy, EntityUid user, EntityUid target)
    {
        if (!TryComp(toy, out TechnovoidVibratorComponent? vibro))
            return;

        vibro.Contact = target;
        vibro.Controller = user;
        if (vibro.Mode == 0)
            SetMode((toy, vibro), 1);
    }

    private bool TryLift(EntityUid toy, EntityUid user, EntityUid target)
    {
        if (!TryComp(toy, out TechnovoidVibratorComponent? vibro)
            || vibro.Contact != target
            || vibro.Mode == 0
            || !IsRunning((toy, vibro), target, false))
        {
            return false;
        }

        vibro.Contact = null;
        Say("toy-lifted", target, user);
        return true;
    }

    private void OnUse(Entity<TechnovoidToyComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp(ent, out TechnovoidToyRemoteComponent? remote))
        {
            args.Handled = true;
            Press((ent.Owner, remote), args.User, null);
        }
        else if (TryComp(ent, out TechnovoidVibratorComponent? vibro))
        {
            if (!vibro.Handheld)
                return;

            args.Handled = true;
            Switch((ent.Owner, vibro), args.User, GetNext(vibro));
        }
        else if (ent.Comp.Actions.Count > 1)
        {
            args.Handled = true;
            Choose(ent, args.User, (ent.Comp.Chosen + 1) % ent.Comp.Actions.Count);
        }
    }

    private void OnModeVerbs(Entity<TechnovoidToyComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !_hands.IsHolding(args.User, ent.Owner))
            return;

        var user = args.User;
        if (TryComp(ent, out TechnovoidToyRemoteComponent? remote))
        {
            if (TryComp(remote.Linked, out TechnovoidVibratorComponent? linked))
                AddModes(args, linked, mode => Press((ent.Owner, remote), user, mode));
        }
        else if (TryComp(ent, out TechnovoidVibratorComponent? vibro))
        {
            if (vibro.Handheld)
                AddModes(args, vibro, mode => Switch((ent.Owner, vibro), user, mode));
        }
        else if (ent.Comp.Actions.Count > 1)
        {
            for (var i = 0; i < ent.Comp.Actions.Count; i++)
            {
                if (!_catalog.TryGetInteraction(ent.Comp.Actions[i], out var action))
                    continue;

                var chosen = i;
                args.Verbs.Add(new Verb
                {
                    Category = new VerbCategory(ModesCategory, null),
                    Text = action.Name,
                    Disabled = ent.Comp.Chosen == chosen,
                    Act = () => Choose(ent, user, chosen),
                });
            }
        }
    }

    private void AddModes(GetVerbsEvent<Verb> args, TechnovoidVibratorComponent vibro, Action<int> act)
    {
        for (var i = 0; i <= vibro.Modes.Count; i++)
        {
            var mode = i;
            args.Verbs.Add(new Verb
            {
                Category = new VerbCategory(ModesCategory, null),
                Text = GetModeName(vibro, mode),
                Priority = -mode,
                Disabled = vibro.Mode == mode,
                Act = () => act(mode),
            });
        }
    }

    private string GetModeName(TechnovoidVibratorComponent vibro, int mode)
    {
        return Loc.GetString(mode == 0 ? "toy-mode-off" : vibro.Modes[mode - 1].Name.Id);
    }

    private static int GetNext(TechnovoidVibratorComponent vibro)
    {
        return (vibro.Mode + 1) % (vibro.Modes.Count + 1);
    }

    private void Choose(Entity<TechnovoidToyComponent> ent, EntityUid user, int chosen)
    {
        ent.Comp.Chosen = chosen;
        if (_catalog.TryGetInteraction(GetAction(ent), out var action))
            _popup.PopupEntity(action.Name, user, user);
    }

    private void Switch(Entity<TechnovoidVibratorComponent> ent, EntityUid user, int mode)
    {
        SetMode(ent, mode);
        _popup.PopupEntity(GetModeName(ent, mode), user, user);
    }

    private void Link(Entity<TechnovoidToyRemoteComponent> ent, EntityUid toy, EntityUid user)
    {
        ent.Comp.Linked = toy;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.Click, ent);
        _popup.PopupEntity(Loc.GetString("toy-remote-linked", ("toy", toy)), user, user);
    }

    private void LinkWorn(Entity<TechnovoidToyRemoteComponent> ent, EntityUid wearer, EntityUid user)
    {
        var worn = GetWorn(wearer);
        var last = ent.Comp.Linked is { } linked ? worn.IndexOf(linked) : -1;
        Link(ent, worn[(last + 1) % worn.Count], user);
    }

    private void Press(Entity<TechnovoidToyRemoteComponent> ent, EntityUid user, int? chosen)
    {
        if (ent.Comp.Linked is not { } toy || !TryComp(toy, out TechnovoidVibratorComponent? vibro))
        {
            Say("toy-remote-empty", user, user);
            return;
        }

        if (chosen is { } wanted && !IsMode(vibro, wanted))
            return;

        _audio.PlayPvs(ent.Comp.Click, ent);
        if (!_transform.InRange(user, toy, vibro.RemoteReach))
        {
            Say("toy-remote-far", user, user);
            return;
        }

        var wearer = GetWearer(toy);
        if ((wearer ?? vibro.Contact) is { } target && !_panel.AllowsToy(user, target))
        {
            Say("toy-no-consent", user, user);
            return;
        }

        var mode = chosen ?? GetNext(vibro);
        if (wearer != null)
        {
            vibro.Controller = user;
            if (wearer != user)
                Say(mode == 0 ? "toy-felt-off" : "toy-felt", wearer.Value, wearer.Value);
        }

        Switch((toy, vibro), user, mode);
    }
}
