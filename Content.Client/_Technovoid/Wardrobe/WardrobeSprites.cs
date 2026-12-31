using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Wardrobe;

public sealed class WardrobeSprites(IEntityManager entities)
{
    private readonly Dictionary<EntProtoId, EntityUid> _spawned = new();

    public void Show(SpriteView view, EntProtoId item, float room, float least)
    {
        var sprites = entities.System<SpriteSystem>();
        if (!_spawned.TryGetValue(item, out var uid) || !entities.EntityExists(uid))
        {
            uid = entities.Spawn(item);
            sprites.ForceUpdate(uid);
            _spawned[item] = uid;
        }

        view.Stretch = SpriteView.StretchMode.Fit;
        view.WorldRotation = Angle.Zero;
        view.SetEntity(uid);
        if (!entities.TryGetComponent(uid, out SpriteComponent? sprite))
            return;

        var size = sprites.GetLocalBounds((uid, sprite)).Size * EyeManager.PixelsPerMeter;
        view.Scale = Vector2.One * MathF.Max(1f, MathF.Floor(room / MathF.Max(least, MathF.Max(size.X, size.Y)) + 0.01f));
    }

    public void Clear()
    {
        foreach (var uid in _spawned.Values)
            entities.DeleteEntity(uid);

        _spawned.Clear();
    }
}
