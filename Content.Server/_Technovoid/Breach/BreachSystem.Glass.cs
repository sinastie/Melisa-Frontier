using System.Numerics;
using Content.Shared._Technovoid.Breach;
using Content.Shared._LuaM.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Destructible;
using Content.Shared.Physics;
using Content.Shared.Tiles;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Breach;

public sealed partial class BreachSystem
{
    private const int MaxPanes = 60;
    private const float MaxWave = 9f;
    private const float MinWave = 3f;
    private const float PopShare = 0.55f;
    private static readonly ProtoId<DamageTypePrototype> WaveDamage = "Blunt";
    private readonly HashSet<Entity<TechnovoidBreakableGlassComponent>> _panes = new();

    private void OnGlassDestroyed(Entity<TechnovoidBreakableGlassComponent> ent, ref DestructionEventArgs args)
    {
        RaiseNetworkEvent(new GlassBrokenEvent(GetNetEntity(ent)), Filter.Pvs(ent));
    }

    public void Wave(MapCoordinates epicenter, float intensity, EntityUid? cause)
    {
        var strength = _cfg.GetCVar(LuaMCVars.GlassWave);
        if (!_enabled || strength <= 0f || intensity < MinWave)
            return;

        var reach = MathF.Min(MaxWave, 1f + MathF.Sqrt(intensity) * 0.4f);
        _panes.Clear();
        _lookup.GetEntitiesInRange(epicenter, reach, _panes, LookupFlags.StaticSundries);
        var left = MaxPanes;
        foreach (var pane in _panes)
        {
            if (left-- <= 0)
                break;

            if (Gone(pane) || !TryComp<DamageableComponent>(pane, out var damageable))
                continue;

            if (TryComp<ProtectedGridComponent>(Transform(pane).GridUid, out var shield) && shield.PreventExplosions)
                continue;

            var limit = _destructible.DestroyedAt(pane).Float();
            var way = _transform.GetWorldPosition(pane) - epicenter.Position;
            var distance = MathF.Max(0f, way.Length() - 0.5f);
            if (limit <= 0f || limit > 1000000f || distance >= reach)
                continue;

            var share = (1f - distance / reach) * _random.NextFloat(0.72f, 1.2f) * strength;
            if (distance > 0.6f && Covered(epicenter, way, distance, pane))
                share *= 0.3f;

            if (share < 0.08f)
                continue;

            var damage = share > PopShare
                ? MathF.Max(1f, limit - damageable.TotalDamage.Float() + 1f)
                : limit * share;
            var hit = new DamageSpecifier();
            hit.DamageDict[WaveDamage] = damage;
            _damageable.TryChangeDamage(pane, hit, true, origin: cause);
        }

        _panes.Clear();
    }

    private bool Covered(MapCoordinates epicenter, Vector2 way, float distance, EntityUid pane)
    {
        var ray = new CollisionRay(epicenter.Position, Vector2.Normalize(way), (int) CollisionGroup.Opaque);
        foreach (var hit in _physics.IntersectRay(epicenter.MapId, ray, distance, pane, false))
        {
            if (hit.Distance > 0.35f)
                return true;
        }

        return false;
    }
}
