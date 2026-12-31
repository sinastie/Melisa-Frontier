using System.Numerics;
using Content.Client.Humanoid;
using Content.Shared._Technovoid.Wardrobe;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Wardrobe;

public sealed class WardrobeDoll : SpriteView
{
    private static readonly Direction[] Turns = [Direction.South, Direction.West, Direction.North, Direction.East];

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPlayerManager _players = IoCManager.Resolve<IPlayerManager>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly HashSet<string> _worn = new();
    private EntityUid? _doll;
    private int _turn;

    public bool BothSexes { get; private set; }
    public bool Female { get; private set; }

    public WardrobeDoll()
    {
        Stretch = StretchMode.None;
        Scale = new Vector2(6f, 6f);
        OverrideDirection = Turns[0];
        SetSize = new Vector2(192f, 192f);
        RectClipContent = true;
    }

    public void Build()
    {
        Clear();
        var player = _players.LocalEntity;
        var species = SharedHumanoidAppearanceSystem.DefaultSpecies;
        if (_entities.TryGetComponent(player, out HumanoidAppearanceComponent? own))
            species = own.Species;

        var kind = _prototypes.Index(species);
        var doll = _entities.SpawnEntity(kind.DollPrototype, MapCoordinates.Nullspace);
        _doll = doll;
        if (_entities.TryGetComponent(doll, out HumanoidAppearanceComponent? humanoid))
        {
            var appearance = _entities.System<HumanoidAppearanceSystem>();
            if (own != null)
                appearance.CloneAppearance(player!.Value, doll, own, humanoid);

            appearance.RefreshAnnouncementAppearance((doll, humanoid));
            Female = humanoid.Sex == Sex.Female;
        }

        BothSexes = kind.Sexes.Contains(Sex.Male) && kind.Sexes.Contains(Sex.Female);
        SetEntity(doll);
    }

    public void Turn(int step)
    {
        _turn = (_turn + step + Turns.Length) % Turns.Length;
        OverrideDirection = Turns[_turn];
    }

    public void SwapSex()
    {
        if (_doll is not { } doll || !_entities.TryGetComponent(doll, out HumanoidAppearanceComponent? humanoid))
            return;

        Female = !Female;
        var appearance = _entities.System<HumanoidAppearanceSystem>();
        appearance.SetSex(doll, Female ? Sex.Female : Sex.Male, false, humanoid);
        appearance.RefreshAnnouncementAppearance((doll, humanoid));
    }

    public void Dress(IEnumerable<KeyValuePair<WardrobeShelf, EntProtoId>> outfit)
    {
        if (_doll is not { } doll)
            return;

        var inventory = _entities.System<InventorySystem>();
        var catalog = _entities.System<WardrobeCatalogSystem>();
        foreach (var slot in _worn)
        {
            if (inventory.TryUnequip(doll, slot, out var old, silent: true, force: true, reparent: false))
                _entities.DeleteEntity(old.Value);
        }

        _worn.Clear();
        foreach (var (shelf, id) in outfit)
        {
            var item = _entities.SpawnEntity(id, MapCoordinates.Nullspace);
            if (catalog.PickSlot(doll, item, shelf) is { } slot
                && inventory.TryEquip(doll, item, slot, silent: true, force: true))
            {
                _worn.Add(slot);
                continue;
            }

            _entities.DeleteEntity(item);
        }
    }

    public void Clear()
    {
        SetEntity(null);
        _entities.DeleteEntity(_doll);
        _doll = null;
        _worn.Clear();
    }
}
