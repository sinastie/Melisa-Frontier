using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.Gore;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;

namespace Content.Client._LuaM.Gore;

public sealed partial class LuaMBloodSprayVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private bool _enabled = true;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LuaMBloodSplatComponent, ComponentStartup>(OnSplatStartup);
        SubscribeLocalEvent<LuaMBloodSplatComponent, AfterAutoHandleStateEvent>(OnSplatState);
        Subs.CVar(_cfg, LuaMCVars.BloodEffects, _ => UpdateVisible(), true);
        Subs.CVar(_cfg, LuaMCVars.BloodAmount, _ => UpdateVisible());
    }

    private void UpdateVisible()
    {
        _enabled = _cfg.GetCVar(LuaMCVars.BloodEffects) && _cfg.GetCVar(LuaMCVars.BloodAmount) > 0f;
        var splats = EntityQueryEnumerator<LuaMBloodSplatComponent, SpriteComponent>();
        while (splats.MoveNext(out var uid, out _, out var sprite))
            _sprite.SetVisible((uid, sprite), _enabled);
    }

    private void OnSplatStartup(Entity<LuaMBloodSplatComponent> splat, ref ComponentStartup args)
    {
        Apply(splat);
    }

    private void OnSplatState(Entity<LuaMBloodSplatComponent> splat, ref AfterAutoHandleStateEvent args)
    {
        Apply(splat);
    }

    private void Apply(Entity<LuaMBloodSplatComponent> splat)
    {
        if (!TryComp(splat, out SpriteComponent? sprite))
            return;

        _sprite.SetColor((splat.Owner, sprite), splat.Comp.Color);
        _sprite.LayerSetRsiState((splat.Owner, sprite), 0, splat.Comp.State);
        _sprite.SetVisible((splat.Owner, sprite), _enabled);
    }
}
