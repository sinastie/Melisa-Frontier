using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Foldable;
using Robust.Client.GameObjects;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Technovoid.RescueCar;

public sealed partial class RescueBedLookSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RescueBedComponent, AppearanceChangeEvent>(OnAppearance);
    }

    private void OnAppearance(Entity<RescueBedComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var folded = _appearance.TryGetData(ent, FoldableSystem.FoldedVisuals.State, out bool state, args.Component) && state;
        _sprite.SetDrawDepth((ent.Owner, sprite), (int) (folded ? DrawDepth.Items : DrawDepth.HighFloorObjects));
    }
}
