using System.Text;
using System.Text.RegularExpressions;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Собственный рендерер таблицы: контролирует ширины колонок, позиции заголовков
/// (для сортировки кликом мыши), символ ▲/▼ у сортируемой колонки и гарантированно
/// не упирает таблицу в самый край окна (правая граница всегда видна).
/// Ячейки — простой текст; подсветка выбранной строки выполняется здесь.
/// </summary>
internal sealed partial class DataTable
{
    [GeneratedRegex(@"\x1B\[[0-9;]*m")]
    private static partial Regex AnsiRegex();

    public sealed record Column(string Title, int MinWidth);

    public static string Bold(string s) => "\x1b[1m" + s + "\x1b[0m";
    public static string Green(string s) => "\x1b[32m" + s + "\x1b[0m";
    public static string Cyan(string s) => "\x1b[1;36m" + s + "\x1b[0m";
    public static string Dim(string s) => "\x1b[90m" + s + "\x1b[0m";
    public static string Red(string s) => "\x1b[31m" + s + "\x1b[0m";
    public static string Yellow(string s) => "\x1b[33m" + s + "\x1b[0m";

    private readonly string _title;
    private readonly string _hint;
    private readonly Column[] _columns;
    private readonly IReadOnlyList<string[]> _rows;
    private readonly int _selected;
    private readonly int _firstVisible;
    private readonly int _visibleCount;
    private readonly int? _sortColumn;
    private readonly bool _sortDesc;

    public int HeaderLine => 2;               // 0 — заголовок экрана, 1 — верхняя граница
    private int _dataStartLine = 4;           // 3 — разделитель, 4 — первая строка данных
    private int _rowsRendered;
    public List<(int Start, int End)> ColumnRanges { get; } = new();

    public DataTable(string title, Column[] columns, IReadOnlyList<string[]> rows, string hint,
        int selected, int firstVisible, int visibleCount, int? sortColumn, bool sortDesc)
    {
        _title = title;
        _columns = columns;
        _rows = rows;
        _hint = hint;
        _selected = selected;
        _firstVisible = firstVisible;
        _visibleCount = visibleCount;
        _sortColumn = sortColumn;
        _sortDesc = sortDesc;
    }

        /// <summary>Колонка заголовка по X-координате клика (0-based внутри строки), либо -1.</summary>
        public int HitColumn(int line, int x)
        {
            if (line != HeaderLine)
                return -1;
            for (var c = 0; c < ColumnRanges.Count; c++)
            {
                var (start, end) = ColumnRanges[c];
                if (x >= start && x < end)
                    return c;
            }
            return -1;
        }

    /// <summary>Абсолютный индекс строки данных по Y-координате клика, либо -1.</summary>
    public int HitRow(int line)
    {
        var index = line - _dataStartLine;
        if (index < 0 || index >= _rowsRendered)
            return -1;
        return _firstVisible + index;
    }

    public string Render(int windowWidth)
    {
        var width = Math.Max(24, windowWidth - 1); // отступ справа, чтобы граница не упиралась в край
        var n = _columns.Length;
        var widths = new int[n];
        for (var c = 0; c < n; c++)
        {
            var w = _columns[c].Title.Length + 1; // запас под ▲/▼
            foreach (var row in _rows)
                if (c < row.Length)
                    w = Math.Max(w, row[c].Length);
            widths[c] = Math.Max(w, _columns[c].MinWidth);
        }

        var total = widths.Sum() + n * 3 + 1;
        if (total > width)
        {
            var overflow = total - width;
            while (overflow > 0)
            {
                var maxIdx = -1;
                for (var c = 0; c < n; c++)
                    if (maxIdx < 0 || widths[c] > widths[maxIdx])
                        maxIdx = c;
                if (widths[maxIdx] <= _columns[maxIdx].MinWidth)
                    break;
                var cut = Math.Min(overflow, widths[maxIdx] - _columns[maxIdx].MinWidth);
                widths[maxIdx] -= cut;
                overflow -= cut;
            }
        }
        else
        {
            for (var i = 0; i < width - total; i++)
                widths[i % n]++;
        }

        ColumnRanges.Clear();
        var pos = 1;
        for (var c = 0; c < n; c++)
        {
            ColumnRanges.Add((pos, pos + widths[c] + 2));
            pos += widths[c] + 3;
        }

        string Border(char left, char mid, char right) =>
            left + string.Join(mid, widths.Select(w => new string('─', w + 2))) + right;

        string PlainTrunc(string text, int max) =>
            text.Length <= max ? text : text[..Math.Max(1, max - 1)] + "…";

        var sb = new StringBuilder();
        sb.Append(_title).Append('\n');
        sb.Append(Border('┌', '┬', '┐')).Append('\n');

        sb.Append('│');
        for (var c = 0; c < n; c++)
        {
            var mark = _sortColumn == c ? (_sortDesc ? "▼" : "▲") : "";
            var title = (PlainTrunc(_columns[c].Title, Math.Max(1, widths[c] - mark.Length)) + mark).PadRight(widths[c]);
            if (_sortColumn == c)
                title = Cyan(title);
            sb.Append(' ').Append(title).Append(' ').Append('│');
        }
        sb.Append('\n');

        sb.Append(Border('├', '┼', '┤')).Append('\n');

        _rowsRendered = 0;
        for (var i = _firstVisible; i < Math.Min(_rows.Count, _firstVisible + _visibleCount); i++)
        {
            var row = _rows[i];
            var sel = i == _selected;
            sb.Append('│');
            for (var c = 0; c < n; c++)
            {
                var text = c < row.Length ? row[c] : "";
                if (text.Length > widths[c])
                    text = PlainTrunc(text, widths[c]);
                var padded = text.PadRight(widths[c]);
                if (sel)
                    // инверсия (фон вместо текста) на всю ячейку, включая отступы —
                    // видно в любой теме терминала, в отличие от цвета текста
                    padded = "\x1b[7m" + padded + "\x1b[0m";
                sb.Append(' ').Append(padded).Append(' ').Append('│');
            }
            sb.Append('\n');
            _rowsRendered++;
        }

        sb.Append(Border('└', '┴', '┘')).Append('\n');
        sb.Append(_hint);
        return sb.ToString();
    }
}
