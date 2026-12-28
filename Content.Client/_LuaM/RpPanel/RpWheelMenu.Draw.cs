using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._LuaM.RpPanel;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.RpPanel;

public sealed partial class RpWheelMenu
{
    private const int Ticks = 72;
    private const int BigTick = 18;
    private const float Top = -MathF.PI / 2f;

    private static readonly (float From, float To, Color Color)[] Levels =
    {
        (0f, RpArousalComponent.Warm, RpPanelStyles.ErpHeaderBorder),
        (RpArousalComponent.Warm, RpArousalComponent.Edge, RpPanelStyles.ErpHoverBorder),
        (RpArousalComponent.Edge, RpArousalComponent.Max, RpPanelStyles.ErpColor),
    };

    private Color Accent => _intimate ? RpPanelStyles.ErpColor : HudPalette.Fg;
    private Color AccentDark => _intimate ? RpPanelStyles.ErpHoverBg.WithAlpha(1f) : HudPalette.FgFaint;
    private Color AccentLine => _intimate ? RpPanelStyles.ErpHeaderBorder : HudPalette.FgDim;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        DrawRim(handle);

        var hovered = GetIndex(_mouse);
        for (var i = 0; i < Sectors; i++)
            DrawSector(handle, i, hovered);

        DrawCore(handle);
        DrawTimers(handle);

        if (!_intimate || !Self && _consent != RpConsentStatus.Granted)
            return;

        var level = GetArousal(_user);
        DrawLevel(handle, level, 1f);
        DrawLevel(handle, Self ? level : GetArousal(_target), -1f);
    }

    private void DrawRim(DrawingHandleScreen handle)
    {
        Ring(handle, 0f, Radius - 2f, 0f, MathF.Tau, 0f, HudPalette.Void.WithAlpha(0.92f));
        Ring(handle, Radius - 3f, Radius - 2f, 0f, MathF.Tau, 0f, AccentLine);

        for (var i = 0; i < Ticks; i++)
        {
            var big = i % BigTick == 0;
            var direction = Direction(i * MathF.Tau / Ticks);
            handle.DrawLine(
                (Middle + direction * (Radius - 3f)) * UIScale,
                (Middle + direction * (Radius - (big ? 12f : 7f))) * UIScale,
                big ? Accent : AccentLine);
        }
    }

    private void DrawSector(DrawingHandleScreen handle, int slot, int hovered)
    {
        var index = _page * PageSize + slot;
        var item = index < _items.Count ? _items[index] : null;
        var active = item != null && index == hovered && (item.Ready || item.Folder);
        var from = SectorStart + slot * SectorAngle;
        var to = from + SectorAngle;

        Ring(handle, SectorInner, SectorOuter, from, to, SectorGap, active ? AccentDark : item == null ? EmptyColor : SectorColor);
        Outline(handle, SectorInner, SectorOuter, from, to,
            active ? Accent
            : item == null ? HudPalette.PanelHover
            : item.Ready ? AccentLine
            : HudPalette.LineDim);

        if (active)
            Outline(handle, SectorInner + 1f, SectorOuter - 1f, from, to, Accent);

        if (item?.Label is { } label)
            DrawItem(handle, item, label);
    }

    private void DrawItem(DrawingHandleScreen handle, RpWheelItem item, RpWheelLabel label)
    {
        var alpha = item.Ready ? 1f : 0.4f;
        var side = label.Step.Icon;
        var line = RpWheelLayout.LineHeight(label.Step.Font);
        var height = side + RpWheelLayout.IconGap + line * label.Lines.Count;
        if (item.Folder)
            height += _smallFont.GetLineHeight(1f);

        var middle = Middle + label.Middle;
        var y = middle.Y - height / 2f;
        var icon = item.Icon.Size * (side / Math.Max(item.Icon.Width, item.Icon.Height)) / 2f;
        var iconMiddle = new Vector2(middle.X, y + side / 2f);
        handle.DrawTextureRect(item.Icon,
            new UIBox2((iconMiddle - icon) * UIScale, (iconMiddle + icon) * UIScale),
            Color.White.WithAlpha(alpha));

        y += side + RpWheelLayout.IconGap;
        foreach (var text in label.Lines)
        {
            Caption(handle, label.Step.Font, text, middle.X, y, HudPalette.Text.WithAlpha(alpha));
            y += line;
        }

        if (item.Folder)
            Caption(handle, _smallFont, item.Actions.Count.ToString(), middle.X, y, AccentLine.WithAlpha(alpha));
    }

    private void DrawCore(DrawingHandleScreen handle)
    {
        var distance = _mouse.Length();
        var normal = distance <= CoreRadius && _mouse.Y < -CapHeight;
        var intimate = distance <= CoreRadius && _mouse.Y > CapHeight;

        Ring(handle, 0f, CoreRadius, 0f, MathF.Tau, 0f, HudPalette.Void);
        Cap(handle, -MathF.PI / 2f, !_intimate ? AccentDark : normal ? HudPalette.PanelHover : HudPalette.Panel);
        Cap(handle, MathF.PI / 2f, _intimate ? AccentDark : intimate ? HudPalette.PanelHover : HudPalette.Panel);
        Ring(handle, CoreRadius - 1f, CoreRadius, 0f, MathF.Tau, 0f, AccentLine);

        var half = _modeFont.GetLineHeight(UIScale) / UIScale / 2f;
        Caption(handle, _modeFont, Loc.GetString("rp-wheel-mode-normal"), Middle.X, NormalPoint.Y - half,
            _intimate ? HudPalette.TextDim : Accent);
        Caption(handle, _modeFont, Loc.GetString("rp-wheel-mode-intimate"), Middle.X, IntimatePoint.Y - half,
            _intimate ? Accent : HudPalette.TextDim);

        var hint = _category == null && Spot == null ? string.Empty : Loc.GetString("rp-wheel-back");
        if (Pages > 1)
        {
            var page = Loc.GetString("rp-wheel-page", ("page", _page + 1), ("pages", Pages));
            hint = hint.Length == 0 ? page : $"{hint}  {page}";
        }

        var line = _nameFont.GetLineHeight(UIScale) / UIScale;
        var height = line * _title.Count;
        if (hint.Length > 0)
            height += _smallFont.GetLineHeight(UIScale) / UIScale;

        var y = Middle.Y - height / 2f;
        foreach (var text in _title)
        {
            Caption(handle, _nameFont, text, Middle.X, y, HudPalette.Cream);
            y += line;
        }

        if (hint.Length > 0)
            Caption(handle, _smallFont, hint, Middle.X, y, Accent);
    }

    private void DrawLevel(DrawingHandleScreen handle, float value, float side)
    {
        foreach (var (from, to, color) in Levels)
        {
            Arc(from, to, RpPanelStyles.ErpBorder);
            if (value > from + 1f)
                Arc(from, MathF.Min(value, to), color);
        }

        void Arc(float from, float to, Color color)
        {
            var start = -Top + side * MathF.PI * from / RpArousalComponent.Max;
            var end = -Top + side * MathF.PI * to / RpArousalComponent.Max;
            Ring(handle, Radius + 2f, Radius + 7f, MathF.Min(start, end), MathF.Max(start, end), SectorGap, color);
        }
    }

    private void DrawTimers(DrawingHandleScreen handle)
    {
        var now = _timing.CurTime;
        var cooldown = Share(_wheel.CooldownEnd - now, RpPanelOwnerComponent.Cooldown);
        if (cooldown > 0f)
            Ring(handle, CoreRadius + 2f, CoreRadius + 5f, Top, Top + MathF.Tau * cooldown, 0f, Accent);

        if (!_intimate || Self || _consent != RpConsentStatus.Waiting)
            return;

        var waiting = Share(_consentUntil - now, RpPanelOwnerComponent.ConsentAnswerTime);
        if (waiting > 0f)
            Ring(handle, Radius + 3f, Radius + 7f, Top, Top + MathF.Tau * waiting, 0f, HudPalette.Caution);
    }

    private static float Share(TimeSpan left, TimeSpan total)
    {
        return Math.Clamp((float) (left / total), 0f, 1f);
    }

    private void Caption(DrawingHandleScreen handle, Font font, string text, float x, float y, Color color)
    {
        var position = new Vector2(x * UIScale - RpWheelLayout.TextWidth(font, text, UIScale) / 2f, y * UIScale);
        handle.DrawString(font, position.Rounded(), text, UIScale, color);
    }

    private void Cap(DrawingHandleScreen handle, float middle, Color color)
    {
        var half = MathF.Acos(CapHeight / CoreRadius);
        var parts = Parts(half * 2f);

        _points.Clear();
        for (var i = 0; i <= parts; i++)
            _points.Add((Middle + Direction(middle - half + half * 2f * i / parts) * CoreRadius) * UIScale);

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _points, StyleBoxHud.Flat(color));
    }

    private void Ring(DrawingHandleScreen handle, float inner, float outer, float from, float to, float gap, Color color)
    {
        var parts = Parts(to - from);

        _points.Clear();
        for (var i = 0; i <= parts; i++)
        {
            _points.Add(Edgewise(outer, from, to, gap, i, parts));
            _points.Add(inner > 0f ? Edgewise(inner, from, to, gap, i, parts) : Middle * UIScale);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _points, StyleBoxHud.Flat(color));
    }

    private void Outline(DrawingHandleScreen handle, float inner, float outer, float from, float to, Color color)
    {
        var parts = Parts(to - from);

        _outline.Clear();
        for (var i = 0; i <= parts; i++)
            _outline.Add(Edgewise(outer, from, to, SectorGap, i, parts));

        for (var i = parts; i >= 0; i--)
            _outline.Add(Edgewise(inner, from, to, SectorGap, i, parts));

        handle.DrawPrimitives(DrawPrimitiveTopology.LineLoop, _outline, StyleBoxHud.Flat(color));
    }

    private Vector2 Edgewise(float radius, float from, float to, float gap, int part, int parts)
    {
        var skip = gap / radius;
        return (Middle + Direction(MathHelper.Lerp(from + skip, to - skip, part / (float) parts)) * radius) * UIScale;
    }

    private static int Parts(float angle)
    {
        return Math.Max(1, (int) MathF.Ceiling(angle / ArcStep));
    }
}
