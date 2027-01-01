using System.Linq;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Atmos;
using Content.Shared.Chemistry;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.SubFloor;
using Content.Shared.Temperature;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    private const float ScrapeTime = 2.5f;
    private const float CutTime = 1f;
    private static readonly TimeSpan HushTime = TimeSpan.FromMinutes(1);

    private void InitializeCells()
    {
        SubscribeLocalEvent<TechnovoidBlightComponent, InteractUsingEvent>(OnTool);
        SubscribeLocalEvent<TechnovoidBlightComponent, BlightScrapeDoAfterEvent>(OnScraped);
        SubscribeLocalEvent<TechnovoidBlightComponent, ReactionEntityEvent>(OnReagent);
        SubscribeLocalEvent<TechnovoidBlightComponent, TileFireEvent>(OnTileFire);
        SubscribeLocalEvent<TechnovoidBlightComponent, GettingAttackedAttemptEvent>(OnAttacked);
        SubscribeLocalEvent<TechnovoidBlightComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<TechnovoidBlightComponent, ComponentShutdown>(OnCellGone);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
    }

    public bool TryGetSickness(EntityUid cell, out ProtoId<TechnovoidDiseasePrototype> disease)
    {
        disease = default;
        if (!TryComp<TechnovoidBlightComponent>(cell, out var blight) || !_prototypes.TryIndex(blight.Strain, out var strain) || strain.Sickness.Count == 0)
            return false;

        disease = strain.Sickness.Keys.First();
        return true;
    }

    private bool TryGetCell(EntityUid uid, out Entity<TechnovoidStrainGridComponent> ship, out StrainColony colony, out Vector2i spot, out StrainCell cell)
    {
        ship = default;
        colony = default!;
        spot = default;
        cell = default!;
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid
            || !TryComp<TechnovoidStrainGridComponent>(grid, out var comp)
            || !TryComp<MapGridComponent>(grid, out var map))
        {
            return false;
        }

        ship = (grid, comp);
        spot = _map.TileIndicesFor(grid, map, xform.Coordinates);
        foreach (var other in comp.Colonies)
        {
            if (!other.Cells.TryGetValue(spot, out var found) || found.Uid != uid)
                continue;

            colony = other;
            cell = found;
            return true;
        }

        return false;
    }

    private void RemoveCell(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, Vector2i spot, bool scar, bool stain = false)
    {
        if (!colony.Cells.Remove(spot, out var cell))
            return;

        if (scar)
            colony.Scars[spot] = _timing.CurTime + ScarTime;

        foreach (var side in Sides)
        {
            if (colony.Cells.TryGetValue(spot + side, out var child) && child.Parent == spot)
                child.Parent = null;
        }

        if (colony.Strain.Snares && TryComp<MapGridComponent>(ent, out var grid))
            Unsnare((ent.Owner, grid), spot);

        if (stain)
            Stain(cell.Uid);
        else
            QueueDel(cell.Uid);
    }

    private void OnTool(Entity<TechnovoidBlightComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Stale || IsCovered(ent) || !_prototypes.TryIndex(ent.Comp.Strain, out var strain))
            return;

        if (strain.Burns && IsHot(args.Used))
        {
            args.Handled = true;
            Ignite(ent);
            return;
        }

        if (strain.Hush is { } hush && _tools.HasQuality(args.Used, hush) && TryGetCell(ent, out _, out var colony, out _, out _))
        {
            args.Handled = true;
            colony.QuietUntil = _timing.CurTime + HushTime;
            _popup.PopupEntity(Loc.GetString($"technovoid-strain-{strain.Key}-hush"), ent, args.User);
            return;
        }

        foreach (var quality in strain.Tools)
        {
            if (!_tools.HasQuality(args.Used, quality))
                continue;

            args.Handled = _tools.UseTool(args.Used, args.User, ent, strain.Buried ? CutTime : ScrapeTime, quality, new BlightScrapeDoAfterEvent());
            return;
        }

        if (!IsHot(args.Used))
            return;

        args.Handled = true;
        Ignite(ent);
    }

    private bool IsHot(EntityUid item)
    {
        var hot = new IsHotEvent();
        RaiseLocalEvent(item, hot);
        return hot.IsHot;
    }

    private void Ignite(EntityUid uid)
    {
        if (!TryGetCell(uid, out var ship, out var colony, out _, out var cell) || cell.Fire > 0f || _timing.CurTime < cell.Charred)
            return;

        cell.Fire = 0.1f;
        Sync(ship, colony);
    }

    private void OnScraped(Entity<TechnovoidBlightComponent> ent, ref BlightScrapeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || IsCovered(ent) || !TryGetCell(ent, out var ship, out var colony, out var spot, out var cell))
            return;

        args.Handled = true;
        if (TryComp<MapGridComponent>(ship, out var grid) && IsOverTile((ship.Owner, grid), spot, cell))
        {
            Sink(cell, _random.NextFloat(2f, 7f));
            Sync(ship, colony);
            _popup.PopupEntity(Loc.GetString("technovoid-strain-scraped-top"), args.User, args.User);
            return;
        }

        RemoveCell(ship, colony, spot, true);
        Sync(ship, colony);
        _popup.PopupEntity(Loc.GetString($"technovoid-strain-{colony.Strain.Key}-scraped"), args.User, args.User);
    }

    private void OnReagent(Entity<TechnovoidBlightComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && ent.Comp.Stale && _prototypes.TryIndex(ent.Comp.Strain, out var strain) && strain.Killers.ContainsKey(args.Reagent.ID))
        {
            QueueDel(ent);
            return;
        }

        if (args.Method != ReactionMethod.Touch
            || !TryGetCell(ent, out var ship, out var colony, out var spot, out var cell)
            || !colony.Strain.Killers.TryGetValue(args.Reagent.ID, out var power))
        {
            return;
        }

        cell.Growth -= power * args.ReagentQuantity.Quantity.Float();
        cell.Surface = MathF.Min(cell.Surface, MathF.Max(0f, cell.Growth));
        if (cell.Growth <= 0f)
            RemoveCell(ship, colony, spot, true);
        else
            Sync(ship, colony);
    }

    private void OnTileFire(Entity<TechnovoidBlightComponent> ent, ref TileFireEvent args)
    {
        Ignite(ent);
    }

    private void OnAttacked(Entity<TechnovoidBlightComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (IsCovered(ent))
            args.Cancelled = true;
    }

    private bool IsCovered(EntityUid cell)
    {
        return TryComp<SubFloorHideComponent>(cell, out var hide) && hide.IsUnderCover;
    }

    private void OnExamined(Entity<TechnovoidBlightComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && !ent.Comp.Stale && _prototypes.TryIndex(ent.Comp.Strain, out var strain) && !strain.Buried)
            args.PushMarkup(strain.Line("stop"));
    }

    private void OnCellGone(Entity<TechnovoidBlightComponent> ent, ref ComponentShutdown args)
    {
        if (TryGetCell(ent, out _, out var colony, out var spot, out _))
        {
            colony.Cells.Remove(spot);
            colony.Scars[spot] = _timing.CurTime + ScarTime;
        }
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (_wearing || !TryComp<TechnovoidStrainGridComponent>(args.Entity, out var comp))
            return;

        foreach (var change in args.Changes)
        {
            if (!change.NewTile.IsEmpty && _tileDefs[change.NewTile.TypeId].ID != LatticeTile.Id)
                continue;

            foreach (var colony in comp.Colonies)
                RemoveCell((args.Entity.Owner, comp), colony, change.GridIndices, true);
        }
    }
}
