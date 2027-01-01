using System.Linq;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Maps;
using Content.Shared.Sprite;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class GlitchStage
{
    private const int Margin = 18;

    private readonly IEntityManager _entities;
    private readonly IRobustRandom _random;
    private readonly SharedMapSystem _maps;
    private readonly SharedPointLightSystem _lights;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprites;
    private readonly List<(EntityUid Lamp, float Energy, float Flicker, float Seed)> _lamps = new();

    public readonly MapId Map;
    public readonly EntityUid Grid;
    public readonly GlitchGround Ground = new();
    public readonly List<Vector2i> Haunts = new();
    public readonly Vector2i Start;

    public GlitchStage(IEntityManager entities, IRobustRandom random, ITileDefinitionManager tiles, TechnovoidGlitchPlacePrototype place)
    {
        _entities = entities;
        _random = random;
        _maps = entities.System<SharedMapSystem>();
        _lights = entities.System<SharedPointLightSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _sprites = entities.System<SpriteSystem>();
        _maps.CreateMap(out Map);
        Entity<MapGridComponent> grid = _maps.CreateGridEntity(Map);
        Grid = grid;
        _maps.SetAmbientLight(Map, place.Ambient);

        var height = place.Rows.Count;
        var width = place.Rows.Max(row => row.Length);
        var turf = entities.System<TileSystem>();
        var paving = new Dictionary<Vector2i, Tile>();
        var bricks = new List<(Vector2i Cell, GlitchBrick Brick)>();
        for (var x = -Margin; x < width + Margin; x++)
        {
            for (var y = -Margin; y < height + Margin; y++)
                paving[new Vector2i(x, y)] = Pave(place.Floor);
        }

        for (var row = 0; row < height; row++)
        {
            for (var x = 0; x < place.Rows[row].Length; x++)
            {
                var cell = new Vector2i(x, height - 1 - row);
                place.Bricks.TryGetValue(place.Rows[row].Substring(x, 1), out var brick);
                if (brick is not { Solid: true })
                    Ground.Cells.Add(cell);

                if (brick == null)
                    continue;

                if (brick.Tile is { } tile)
                    paving[cell] = Pave(tile);

                if (brick.Start)
                    Start = cell;

                if (brick.Haunt)
                    Haunts.Add(cell);

                bricks.Add((cell, brick));
            }
        }

        _maps.SetTiles(grid, paving.Select(pair => (pair.Key, pair.Value)).ToList());
        foreach (var (cell, brick) in bricks)
            Lay(cell, brick);

        return;

        Tile Pave(string id)
        {
            var tile = (ContentTileDefinition) tiles[id];
            return new Tile(tile.TileId, variant: turf.PickVariant(tile));
        }
    }

    public void Flicker(float clock)
    {
        foreach (var (lamp, energy, flicker, seed) in _lamps)
        {
            if (flicker <= 0f || _entities.Deleted(lamp))
                continue;

            var wave = MathF.Sin(clock * 19f + seed) * MathF.Sin(clock * 5.7f + seed * 2f) + MathF.Sin(clock * 1.3f + seed);
            _lights.SetEnergy(lamp, wave > 1f ? energy * (1f - flicker) : energy);
        }
    }

    public void Close()
    {
        _maps.DeleteMap(Map);
    }

    private void Lay(Vector2i cell, GlitchBrick brick)
    {
        var spot = new EntityCoordinates(Grid, GlitchGround.Middle(cell));
        if (_random.Prob(brick.Chance))
        {
            foreach (var id in brick.Spawn)
                Put(id);

            if (brick.Any.Count > 0)
                Put(_random.Pick(brick.Any));
        }

        if (brick.Light is not { } color)
            return;

        var lamp = _entities.SpawnEntity(null, spot);
        var light = _lights.EnsureLight(lamp);
        _lights.SetColor(lamp, color, light);
        _lights.SetRadius(lamp, brick.Radius, light);
        _lights.SetEnergy(lamp, brick.Energy, light);
        _lamps.Add((lamp, brick.Energy, brick.Flicker, _random.NextFloat(60f)));
        return;

        void Put(string id)
        {
            var uid = _entities.SpawnEntity(id, spot);
            if (brick.Face != Direction.Invalid)
                _transform.SetLocalRotationNoLerp(uid, brick.Face.ToAngle());

            if (!_entities.TryGetComponent(uid, out RandomSpriteComponent? mix) || mix.Available.Count == 0)
                return;

            foreach (var (layer, states) in _random.Pick(mix.Available))
            {
                if (states.Count > 0 && _sprites.LayerMapTryGet(uid, layer, out var index, false))
                    _sprites.LayerSetRsiState(uid, index, _random.Pick(states.Keys.ToList()));
            }
        }
    }
}
