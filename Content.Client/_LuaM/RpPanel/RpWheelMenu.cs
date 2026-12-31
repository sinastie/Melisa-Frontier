using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client._Technovoid.Toys; // Technovoid
using Content.Client.Stylesheets;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent; // Technovoid
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._LuaM.RpPanel;

public sealed partial class RpWheelMenu : BaseWindow, IWindowPopoutExcluded
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IResourceCache _resources = default!;

    public const int PageSize = 10;

    private const string FavoritesId = "Favorites";
    private const int MinSectors = 3;
    private const int ErpAge = 18;
    private const int ErpCategoryOrder = 9;

    private const float Edge = 8f;
    private const float Radius = 230f;
    private const float CoreRadius = 88f;
    private const float CapHeight = CoreRadius * 0.36f;
    private const float SectorInner = CoreRadius + 8f;
    private const float SectorOuter = Radius - 15f;
    private const float SectorMiddle = (SectorInner + SectorOuter) / 2f;
    private const float SectorGap = 2f;
    private const float StatusSpace = 144f; // Technovoid
    private const float ArcStep = MathF.Tau / 96f;

    private static readonly Vector2 Middle = new(Edge + Radius, Edge + Radius);
    private static readonly TimeSpan ReadyCooldown = TimeSpan.FromMilliseconds(250);
    private static readonly SpriteSpecifier FavoritesIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/NavMap/beveled_star.png"));
    private static readonly SpriteSpecifier CarryIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_LuaM/Interface/RpPanel/pat_shoulders.png"));

    private static readonly Color SectorColor = Color.FromHex("#0E1315").WithAlpha(0.94f);
    private static readonly Color EmptyColor = Color.FromHex("#0E1315").WithAlpha(0.5f);

    private readonly SpriteSystem _sprite;
    private readonly SharedInteractionSystem _interaction;
    private readonly MobStateSystem _mobState;
    private readonly RpPanelCatalogSystem _catalog;
    private readonly RpStateSystem _states;
    private readonly RpWheelSystem _wheel;
    private readonly ToySystem _toys; // Technovoid
    private readonly ToyModesBar _toyModes; // Technovoid
    private readonly List<EntityUid> _held = new(); // Technovoid

    private readonly Font _font;
    private readonly Font _nameFont;
    private readonly Font _smallFont;
    private readonly Font _modeFont;

    private readonly PanelContainer _status;
    private readonly StyleBoxFlat _statusStyle;
    private readonly Label _statusLabel;
    private readonly Button _statusButton;
    private readonly RpMoodBar _moods;

    private readonly List<RpWheelItem> _items = new();
    private readonly List<Vector2> _points = new();
    private readonly List<Vector2> _outline = new();

    private EntityUid _user;
    private EntityUid _target;
    private bool _targetErp;
    private bool _intimate;
    private RpConsentStatus _consent;
    private TimeSpan _consentUntil;
    private ConsentGroup _open; // Technovoid
    private bool _canStop; // Technovoid
    private string? _category;
    private List<string> _title = new();
    private int _page;
    private int _catalogVersion;
    private RpScene _scene;
    private TimeSpan _nextReady;
    private Vector2 _mouse;

    public event Action<string, EntityUid?>? OnAction;
    public event Action? OnCarry;
    public event Action? OnStopConsent;

    public EntityUid? Spot { get; set; }
    public RpErpMood Mood => _moods.Mood;
    public RpWheelLayout Layout { get; }
    public IReadOnlyList<RpWheelItem> Items => _items;
    public Vector2 NormalPoint => Middle - new Vector2(0f, (CoreRadius + CapHeight) / 2f);
    public Vector2 IntimatePoint => Middle + new Vector2(0f, (CoreRadius + CapHeight) / 2f);

    private bool Self => _user == _target;
    private bool Agreed => _consent == RpConsentStatus.Granted || _consent == RpConsentStatus.None && _open == ConsentGroup.All; // Technovoid
    private int Pages => Math.Max(1, (_items.Count + PageSize - 1) / PageSize);
    private int Sectors => Pages > 1 ? PageSize : Math.Max(MinSectors, _items.Count);
    private float SectorAngle => MathF.Tau / Sectors;
    private float SectorStart => -(MathF.PI + SectorAngle) / 2f;

    public RpWheelMenu()
    {
        IoCManager.InjectDependencies(this);

        _sprite = _entManager.System<SpriteSystem>();
        _interaction = _entManager.System<SharedInteractionSystem>();
        _mobState = _entManager.System<MobStateSystem>();
        _catalog = _entManager.System<RpPanelCatalogSystem>();
        _states = _entManager.System<RpStateSystem>();
        _wheel = _entManager.System<RpWheelSystem>();
        _toys = _entManager.System<ToySystem>(); // Technovoid

        _font = LobbyHudStyles.UiFont(_resources, 12, "Medium");
        _nameFont = LobbyHudStyles.UiFont(_resources, 13);
        _smallFont = LobbyHudStyles.MonoFont(_resources, 11);
        _modeFont = LobbyHudStyles.MonoFont(_resources, 12, true);

        Layout = new RpWheelLayout(new[]
        {
            new RpWheelStep(_font, 32f, 3),
            new RpWheelStep(_font, 26f, 3),
            new RpWheelStep(LobbyHudStyles.UiFont(_resources, 11, "Medium"), 26f, 3),
            new RpWheelStep(LobbyHudStyles.UiFont(_resources, 11, "Medium"), 22f, 4),
            new RpWheelStep(LobbyHudStyles.UiFont(_resources, 10, "Medium"), 20f, 4),
            new RpWheelStep(LobbyHudStyles.UiFont(_resources, 9, "Medium"), 18f, 4),
            new RpWheelStep(LobbyHudStyles.UiFont(_resources, 9, "Medium"), 14f, 4),
        }, SectorInner, SectorOuter);

        Resizable = false;
        MouseFilter = MouseFilterMode.Stop;
        SetSize = new Vector2((Edge + Radius) * 2f, (Edge + Radius) * 2f + StatusSpace);

        _statusStyle = new StyleBoxFlat
        {
            BackgroundColor = SectorColor,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 10,
            ContentMarginRightOverride = 10,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };
        _statusLabel = new Label { VerticalAlignment = VAlignment.Center, FontOverride = _font };
        _statusButton = new Button { VerticalAlignment = VAlignment.Center };
        _statusButton.OnPressed += _ => PressStatus();

        var row = new BoxContainer { SeparationOverride = 8 };
        row.AddChild(_statusLabel);
        row.AddChild(_statusButton);
        _status = new PanelContainer
        {
            PanelOverride = _statusStyle,
            HorizontalAlignment = HAlignment.Center,
            MouseFilter = MouseFilterMode.Stop,
            Visible = false,
        };
        _status.AddChild(row);
        _moods = new RpMoodBar { HorizontalAlignment = HAlignment.Center, MouseFilter = MouseFilterMode.Stop, Visible = false };

        _toyModes = new ToyModesBar(true) { HorizontalAlignment = HAlignment.Center, MouseFilter = MouseFilterMode.Stop, Visible = false }; // Technovoid

        var under = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0f, (Edge + Radius) * 2f, 0f, 0f),
        };
        under.AddChild(_status);
        under.AddChild(_moods);
        under.AddChild(_toyModes); // Technovoid
        AddChild(under);
    }

    public void OpenAt(Vector2 screenPosition)
    {
        Open();
        var room = Vector2.Max(Vector2.Zero, UserInterfaceManager.WindowRoot.Size - SetSize);
        LayoutContainer.SetPosition(this, Vector2.Clamp(screenPosition / UIScale - Middle, Vector2.Zero, room));
        _mouse = UserInterfaceManager.MousePositionScaled.Position - Position - Middle;
    }

    public void SetTarget(EntityUid user, EntityUid target, bool erp)
    {
        var changed = _user != user || _target != target;
        _user = user;
        _toyModes.User = user; // Technovoid
        _target = target;
        _targetErp = Self ? IsAdult(user) : erp;

        if (!changed)
        {
            UpdateReady();
            return;
        }

        _intimate = Self ? _wheel.SelfIntimate : _wheel.TargetIntimate;
        OpenCategory(null);
    }

    public void SetConsent(RpConsentStatus status, TimeSpan until, ConsentGroup open, bool canStop) // Technovoid
    {
        _open = open; // Technovoid
        _canStop = canStop; // Technovoid
        var answered = _consent == RpConsentStatus.Waiting && status == RpConsentStatus.Granted;
        _consent = status;
        _consentUntil = until;
        UpdateReady();

        if (!answered)
            return;

        _wheel.CooldownEnd = _timing.CurTime + RpPanelOwnerComponent.Cooldown;
        UserInterfaceManager.DeferAction(Close);
    }

    public Vector2 GetPoint(int index)
    {
        return Middle + Direction(SectorStart + (index % PageSize + 0.5f) * SectorAngle) * SectorMiddle;
    }

    protected override bool HasPoint(Vector2 point)
    {
        return true;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _mouse = args.RelativePosition - Middle;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        args.Handle();

        if (args.Delta.Y != 0f)
            _page = (_page + (args.Delta.Y < 0f ? 1 : Pages - 1)) % Pages;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            args.Handle();
            GoBack();
            return;
        }

        if (args.Function != EngineKeyFunctions.UIClick &&
            args.Function != ContentKeyFunctions.RpWheel &&
            args.Function != ContentKeyFunctions.AltActivateItemInWorld)
            return;

        args.Handle();

        var offset = args.RelativePosition - Middle;
        var distance = offset.Length();
        if (distance > Radius)
            Close();
        else if (distance > CoreRadius)
            Pick(GetIndex(offset));
        else if (MathF.Abs(offset.Y) > CapHeight)
            SetMode(offset.Y > 0f);
        else
            GoBack();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_catalogVersion != _catalog.Version)
            Rebuild();
        else if (_timing.CurTime >= _nextReady)
            Refresh();
    }

    private void Refresh()
    {
        if (_entManager.Deleted(_user) || _entManager.Deleted(_target) || _states.GetScene(_user, _target) == _scene && !_toys.RefreshHeld(_user, _held)) // Technovoid
            UpdateReady();
        else
            Rebuild();
    }

    private void SetMode(bool intimate)
    {
        if (_intimate == intimate)
            return;

        _intimate = intimate;
        if (Self)
            _wheel.SelfIntimate = intimate;
        else
            _wheel.TargetIntimate = intimate;

        OpenCategory(null);
    }

    private void GoBack()
    {
        if (_category == null && Spot == null)
        {
            Close();
            return;
        }

        if (_category == null)
            Spot = null;

        OpenCategory(null);
    }

    private void OpenCategory(string? category)
    {
        _category = category;
        _page = 0;
        Rebuild();
    }

    private int GetIndex(Vector2 offset)
    {
        var distance = offset.Length();
        if (distance < SectorInner || distance > SectorOuter)
            return -1;

        var turn = (MathF.Atan2(offset.Y, offset.X) - SectorStart + MathF.Tau * 2f) % MathF.Tau;
        var index = _page * PageSize + Math.Min((int) (turn / SectorAngle), Sectors - 1);
        return index < _items.Count ? index : -1;
    }

    private void Pick(int index)
    {
        if (index < 0)
            return;

        var item = _items[index];
        if (item.Folder)
        {
            Spot = item.Spot;
            OpenCategory(item.Category);
            return;
        }

        if (!item.Ready)
            return;

        if (item.Actions.Count == 0)
        {
            OnCarry?.Invoke();
            Close();
            return;
        }

        if (_wheel.CooldownEnd > _timing.CurTime)
            return;

        OnAction?.Invoke(item.Actions[0].ID, Spot);
        if (_intimate && !Self && !Agreed && !ErpConsent.Covers(_open, ErpConsent.GetNeed(item.Actions[0]))) // Technovoid
            return;

        _wheel.CooldownEnd = _timing.CurTime + RpPanelOwnerComponent.Cooldown;
        Close();
    }

    private void PressStatus()
    {
        if (_cfg.GetCVar(LuaMCVars.RpErpEnabled))
        {
            OnStopConsent?.Invoke();
            return;
        }

        ErpConsent.Choose(_cfg, ConsentMode.Partial); // Technovoid
        UpdateReady();
    }

    private void Rebuild()
    {
        _catalogVersion = _catalog.Version;
        _items.Clear();

        if (_entManager.Deleted(_user) || _entManager.Deleted(_target))
        {
            _title.Clear();
            return;
        }

        if (Spot is { } place && _entManager.Deleted(place))
            Spot = null;

        _scene = _states.GetScene(_user, _target);
        var saved = _cfg.GetCVar(LuaMCVars.RpFavoriteInteractions).Split(',');
        var actions = _catalog.Interactions
            .Where(action => _catalog.Fits(action, _user, _target, _intimate))
            .OrderBy(action => action.Order)
            .ThenBy(action => action.Name)
            .ToList();
        var spots = Self ? _states.GetSpots(_user) : new Dictionary<RpState, EntityUid>();
        var onSpots = spots
            .Where(spot => Spot == null && !_scene.User.HasFlag(spot.Key))
            .Select(spot => (spot.Key, Spot: spot.Value, Actions: GetSpotActions(actions, spot.Value)))
            .Where(spot => spot.Actions.Count > 0)
            .ToList();
        actions = Spot == null ? actions.Where(action => action.FitsScene(_scene)).ToList() : GetSpotActions(actions, Spot.Value);
        var favorites = actions.Where(action => saved.Contains(action.ID)).ToList();

        if (_category != null)
        {
            AddActions(_category == FavoritesId ? favorites : actions.Where(a => a.Category.ID == _category));

            if (_items.Count == 0)
            {
                OpenCategory(null);
                return;
            }
        }
        else if (Spot != null)
        {
            AddActions(actions);
        }
        else
        {
            if (favorites.Count > 0)
                AddCategory(FavoritesId, Loc.GetString("rp-panel-favorites-category-name"), FavoritesIcon, favorites);

            foreach (var (state, spot, inside) in onSpots)
            {
                var name = Loc.GetString($"rp-wheel-spot-{RpPanelCatalogSystem.ToKebabCase(state.ToString())}");
                if (_entManager.GetComponent<MetaDataComponent>(spot).EntityPrototype is { } prototype)
                    _items.Add(new RpWheelItem(name, _sprite.Frame0(prototype), null, inside, spot));
            }

            foreach (var category in _catalog.Categories.OrderBy(c => c.ID != ToySystem.PanelCategory).ThenBy(c => !_intimate || c.Order <= ErpCategoryOrder).ThenBy(c => c.Order)) // Technovoid
            {
                var inside = actions.Where(action => action.Category.ID == category.ID).ToList();
                if (inside.Count > 0)
                    AddCategory(category.ID, category.Name, category.Icon, inside);
            }

            if (!_intimate && !Self)
                _items.Add(new RpWheelItem(Loc.GetString("rp-wheel-carry"), _sprite.Frame0(CarryIcon), null, new List<RpInteraction>()));
        }

        _page = Math.Min(_page, Pages - 1);

        var count = _smallFont.GetLineHeight(1f);
        for (var i = 0; i < _items.Count; i++)
        {
            var from = SectorStart + i % PageSize * SectorAngle;
            _items[i].Label = Layout.Fit(_items[i].Name, from, from + SectorAngle, _items[i].Folder ? count : 0f);
        }

        var title = Spot is { } opened ? _entManager.GetComponent<MetaDataComponent>(opened).EntityName
            : _category == null ? Identity.Name(_target, _entManager, _user)
            : _category == FavoritesId ? Loc.GetString("rp-panel-favorites-category-name")
            : _catalog.TryGetCategory(_category, out var current) ? current.Name
            : string.Empty;
        _title = Wrap(_nameFont, title, CoreRadius * 1.7f, 2);

        UpdateReady();
    }

    private List<RpInteraction> GetSpotActions(List<RpInteraction> actions, EntityUid spot)
    {
        return actions.Where(action => _states.TryGetSpotScene(_user, spot, action, out _)).ToList();
    }

    private void AddActions(IEnumerable<RpInteraction> actions)
    {
        foreach (var action in actions)
            _items.Add(new RpWheelItem(action.Name, _toys.GetIcon(_user, action.ID) ?? _sprite.Frame0(action.Icon), null, new List<RpInteraction> { action })); // Technovoid
    }

    private void AddCategory(string id, string name, SpriteSpecifier icon, List<RpInteraction> actions)
    {
        _items.Add(new RpWheelItem(name, _sprite.Frame0(icon), id, actions));
    }

    private void UpdateReady()
    {
        var now = _timing.CurTime;
        _nextReady = now + ReadyCooldown;

        if (_consent == RpConsentStatus.Refused && now >= _consentUntil)
            _consent = RpConsentStatus.None;

        var enabled = _cfg.GetCVar(LuaMCVars.RpErpEnabled);
        var blocked = _intimate && (!enabled || !_targetErp ||
                                    !Self && _consent is RpConsentStatus.Waiting or RpConsentStatus.Refused);
        UpdateStatus(enabled, now);

        var here = !_entManager.Deleted(_user) && !_entManager.Deleted(_target) && !_mobState.IsIncapacitated(_user);
        var awake = here && !_mobState.IsIncapacitated(_target);
        var near = Spot is not { } spot || !_entManager.Deleted(spot) && _interaction.InRangeUnobstructed(_user, spot);
        var ranges = new Dictionary<float, bool>();

        foreach (var item in _items)
        {
            item.Ready = !item.Folder && item.Actions.Count == 0
                ? here && InRange(SharedInteractionSystem.InteractionRange)
                : awake && near && (item.Folder || !blocked) && item.Actions.Any(action => InRange(action.Range));
        }

        bool InRange(float range)
        {
            if (!ranges.TryGetValue(range, out var inRange))
                ranges[range] = inRange = _interaction.InRangeAndAccessible(_user, _target, range);

            return inRange;
        }
    }

    private void UpdateStatus(bool enabled, TimeSpan now)
    {
        _status.Visible = _intimate;
        _moods.Visible = _intimate && enabled && _targetErp;
        _toyModes.Visible = _moods.Visible; // Technovoid
        if (!_intimate)
            return;

        var level = GetArousal(_user);
        _moods.ShowLevel(_cfg.GetCVar(LuaMCVars.RpErpDominance), level);

        var left = _consentUntil > now ? _consentUntil - now : TimeSpan.Zero;
        _statusLabel.Text = !enabled ? Loc.GetString("rp-wheel-erp-off")
            : !_targetErp ? Loc.GetString(Self ? "rp-wheel-erp-age" : "rp-panel-empty-erp-target")
            : Self ? Loc.GetString("rp-wheel-level-self", ("user", Stage(level)))
            : _consent switch
            {
                RpConsentStatus.Waiting => Loc.GetString("rp-consent-status-waiting", ("seconds", (int) Math.Ceiling(left.TotalSeconds))),
                RpConsentStatus.Refused => Loc.GetString("rp-consent-status-refused", ("time", left.ToString(@"m\:ss"))),
                _ when Agreed => Loc.GetString("rp-wheel-level-both", ("user", Stage(level)), ("target", Stage(GetArousal(_target)))), // Technovoid
                _ when _open != ConsentGroup.None => Loc.GetString("technovoid-consent-status-partial"), // Technovoid
                _ => Loc.GetString("rp-consent-status-none"),
            };
        _statusStyle.BorderColor = RpPanelStyles.ErpHeaderBorder;

        _statusButton.Visible = !enabled || !Self && _targetErp && _canStop; // Technovoid
        _statusButton.Text = Loc.GetString(enabled ? "rp-consent-stop" : "rp-wheel-erp-enable");
        _statusButton.RemoveStyleClass(enabled ? RpPanelStyles.ButtonErp : DeadSpaceAHelpStyles.ProfileControlDanger);
        _statusButton.AddStyleClass(enabled ? DeadSpaceAHelpStyles.ProfileControlDanger : RpPanelStyles.ButtonErp);
    }

    private float GetArousal(EntityUid uid)
    {
        return _entManager.TryGetComponent<RpArousalComponent>(uid, out var arousal) ? arousal.GetValue(_timing.CurTime) : 0f;
    }

    private static string Stage(float value)
    {
        return RpPanelWindow.GetStage(value).ToLowerInvariant();
    }

    private bool IsAdult(EntityUid uid)
    {
        return _entManager.TryGetComponent<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.Age >= ErpAge;
    }

    private static List<string> Wrap(Font font, string text, float width, int max)
    {
        var lines = new List<string>();
        var line = string.Empty;

        foreach (var word in text.Split(' '))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && RpWheelLayout.TextWidth(font, longer, 1f) > width)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }

        lines.Add(line);
        if (lines.Count > max)
        {
            lines.RemoveRange(max, lines.Count - max);
            lines[max - 1] = $"{lines[max - 1]}...";
        }

        return lines;
    }

    private static Vector2 Direction(float angle)
    {
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}
