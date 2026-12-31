using System.Linq;
using Content.Shared._Technovoid.Toys;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Toys;

public sealed partial class ToySystem : SharedToySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public Texture? GetIcon(EntityUid user, string action)
    {
        return TryGetHeld(user, action, out var toy) ? GetIcon(toy) : null;
    }

    public Texture? GetIcon(EntityUid toy)
    {
        return Prototype(toy) is { } prototype ? _sprite.Frame0(prototype) : null;
    }

    public bool RefreshHeld(EntityUid user, List<EntityUid> known)
    {
        var held = GetHeld(user).Select(toy => toy.Owner).ToList();
        if (held.SequenceEqual(known))
            return false;

        known.Clear();
        known.AddRange(held);
        return true;
    }

    public List<ToyControls> GetControls(EntityUid user)
    {
        var controls = new List<ToyControls>();
        foreach (var toy in GetHeld(user))
        {
            var remote = CompOrNull<TechnovoidToyRemoteComponent>(toy);
            var target = remote == null ? toy.Owner : remote.Linked;
            if (TryComp(target, out TechnovoidVibratorComponent? vibro) && (remote != null || vibro.Handheld))
                controls.Add(new ToyControls(toy, target.Value));
        }

        return controls;
    }

    public void SetMode(EntityUid held, int mode)
    {
        RaiseNetworkEvent(new ToyModeEvent(GetNetEntity(held), mode));
    }
}

public readonly record struct ToyControls(EntityUid Held, EntityUid Toy);
