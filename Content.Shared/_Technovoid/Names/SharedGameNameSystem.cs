using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._Crescent.SpaceBiomes;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Radio;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Names;

public abstract partial class SharedGameNameSystem : EntitySystem
{
    [Dependency] protected IPrototypeManager Prototypes = default!;

    private readonly Dictionary<(GameNameKind Kind, string Id), Slot> _slots = new();

    protected List<GameNameChange> Changes { get; private set; } = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        CollectSlots();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Restore();
    }

    public IEnumerable<GameNameInfo> GetNames()
    {
        return _slots.Select(pair => CreateInfo(pair.Key.Kind, pair.Key.Id, pair.Value));
    }

    public bool TryGetName(GameNameKind kind, string id, [NotNullWhen(true)] out GameNameInfo? info)
    {
        info = _slots.TryGetValue((kind, id), out var slot) ? CreateInfo(kind, id, slot) : null;
        return info != null;
    }

    public string GetOriginal(GameNameKind kind, string name)
    {
        foreach (var (key, slot) in _slots)
        {
            if (key.Kind == kind && slot.Current.Equals(name, StringComparison.OrdinalIgnoreCase))
                return slot.Original;
        }

        return name;
    }

    protected void Apply(List<GameNameChange> changes)
    {
        Restore();
        Changes = changes;

        foreach (var change in changes)
        {
            if (!_slots.TryGetValue((change.Kind, change.Id), out var slot))
                continue;

            slot.Current = change.Name;
            slot.Set(change.Name);
        }
    }

    protected void RenameSystems(string from, string to)
    {
        var query = AllEntityQuery<StarSystemMapComponent>();
        while (query.MoveNext(out var map))
        {
            if (map.StarSystem is not { } system)
                continue;

            if (system.Star.Name == from)
                system.Star.Name = to;

            foreach (var planet in system.Planets)
            {
                if (planet.Name == from)
                    planet.Name = to;
            }
        }
    }

    protected virtual void CollectSlots()
    {
        foreach (var job in Prototypes.EnumeratePrototypes<JobPrototype>())
        {
            AddSlot(GameNameKind.Job, job.ID, job.Name, name => job.Name = name);
        }

        foreach (var department in Prototypes.EnumeratePrototypes<DepartmentPrototype>())
        {
            AddSlot(GameNameKind.Department, department.ID, department.Name, name => department.Name = name);
        }

        foreach (var antag in Prototypes.EnumeratePrototypes<AntagPrototype>())
        {
            AddSlot(GameNameKind.Antag, antag.ID, antag.Name, name => antag.Name = name);
        }

        foreach (var company in Prototypes.EnumeratePrototypes<CompanyPrototype>())
        {
            if (company.ID != CompanyPrototype.NoCompany.Id)
                AddSlot(GameNameKind.Faction, company.ID, company.Name, name => company.Name = name);
        }

        foreach (var channel in Prototypes.EnumeratePrototypes<RadioChannelPrototype>())
        {
            AddSlot(GameNameKind.Channel, channel.ID, channel.Name, name => channel.Name = name);
        }

        foreach (var biome in Prototypes.EnumeratePrototypes<SpaceBiomePrototype>())
        {
            AddSlot(GameNameKind.Sector, biome.ID, biome.Name, name => biome.Name = name);
        }

        foreach (var star in Prototypes.EnumeratePrototypes<StarTypePrototype>())
        {
            AddSlot(GameNameKind.Star, star.ID, star.Name, name => star.Name = name);
        }

        foreach (var vessel in Prototypes.EnumeratePrototypes<VesselPrototype>())
        {
            if (vessel.LocName.Length > 0)
                AddSlot(GameNameKind.Ship, vessel.ID, vessel.LocName, name => vessel.LocName = name);
            else
                AddSlot(GameNameKind.Ship, vessel.ID, vessel.Name, name => vessel.Name = name);
        }

        CollectPlanets();
    }

    protected void AddSlot(GameNameKind kind, string id, string raw, Action<string> set)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;

        var name = Loc.TryGetString(raw, out var text) ? text : raw;
        _slots[(kind, id)] = new Slot(raw, name, set);
    }

    private void CollectPlanets()
    {
        foreach (var system in Prototypes.EnumeratePrototypes<StarSystemPrototype>())
        {
            foreach (var entry in system.Planets)
            {
                if (entry.Name != null)
                    AddSlot(GameNameKind.Planet, $"{system.ID}/{entry.Planet}", entry.Name, name => entry.Name = name);
                else if (Prototypes.TryIndex(entry.Planet, out var planet) && !_slots.ContainsKey((GameNameKind.Planet, planet.ID)))
                    AddSlot(GameNameKind.Planet, planet.ID, planet.Name, name => planet.Name = name);
            }
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        Restore();
        _slots.Clear();
        CollectSlots();
        Apply(Changes);
    }

    private void Restore()
    {
        foreach (var slot in _slots.Values)
        {
            if (slot.Current == slot.Original)
                continue;

            slot.Current = slot.Original;
            slot.Set(slot.Raw);
        }
    }

    private static GameNameInfo CreateInfo(GameNameKind kind, string id, Slot slot)
    {
        return new GameNameInfo { Kind = kind, Id = id, Original = slot.Original, Current = slot.Current };
    }

    private sealed class Slot(string raw, string original, Action<string> set)
    {
        public readonly string Raw = raw;
        public readonly string Original = original;
        public readonly Action<string> Set = set;
        public string Current = original;
    }
}
