using Content.Client.Damage;
using Content.Shared._Technovoid.Breach;
using Content.Shared.Damage;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Breach;

public sealed partial class BreachVisualsSystem
{
    private const string CrackSprite = "Structures/Windows/cracks.rsi";
    private const float CrackSteps = 6f;
    private const float LimitShare = 0.8f;
    private const int MaxRemnants = 70;
    private const int MaxSnapshots = 80;
    private static readonly TimeSpan SnapshotLife = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RemnantLife = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan RemnantCheck = TimeSpan.FromSeconds(1);

    private readonly GlassBaker _glass = new();
    private readonly HashSet<EntityUid> _cracked = new();
    private readonly Dictionary<NetEntity, TimeSpan> _broken = new();
    private readonly List<Snapshot> _snapshots = new();
    private readonly List<Remnant> _remnants = new();
    private readonly List<NetEntity> _stale = new();
    private TimeSpan _nextRemnantCheck;

    private readonly record struct Part(RSI Rsi, RSI.StateId State, SpriteComponent.DirectionOffset Offset, Color Color);

    private sealed record Snapshot(NetEntity Pane, EntityCoordinates Coordinates, Angle Rotation, int Depth, List<Part> Parts, TimeSpan Time);

    private readonly record struct Remnant(EntityUid Uid, TimeSpan Time);

    private void InitializeGlass()
    {
        SubscribeLocalEvent<TechnovoidBreakableGlassComponent, DamageChangedEvent>(OnGlassDamaged);
        SubscribeLocalEvent<TechnovoidBreakableGlassComponent, ComponentShutdown>(OnGlassShutdown);
        SubscribeLocalEvent<TechnovoidBreakableGlassComponent, EntityTerminatingEvent>(OnGlassTerminating);
        SubscribeNetworkEvent<GlassBrokenEvent>(OnGlassBroken);
    }

    public static bool OwnsCracks(DamageVisualsComponent visuals)
    {
        return visuals.DamageOverlay?.Sprite == CrackSprite;
    }

    private void OnGlassDamaged(Entity<TechnovoidBreakableGlassComponent> ent, ref DamageChangedEvent args)
    {
        _cracked.Add(ent);
    }

    private void OnGlassShutdown(Entity<TechnovoidBreakableGlassComponent> ent, ref ComponentShutdown args)
    {
        _cracked.Remove(ent);
        Drop(ent);
    }

    private void OnGlassBroken(GlassBrokenEvent ev)
    {
        _broken[ev.Pane] = _timing.RealTime;
    }

    private void OnGlassTerminating(Entity<TechnovoidBreakableGlassComponent> ent, ref EntityTerminatingEvent args)
    {
        if (IsClientSide(ent)
            || _snapshots.Count >= MaxSnapshots
            || !TryComp<DamageVisualsComponent>(ent, out var visuals)
            || !OwnsCracks(visuals)
            || !_sprites.TryComp(ent, out var sprite))
            return;

        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || TerminatingOrDeleted(grid))
            return;

        var parts = new List<Part>();
        for (var i = 0; _sprite.TryGetLayer((ent, sprite), i, out var layer, false); i++)
        {
            if (layer is { Visible: true, ActualState: not null } && layer.ActualRsi is { } rsi)
                parts.Add(new Part(rsi, layer.State, layer.DirOffset, layer.Color));
        }

        if (parts.Count > 0)
            _snapshots.Add(new Snapshot(GetNetEntity(ent), xform.Coordinates, xform.LocalRotation, sprite.DrawDepth, parts, _timing.RealTime));
    }

    private void BakeGlass(ref int budget)
    {
        foreach (var uid in _cracked)
        {
            if (budget <= 0)
                break;

            _done.Add(uid);
            if (!_sprites.TryComp(uid, out var sprite)
                || !TryComp<DamageableComponent>(uid, out var damageable)
                || !TryComp<DamageVisualsComponent>(uid, out var visuals)
                || !OwnsCracks(visuals))
                continue;

            var limit = visuals.Thresholds[^1].Float() * visuals.Divisor / LimitShare;
            var level = limit > 0f ? MathF.Min(1f, MathF.Ceiling(damageable.TotalDamage.Float() / limit * CrackSteps) / CrackSteps) : 0f;
            if (level <= 0f)
            {
                Drop(uid);
                continue;
            }

            var signature = (int) MathF.Round(level * CrackSteps);
            var look = Look(uid);
            if (look.Signature == signature)
                continue;

            budget--;
            look.Signature = signature;
            _glass.Crack(GetNetEntity(uid).Id, level);
            Glaze((uid, sprite), look);
        }

        foreach (var uid in _done)
            _cracked.Remove(uid);

        _done.Clear();
    }

    private void Glaze(Entity<SpriteComponent> pane, BreachLook look)
    {
        _atlas.Write(look.Slot, BreachPart.Skin, _glass.Skin);
        _atlas.Write(look.Slot, BreachPart.Cut, _glass.Cut);
        Carve(pane, look, true);
    }

    private void UpdateRemnants()
    {
        var now = _timing.RealTime;
        for (var i = _snapshots.Count - 1; i >= 0; i--)
        {
            var snapshot = _snapshots[i];
            if (_broken.Remove(snapshot.Pane))
                Leave(snapshot);
            else if (now - snapshot.Time < SnapshotLife)
                continue;

            _snapshots.RemoveSwap(i);
        }

        if (now < _nextRemnantCheck)
            return;

        _nextRemnantCheck = now + RemnantCheck;
        foreach (var (pane, time) in _broken)
        {
            if (now - time > SnapshotLife)
                _stale.Add(pane);
        }

        foreach (var pane in _stale)
            _broken.Remove(pane);

        _stale.Clear();
        for (var i = _remnants.Count - 1; i >= 0; i--)
        {
            var remnant = _remnants[i];
            if (!TerminatingOrDeleted(remnant.Uid) && now - remnant.Time < RemnantLife && !Covered(remnant.Uid))
                continue;

            Clear(remnant.Uid);
            _remnants.RemoveAt(i);
        }
    }

    private bool Covered(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !_grids.TryComp(gridUid, out var grid))
            return true;

        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (!_maps.TryGetTileRef(gridUid, grid, tile, out var found) || found.Tile.IsEmpty)
            return true;

        var anchored = _maps.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var other))
        {
            if (HasComp<TechnovoidBreachableComponent>(other.Value) || HasComp<TechnovoidBreakableGlassComponent>(other.Value))
                return true;
        }

        return false;
    }

    private void Leave(Snapshot snapshot)
    {
        if (TerminatingOrDeleted(snapshot.Coordinates.EntityId))
            return;

        if (_remnants.Count >= MaxRemnants)
        {
            Clear(_remnants[0].Uid);
            _remnants.RemoveAt(0);
        }

        var uid = Spawn(null, snapshot.Coordinates);
        _transform.SetLocalRotation(uid, snapshot.Rotation);
        var sprite = EnsureComp<SpriteComponent>(uid);
        _sprite.SetDrawDepth((uid, sprite), snapshot.Depth);
        foreach (var part in snapshot.Parts)
        {
            var layer = _sprite.AddRsiLayer((uid, sprite), part.State, part.Rsi);
            _sprite.LayerSetDirOffset((uid, sprite), layer, part.Offset);
            _sprite.LayerSetColor((uid, sprite), layer, part.Color);
        }

        _glass.Remnant(snapshot.Pane.Id);
        Glaze((uid, sprite), Look(uid));
        _remnants.Add(new Remnant(uid, _timing.RealTime));
    }

    private void Clear(EntityUid uid)
    {
        Drop(uid);
        if (!TerminatingOrDeleted(uid))
            QueueDel(uid);
    }
}
