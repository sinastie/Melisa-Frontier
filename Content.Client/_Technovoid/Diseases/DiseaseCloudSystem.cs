using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class DiseaseCloudSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    private const float SheetTiles = 3f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidDiseaseCloudComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<TechnovoidDiseaseCloudComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var scale = ent.Comp.Range * 2f / SheetTiles;
        _sprites.SetColor((ent, sprite), ent.Comp.Tint.WithAlpha(0.55f));
        _sprites.SetScale((ent, sprite), new Vector2(scale, scale));
    }
}
