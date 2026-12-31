using System.Linq;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Atmos;
using Content.Shared.Chemistry;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    private const float ScrapeTime = 2.5f;

    private void InitializeCells()
    {
        SubscribeLocalEvent<TechnovoidBlightComponent, InteractUsingEvent>(OnTool);
        SubscribeLocalEvent<TechnovoidBlightComponent, BlightScrapeDoAfterEvent>(OnScraped);
        SubscribeLocalEvent<TechnovoidBlightComponent, ReactionEntityEvent>(OnReagent);
        SubscribeLocalEvent<TechnovoidBlightComponent, TileFireEvent>(OnTileFire);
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

    private bool TryGetCell(EntityUid uid, out Entity<TechnovoidStrainGridComponent> ship, out Vector2i spot, out StrainCell cell)
    {
        ship = default;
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
        return comp.Cells.TryGetValue(spot, out cell!) && cell.Uid == uid;
    }

    private void RemoveCell(Entity<TechnovoidStrainGridComponent> ent, Vector2i spot, bool scar)
    {
        if (!ent.Comp.Cells.Remove(spot, out var cell))
            return;

        if (scar)
            ent.Comp.Scars[spot] = _timing.CurTime + ScarTime;

        foreach (var side in Sides)
        {
            if (ent.Comp.Cells.TryGetValue(spot + side, out var child) && child.Parent == spot)
                child.Parent = null;
        }

        if (ent.Comp.Strain.Snares && TryComp<MapGridComponent>(ent, out var grid))
            Unsnare((ent.Owner, grid), spot);

        QueueDel(cell.Uid);
    }

    private void OnTool(Entity<TechnovoidBlightComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_prototypes.TryIndex(ent.Comp.Strain, out var strain))
            return;

        if (strain.Burns && IsHot(args.Used))
        {
            args.Handled = true;
            Ignite(ent);
            return;
        }

        foreach (var quality in strain.Tools)
        {
            if (!_tools.HasQuality(args.Used, quality))
                continue;

            args.Handled = _tools.UseTool(args.Used, args.User, ent, ScrapeTime, quality, new BlightScrapeDoAfterEvent());
            return;
        }
    }

    private bool IsHot(EntityUid item)
    {
        var hot = new IsHotEvent();
        RaiseLocalEvent(item, hot);
        return hot.IsHot;
    }

    private void Ignite(EntityUid uid)
    {
        if (!TryGetCell(uid, out var ship, out _, out var cell) || cell.Fire > 0f)
            return;

        cell.Fire = 0.1f;
        Sync(ship);
    }

    private void OnScraped(Entity<TechnovoidBlightComponent> ent, ref BlightScrapeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryGetCell(ent, out var ship, out var spot, out _))
            return;

        args.Handled = true;
        RemoveCell(ship, spot, true);
        Sync(ship);
        _popup.PopupEntity(Loc.GetString($"technovoid-strain-{ship.Comp.Strain.Key}-scraped"), args.User, args.User);
    }

    private void OnReagent(Entity<TechnovoidBlightComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch
            || !TryGetCell(ent, out var ship, out var spot, out var cell)
            || !ship.Comp.Strain.Killers.TryGetValue(args.Reagent.ID, out var power))
        {
            return;
        }

        cell.Growth -= power * args.ReagentQuantity.Quantity.Float();
        if (cell.Growth <= 0f)
            RemoveCell(ship, spot, true);
        else
            Sync(ship);
    }

    private void OnTileFire(Entity<TechnovoidBlightComponent> ent, ref TileFireEvent args)
    {
        if (_prototypes.TryIndex(ent.Comp.Strain, out var strain) && strain.Burns)
            Ignite(ent);
    }

    private void OnExamined(Entity<TechnovoidBlightComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && _prototypes.TryIndex(ent.Comp.Strain, out var strain))
            args.PushMarkup(strain.Line("stop"));
    }

    private void OnCellGone(Entity<TechnovoidBlightComponent> ent, ref ComponentShutdown args)
    {
        if (TryGetCell(ent, out var ship, out var spot, out _))
            ship.Comp.Cells.Remove(spot);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (_wearing || !TryComp<TechnovoidStrainGridComponent>(args.Entity, out var comp))
            return;

        foreach (var change in args.Changes)
        {
            if (change.NewTile.TypeId != change.OldTile.TypeId && comp.Cells.ContainsKey(change.GridIndices))
                RemoveCell((args.Entity.Owner, comp), change.GridIndices, true);
        }
    }
}
