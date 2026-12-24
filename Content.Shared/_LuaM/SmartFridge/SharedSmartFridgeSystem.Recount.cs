using Content.Shared.IdentityManagement;

namespace Content.Shared.SmartFridge;

public abstract partial class SharedSmartFridgeSystem
{
    public void Recount(Entity<SmartFridgeComponent> ent)
    {
        ent.Comp.ContainedEntries.Clear();
        if (!_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            return;

        foreach (var item in container.ContainedEntities)
        {
            var key = new SmartFridgeEntry(Identity.Name(item, EntityManager));
            if (!ent.Comp.Entries.Contains(key))
                ent.Comp.Entries.Add(key);

            if (!ent.Comp.ContainedEntries.TryGetValue(key, out var held))
                ent.Comp.ContainedEntries[key] = held = new HashSet<NetEntity>();

            held.Add(GetNetEntity(item));
        }

        Dirty(ent);
        UpdateUI(ent);
    }
}
