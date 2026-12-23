using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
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
    private const int NameLines = 3;

    private const float Edge = 8f;
    private const float Radius = 230f;
    private const float CoreRadius = 88f;
    private const float CapHeight = CoreRadius * 0.36f;
    private const float SectorInner = CoreRadius + 8f;
    private const float SectorOuter = Radius - 15f;
    private const float SectorMiddle = (SectorInner + SectorOuter) / 2f;
    private const float SectorGap = 2f;
    private const float IconSize = 32f;
    private const float LabelGap = 3f;
    private const float LabelWidth = 118f;
    private const float StatusSpace = 44f;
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

    private readonly Font _font;
    private readonly Font _nameFont;
    private readonly Font _smallFont;
    private readonly Font _modeFont;

    private readonly PanelContainer _status;
    private readonly StyleBoxFlat _statusStyle;
    private readonly Label _statusLabel;
    private readonly Button _statusButton;

    private readonly List<RpWheelItem> _items = new();
    private readonly List<Vector2> _points = new();
    private readonly List<Vector2> _outline = new();

    private EntityUid _user;
    private EntityUid _target;
    private bool _targetErp;
    private bool _intimate;
    private RpConsentStatus _consent;
    private TimeSpan _consentUntil;
    private string? _category;
    private List<string> _title = new();
    private int _page;
    private int _catalogVersion;
    private RpScene _scene;
    private TimeSpan _nextReady;
    private Vector2 _mouse;

    public event Action<string>? OnAction;
    public event Action? OnCarry;
    public event Action? OnStopConsent;

    public IReadOnlyList<RpWheelItem> Items => _items;
    public Vector2 NormalPoint => Middle - new Vector2(0f, (CoreRadius + CapHeight) / 2f);
    public Vector2 IntimatePoint => Middle + new Vector2(0f, (CoreRadius + CapHeight) / 2f);

    private bool Self => _user == _target;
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

        _font = LobbyHudStyles.UiFont(_resources, 12, "Medium");
        _nameFont = LobbyHudStyles.UiFont(_resources, 13);
        _smallFont = LobbyHudStyles.MonoFont(_resources, 11);
        _modeFont = LobbyHudStyles.MonoFont(_resources, 12, true);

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
            VerticalAlignment = VAlignment.Bottom,
            MouseFilter = MouseFilterMode.Stop,
            Visible = false,
        };
        _status.AddChild(row);
        AddChild(_status);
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

    public void SetConsent(RpConsentStatus status, TimeSpan until)
    {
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
        if (_entManager.Deleted(_user) || _entManager.Deleted(_target) || _states.GetScene(_user, _target) == _scene)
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
        if (_category == null)
            Close();
        else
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
        if (item.Category != null)
        {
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

        OnAction?.Invoke(item.Actions[0].ID);
        if (_intimate && !Self && _consent != RpConsentStatus.Granted)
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

        _cfg.SetCVar(LuaMCVars.RpErpEnabled, true);
        _cfg.SaveToFile();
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

        _scene = _states.GetScene(_user, _target);
        var saved = _cfg.GetCVar(LuaMCVars.RpFavoriteInteractions).Split(',');
        var actions = _catalog.Interactions
            .Where(action => _catalog.Fits(action, _user, _target, _intimate) && action.FitsScene(_scene))
            .OrderBy(action => action.Order)
            .ThenBy(action => action.Name)
            .ToList();
        var favorites = actions.Where(action => saved.Contains(action.ID)).ToList();

        if (_category != null)
        {
            foreach (var action in _category == FavoritesId ? favorites : actions.Where(a => a.Category.ID == _category))
                _items.Add(new RpWheelItem(action.Name, _sprite.Frame0(action.Icon), null, new List<RpInteraction> { action }));

            if (_items.Count == 0)
            {
                OpenCategory(null);
                return;
            }
        }
        else
        {
            if (favorites.Count > 0)
                AddCategory(FavoritesId, Loc.GetString("rp-panel-favorites-category-name"), FavoritesIcon, favorites);

            foreach (var category in _catalog.Categories.OrderBy(c => !_intimate || c.Order <= ErpCategoryOrder).ThenBy(c => c.Order))
            {
                var inside = actions.Where(action => action.Category.ID == category.ID).ToList();
                if (inside.Count > 0)
                    AddCategory(category.ID, category.Name, category.Icon, inside);
            }

            if (!_intimate && !Self)
                _items.Add(new RpWheelItem(Loc.GetString("rp-wheel-carry"), _sprite.Frame0(CarryIcon), null, new List<RpInteraction>()));
        }

        _page = Math.Min(_page, Pages - 1);

        var width = MathF.Min(LabelWidth, 2f * SectorMiddle * MathF.Sin(SectorAngle / 2f) - 10f);
        foreach (var item in _items)
            item.Lines = Wrap(_font, item.Name, width, NameLines);

        var title = _category == null ? Identity.Name(_target, _entManager, _user)
            : _category == FavoritesId ? Loc.GetString("rp-panel-favorites-category-name")
            : _catalog.TryGetCategory(_category, out var opened) ? opened.Name
            : string.Empty;
        _title = Wrap(_nameFont, title, CoreRadius * 1.7f, 2);

        UpdateReady();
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
        var ranges = new Dictionary<float, bool>();

        foreach (var item in _items)
        {
            item.Ready = item.Category == null && item.Actions.Count == 0
                ? here && InRange(SharedInteractionSystem.InteractionRange)
                : awake && (item.Category != null || !blocked) && item.Actions.Any(action => InRange(action.Range));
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
        _status.Visible = _intimate && (!Self || !enabled || !_targetErp);
        if (!_status.Visible)
            return;

        var left = _consentUntil > now ? _consentUntil - now : TimeSpan.Zero;
        _statusLabel.Text = !enabled ? Loc.GetString("rp-wheel-erp-off")
            : !_targetErp ? Loc.GetString(Self ? "rp-wheel-erp-age" : "rp-panel-empty-erp-target")
            : _consent switch
            {
                RpConsentStatus.Waiting => Loc.GetString("rp-consent-status-waiting", ("seconds", (int) Math.Ceiling(left.TotalSeconds))),
                RpConsentStatus.Refused => Loc.GetString("rp-consent-status-refused", ("time", left.ToString(@"m\:ss"))),
                RpConsentStatus.Granted => Loc.GetString("rp-consent-status-granted"),
                _ => Loc.GetString("rp-consent-status-none"),
            };
        _statusStyle.BorderColor = RpPanelStyles.ErpHeaderBorder;

        _statusButton.Visible = !enabled || _targetErp && _consent == RpConsentStatus.Granted;
        _statusButton.Text = Loc.GetString(enabled ? "rp-consent-stop" : "rp-wheel-erp-enable");
        _statusButton.RemoveStyleClass(enabled ? RpPanelStyles.ButtonErp : DeadSpaceAHelpStyles.ProfileControlDanger);
        _statusButton.AddStyleClass(enabled ? DeadSpaceAHelpStyles.ProfileControlDanger : RpPanelStyles.ButtonErp);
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
            if (line.Length > 0 && TextWidth(font, longer, 1f) > width)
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

    private static float TextWidth(Font font, string text, float scale)
    {
        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
            width += font.GetCharMetrics(rune, scale)?.Advance ?? 0;

        return width;
    }

    private static Vector2 Direction(float angle)
    {
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}
