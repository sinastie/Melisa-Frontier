using System.Text.RegularExpressions;
using Content.Shared._Technovoid.RulesEditor;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.RulesEditor;

public static class RulesMarkup
{
    private static readonly Regex EmptyLine = new(@"^\s*(#{1,3}|-{1,2})\s*$");
    private static readonly Regex PairedTag = new(@"(?<!\\)\[(/?)(bolditalic|bold|italic|color|head|mono|font)\b[^\]]*\]");

    public static string ToDocument(string text)
    {
        return string.Concat("<Document>\n", text.Trim().Replace("\\<", "<").Replace("<", "\\<"), "\n</Document>");
    }

    public static string? FindError(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Loc.GetString("rules-editor-error-empty");

        if (text.Length > RulesTextSaveEvent.MaxLength)
            return Loc.GetString("rules-editor-error-long", ("max", RulesTextSaveEvent.MaxLength));

        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (FindLineError(lines[i]) is { } error)
                return Loc.GetString("rules-editor-error-line", ("line", i + 1), ("error", error));
        }

        return null;
    }

    private static string? FindLineError(string line)
    {
        if (EmptyLine.IsMatch(line))
            return Loc.GetString("rules-editor-error-heading");

        var open = new Stack<string>();
        foreach (Match match in PairedTag.Matches(line))
        {
            var tag = match.Groups[2].Value;
            if (match.Groups[1].Length == 0)
                open.Push(tag);
            else if (!open.TryPop(out var last) || last != tag)
                return Loc.GetString("rules-editor-error-extra", ("tag", tag));
        }

        if (open.TryPop(out var unclosed))
            return Loc.GetString("rules-editor-error-open", ("tag", unclosed));

        return new FormattedMessage().TryAddMarkup(line, out _) ? null : Loc.GetString("rules-editor-error-markup");
    }
}
