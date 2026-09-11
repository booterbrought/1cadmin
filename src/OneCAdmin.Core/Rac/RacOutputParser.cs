using System.Text;
using System.Text.RegularExpressions;

namespace OneCAdmin.Core.Rac;

/// <summary>
/// Разбирает вывод утилиты rac.exe: записи вида "ключ : значение",
/// разделённые пустыми строками. Ключи могут содержать пробелы и дефисы,
/// значения — двоеточия (метки времени) и кириллицу.
/// </summary>
public static partial class RacOutputParser
{
    [GeneratedRegex(@"^(?<key>[^:]+?)\s*:\s?(?<value>.*)$", RegexOptions.Compiled)]
    private static partial Regex KeyValueRegex();

    public static List<IReadOnlyDictionary<string, string>> Parse(string output)
    {
        var records = new List<IReadOnlyDictionary<string, string>>();
        var current = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r', ' ');
            if (line.Length == 0)
            {
                if (current.Count > 0)
                {
                    records.Add(current);
                    current = new Dictionary<string, string>(StringComparer.Ordinal);
                }
                continue;
            }

            var match = KeyValueRegex().Match(line);
            if (!match.Success)
                continue; // служебные/баннерные строки пропускаем

            current[match.Groups["key"].Value.Trim()] = match.Groups["value"].Value.Trim();
        }

        if (current.Count > 0)
            records.Add(current);

        return records;
    }

    public static string Unquote(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        var builder = new StringBuilder(value);
        if (builder.Length >= 2 && builder[0] == '"' && builder[^1] == '"')
            return value[1..^1];
        return value;
    }
}
