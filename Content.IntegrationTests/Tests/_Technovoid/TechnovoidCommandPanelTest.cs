#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Technovoid.Command;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Tests._LuaM;
using Content.Server._Technovoid.Command;
using Content.Shared._Technovoid.Command;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Technovoid;

[TestFixture]
public sealed class TechnovoidCommandPanelTest
{
    private const float Slack = 1.5f;
    private static readonly EntProtoId Soldier = "MobTSFMCBaseA";
    private static readonly EntProtoId Pet = "MobCorgi";
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public async Task PanelFitsEveryScreenAndSendsOrders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var view = client.System<TechnovoidCommandViewSystem>();
        var commander = await VehicleClientTests.PlaceRiderOnTestGrid(pair);
        var units = new List<EntityUid>();
        var faults = new List<string>();

        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<UplinkMasterComponent>(commander);
            var at = entMan.GetComponent<TransformComponent>(commander).Coordinates;
            foreach (var (proto, place) in new[] { (Soldier, new Vector2(2f, 2f)), (Soldier, new Vector2(2f, -2f)), (Pet, new Vector2(-2f, 2f)) })
            {
                var unit = entMan.SpawnEntity(proto, at.Offset(place));
                entMan.System<TechnovoidCommandedSystem>().Take(unit)!.Fire = CommandFire.None;
                units.Add(unit);
            }

            Assert.That(entMan.System<TechnovoidCommandSystem>().Toggle(commander, null), Is.True);
        });
        await pair.RunTicksSync(60);

        await client.WaitAssertion(() =>
        {
            Assert.That(Layer(ui), Is.Not.Null);
            Assert.That(units.All(unit => view.Near.Contains(entMan.GetNetEntity(unit))), Is.True);
        });

        foreach (var (layout, scale) in new[]
                 {
                     (ScreenType.Default, 1f), (ScreenType.Default, 1.25f), (ScreenType.Default, 1.5f), (ScreenType.Separated, 1f), (ScreenType.Separated, 1.25f),
                 })
        {
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(CCVars.UILayout, layout.ToString());
                client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
            });
            await pair.RunTicksSync(60);
            await client.WaitAssertion(() => Assert.That(units.All(unit => view.Near.Contains(entMan.GetNetEntity(unit))), Is.True));
            foreach (var size in new[] { CommandLayer.LeastScale, 100, CommandLayer.MostScale })
            {
                foreach (var open in new[] { true, false })
                {
                    await client.WaitPost(() =>
                    {
                        client.CfgMan.SetCVar(CommandCVars.PanelScale, size);
                        view.HelpOpen = open;
                        view.Pick(units.Select(unit => entMan.GetNetEntity(unit)));
                        view.Mode = null;
                        view.Arm(CommandTool.Versus);
                    });
                    await pair.RunTicksSync(6);
                    await client.WaitPost(() => Check(ui, $"{layout} x{scale} {size}% help {open}", faults));
                }
            }
        }

        Assert.That(faults, Is.Empty, string.Join('\n', faults));

        await client.WaitPost(() =>
        {
            view.Mode = null;
            view.Arm(CommandTool.Hold);
        });
        await pair.RunTicksSync(20);
        await server.WaitAssertion(() =>
        {
            foreach (var unit in units)
            {
                Assert.That(entMan.GetComponent<TechnovoidCommandedComponent>(unit).Queue.Single().Step.Order, Is.EqualTo(CommandOrder.Hold));
            }
        });

        await client.WaitPost(view.Leave);
        await pair.RunTicksSync(20);
        await client.WaitAssertion(() => Assert.That(Layer(ui), Is.Null));
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<TechnovoidCommanderComponent>(commander), Is.False));
        await pair.CleanReturnAsync();
    }

    private static CommandLayer? Layer(IUserInterfaceManager ui)
    {
        return Every(ui.ActiveScreen!).OfType<CommandLayer>().SingleOrDefault();
    }

    private static IEnumerable<Control> Every(Control control)
    {
        yield return control;
        foreach (var child in control.Children.ToArray())
        {
            foreach (var deeper in Every(child))
            {
                yield return deeper;
            }
        }
    }

    private static void Check(IUserInterfaceManager ui, string where, List<string> faults)
    {
        var layer = Layer(ui)!;
        var help = layer.Children.OfType<CommandHelp>().Single();
        if (ui.ActiveScreen is DefaultGameScreen { ChatBox: { VisibleInTree: true } chat } &&
            UIBox2.FromDimensions(help.GlobalPosition, help.Size).Intersects(UIBox2.FromDimensions(chat.GlobalPosition, chat.Size)))
            faults.Add($"{where}: справка под чатом");

        var parts = layer.Children.Where(part => part.Visible).ToArray();
        if (parts.Length != 3)
            faults.Add($"{where}: видно частей {parts.Length}");

        for (var i = 0; i < parts.Length; i++)
        {
            for (var j = i + 1; j < parts.Length; j++)
            {
                if (Box(parts[i]).Intersects(Box(parts[j])))
                    faults.Add($"{where}: {parts[i].GetType().Name} {Box(parts[i])} и {parts[j].GetType().Name} {Box(parts[j])}");
            }
        }

        foreach (var control in parts.SelectMany(Every).Where(control => control.VisibleInTree))
        {
            if (control.Parent is { } parent and not (ScrollContainer or Slider) &&
                (control.Position.X < -Slack || control.Position.Y < -Slack ||
                 control.Position.X + control.Size.X > parent.Size.X + Slack || control.Position.Y + control.Size.Y > parent.Size.Y + Slack))
                faults.Add($"{where}: {Name(control)} {control.Position} {control.Size} в {parent.GetType().Name} {parent.Size}");

            if (control is not CommandText text || Read<CommandFit>(text, "_fit") == CommandFit.Trim)
                continue;

            var font = Read<Font>(text, "_font");
            var lines = Read<List<string>>(text, "_lines");
            var width = lines.Max(line => CommandLook.Span(font, line, text.UIScale)) / text.UIScale;
            var height = font.GetLineHeight(text.UIScale) * lines.Count / text.UIScale;
            if (width > text.Size.X + Slack || height > text.Size.Y + Slack)
                faults.Add($"{where}: {Name(text)} просит {width}x{height}, дали {text.Size}");
        }
    }

    private static UIBox2 Box(Control control)
    {
        return UIBox2.FromDimensions(control.Position, control.Size);
    }

    private static string Name(Control control)
    {
        return control is CommandText text ? $"\"{text.Words}\"" : control.GetType().Name;
    }

    private static T Read<T>(object from, string field)
    {
        return (T) from.GetType().GetField(field, Hidden)!.GetValue(from)!;
    }
}
