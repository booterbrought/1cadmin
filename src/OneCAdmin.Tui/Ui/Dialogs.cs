namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Попап-диалог в стиле Claude Code: скруглённая рамка, цвет рамки = тип,
/// пронумерованные варианты с подсказками клавиш, приглушённый футер.
/// Работает в том же конвейере ввода, что и таблицы (клавиатура VT + мышь).
/// </summary>
internal abstract class Dialog
{
    public string Title = "";
    public DialogKind Kind = DialogKind.Info;

    /// <summary>Геометрия на экране — заполняется при отрисовке оверлеем.</summary>
    public int Left, Top, Width, Height;

    public abstract List<string> Render(int maxWidth);

    /// <summary>true — диалог закрыт, результат готов.</summary>
    public abstract bool HandleKey(InputEvent input);

    /// <summary>Клик мышью; координаты относительно левого верхнего угла рамки.</summary>
    public virtual bool HandleMouse(int x, int y) => false;

    protected bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>Строка варианта: выбранная — с указателем ❯ и фоном.</summary>
    protected static string OptionLine(bool selected, string text) =>
        selected ? Theme.Selected("❯ " + text) : Theme.Dim("  " + text);
}

internal static class DialogOverlay
{
    /// <summary>Накладывает диалог поверх кадра, сохраняя видимые части строк слева и справа.</summary>
    public static string Apply(string frame, Dialog dialog, int windowWidth, int windowHeight)
    {
        var frameLines = frame.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        var box = dialog.Render(Math.Max(20, windowWidth - 2));
        dialog.Width = box.Max(AnsiText.VisibleLength);
        dialog.Height = box.Count;
        dialog.Left = Math.Max(0, (windowWidth - dialog.Width) / 2);
        var totalLines = Math.Max(frameLines.Length, windowHeight - 1);
        dialog.Top = Math.Max(0, (totalLines - dialog.Height) / 2);

        // кадр таблицы может быть короче окна: дополняем пустыми строками, чтобы диалог не обрезался
        var count = Math.Max(frameLines.Length, dialog.Top + dialog.Height);
        var result = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            var line = i < frameLines.Length ? frameLines[i] : "";
            var boxRow = i - dialog.Top;
            if (boxRow < 0 || boxRow >= box.Count)
            {
                result.Add(line);
                continue;
            }
            var prefix = AnsiText.PadRight(AnsiText.Slice(line, 0, dialog.Left), dialog.Left);
            var suffix = AnsiText.Slice(line, dialog.Left + dialog.Width, int.MaxValue);
            result.Add(prefix + box[boxRow] + suffix);
        }
        return string.Join("\n", result);
    }
}

internal static class DialogHost
{
    /// <summary>Показывает диалог поверх экрана и крутит вложенный цикл ввода до его закрытия.</summary>
    public static void Show(Dialog dialog, Func<string> renderUnderlying, Action<string> paint)
    {
        string Frame() => DialogOverlay.Apply(renderUnderlying(), dialog, UiSize.Width, UiSize.Height);
        Show(dialog, paint, Frame, renderUnderlying, () => Interactive.WaitInputOrResize(() => paint(Frame())));
    }

    /// <summary>Ядро цикла с подменяемым источником ввода — для тестов. Ввод обрабатывается,
    /// затем кадр обязательно перекрашивается: без этого введённый текст «не появляется».</summary>
    internal static void Show(Dialog dialog, Action<string> paint, Func<string> frame,
        Func<string> renderUnderlying, Func<InputEvent> readInput)
    {
        paint(frame());
        while (true)
        {
            var closed = Dispatch(dialog, readInput());
            if (closed)
                break;
            paint(frame());
        }
        paint(renderUnderlying());
    }

    private static bool Dispatch(Dialog dialog, InputEvent input) => input.Kind switch
    {
        InputKind.MouseClick => dialog.HandleMouse(input.MouseX - dialog.Left, input.MouseY - dialog.Top),
        InputKind.WheelUp => dialog.HandleKey(new InputEvent(InputKind.Key, ConsoleKey.UpArrow, '\0', 0, 0)),
        InputKind.WheelDown => dialog.HandleKey(new InputEvent(InputKind.Key, ConsoleKey.DownArrow, '\0', 0, 0)),
        InputKind.MouseIgnored or InputKind.Tick => false,
        _ => dialog.HandleKey(input),
    };
}

internal sealed class MessageDialog : Dialog
{
    private const int WrapWidth = 64;
    private readonly string[] _body;

    public MessageDialog(string title, string body, DialogKind kind = DialogKind.Info)
    {
        Title = title;
        Kind = kind;
        _body = AnsiText.Wrap(body, WrapWidth).ToArray();
    }

    public override List<string> Render(int maxWidth)
    {
        var lines = new List<string>(_body) { "", Theme.Hint("[Enter] / [Esc] / клик — закрыть") };
        var width = Math.Min(maxWidth, Math.Max(44, _body.Max(AnsiText.VisibleLength) + 8));
        return Box.Render($"{Theme.Icon(Kind)}  {Title}", lines, width, Theme.Border(Kind));
    }

    public override bool HandleKey(InputEvent input) =>
        input.Key is ConsoleKey.Enter or ConsoleKey.Escape or ConsoleKey.Spacebar;

    public override bool HandleMouse(int x, int y) => Contains(x, y);
}

internal sealed class ConfirmDialog : Dialog
{
    private readonly string[] _body;
    private readonly string _yes;
    private readonly string _no;
    private int _selected;

    public bool Result { get; private set; }

    public ConfirmDialog(string title, string body, DialogKind kind = DialogKind.Question, string yes = "Да", string no = "Нет")
    {
        Title = title;
        Kind = kind;
        _yes = yes;
        _no = no;
        _body = AnsiText.Wrap(body, 64).ToArray();
    }

    public override List<string> Render(int maxWidth)
    {
        var lines = new List<string>(_body)
        {
            "",
            OptionLine(_selected == 0, $"1  {_yes}"),
            OptionLine(_selected == 1, $"2  {_no}"),
            "",
            Theme.Hint("[↑↓] / [1] / [2] · [Enter] — выбрать · [Esc] — отмена"),
        };
        var width = Math.Min(maxWidth, Math.Max(44, _body.Max(AnsiText.VisibleLength) + 8));
        return Box.Render($"{Theme.Icon(Kind)}  {Title}", lines, width, Theme.Border(Kind));
    }

    public override bool HandleKey(InputEvent input)
    {
        switch (input.Key)
        {
            case ConsoleKey.D1:
            case ConsoleKey.Y:
                return Close(true);
            case ConsoleKey.D2:
            case ConsoleKey.N:
                return Close(false);
            case ConsoleKey.UpArrow:
            case ConsoleKey.DownArrow:
            case ConsoleKey.Tab:
                _selected = 1 - _selected;
                return false;
            case ConsoleKey.Enter:
                return Close(_selected == 0);
            case ConsoleKey.Escape:
                return Close(false);
            default:
                return false;
        }
    }

    public override bool HandleMouse(int x, int y)
    {
        // строки вариантов внутри рамки: заголовок кадра(1) + тело + пустая строка
        var firstOption = _body.Length + 2;
        if (y == firstOption) return Close(true);
        if (y == firstOption + 1) return Close(false);
        return false;
    }

    private bool Close(bool result)
    {
        Result = result;
        return true;
    }
}

internal sealed class SelectDialog<T> : Dialog
{
    public sealed record Item(T Value, string Label);

    private readonly List<Item> _items;
    private readonly string _prompt;
    private readonly int _pageSize;
    private string _filter = "";
    private int _selected;
    private int _scroll;
    private List<Item> _visible;

    public T? Result { get; private set; }

    public SelectDialog(string title, string prompt, IEnumerable<Item> items, int pageSize = 10, int preselect = 0)
    {
        Title = title;
        Kind = DialogKind.Question;
        _prompt = prompt;
        _items = items.ToList();
        _pageSize = Math.Max(3, pageSize);
        _visible = _items;
        _selected = Math.Clamp(preselect, 0, Math.Max(0, _items.Count - 1));
    }

    public override List<string> Render(int maxWidth)
    {
        var longest = _items.Count == 0 ? 20 : _items.Max(i => i.Label.Length);
        var width = Math.Min(maxWidth, Math.Clamp(longest + 8, 56, 90));

        var lines = new List<string> { Theme.Dim(_prompt), "", FgFilter() };
        if (_visible.Count == 0)
            lines.Add(Theme.Faint("  ничего не найдено"));
        else
        {
            for (var i = _scroll; i < Math.Min(_visible.Count, _scroll + _pageSize); i++)
                lines.Add(OptionLine(i == _selected, _visible[i].Label));
            if (_visible.Count > _pageSize)
                lines.Add(Theme.Faint($"  … {_scroll + 1}–{Math.Min(_visible.Count, _scroll + _pageSize)} из {_visible.Count}"));
        }
        lines.Add("");
        lines.Add(Theme.Hint("ввод — фильтр · [↑↓] · [Enter] — выбрать · [Esc] — отмена"));
        (int, int, int, int, int)? scroll = _visible.Count > _pageSize
            ? (_visible.Count, _scroll, Math.Min(_visible.Count, _pageSize), 3, _pageSize)
            : null;
        return Box.Render(Title, lines, width, Theme.Border(Kind), scroll);
    }

    private string FgFilter() =>
        Theme.Dim("Поиск: ") + (_filter.Length == 0 ? Theme.Faint("…") : Theme.Header(_filter)) + Theme.Fg(Theme.Accent, "▌");

    public override bool HandleKey(InputEvent input)
    {
        switch (input.Key)
        {
            case ConsoleKey.Escape:
                if (_filter.Length > 0)
                {
                    _filter = "";
                    Refilter();
                    return false;
                }
                Result = default;
                return true;
            case ConsoleKey.Backspace:
                if (_filter.Length == 0)
                {
                    Result = default;
                    return true;
                }
                _filter = _filter[..^1];
                Refilter();
                return false;
            case ConsoleKey.UpArrow:
                Move(-1);
                return false;
            case ConsoleKey.DownArrow:
                Move(1);
                return false;
            case ConsoleKey.PageUp:
                Move(-_pageSize);
                return false;
            case ConsoleKey.PageDown:
                Move(_pageSize);
                return false;
            case ConsoleKey.Enter:
                if (_visible.Count > 0)
                    Result = _visible[_selected].Value;
                return true;
            case ConsoleKey.Tab:
            case ConsoleKey.None when input.Char == '\0':
                return false;
            default:
                if (input.Char >= ' ' && input.Char != '\x1b' && input.Char != '\x7f')
                {
                    _filter += input.Char;
                    Refilter();
                }
                return false;
        }
    }

    private void Move(int delta)
    {
        if (_visible.Count == 0)
            return;
        _selected = Math.Clamp(_selected + delta, 0, _visible.Count - 1);
        if (_selected < _scroll)
            _scroll = _selected;
        if (_selected >= _scroll + _pageSize)
            _scroll = _selected - _pageSize + 1;
    }

    private void Refilter()
    {
        _visible = _filter.Length == 0
            ? _items
            : _items.Where(i => i.Label.Contains(_filter, StringComparison.OrdinalIgnoreCase)).ToList();
        _selected = 0;
        _scroll = 0;
    }

    public override bool HandleMouse(int x, int y)
    {
        // строки элементов: рамка(1) + prompt + пустая + фильтр
        var index = y - 4 + _scroll;
        if (index < 0 || index >= _visible.Count)
            return false;
        Result = _visible[index].Value;
        return true;
    }
}

internal sealed class TextInputDialog : Dialog
{
    private readonly string _label;
    private int _cursor;
    private string? _error;

    public string Value { get; private set; }
    public bool Secret { get; init; }
    public Func<string, string?>? Validate { get; init; }
    public string? Help { get; init; }
    public string? Result { get; private set; }

    public TextInputDialog(string title, string label, string value = "", string? help = null, Func<string, string?>? validate = null)
    {
        Title = title;
        Kind = DialogKind.Question;
        _label = label;
        Help = help;
        Validate = validate;
        Value = value;
        _cursor = value.Length;
    }

    public override List<string> Render(int maxWidth)
    {
        var width = Math.Min(maxWidth, 64);
        var lines = new List<string> { Theme.Dim(_label), InputLine() };
        if (_error is not null)
            lines.Add(Theme.Fg(Theme.Error, "  " + _error));
        if (Help is not null)
            lines.Add(Theme.Faint("  " + Help));
        lines.Add("");
        lines.Add(Theme.Hint("[Enter] — принять · [Esc] — отмена"));
        return Box.Render(Title, lines, width, _error is null ? Theme.Border(Kind) : Theme.Error);
    }

    private string InputLine()
    {
        if (Secret)
            return Theme.Selected(new string('●', Value.Length) + "▌");
        return Theme.Selected(Value[.._cursor] + "▌" + Value[_cursor..]);
    }

    public override bool HandleKey(InputEvent input)
    {
        switch (input.Key)
        {
            case ConsoleKey.Escape:
                Result = null;
                return true;
            case ConsoleKey.Enter:
                var error = Validate?.Invoke(Value);
                if (error is not null)
                {
                    _error = error;
                    return false;
                }
                Result = Value;
                return true;
            case ConsoleKey.LeftArrow:
                _cursor = Math.Max(0, _cursor - 1);
                return false;
            case ConsoleKey.RightArrow:
                _cursor = Math.Min(Value.Length, _cursor + 1);
                return false;
            case ConsoleKey.Home:
                _cursor = 0;
                return false;
            case ConsoleKey.End:
                _cursor = Value.Length;
                return false;
            case ConsoleKey.Backspace:
                if (_cursor > 0)
                {
                    Value = Value.Remove(_cursor - 1, 1);
                    _cursor--;
                    _error = null;
                }
                return false;
            case ConsoleKey.Delete:
                if (_cursor < Value.Length)
                {
                    Value = Value.Remove(_cursor, 1);
                    _error = null;
                }
                return false;
            case ConsoleKey.Tab:
                return false;
            default:
                if (input.Char >= ' ' && input.Char != '\x1b' && input.Char != '\x7f')
                {
                    Value = Value.Insert(_cursor, input.Char.ToString());
                    _cursor++;
                    _error = null;
                }
                return false;
        }
    }
}

/// <summary>Только чтение: прокручиваемый список «свойство — значение» с секциями.</summary>
internal sealed class PropertiesDialog : Dialog
{
    public sealed record Row(string Label, string Value = "", bool IsSection = false)
    {
        public static Row Section(string title) => new(title, "", IsSection: true);
        public static Row Field(string label, string value) => new(label, value);
    }

    private const int PageSize = 14;
    private readonly List<Row> _rows;
    private readonly int _keyWidth;
    private int _scroll;

    public PropertiesDialog(string title, IEnumerable<Row> rows)
    {
        Title = title;
        Kind = DialogKind.Info;
        _rows = rows.ToList();
        var widths = _rows.Where(r => !r.IsSection).Select(r => r.Label.Length).ToList();
        _keyWidth = widths.Count == 0 ? 10 : Math.Min(34, widths.Max());
    }

    public override List<string> Render(int maxWidth)
    {
        var width = Math.Min(maxWidth, 80);
        // контент целиком, а окно всегда полного размера: иначе высота рамки
        // прыгала при прокрутке, когда секция (пустая строка + заголовок)
        // входила в видимую часть или покидала её
        var all = new List<string>();
        foreach (var row in _rows)
        {
            if (row.IsSection)
            {
                all.Add("");
                all.Add(Theme.Header(row.Label));
            }
            else
                all.Add(Theme.Dim(row.Label.PadRight(_keyWidth)) + "  " + Theme.Fg(Theme.Text, row.Value.Length == 0 ? "—" : row.Value));
        }

        var lines = new List<string>();
        for (var i = _scroll; i < Math.Min(all.Count, _scroll + PageSize); i++)
            lines.Add(all[i]);
        while (lines.Count < PageSize)
            lines.Add("");

        lines.Add("");
        lines.Add(Theme.Hint($"[↑↓] / [PgUp] [PgDn] — прокрутка ({(_rows.Count == 0 ? 0 : _scroll + 1)}–{Math.Min(_rows.Count, _scroll + PageSize)} из {_rows.Count}) · [Esc] — закрыть"));
        var visible = Math.Min(all.Count, PageSize);
        // рельса — ровно над окном контента, не по футеру: бегунок доходит до её конца
        return Box.Render(Title, lines, width, Theme.Border(Kind), (all.Count, _scroll, visible, 0, PageSize));
    }

    public override bool HandleKey(InputEvent input)
    {
        switch (input.Key)
        {
            case ConsoleKey.Escape:
            case ConsoleKey.Enter:
                return true;
            case ConsoleKey.UpArrow:
                _scroll = Math.Max(0, _scroll - 1);
                break;
            case ConsoleKey.DownArrow:
                _scroll = Math.Min(Math.Max(0, _rows.Count - PageSize), _scroll + 1);
                break;
            case ConsoleKey.PageUp:
                _scroll = Math.Max(0, _scroll - PageSize);
                break;
            case ConsoleKey.PageDown:
                _scroll = Math.Min(Math.Max(0, _rows.Count - PageSize), _scroll + PageSize);
                break;
            case ConsoleKey.Home:
                _scroll = 0;
                break;
            case ConsoleKey.End:
                _scroll = Math.Max(0, _rows.Count - PageSize);
                break;
        }
        return false;
    }
}
