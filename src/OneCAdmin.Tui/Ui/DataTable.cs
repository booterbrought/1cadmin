using System.Text;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Собственный рендерер таблицы: контролирует ширины колонок, позиции заголовков
/// (для сортировки кликом мыши), метку ▲/▼ у сортируемой колонки и гарантированно
/// не упирает таблицу в самый край окна (правая граница всегда видна).
/// Ячейки — простой текст; подсветка выбранной строки выполняется здесь.
/// </summary>
internal sealed class DataTable
{
    public sealed record Column(string Title, int MinWidth, bool Flex = false);

    private readonly string _title;
    private readonly string _hint;
    private readonly Column[] _columns;
    private readonly IReadOnlyList<string[]> _rows;
    private readonly int _selected;
    private readonly int _firstVisible;
    private readonly int _visibleCount;
    private readonly int? _sortColumn;
    private readonly bool _sortDesc;

    /// <summary>Номер строки заголовков в кадре: 0 — заголовок экрана, 1 — верхняя граница, 2 — заголовки.</summary>
    public int HeaderLine => 2;
    private const int DataStartLine = 4;
    private int _rowsRendered;

    /// <summary>Видимые диапазоны колонок [Start, End) по горизонтали — заполняются при Render.</summary>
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
        var index = line - DataStartLine;
        if (index < 0 || index >= _rowsRendered)
            return -1;
        return _firstVisible + index;
    }

    /// <summary>Отдаёт overflow колонок за счёт самых широких, но не ниже floor(c).</summary>
    private void Shrink(int[] widths, int overflow, Func<int, int> floor)
    {
        while (overflow > 0)
        {
            var widest = -1;
            for (var c = 0; c < widths.Length; c++)
                if (widths[c] > floor(c) && (widest < 0 || widths[c] > widths[widest]))
                    widest = c;
            if (widest < 0)
                return;
            var cut = Math.Min(overflow, widths[widest] - floor(widest));
            widths[widest] -= cut;
            overflow -= cut;
        }
    }

    public string Render(int windowWidth)
    {
        // под скроллбар (когда список прокручивается) отводим 4 колонки справа:
        // пробел + глиф + пробел + граница
        var scrollable = _rows.Count > _visibleCount;
        var width = Math.Max(24, windowWidth - 1 - (scrollable ? 4 : 0));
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
            // 1) сжимаем пропорционально запасу колонок сверх минимума — заголовок не обрезается,
            //    если место можно взять у длинного содержимого другой колонки
            var minimums = new int[n];
            var slackTotal = 0;
            for (var c = 0; c < n; c++)
            {
                minimums[c] = Math.Max(_columns[c].MinWidth, _columns[c].Title.Length);
                slackTotal += Math.Max(0, widths[c] - minimums[c]);
            }
            if (slackTotal > 0)
            {
                var take = Math.Min(overflow, slackTotal);
                for (var c = 0; c < n; c++)
                    widths[c] -= (int)((long)take * Math.Max(0, widths[c] - minimums[c]) / slackTotal);
                // остаток от округления — по символу у самых широких колонок, но не ниже минимума
                Shrink(widths, widths.Sum() + n * 3 + 1 - width, c => minimums[c]);
            }
            // 2) если и минимумы не влезают (узкое окно) — до 3 символов, чтобы не вылезти за край
            Shrink(widths, widths.Sum() + n * 3 + 1 - width, c => c == 0 ? 1 : 3);
        }
        else
        {
            // свободное место отдаём гибким колонкам (или самым широким, если гибких не задано) —
            // маркер и узкие колонки не должны раздуваться
            var flex = Enumerable.Range(0, n).Where(c => _columns[c].Flex).ToList();
            if (flex.Count == 0)
            {
                var widest = widths.Max();
                flex = Enumerable.Range(0, n).Where(c => widths[c] == widest).ToList();
            }
            var extra = width - total;
            for (var i = 0; i < extra; i++)
                widths[flex[i % flex.Count]]++;
        }

        ColumnRanges.Clear();
        var pos = 1;
        for (var c = 0; c < n; c++)
        {
            ColumnRanges.Add((pos, pos + widths[c] + 2));
            pos += widths[c] + 3;
        }

        string Border(char left, char middle, char right) =>
            Theme.Fg(Theme.Subtle, left + string.Join(middle.ToString(), widths.Select(w => new string('─', w + 2))) + (scrollable ? middle + "───" : "") + right);

        string PlainTrunc(string text, int max) =>
            text.Length <= max ? text : text[..Math.Max(1, max - 1)] + "…";

        var sb = new StringBuilder();
        // в узком окне заголовок и подсказка обрезаются, а не переносятся на новую строку
        sb.Append(AnsiText.Trunc(_title, width - 1)).Append('\n');
        sb.Append(Border('╭', '┬', '╮')).Append('\n');

        sb.Append(Theme.Fg(Theme.Subtle, "│"));
        for (var c = 0; c < n; c++)
        {
            var mark = _sortColumn == c ? (_sortDesc ? " ▼" : " ▲") : "";
            var title = PlainTrunc(_columns[c].Title, Math.Max(1, widths[c] - mark.Length)) + mark;
            var cell = _sortColumn == c ? Theme.Header(title) : Theme.Dim(title);
            sb.Append(' ').Append(AnsiText.PadRight(cell, widths[c])).Append(' ').Append(Theme.Fg(Theme.Subtle, "│"));
        }
        if (scrollable)
            sb.Append(' ').Append(Theme.Fg(Theme.Subtle, "│")).Append(' ').Append(Theme.Fg(Theme.Subtle, "│"));
        sb.Append('\n');

        sb.Append(Border('├', '┼', '┤')).Append('\n');

        _rowsRendered = 0;
        var rendered = Math.Min(_rows.Count - _firstVisible, _visibleCount);
        for (var i = _firstVisible; i < Math.Min(_rows.Count, _firstVisible + _visibleCount); i++)
        {
            var row = _rows[i];
            var cells = new string[n];
            for (var c = 0; c < n; c++)
            {
                var text = c < row.Length ? row[c] : "";
                if (text.Length > widths[c])
                    text = PlainTrunc(text, widths[c]);
                cells[c] = text.PadRight(widths[c]);
            }

            var railGlyph = scrollable
                ? UiText.ScrollRailGlyph(_rows.Count, _firstVisible, rendered, rendered, i - _firstVisible)
                : "";

            // выбранная строка подсвечивается непрерывно — вместе с разделителями, без «разрывов»
            sb.Append(i == _selected
                ? Theme.Selected(BuildRow(cells, plain: true, scrollable, railGlyph))
                : BuildRow(cells, plain: false, scrollable, railGlyph));
            sb.Append('\n');
            _rowsRendered++;
        }

        sb.Append(Border('╰', '┴', '╯')).Append('\n');
        sb.Append(AnsiText.Trunc(_hint, width - 1));
        return sb.ToString();
    }

    private static string BuildRow(string[] cells, bool plain, bool scrollable, string railGlyph)
    {
        var sb = new StringBuilder();
        void Border() => sb.Append(plain ? "│" : Theme.Fg(Theme.Subtle, "│"));
        Border();
        foreach (var cell in cells)
        {
            sb.Append(' ').Append(cell).Append(' ');
            Border();
        }
        if (scrollable)  // рельса рисуется только в прокручиваемых таблицах
        {
            sb.Append(' ').Append(railGlyph).Append(' ');
            Border();
        }
        return sb.ToString();
    }
}
