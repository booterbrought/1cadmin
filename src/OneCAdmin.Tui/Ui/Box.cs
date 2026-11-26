namespace OneCAdmin.Tui.Ui;

/// <summary>Скруглённая рамка в стиле Claude Code: цвет рамки = тип диалога.</summary>
internal static class Box
{
    /// <summary>
    /// Рисует рамку шириной width вокруг строк lines (строки могут содержать ANSI).
    /// Возвращает готовые строки рамки одинаковой видимой ширины.
    /// Если задан scrollbar и содержимое не влезает — правый край тела занимает
    /// вертикальный скроллбар (дорожка с бегунком), ширина рамки не меняется.
    /// </summary>
    public static List<string> Render(string title, IReadOnlyList<string> lines, int width, Rgb border,
        (int Total, int Top, int Visible)? scrollbar = null)
    {
        width = Math.Max(20, width);
        var inner = width - 4;
        var rail = scrollbar is { } sc && sc.Total > sc.Visible;

        string top;
        if (string.IsNullOrEmpty(title))
        {
            top = Theme.Fg(border, "╭" + new string('─', width - 2) + "╮");
        }
        else
        {
            var titleText = AnsiText.Trunc(title, Math.Max(4, inner - 2));
            var dashes = Math.Max(0, inner - 1 - AnsiText.VisibleLength(titleText));
            top = Theme.Fg(border, "╭─ ") + Theme.FgBold(border, titleText) + Theme.Fg(border, " " + new string('─', dashes) + "╮");
        }

        var result = new List<string>(lines.Count + 2) { top };
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (!rail)
            {
                var content = AnsiText.PadRight(AnsiText.Trunc(line, inner), inner);
                result.Add(Theme.Fg(border, "│") + " " + content + " " + Theme.Fg(border, "│"));
                continue;
            }
            var withRail = AnsiText.PadRight(AnsiText.Trunc(line, inner - 2), inner - 2);
            var glyph = UiText.ScrollRailGlyph(scrollbar.Value.Total, scrollbar.Value.Top, scrollbar.Value.Visible, lines.Count, i);
            result.Add(Theme.Fg(border, "│") + " " + withRail + " " + glyph + " " + Theme.Fg(border, "│"));
        }
        result.Add(Theme.Fg(border, "╰" + new string('─', width - 2) + "╯"));
        return result;
    }
}
