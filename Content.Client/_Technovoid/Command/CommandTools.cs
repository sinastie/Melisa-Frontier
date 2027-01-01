using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Command;
using Robust.Client.Input;

namespace Content.Client._Technovoid.Command;

public enum CommandTool : byte
{
    Attack,
    Guard,
    Hold,
    Follow,
    Patrol,
    Versus,
    Free,
    Go,
}

public sealed record CommandToolInfo(CommandTool Tool, Keyboard.Key Key, string Letter, Color Ink, string Bits)
{
    public string Id => Tool.ToString().ToLowerInvariant();
}

public static class CommandTools
{
    public static readonly Color Harm = Color.FromHex("#D9695F");
    public static readonly Color Ward = Color.FromHex("#8FB7D9");
    public static readonly Color Route = Color.FromHex("#D9C27A");

    public static readonly CommandToolInfo[] All =
    {
        new(CommandTool.Attack, Keyboard.Key.Q, "Q", Harm,
            ".....##.....|...######...|..#..##..#..|.#...##...#.|.#........#.|####....####|####....####|.#........#.|.#...##...#.|..#..##..#..|...######...|.....##....."),
        new(CommandTool.Guard, Keyboard.Key.E, "E", HudPalette.Fg,
            "############|#....##....#|#....##....#|#....##....#|#....##....#|############|############|.#...##...#.|.#...##...#.|..#..##..#..|...#.##.#...|.....##....."),
        new(CommandTool.Hold, Keyboard.Key.R, "R", HudPalette.Fg,
            "###......###|#..........#|#..........#|...######...|...######...|...######...|...######...|...######...|...######...|#..........#|#..........#|###......###"),
        new(CommandTool.Follow, Keyboard.Key.F, "F", HudPalette.Fg,
            "............|##....##....|.##....##...|..##....##..|...##....##.|....##....##|....##....##|...##....##.|..##....##..|.##....##...|##....##....|............"),
        new(CommandTool.Patrol, Keyboard.Key.Z, "Z", HudPalette.Fg,
            "......#.....|......##....|.########...|.#....##....|.#....#.....|.#..........|..........#.|.....#....#.|....##....#.|...########.|....##......|.....#......"),
        new(CommandTool.Versus, Keyboard.Key.X, "X", Harm,
            "............|.#........#.|.##......##.|.###....###.|.####..####.|.####..####.|.####..####.|.####..####.|.###....###.|.##......##.|.#........#.|............"),
        new(CommandTool.Free, Keyboard.Key.C, "C", HudPalette.Fg,
            "............|.##......##.|.###....###.|..###..###..|...######...|....####....|....####....|...######...|..###..###..|.###....###.|.##......##.|............"),
        new(CommandTool.Go, Keyboard.Key.V, "V", HudPalette.Fg,
            "..#.........|..######....|..########..|..##########|..########..|..######....|..#.........|..#.........|..#.........|..#.........|.###........|............"),
    };

    public static Color Ink(CommandOrder order)
    {
        return order switch
        {
            CommandOrder.Attack or CommandOrder.Storm or CommandOrder.Versus => Harm,
            CommandOrder.Guard or CommandOrder.Hold => Ward,
            CommandOrder.Patrol => Route,
            _ => HudPalette.Fg,
        };
    }
}
