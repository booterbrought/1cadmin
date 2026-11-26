namespace OneCAdmin.Tui.Ui;

using System.Text;

internal readonly record struct Rgb(byte R, byte G, byte B)
{
    public override string ToString() => $"{R};{G};{B}";
}

internal enum DialogKind { Info, Question, Danger, Success, Warning }

/// <summary>
/// Своя палитра: стиль «как у Claude» (рамка-цвет = смысл, приглушённые подсказки),
/// но акцент другой — мягкий приглушённый лавандовый вместо оранжевого. Truecolor.
/// </summary>
internal static class Theme
{
    public static readonly Rgb Accent = new(166, 156, 214);     // акцент: шапка, указатель, сортировка
    public static readonly Rgb AccentBg = new(56, 51, 84);      // фон выбранной строки
    public static readonly Rgb Question = new(130, 170, 250);   // диалоги-вопросы
    public static readonly Rgb Success = new(98, 200, 120);
    public static readonly Rgb Error = new(255, 99, 112);
    public static readonly Rgb Warning = new(250, 200, 80);
    public static readonly Rgb Inactive = new(140, 148, 164);   // подсказки, заголовки колонок
    public static readonly Rgb Subtle = new(95, 102, 118);      // рамки таблиц
    public static readonly Rgb Text = new(235, 238, 242);

    public static string Fg(Rgb color, string text) => $"\x1b[38;2;{color}m{text}\x1b[0m";
    public static string Bg(Rgb color, string text) => $"\x1b[48;2;{color}m{text}\x1b[0m";
    public static string Bold(string text) => $"\x1b[1m{text}\x1b[0m";
    public static string FgBold(Rgb color, string text) => $"\x1b[1;38;2;{color}m{text}\x1b[0m";
    public static string Dim(string text) => Fg(Inactive, text);
    public static string Faint(string text) => Fg(Subtle, text);
    public static string Header(string text) => FgBold(Accent, text);

    /// <summary>Выбранная строка: явные фон и текст — читается в любой теме терминала.</summary>
    public static string Selected(string text) =>
        $"\x1b[1;38;2;{Text}m\x1b[48;2;{AccentBg}m{text}\x1b[0m";

    public static Rgb Border(DialogKind kind) => kind switch
    {
        DialogKind.Danger => Error,
        DialogKind.Question => Question,
        DialogKind.Success => Success,
        DialogKind.Warning => Warning,
        DialogKind.Info => Subtle,
        _ => Subtle,
    };

    public static string Icon(DialogKind kind) => kind switch
    {
        DialogKind.Danger => "✕",
        DialogKind.Question => "?",
        DialogKind.Success => "✓",
        DialogKind.Warning => "!",
        _ => "i",
    };

    /// <summary>Подсказка с хоткеями: клавиши в [скобках] — акцентом, остальное — тускло.
    /// Незакрытая скобка не ломает вывод.</summary>
    public static string Hint(string markup)
    {
        var sb = new StringBuilder();
        var parts = markup.Split('[');
        sb.Append(Faint(parts[0]));
        for (var i = 1; i < parts.Length; i++)
        {
            var end = parts[i].IndexOf(']');
            if (end < 0)
            {
                sb.Append(Faint("[" + parts[i]));
                continue;
            }
            sb.Append(Header(parts[i][..end]));
            sb.Append(Faint(parts[i][(end + 1)..]));
        }
        return sb.ToString();
    }
}
