namespace OneCAdmin.Tui.Ui;

/// <summary>Скруглённая рамка в стиле Claude Code: цвет рамки = тип диалога.</summary>
internal static class Box
{
    /// <summary>
    /// Рисует рамку шириной width вокруг строк lines (строки могут содержать ANSI).
    /// Возвращает готовые строки рамки одинаковой видимой ширины.
    /// </summary>
    public static List<string> Render(string title, IReadOnlyList<string> lines, int width, Rgb border)
    {
        width = Math.Max(20, width);
        var inner = width - 4;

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
        foreach (var line in lines)
        {
            var content = AnsiText.PadRight(AnsiText.Trunc(line, inner), inner);
            result.Add(Theme.Fg(border, "│") + " " + content + " " + Theme.Fg(border, "│"));
        }
        result.Add(Theme.Fg(border, "╰" + new string('─', width - 2) + "╯"));
        return result;
    }
}
