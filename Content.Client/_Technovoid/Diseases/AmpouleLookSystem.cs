using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class AmpouleLookSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAmpouleLookComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<TechnovoidAmpouleLookComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var look = new AmpouleLook(ent.Comp.Fill, ent.Comp.One, ent.Comp.Two);
        for (var coat = 0; coat < AmpouleLook.Coats.Length; coat++)
        {
            _sprites.LayerSetRsiState((ent, sprite), coat, look.State(coat));
            _sprites.LayerSetColor((ent, sprite), coat, look.Paint(coat));
        }
    }
}
