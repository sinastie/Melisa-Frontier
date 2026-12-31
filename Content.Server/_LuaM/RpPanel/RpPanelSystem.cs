using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server._Technovoid.Toys; // Technovoid
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent; // Technovoid
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private RpPanelCatalogSystem _catalog = default!;
    [Dependency] private RpStateSystem _states = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_LuaM/Interface/RpPanel/friendly.png"));

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RpPanelOwnerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RpPanelOwnerComponent, RpPanelOpenEvent>(OnOpenPanel);
        SubscribeLocalEvent<RpPanelOwnerComponent, BoundUIClosedEvent>(OnBoundUIClosed);
        SubscribeLocalEvent<RpPanelOwnerComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<RpPanelOwnerComponent, RpPanelSendMessage>(OnSendMessage);
        SubscribeLocalEvent<RpPanelOwnerComponent, RpPanelCustomEmoteMessage>(OnCustomEmote);
        SubscribeLocalEvent<RpPanelOwnerComponent, RpPanelSetArousalMessage>(OnSetArousal);
        SubscribeLocalEvent<RpPanelOwnerComponent, RpPanelStopConsentMessage>(OnStopConsent);
        InitializeErp();
        InitializePhrases();
        InitializeWheel();
        InitializeSpots();
    }

    private void OnMapInit(Entity<RpPanelOwnerComponent> entity, ref MapInitEvent args)
    {
        // --  движок молча режет сообщения связанного/оглушённого игрока; проверяем сами в CanAct, чтобы показать попап
        var interfaceData = new InterfaceData(
            clientType: "Content.Client._LuaM.RpPanel.RpPanelBoundUserInterface",
            requireInputValidation: false
        );

        _ui.SetUi(entity.Owner, RpPanelKey.Key, interfaceData);
        _ui.SetUi(entity.Owner, RpPanelKey.Wheel, new InterfaceData(
            clientType: "Content.Client._LuaM.RpPanel.RpWheelBoundUserInterface",
            requireInputValidation: false));
    }

    private void OnOpenPanel(Entity<RpPanelOwnerComponent> entity, ref RpPanelOpenEvent args)
    {
        if (IsValidUi(entity.Owner, args.Target))
            OpenPanel(entity, args.Target, RpPanelKey.Key);
    }

    private void OpenPanel(Entity<RpPanelOwnerComponent> entity, EntityUid target, RpPanelKey key)
    {
        var user = entity.Owner;
        if (!_interaction.IsAccessible(user, target))
        {
            Popup(user, "rp-panel-out-of-reach");
            return;
        }

        if (!CanOpen(user, target)) // Technovoid
            return;

        if (!_ui.TryOpenUi(user, key, user))
            return;

        entity.Comp.Target = target;
        UpdatePanel(user);
    }

    private void OnBoundUIClosed(Entity<RpPanelOwnerComponent> entity, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is not RpPanelKey key || _ui.IsUiOpen(entity.Owner, key == RpPanelKey.Key ? RpPanelKey.Wheel : RpPanelKey.Key))
            return;

        entity.Comp.Target = null;
    }

    private void OnSendMessage(Entity<RpPanelOwnerComponent> entity, ref RpPanelSendMessage args)
    {
        if (!TryGetTarget(entity, args.Actor, out var target))
            return;

        if (_catalog.TryGetInteraction(args.Interaction, out var interaction) && interaction.Hidden)
            return;

        var mood = Enum.IsDefined(args.Mood) ? args.Mood : RpErpMood.Auto;
        if (_toys.TryUse(args.Actor, target.Value, args.Interaction, new ToyStyle(args.PrivateMode, args.Dominance, mood))) // Technovoid
            return;

        ProcessInteraction(args.Actor, target.Value, args.Interaction, args.PrivateMode, args.Dominance, mood, GetEntity(args.Spot));
    }

    private void OnStopConsent(Entity<RpPanelOwnerComponent> entity, ref RpPanelStopConsentMessage args)
    {
        if (TryGetTarget(entity, args.Actor, out var target))
            StopConsent(args.Actor, target.Value);
    }

    private void OnSetArousal(Entity<RpPanelOwnerComponent> entity, ref RpPanelSetArousalMessage args)
    {
        if (args.Actor != entity.Owner || float.IsNaN(args.Value) || float.IsInfinity(args.Value))
            return;

        if (!IsAdult(args.Actor) || !IsErpEnabled(args.Actor))
            return;

        SetArousalLevel(args.Actor, args.Value);
    }

    private void OnCustomEmote(Entity<RpPanelOwnerComponent> entity, ref RpPanelCustomEmoteMessage args)
    {
        if (!TryGetTarget(entity, args.Actor, out var target))
            return;

        ProcessCustomInteraction(args.Actor, target.Value, args.Emote, args.PrivateMode);
    }

    private bool TryGetTarget(Entity<RpPanelOwnerComponent> entity, EntityUid actor, [NotNullWhen(true)] out EntityUid? target)
    {
        target = entity.Comp.Target;
        if (target == null || actor != entity.Owner)
            return false;

        if (!TerminatingOrDeleted(target.Value))
            return true;

        entity.Comp.Target = null;
        target = null;
        return false;
    }

    private void OnGetVerbs(Entity<RpPanelOwnerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        AddOwnStopVerbs(args.User, ent.Owner, args); // Technovoid

        if (!IsValidUi(args.User, ent.Owner))
            return;

        var user = args.User;

        args.Verbs.Add(new Verb
        {
            Act = () =>
            {
                var ev = new RpPanelOpenEvent(ent.Owner);
                RaiseLocalEvent(user, ref ev);
            },
            Text = Loc.GetString("rp-panel-open-verb"),
            Icon = VerbIcon,
            Priority = 2,
        });

        AddConsentVerb(user, ent.Owner, args);
        AddIntimacyVerbs(user, ent.Owner, args);
    }

    public bool ProcessInteraction(
        EntityUid user,
        EntityUid target,
        string interactionId,
        bool privateMode = false,
        int? dominanceOverride = null,
        RpErpMood? moodOverride = null,
        EntityUid? spot = null)
    {
        if (!_catalog.TryGetInteraction(interactionId, out var interaction))
            return false;

        if (!_catalog.MeetsRequirements(user, interaction.UserRequirements) ||
            !_catalog.MeetsRequirements(target, interaction.TargetRequirements))
            return false;

        if (interaction.Erp && !CanErp(user, target))
        {
            Popup(user, GetErpRefusal(user, target)); // Technovoid
            return false;
        }

        var self = user == target;
        if (!interaction.Climax && !interaction.IsFor(self))
            return false;

        var scene = _states.GetScene(user, target);
        if (spot != null && (!self || TerminatingOrDeleted(spot) || !_states.TryGetSpotScene(user, spot.Value, interaction, out scene)))
        {
            Popup(user, "rp-panel-target-unavailable");
            return false;
        }

        if (!interaction.FitsScene(scene))
        {
            _popup.PopupEntity(Loc.GetString("rp-panel-state-unfit", ("reason", interaction.DescribeUnmet(scene))), user, user, PopupType.SmallCaution);
            return false;
        }

        var privateFilter = privateMode ? Filter.Entities(user, target) : null;
        var dominance = Math.Clamp(dominanceOverride ?? GetErpDominance(user), -100, 100);
        var mood = moodOverride ?? GetErpMood(user);
        var feel = RpErpFeel.Create(dominance, mood, GetCurrentArousal(user));

        if (interaction.Erp && !MayAct(user, target, ErpConsent.GetNeed(interaction))) // Technovoid
        {
            AskConsent(user, target, interaction, privateMode, dominance, mood);
            return false;
        }

        if (interaction.Climax)
            return TryClimax(user, target, privateFilter, feel);

        if (!CanRunInteraction(user, target, interaction.Range, out var userPanel, interaction.Erp)) // Technovoid
            return false;

        if (interaction.Strip is { } slots && !slots.Any(slot => CanStrip(user, target, slot)))
        {
            Popup(user, "rp-panel-undress-nothing");
            return false;
        }

        if (spot != null && !TakeSpot((user, userPanel), scene.User,
                new RpSpotAction(spot.Value, interactionId, privateMode, dominance, mood, _timing.CurTime + SpotTime)))
            return false;

        var message = PickPhrase(interaction.GetSet(self), user, target, interaction.Erp ? feel : null, scene);
        if (message == null)
        {
            Popup(user, "rp-panel-target-unavailable");
            return false;
        }

        if (interaction.Erp)
            message = Dress(message, (user, userPanel), self, feel);

        RunInteraction(user, target, userPanel, interaction.Sound, message, privateMode);

        if (interaction.Strip != null)
            Strip(user, target, interaction.Strip);

        if (interaction.Erp)
            ApplyErp(user, target, interaction.MoanChance, feel, privateFilter);

        SpreadDiseases(user, target, interaction); // Technovoid
        return true;
    }

    public void ProcessCustomInteraction(EntityUid user, EntityUid target, RpCustomEmote emote, bool privateMode)
    {
        if (emote.Self != (user == target) || !Enum.IsDefined(emote.Kind) || !_prototype.HasIndex(emote.Category))
            return;

        var message = RpCustomEmote.Sanitize(emote.Message, RpCustomEmote.MaxMessageLength);
        if (message.Length == 0)
            return;

        SoundSpecifier? sound = null;
        if (emote.Sound is { } soundId)
        {
            if (!_prototype.TryIndex(soundId, out var soundProto))
                return;

            sound = soundProto.Sound;
        }

        if (!CanRunInteraction(user, target, RpCustomEmote.Range, out var userPanel))
            return;

        message = message.Replace(RpCustomEmote.TargetPlaceholder, Identity.Name(target, EntityManager, user));

        RunInteraction(user, target, userPanel, sound, message, privateMode);
    }

    private void RunInteraction(
        EntityUid user,
        EntityUid target,
        RpPanelOwnerComponent userPanel,
        SoundSpecifier? sound,
        string message,
        bool privateMode)
    {
        Filter? privateFilter = privateMode
            ? Filter.Entities(user, target)
            : null;

        userPanel.LastInteraction = _timing.CurTime;

        SendEmote(user, message, privateFilter);
        PlaySound(user, sound, privateFilter);
        ProcessLunge(user, target, privateFilter);
    }

    private void SendEmote(EntityUid source, string message, Filter? privateFilter)
    {
        if (privateFilter == null)
        {
            _chat.TrySendInGameICMessage(source, message, InGameICChatType.Emote, false, checkRadioPrefix: false);
            return;
        }

        var ent = Identity.Entity(source, EntityManager);
        var wrapped = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", FormattedMessage.EscapeText(Name(ent))),
            ("entity", ent),
            ("message", FormattedMessage.RemoveMarkupOrThrow(message)));

        _chatManager.ChatMessageToManyFiltered(privateFilter, ChatChannel.Emotes, message, wrapped, source, false, false, null);

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Private RP emote from {ToPrettyString(source):user}: {message}");
    }

    private void PlaySound(EntityUid user, SoundSpecifier? sound, Filter? privateFilter)
    {
        if (privateFilter != null)
            _audio.PlayEntity(sound, privateFilter, user, false);
        else
            _audio.PlayPvs(sound, user);
    }

    private void ProcessLunge(EntityUid user, EntityUid target, Filter? privateFilter)
    {
        if (user == target)
            return;

        var userXform = Transform(user);

        var invMatrix = _transform.GetInvWorldMatrix(userXform);
        var localPos = Vector2.Transform(_transform.GetMapCoordinates(target).Position, invMatrix);

        if (localPos.LengthSquared() <= 0f)
            return;

        localPos = userXform.LocalRotation.RotateVec(localPos);

        RaiseNetworkEvent(
            new RpLungeEvent(GetNetEntity(user), localPos),
            privateFilter ?? Filter.Pvs(user, entityManager: EntityManager));
    }

    private bool IsValidUi(EntityUid user, EntityUid target)
    {
        if (!HasComp<RpPanelOwnerComponent>(user) || !HasComp<RpPanelOwnerComponent>(target))
            return false;

        if (!IsPanelEnabled(user) || !IsPanelEnabled(target))
            return false;

        return !_mobState.IsIncapacitated(user) && !_mobState.IsIncapacitated(target);
    }

    private bool CanRunInteraction(
        EntityUid user,
        EntityUid target,
        float range,
        [NotNullWhen(true)] out RpPanelOwnerComponent? userPanel,
        bool erp = false) // Technovoid
    {
        if (!TryComp(user, out userPanel))
            return false;

        if (userPanel.LastInteraction + RpPanelOwnerComponent.Cooldown > _timing.CurTime)
            return false;

        if (!IsValidUi(user, target))
        {
            Popup(user, "rp-panel-target-unavailable");
            return false;
        }

        if (!CanAct(user, target, erp)) // Technovoid
            return false;

        if (!_interaction.InRangeAndAccessible(user, target, range))
        {
            Popup(user, "rp-panel-out-of-reach");
            return false;
        }

        return true;
    }

    private bool CanAct(EntityUid user, EntityUid target, bool erp = false) // Technovoid
    {
        if (!_actionBlocker.CanInteract(user, null) || !_actionBlocker.CanEmote(user))
        {
            Popup(user, $"rp-panel-blocked-self-{GetBlockReason(user)}");
            return false;
        }

        if (user == target)
            return true;

        if (!_actionBlocker.CanInteract(target, null) && !(erp && IsBoundPartner(user, target))) // Technovoid
        {
            Popup(user, $"rp-panel-blocked-target-{GetBlockReason(target)}");
            return false;
        }

        if (!_actionBlocker.CanInteract(user, target))
        {
            Popup(user, "rp-panel-blocked-target-busy");
            return false;
        }

        return true;
    }

    private string GetBlockReason(EntityUid uid)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffable) && !cuffable.CanStillInteract)
            return "cuffed";

        if (HasComp<SleepingComponent>(uid))
            return "asleep";

        if (HasComp<StunnedComponent>(uid))
            return "stunned";

        return "busy";
    }

    private void Popup(EntityUid user, string locId)
    {
        _popup.PopupEntity(Loc.GetString(locId), user, user, PopupType.SmallCaution);
    }

    private bool IsPanelEnabled(EntityUid uid)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return false;

        return _netCfg.GetClientCVar(actor.PlayerSession.Channel, LuaMCVars.RpPanelEnabled);
    }
}
