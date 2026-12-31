using Content.Shared._Shitmed.Targeting;
using Robust.Shared.Graphics.RSI;

namespace Content.Client._Technovoid.Gore;

public sealed class GoreShape
{
    public const int Side = 32;
    public const int Area = Side * Side;
    public const int Parts = 10;
    private const int Reach = 5;
    private const int HeadReach = 9;

    public static readonly TargetBodyPart[] Targets =
    [
        TargetBodyPart.Torso,
        TargetBodyPart.Head,
        TargetBodyPart.LeftArm,
        TargetBodyPart.RightArm,
        TargetBodyPart.LeftHand,
        TargetBodyPart.RightHand,
        TargetBodyPart.LeftLeg,
        TargetBodyPart.RightLeg,
        TargetBodyPart.LeftFoot,
        TargetBodyPart.RightFoot,
    ];

    private static readonly int[][] Orders =
    [
        [6, 7, 8, 9, 0, 1, 2, 3, 4, 5],
        [2, 3, 4, 5, 6, 7, 8, 9, 0, 1],
        [2, 4, 6, 8, 0, 1, 7, 9, 3, 5],
        [3, 5, 7, 9, 0, 1, 6, 8, 2, 4],
    ];

    public readonly int[] Owner = new int[Area];
    public readonly bool[] Skin = new bool[Area];
    public readonly int[] Cover = new int[Area];
    public readonly int[] Left = new int[Parts];
    public readonly int[] Top = new int[Parts];
    public readonly int[] Right = new int[Parts];
    public readonly int[] Bottom = new int[Parts];
    public readonly RsiDirection Direction;

    public GoreShape(RsiDirection direction, Func<int, int, int, bool> solid, int front = -1)
    {
        Direction = direction;
        for (var i = 0; i < Area; i++)
        {
            Owner[i] = -1;
        }

        for (var part = 0; part < Parts; part++)
        {
            Left[part] = Top[part] = Side;
            Right[part] = Bottom[part] = -1;
        }

        var order = new List<int>(Orders[(int) direction]);
        if (order.Remove(front))
            order.Add(front);

        foreach (var part in order)
        {
            for (var i = 0; i < Area; i++)
            {
                var x = i % Side;
                var y = i / Side;
                if (!solid(part, x, y))
                    continue;

                Owner[i] = part;
                Skin[i] = true;
                Cover[i] |= 1 << part;
                Left[part] = Math.Min(Left[part], x);
                Right[part] = Math.Max(Right[part], x);
                Top[part] = Math.Min(Top[part], y);
                Bottom[part] = Math.Max(Bottom[part], y);
            }
        }

        Spread();
    }

    public bool Has(int part)
    {
        return Right[part] >= Left[part];
    }

    public static int IndexOf(TargetBodyPart part)
    {
        return Array.IndexOf(Targets, part);
    }

    public static int ChildOf(int part)
    {
        return part is 2 or 3 or 6 or 7 ? part + 2 : -1;
    }

    private void Spread()
    {
        var skin = new int[Area];
        for (var i = 0; i < Area; i++)
        {
            skin[i] = Owner[i];
        }

        for (var i = 0; i < Area; i++)
        {
            if (skin[i] >= 0)
                continue;

            var x = i % Side;
            var y = i / Side;
            var best = float.MaxValue;
            for (var v = Math.Max(0, y - HeadReach); v <= Math.Min(Side - 1, y + HeadReach); v++)
            {
                for (var u = Math.Max(0, x - HeadReach); u <= Math.Min(Side - 1, x + HeadReach); u++)
                {
                    var part = skin[v * Side + u];
                    if (part < 0)
                        continue;

                    var distance = MathF.Sqrt((u - x) * (u - x) + (v - y) * (v - y));
                    if (distance > (part == 1 ? HeadReach : Reach) || distance >= best)
                        continue;

                    best = distance;
                    Owner[i] = part;
                }
            }
        }
    }
}
