using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using Content.Shared._LuaM.RpPanel.Requirements;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._LuaM.RpPanel;

public sealed partial class RpPanelCatalogSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public const char SetSeparator = ':';

    private const string IconFolder = "/Textures/_LuaM/Interface/RpPanel";
    private const string RsiSeparator = ".rsi:";

    private static readonly RpCategoryPatch EmptyCategory = new();
    private static readonly RpInteractionPatch EmptyInteraction = new();

    private readonly Dictionary<string, RpCategory> _categories = new();
    private readonly Dictionary<string, RpInteraction> _interactions = new();

    public RpCatalogPatch Patch { get; private set; } = new();
    public int Version { get; private set; }
    public IReadOnlyCollection<RpCategory> Categories => _categories.Values;
    public IReadOnlyCollection<RpInteraction> Interactions => _interactions.Values;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        if (_net.IsClient)
            SubscribeNetworkEvent<RpCatalogEvent>(ev => Apply(ev.Patch));

        Apply(Patch);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<RpInteractionPrototype>() || args.WasModified<RpInteractionCategoryPrototype>())
            Apply(Patch);
    }

    public bool TryGetCategory(string id, [NotNullWhen(true)] out RpCategory? category)
    {
        return _categories.TryGetValue(id, out category);
    }

    public bool TryGetInteraction(string id, [NotNullWhen(true)] out RpInteraction? interaction)
    {
        return _interactions.TryGetValue(id, out interaction);
    }

    public bool Fits(RpInteraction interaction, EntityUid user, EntityUid target, bool erp)
    {
        return !interaction.Hidden
               && interaction.Erp == erp
               && interaction.IsFor(user == target)
               && (interaction.Strip is not { } slots || slots.Any(slot => _inventory.TryGetSlotEntity(target, slot, out _)))
               && MeetsRequirements(user, interaction.UserRequirements)
               && MeetsRequirements(target, interaction.TargetRequirements);
    }

    public bool MeetsRequirements(EntityUid uid, List<RpRequirement>? requirements)
    {
        return requirements == null || requirements.All(requirement => requirement.IsAvailable(uid, EntityManager));
    }

    public bool IsEditable(string set)
    {
        return set == RpPhraseDatasets.ClimaxFemale.Id
               || set == RpPhraseDatasets.ClimaxMale.Id
               || _interactions.Values.Any(i => !i.Climax && (i.TargetSet == set || i.SelfSet == set));
    }

    public void Apply(RpCatalogPatch patch)
    {
        Patch = patch;
        Version++;
        _categories.Clear();
        _interactions.Clear();

        foreach (var proto in _prototype.EnumeratePrototypes<RpInteractionCategoryPrototype>())
        {
            AddCategory(proto.ID, proto, patch.Categories.GetValueOrDefault(proto.ID, EmptyCategory));
        }

        foreach (var (id, category) in patch.Categories)
        {
            if (!_categories.ContainsKey(id))
                AddCategory(id, null, category);
        }

        foreach (var proto in _prototype.EnumeratePrototypes<RpInteractionPrototype>())
        {
            AddInteraction(proto.ID, proto, patch.Interactions.GetValueOrDefault(proto.ID, EmptyInteraction), false);
        }

        foreach (var (id, interaction) in patch.Interactions)
        {
            if (_interactions.ContainsKey(id))
                continue;

            RpInteractionPrototype? source = null;
            if (interaction.Copy != null)
                _prototype.TryIndex(interaction.Copy, out source);

            AddInteraction(id, source, interaction, true);
        }
    }

    private void AddCategory(string id, RpInteractionCategoryPrototype? proto, RpCategoryPatch patch)
    {
        var name = patch.Name ?? (proto == null ? null : Loc.GetString($"rp-panel-category-{ToKebabCase(id)}-name"));
        if (name == null)
            return;

        _categories[id] = new RpCategory
        {
            ID = id,
            Name = name,
            Icon = GetIcon(patch.Icon, proto?.Icon),
            Order = patch.Order ?? proto?.Order ?? int.MaxValue,
            Hidden = patch.Hidden,
        };
    }

    private void AddInteraction(string id, RpInteractionPrototype? proto, RpInteractionPatch patch, bool custom)
    {
        var name = patch.Name ?? (custom ? null : Loc.GetString($"rp-panel-interaction-{ToKebabCase(id)}-name"));
        if (name == null || !TryGetCategory(patch.Category, proto, out var category))
            return;

        var target = custom ? null : proto?.Messages?.Id;
        var self = custom ? null : proto?.SelfMessages?.Id;
        var targetSet = target ?? $"{id}{SetSeparator}target";
        var selfSet = self ?? $"{id}{SetSeparator}self";

        _interactions[id] = new RpInteraction
        {
            ID = id,
            Name = name,
            Category = category,
            TargetSet = targetSet,
            SelfSet = selfSet,
            Icon = GetIcon(patch.Icon, proto?.Icon),
            Kind = patch.Kind ?? proto?.Kind ?? RpInteractionKind.Soft,
            Sound = patch.Sound == null ? proto?.Sound : GetSound(patch.Sound),
            Range = patch.Range ?? proto?.Range ?? RpCustomEmote.Range,
            MoanChance = patch.Moan ?? proto?.MoanChance ?? 0f,
            Erp = proto is { Erp: true } || (patch.Erp ?? proto == null),
            Quick = patch.Quick ?? proto?.Quick ?? false,
            QuickSex = patch.QuickSex == null ? proto?.QuickSex : GetSex(patch.QuickSex.Value),
            Climax = !custom && proto is { Climax: true },
            Strip = proto?.Strip,
            Custom = custom,
            ForTarget = target != null || Patch.Sets.Contains(targetSet),
            ForSelf = self != null || Patch.Sets.Contains(selfSet),
            Hidden = patch.Hidden || category.Hidden,
            Order = patch.Order ?? 0,
            UserRequirements = GetRequirements(proto?.UserRequirements, patch.UserSex),
            TargetRequirements = GetRequirements(proto?.TargetRequirements, patch.TargetSex),
            UserRule = GetRule(id, patch.UserState ?? proto?.UserState),
            TargetRule = GetRule(id, patch.TargetState ?? proto?.TargetState),
        };
    }

    private bool TryGetCategory(string? id, RpInteractionPrototype? proto, [NotNullWhen(true)] out RpCategory? category)
    {
        category = null;
        return id != null && _categories.TryGetValue(id, out category)
               || proto != null && _categories.TryGetValue(proto.Category.Id, out category);
    }

    private RpStateRule? GetRule(string id, string? text)
    {
        if (!RpStateRule.TryParse(text, out var rule))
            Log.Error($"{id}: не понято условие \"{text}\"");

        return rule;
    }

    private SoundSpecifier? GetSound(string id)
    {
        if (_prototype.TryIndex<RpCustomSoundPrototype>(id, out var sound))
            return sound.Sound;

        return _prototype.HasIndex<SoundCollectionPrototype>(id)
            ? new SoundCollectionSpecifier(id, AudioParams.Default.WithVariation(0.05f))
            : null;
    }

    private static SpriteSpecifier GetIcon(string? icon, SpriteSpecifier? standard)
    {
        if (icon == null)
            return standard ?? new SpriteSpecifier.Texture(new ResPath($"{IconFolder}/heart_icon.png"));

        var split = icon.IndexOf(RsiSeparator, StringComparison.Ordinal);
        if (split > 0)
        {
            var state = split + RsiSeparator.Length;
            return new SpriteSpecifier.Rsi(new ResPath(icon[..(state - 1)]), icon[state..]);
        }

        return new SpriteSpecifier.Texture(new ResPath(icon.Contains('/')
            ? $"/Textures/{icon}"
            : $"{IconFolder}/{icon}.png"));
    }

    private static Sex? GetSex(RpPhraseSex sex)
    {
        return sex switch
        {
            RpPhraseSex.Female => Sex.Female,
            RpPhraseSex.Male => Sex.Male,
            _ => null,
        };
    }

    private static List<RpRequirement>? GetRequirements(List<RpRequirement>? standard, RpPhraseSex? patch)
    {
        if (patch == null)
            return standard;

        var requirements = standard?.Where(r => r is not SexRequirement).ToList() ?? new List<RpRequirement>();
        if (GetSex(patch.Value) is { } sex)
            requirements.Add(new SexRequirement { Sex = sex });

        return requirements;
    }

    public static string ToKebabCase(string value)
    {
        var builder = new StringBuilder(value.Length * 2);

        for (var i = 0; i < value.Length; i++)
        {
            var character = value[i];

            if (char.IsUpper(character))
            {
                if (i > 0)
                    builder.Append('-');

                builder.Append(char.ToLowerInvariant(character));
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
