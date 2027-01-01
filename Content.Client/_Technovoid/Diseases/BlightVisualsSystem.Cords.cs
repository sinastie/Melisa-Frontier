using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class BlightVisualsSystem
{
    private const int LaidFrom = 3;
    private const float TwitchChance = 0.004f;
    private const float FlashChance = 0.003f;

    private static readonly (Vector2i Way, int Bit)[] Ways =
    [
        (Vector2i.Up, 1),
        (Vector2i.Down, 2),
        (Vector2i.Right, 4),
        (Vector2i.Left, 8),
    ];

    private void Lay(Entity<TechnovoidBlightComponent, SpriteComponent> ent, BlightLook look, StrainLook kind, BlightKey key)
    {
        var mask = 0;
        foreach (var (way, bit) in Ways)
        {
            if (_cells.TryGetValue(key with { Spot = key.Spot + way }, out var uid)
                && TryComp<TechnovoidBlightComponent>(uid, out var near)
                && near.Growth >= LaidFrom
                && (ent.Comp1.Parent == way || near.Parent == -way))
            {
                mask |= bit;
            }
        }

        look.Cord = true;
        look.Kind = kind;
        var (path, state) = kind == StrainLook.Helm
            ? ("Structures/Power/Cables/mv_cable.rsi", "mvcable_")
            : ("Structures/Power/Cables/lv_cable.rsi", "lvcable_");
        var sprite = (ent.Owner, ent.Comp2);
        _sprites.LayerSetSprite(sprite, 0, new SpriteSpecifier.Rsi(new ResPath(path), $"{state}{mask}"));
        _sprites.LayerSetColor(sprite, 0, GetCoat(kind).WithAlpha(ent.Comp1.Growth < LaidFrom ? 0f : 1f - ent.Comp1.Dry / (float) TechnovoidBlightComponent.DrySteps));
    }

    private void Twitch(EntityUid uid, BlightLook look, int step)
    {
        if (look.Key is not { } key)
            return;

        var roll = BlightNoise.Hash(key.Spot.X + step * 7, key.Spot.Y, step);
        var twitched = roll < (look.Kind == StrainLook.Helm ? TwitchChance : FlashChance);
        if (look.Twitched == twitched || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        look.Twitched = twitched;
        if (look.Kind == StrainLook.Helm)
        {
            _sprites.LayerSetOffset((uid, sprite), 0, twitched ? new Vector2(1f, roll < TwitchChance / 2f ? 1f : -1f) / EyeManager.PixelsPerMeter : Vector2.Zero);
            return;
        }

        var coat = twitched ? Color.FromHex("#9BE08A") : GetCoat(look.Kind);
        _sprites.LayerSetColor((uid, sprite), 0, coat.WithAlpha(sprite[0].Color.A));
    }

    private static Color GetCoat(StrainLook kind)
    {
        return kind == StrainLook.Helm ? Color.Yellow : Color.Green;
    }
}
