using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Универсальный редактор свойств сущности (информационная база, рабочий сервер,
/// кластер): показывает все поля, редактируемые помечены ✎, изменение — попапом.
/// </summary>
internal sealed class PropertiesScreen
{
    /// <summary>Поле: ключ rac, подпись, редактируемость, варианты, секретность, числовое.</summary>
    public sealed record Spec(string Key, string Label, bool Editable = false,
        (string Value, string Label)[]? Choices = null, bool Secret = false, bool Numeric = false);

    private sealed record Row(Spec? Spec, string Key, string Label, string Value, bool Editable);

    private static readonly DataTable.Column[] Columns =
    [
        new("", 1),
        new("Свойство", 10),
        new("Значение", 12, Flex: true),
    ];

    private readonly string _title;
    private readonly IReadOnlyList<Spec> _specs;
    private readonly Func<IReadOnlyDictionary<string, string>> _load;
    private readonly Action<string, string> _save;
    private readonly bool _confirmEach;
    private readonly ScreenPainter _painter = new();
    private IReadOnlyDictionary<string, string> _info = new Dictionary<string, string>();
    private DataTable? _table;
    private int _selected;
    private int _scroll;
    private string _status = "";
    private long _statusUntil;

    public PropertiesScreen(string title, IReadOnlyList<Spec> specs,
        Func<IReadOnlyDictionary<string, string>> load, Action<string, string> save, bool confirmEach = true)
    {
        _title = title;
        _specs = specs;
        _load = load;
        _save = save;
        _confirmEach = confirmEach;
    }

    public void Run()
    {
        if (!Reload())
            return;
        while (true)
        {
            var rows = BuildRows();
            Paint(rows);
            var timeout = _status.Length > 0 && _statusUntil > 0 ? 4000 : -1;
            var input = Interactive.WaitInputOrResize(() => { _painter.Invalidate(); Paint(BuildRows()); }, timeout);

            if (input.Kind == InputKind.Tick)
            {
                _status = "";
                continue;
            }
            if (input.Kind == InputKind.MouseIgnored)
                continue;
            if (input.Kind is InputKind.WheelUp or InputKind.WheelDown)
            {
                Move(rows.Count, input.Kind == InputKind.WheelUp ? -1 : 1);
                continue;
            }
            if (input.Kind == InputKind.MouseClick)
            {
                var row = _table?.HitRow(input.MouseY) ?? -1;
                if (row >= 0)
                    _selected = row;
                continue;
            }

            switch (input.Key)
            {
                case ConsoleKey.UpArrow:
                    Move(rows.Count, -1);
                    break;
                case ConsoleKey.DownArrow:
                    Move(rows.Count, 1);
                    break;
                case ConsoleKey.PageUp:
                    Move(rows.Count, -ListScreenMaxRows());
                    break;
                case ConsoleKey.PageDown:
                    Move(rows.Count, ListScreenMaxRows());
                    break;
                case ConsoleKey.Enter when rows.Count > 0:
                    if (rows[_selected].Editable)
                        Edit(rows[_selected]);
                    break;
                case ConsoleKey.Escape:
                case ConsoleKey.Backspace:
                case ConsoleKey.LeftArrow:
                    return;
            }
        }
    }

    private static int ListScreenMaxRows() => Math.Max(1, UiSize.Height - 8);

    private void Move(int count, int delta)
    {
        if (count > 0)
            _selected = Math.Clamp(_selected + delta, 0, count - 1);
    }

    private bool Reload()
    {
        try
        {
            _info = _load();
            return true;
        }
        catch (RacException ex)
        {
            Show(new MessageDialog("Ошибка", UiText.Explain(ex), DialogKind.Danger));
            return false;
        }
    }

    private List<Row> BuildRows()
    {
        var rows = new List<Row>();
        var used = new HashSet<string>();

        foreach (var spec in _specs)
        {
            if (!_info.TryGetValue(spec.Key, out var value))
                continue;
            // rac отдаёт текстовые значения в кавычках («"Имя базы"»): показываем и редактируем без них
            if (spec.Choices is null && !spec.Numeric)
                value = OneCAdmin.Core.Rac.RacOutputParser.Unquote(value);
            rows.Add(new Row(spec, spec.Key, spec.Label, value, spec.Editable));
            used.Add(spec.Key);
        }
        foreach (var (key, value) in _info)
        {
            if (!used.Add(key))
                continue;
            rows.Add(new Row(null, key, key, value, false));
        }
        return rows;
    }

    private string RenderFrame(List<Row>? rows = null)
    {
        rows ??= BuildRows();
        if (rows.Count > 0)
            _selected = Math.Clamp(_selected, 0, rows.Count - 1);

        var maxRows = ListScreenMaxRows();
        if (_selected < _scroll)
            _scroll = _selected;
        if (_selected >= _scroll + maxRows)
            _scroll = _selected - maxRows + 1;

        var data = new List<string[]>();
        for (var i = _scroll; i < Math.Min(rows.Count, _scroll + maxRows); i++)
        {
            var row = rows[i];
            data.Add(
            [
                i == _selected ? "❯" : (row.Editable ? "✎" : " "),
                row.Label,
                string.IsNullOrEmpty(row.Value) ? "—" : row.Value,
            ]);
        }

        var title = Theme.Header(_title) + Theme.Faint("  — свойства  (✎ — можно менять)");
        var hint = (_status.Length > 0 ? Theme.Header(_status) : Theme.Faint("↑↓ — выбор · Enter — изменить (только ✎) · Esc — назад"))
                   + "  " + Theme.Faint($"{Math.Min(_selected + 1, rows.Count)}/{rows.Count}");
        var table = new DataTable(title, Columns, data, hint, _selected, _scroll, maxRows, null, false);
        _table = table;
        return table.Render(UiSize.Width);
    }

    private void Paint(List<Row>? rows = null) => _painter.Paint(RenderFrame(rows));

    /// <summary>Кадр и отрисовка редактора — для диалогов, которые открываются поверх него.</summary>
    public Func<string> Frame => () => RenderFrame();
    public Action<string> PaintFrame => _painter.Paint;

    /// <summary>Загружает свойства и возвращает кадр — для тестов и режима --smoke.</summary>
    public string LoadFrame()
    {
        if (!Reload())
            throw new InvalidOperationException("не удалось загрузить свойства");
        return RenderFrame();
    }

    private void Show(Dialog dialog) => DialogHost.Show(dialog, () => RenderFrame(), _painter.Paint);

    private void Edit(Row row)
    {
        if (row.Spec is null)
            return;
        string? newValue;

        if (row.Spec.Choices is { } choices)
        {
            var select = new SelectDialog<string>(row.Label, $"Сейчас: {UiText.ValueOrDash(row.Value)}",
                choices.Select(c => new SelectDialog<string>.Item(c.Value, $"{c.Label}    {c.Value}")).ToList());
            Show(select);
            newValue = select.Result;
        }
        else
        {
            var input = new TextInputDialog(row.Label, "Новое значение", row.Value)
            {
                Secret = row.Spec.Secret,
                Validate = row.Spec.Numeric ? ValidateNumber : null,
                Help = row.Spec.Numeric ? "Должно быть целое число" : null,
            };
            Show(input);
            newValue = input.Result;
        }

        if (newValue is null || newValue == row.Value)
            return;
        if (row.Spec.Numeric && newValue.Length == 0)
            newValue = "0";

        if (_confirmEach)
        {
            var confirm = new ConfirmDialog($"Изменить «{row.Label}»?",
                $"Было:    {UiText.ValueOrDash(row.Value)}\nСтанет:  {newValue}",
                DialogKind.Question, "Изменить", "Отмена");
            Show(confirm);
            if (!confirm.Result)
                return;
        }

        try
        {
            _save(row.Key, newValue);
            _status = $"✓ {row.Label}: {newValue}";
            _statusUntil = Environment.TickCount64 + 4000;
            if (!Reload())
                return;
        }
        catch (RacException ex)
        {
            _status = "";
            Show(new MessageDialog("Не удалось сохранить", UiText.Explain(ex), DialogKind.Danger));
        }
    }

    private static string? ValidateNumber(string value) =>
        value.Length == 0 || long.TryParse(value, out _) ? null : "Должно быть целое число";
}
