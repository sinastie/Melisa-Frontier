using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Command;
using Content.Shared.IdentityManagement;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._Technovoid.Command;

public sealed partial class CommandLayer
{
    private const float Foot = 0.3f;
    private const float Squash = 0.55f;
    private const float ArcStart = -0.45f;
    private const int ArcSteps = 22;
    private const float DashSpeed = 14f;
    private const float PingTime = 0.7f;
    private const float Weak = 0.35f;

    private readonly List<Vector2> _strip = new();
    private NetEntity? _over;
    private float _cell;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_look == null)
            return;

        _cell = _view.Cell();
        var chosen = _view.Chosen();
        Plans(handle, chosen);
        Rings(handle, chosen);
        Bars(handle);
        Pings(handle);
        Draft(handle, chosen.Count);
    }

    private Vector2 Local(Vector2 screen)
    {
        return screen - GlobalPixelPosition;
    }

    private bool Spot(NetEntity? uid, out Vector2 at)
    {
        var found = _view.Where(uid, out at);
        at = Local(at);
        return found;
    }

    private bool Spot(NetCoordinates? place, out Vector2 at)
    {
        at = default;
        if (place is not { } spot || !_view.Where(spot, out at))
            return false;

        at = Local(at);
        return true;
    }

    private bool Spot(CommandStep step, out Vector2 at)
    {
        if (step.Target != null)
            return Spot(step.Target, out at);

        at = default;
        var count = 0;
        foreach (var point in step.Points)
        {
            if (!Spot(point, out var spot))
                continue;

            at += spot;
            count++;
        }

        if (count == 0)
            return false;

        at /= count;
        return true;
    }

    private void Plans(DrawingHandleScreen handle, List<CommandUnit> chosen)
    {
        var plans = new Dictionary<int, Plan>();
        foreach (var unit in chosen)
        {
            for (var i = 0; i < unit.Tasks.Count; i++)
            {
                if (!plans.TryGetValue(unit.Tasks[i].Step, out var plan))
                    plans[unit.Tasks[i].Step] = plan = new Plan(i > 0 ? unit.Tasks[i - 1].Step : null);

                plan.Units.Add(unit);
                if (Spot(unit.Tasks[i].Spot, out var spot))
                    plan.Spots.Add(spot);
            }
        }

        foreach (var (id, plan) in plans)
        {
            if (!_view.Steps.TryGetValue(id, out var step))
                continue;

            var ink = CommandTools.Ink(step.Order);
            switch (step.Order)
            {
                case CommandOrder.Patrol:
                    Route(handle, step, ink);
                    continue;
                case CommandOrder.Versus:
                    foreach (var unit in plan.Units)
                    {
                        if (Spot(unit.Uid, out var from) && Spot(unit.Foe, out var to))
                            Dash(handle, from, to, ink.WithAlpha(0.35f));
                    }

                    continue;
            }

            if (!Spot(step, out var end))
                continue;

            if (Start(plan, out var start))
                Dash(handle, start, end, ink);

            foreach (var point in step.Points)
            {
                if (Spot(point, out var at))
                    Mark(handle, at, ink);
            }

            foreach (var spot in plan.Spots)
            {
                var half = MathF.Round(2f * UIScale);
                handle.DrawRect(new UIBox2(spot.X - half, spot.Y - half, spot.X + half, spot.Y + half), ink.WithAlpha(0.55f));
            }
        }
    }

    private bool Start(Plan plan, out Vector2 at)
    {
        if (plan.Before is { } before)
        {
            at = default;
            return _view.Steps.TryGetValue(before, out var step) && Spot(step, out at);
        }

        at = default;
        var count = 0;
        foreach (var unit in plan.Units)
        {
            if (!Spot(unit.Uid, out var spot))
                continue;

            at += spot;
            count++;
        }

        if (count == 0)
            return false;

        at /= count;
        return true;
    }

    private void Route(DrawingHandleScreen handle, CommandStep step, Color ink)
    {
        var points = new List<Vector2>();
        foreach (var point in step.Points)
        {
            if (Spot(point, out var at))
                points.Add(at);
        }

        for (var i = 0; i < points.Count; i++)
        {
            Mark(handle, points[i], ink);
            if (i + 1 < points.Count || points.Count > 2)
                Dash(handle, points[i], points[(i + 1) % points.Count], ink);
        }
    }

    private void Rings(DrawingHandleScreen handle, List<CommandUnit> chosen)
    {
        var aims = new Dictionary<NetEntity, Color>();
        foreach (var unit in chosen)
        {
            if (Spot(unit.Uid, out var at))
                Ring(handle, at, _view.Bulk(unit.Uid) * 0.9f, HudPalette.Fg);

            if (unit.Tasks.Count == 0 || !_view.Steps.TryGetValue(unit.Tasks[0].Step, out var step))
                continue;

            if ((step.Order == CommandOrder.Versus ? unit.Foe : step.Target) is { } aim)
                aims[aim] = CommandTools.Ink(step.Order);
        }

        foreach (var (uid, ink) in aims)
        {
            if (!_view.Picked.Contains(uid) && Spot(uid, out var at))
                Ring(handle, at, _view.Bulk(uid) * 0.96f, ink);
        }

        if (_over is { } over && !_view.Picked.Contains(over) && Spot(over, out var under))
            Ring(handle, under, _view.Bulk(over) * 0.9f, HudPalette.Cream.WithAlpha(0.7f), 1f);
    }

    private void Bars(DrawingHandleScreen handle)
    {
        foreach (var uid in _view.Near)
        {
            var unit = _view.Units[uid];
            var picked = _view.Picked.Contains(uid);
            if (!Spot(uid, out var at) || at.X < -_cell || at.Y < -_cell || at.X > PixelWidth + _cell || at.Y > PixelHeight + _cell)
                continue;

            if (picked || unit.Health < 100)
            {
                var edge = MathF.Max(1f, MathF.Round(UIScale));
                var width = MathF.Round(_cell * 0.7f);
                var left = MathF.Round(at.X - width / 2f);
                var top = MathF.Round(at.Y - _cell * (_view.Bulk(uid) + 0.1f));
                var share = unit.Health / 100f;
                handle.DrawRect(new UIBox2(left - edge, top - edge, left + width + edge, top + edge * 4f), HudPalette.Background.WithAlpha(0.8f));
                handle.DrawRect(new UIBox2(left, top, left + MathF.Round(width * share), top + edge * 3f),
                    share < Weak ? CommandTools.Harm : picked ? HudPalette.Fg : HudPalette.TextDim);
            }

            if (unit.Kind != CommandKind.Player || _look == null || !_ents.TryGetEntity(uid, out var mob))
                continue;

            var words = Identity.Name(mob.Value, _ents);
            var spot = new Vector2(MathF.Round(at.X - CommandLook.Span(_look.Body, words, UIScale) / 2f), MathF.Round(at.Y + _cell * 0.62f));
            handle.DrawString(_look.Body, spot + Vector2.One, words, UIScale, HudPalette.Background);
            handle.DrawString(_look.Body, spot, words, UIScale, HudPalette.Cream);
        }
    }

    private void Pings(DrawingHandleScreen handle)
    {
        foreach (var ping in _view.Pings)
        {
            var age = (float) (_timing.RealTime - ping.At).TotalSeconds / PingTime;
            if (age >= 1f)
                continue;

            var ink = ping.Ink.WithAlpha(1f - age);
            if (ping.Target is { } uid)
            {
                if (Spot(uid, out var at))
                    Ring(handle, at, 0.95f - 0.45f * age, ink);
            }
            else if (Spot(ping.Place, out var place))
            {
                Square(handle, place, _cell * (0.275f - 0.175f * age), ink);
            }
        }
    }

    private void Draft(DrawingHandleScreen handle, int count)
    {
        if (_view.Drag is not { } drag || !_view.Dragging)
            return;

        var from = Local(drag.From);
        var to = Local(_view.Mouse);
        if (drag.Left)
        {
            if (_view.Mode is not null and not CommandTool.Versus)
                return;

            var pitting = _view.Mode == CommandTool.Versus;
            var ink = pitting ? CommandTools.Harm : drag.Ctrl ? CommandTools.Route : HudPalette.Fg;
            var box = new UIBox2(Vector2.Min(from, to), Vector2.Max(from, to));
            handle.DrawRect(box, ink.WithAlpha(0.12f));
            handle.DrawRect(box, ink, false);
            foreach (var uid in _view.Boxed(drag.From, _view.Mouse))
            {
                if ((!pitting || !_view.Picked.Contains(uid)) && Spot(uid, out var at))
                    Ring(handle, at, _view.Bulk(uid) * 0.9f, ink, 1f);
            }

            return;
        }

        if (count == 0 || _view.Mode != null)
            return;

        Dash(handle, from, to, HudPalette.Fg);
        var wide = Math.Clamp((int) (Vector2.Distance(from, to) / _cell) + 1, 1, count);
        for (var i = 0; i < wide; i++)
        {
            Mark(handle, Vector2.Lerp(from, to, wide > 1 ? i / (wide - 1f) : 0.5f), HudPalette.Fg);
        }
    }

    private void Dash(DrawingHandleScreen handle, Vector2 from, Vector2 to, Color ink)
    {
        var line = to - from;
        if (line.LengthSquared() < 1f)
            return;

        var run = (float) (_timing.RealTime.TotalSeconds * DashSpeed * UIScale % (13f * UIScale));
        var side = Vector2.Normalize(new Vector2(-line.Y, line.X)) * 0.5f;
        handle.DrawDottedLine(from + side, to + side, ink, run, 7f * UIScale, 6f * UIScale);
        handle.DrawDottedLine(from - side, to - side, ink, run, 7f * UIScale, 6f * UIScale);
    }

    private void Mark(DrawingHandleScreen handle, Vector2 at, Color ink)
    {
        Square(handle, at, 6f * UIScale, ink);
    }

    private void Square(DrawingHandleScreen handle, Vector2 at, float half, Color ink)
    {
        var box = new UIBox2(MathF.Round(at.X - half), MathF.Round(at.Y - half), MathF.Round(at.X + half), MathF.Round(at.Y + half));
        handle.DrawRect(box, ink, false);
        handle.DrawRect(new UIBox2(box.Left + 1f, box.Top + 1f, box.Right - 1f, box.Bottom - 1f), ink, false);
    }

    private void Ring(DrawingHandleScreen handle, Vector2 at, float radius, Color ink, float thick = 2f)
    {
        var center = at + new Vector2(0f, _cell * Foot);
        var wide = radius * _cell;
        var half = thick * UIScale / 2f;
        _strip.Clear();
        for (var i = 0; i <= ArcSteps; i++)
        {
            var angle = MathHelper.Lerp(ArcStart, MathF.PI - ArcStart, i / (float) ArcSteps);
            var ray = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            _strip.Add(center + ray * new Vector2(wide + half, wide * Squash + half));
            _strip.Add(center + ray * new Vector2(wide - half, wide * Squash - half));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _strip, ink);
    }

    private sealed class Plan(int? before)
    {
        public readonly int? Before = before;
        public readonly List<CommandUnit> Units = new();
        public readonly List<Vector2> Spots = new();
    }
}
