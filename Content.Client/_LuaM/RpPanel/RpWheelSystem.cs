using System.Numerics;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._LuaM.RpPanel;

public sealed partial class RpWheelSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RpStateSystem _states = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedVerbSystem _verbs = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> BedsheetTag = "Bedsheet";

    public Vector2 ClickPosition { get; private set; }
    public EntityUid? Spot { get; private set; }
    public TimeSpan CooldownEnd { get; set; }
    public bool SelfIntimate { get; set; }
    public bool TargetIntimate { get; set; }

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(ContentKeyFunctions.RpWheel, new PointerInputCmdHandler(OnWheel, outsidePrediction: true))
            .Register<RpWheelSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<RpWheelSystem>();
    }

    private bool OnWheel(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (_player.LocalEntity is not { } user ||
            !HasComp<RpPanelOwnerComponent>(user) ||
            args.EntityUid.IsValid() && IsClientSide(args.EntityUid) ||
            !_cfg.GetCVar(LuaMCVars.RpPanelEnabled) ||
            _mobState.IsIncapacitated(user))
            return false;

        var target = args.EntityUid;
        EntityUid? spot = null;
        if (!HasComp<RpPanelOwnerComponent>(target))
        {
            spot = GetSpot(user, target, args.Coordinates);
            if (spot == null)
                return false;

            target = user;
        }

        if (_mobState.IsIncapacitated(target))
            return false;

        if (spot != null && !_interaction.InRangeUnobstructed(user, spot.Value))
        {
            if (_states.GetSpotState(spot.Value) == RpState.NearWall)
                return false;

            _popup.PopupEntity(Loc.GetString("rp-panel-out-of-reach"), user, PopupType.SmallCaution);
            return true;
        }

        Spot = spot;
        ClickPosition = args.ScreenCoordinates.Position;
        RaiseNetworkEvent(new RpWheelRequestEvent(GetNetEntity(target)));
        return true;
    }

    private EntityUid? GetSpot(EntityUid user, EntityUid clicked, EntityCoordinates point)
    {
        if (!clicked.IsValid())
            return _states.FindSpot(point);

        if (_states.GetSpotState(clicked) != RpState.None)
            return clicked;

        var cover = _tags.HasTag(clicked, BedsheetTag) ||
                    !HasComp<ItemComponent>(clicked) && _verbs.GetLocalVerbs(clicked, user, typeof(AlternativeVerb)).Count == 0;
        return cover ? _states.FindSpot(point) : null;
    }
}
