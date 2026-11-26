using System.Text;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Работа с текстом, содержащим ANSI escape-последовательности: измерение,
/// обрезка и дополнение по видимым колонкам (для попапов поверх таблицы).
/// </summary>
internal static class AnsiText
{
    /// <summary>Длина escape-последовательности, начинающейся в позиции i (иначе 1 — обычный символ).</summary>
    private static int TokenLength(string s, int i)
    {
        if (s[i] != '\x1b')
            return 1;
        var j = i + 1;
        if (j < s.Length && s[j] == '[')
        {
            j++;
            while (j < s.Length && !char.IsAsciiLetter(s[j]))
                j++;
            return j < s.Length ? j - i + 1 : s.Length - i;
        }
        return 1;
    }

    public static int VisibleLength(string s)
    {
        var length = 0;
        for (var i = 0; i < s.Length;)
        {
            var token = TokenLength(s, i);
            if (token == 1)
                length++;
            i += token;
        }
        return length;
    }

    /// <summary>Вырезает видимые колонки [start, end), сохраняя escape-последовательности.</summary>
    public static string Slice(string s, int start, int end)
    {
        var sb = new StringBuilder();
        var column = 0;
        for (var i = 0; i < s.Length;)
        {
            var token = TokenLength(s, i);
            var isEscape = token > 1;
            if (isEscape || (column >= start && column < end))
                sb.Append(s, i, token);
            if (!isEscape)
                column++;
            i += token;
        }
        return sb.ToString();
    }

    /// <summary>Дополняет пробелами справа до заданной видимой ширины.</summary>
    public static string PadRight(string s, int width)
    {
        var visible = VisibleLength(s);
        return visible >= width ? s : s + new string(' ', width - visible);
    }

    /// <summary>Обрезает до max видимых колонок с многоточием; escape-последовательности сохраняются.</summary>
    public static string Trunc(string s, int max)
    {
        if (max < 1 || VisibleLength(s) <= max)
            return s;
        var sb = new StringBuilder();
        var column = 0;
        for (var i = 0; i < s.Length;)
        {
            var token = TokenLength(s, i);
            if (token == 1)
            {
                if (column >= max - 1)
                    break;
                column++;
            }
            sb.Append(s, i, token);
            i += token;
        }
        sb.Append('…');
        sb.Append("\x1b[0m"); // обрезка могла попасть внутрь цветного сегмента
        return sb.ToString();
    }

    /// <summary>Перенос простого текста по словам до заданной ширины.</summary>
    public static List<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var sourceWord in paragraph.Split(' '))
            {
                var word = sourceWord;
                if (line.Length > 0 && line.Length + 1 + word.Length > width)
                {
                    lines.Add(line.ToString());
                    line.Clear();
                }
                if (line.Length > 0)
                    line.Append(' ');
                while (word.Length > width) // слишком длинное слово режем
                {
                    if (line.Length > 0)
                    {
                        lines.Add(line.ToString());
                        line.Clear();
                    }
                    lines.Add(word[..width]);
                    word = word[width..];
                }
                line.Append(word);
            }
            lines.Add(line.ToString());
        }
        return lines;
    }
}
