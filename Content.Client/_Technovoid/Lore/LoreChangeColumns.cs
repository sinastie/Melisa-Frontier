using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Lore;

public sealed class LoreChangeColumns : Container
{
    private const float MiddleWidth = 96f;
    private const float Gap = 14f;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var height = 0f;
        for (var i = 0; i < ChildCount; i++)
        {
            var child = GetChild(i);
            child.Measure(new Vector2(ColumnWidth(i, availableSize.X), availableSize.Y));
            height = MathF.Max(height, child.DesiredSize.Y);
        }

        return new Vector2(MiddleWidth + Gap * 2, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var x = 0f;
        for (var i = 0; i < ChildCount; i++)
        {
            var width = ColumnWidth(i, finalSize.X);
            GetChild(i).Arrange(UIBox2.FromDimensions(new Vector2(x, 0), new Vector2(width, finalSize.Y)));
            x += width + Gap;
        }

        return finalSize;
    }

    private static float ColumnWidth(int index, float total)
    {
        return index == 1 ? MiddleWidth : MathF.Max(0f, (total - MiddleWidth) / 2f - Gap);
    }
}
