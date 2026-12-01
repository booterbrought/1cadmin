using System.Threading;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// База экранов-списков: таблица с вьюпортом, стрелки/мышь/колесо, сортировка кликом
/// по заголовку, автообновление по таймеру, статус-строка и попапы-диалоги.
/// Потомки задают колонки, загрузку и действия.
/// </summary>
internal abstract class ListScreen<T>
{
    protected readonly ScreenPainter Painter = new();

    protected List<T> Items = new();
    protected int Selected;
    protected int? SortColumn;
    protected bool SortDesc;

    private int _scroll;
    private DataTable? _table;
    private string _status = "";
    private long _statusUntil;
    private string _refreshedAt = "";
    private bool _loaded;
    private bool _quit;
    private int _lastClickRow = -1;
    private long _lastClickAt;

    /// <summary>Период автообновления, мс (0 — только вручную; сейчас нигде не включено).</summary>
    protected virtual int AutoRefreshMs => 0;

    /// <summary>
    /// Просит цикл экрана завершиться (выход из приложения). Вместо Environment.Exit:
    /// тот минует finally в Program.Main, и терминал остаётся с включённой мышью
    /// (?1000h) в альтернативном буфере — колесо и клики перестают работать после выхода.
    /// </summary>
    protected void Quit() => _quit = true;
    protected abstract DataTable.Column[] Columns { get; }
    protected abstract string MakeTitle(int count);
    /// <summary>Имя экрана для заголовка окна терминала («Кластеры», «Сеансы») —
    /// чистый текст, без ANSI-разметки (MakeTitle отдаёт разметку кадра).</summary>
    protected abstract string ScreenName { get; }
    /// <summary>Загружает элементы (блокирующий вызов rac); кидает RacException.</summary>
    protected abstract List<T> LoadItems();
    protected abstract string[] ToRow(T item, bool selected);
    /// <summary>Ключ сортировки для колонки (начиная с 1; 0 — маркер).</summary>
    protected abstract object? SortKey(T item, int column);
    protected virtual string ItemKey(T item) => "";
    protected virtual string Hint => "[↑↓] — выбор · [Enter] — действие · [R] — обновить · [Esc] — назад";
    protected virtual string EmptyText => "— пусто —";
    protected virtual string LoadingText => "Загрузка…";

    protected static int MaxRows() => Math.Max(1, UiSize.Height - 8);

    protected List<T> Ordered
    {
        get
        {
            if (SortColumn is null)
                return Items;
            var column = SortColumn.Value;
            return (SortDesc
                ? Items.OrderByDescending(i => SortKey(i, column))
                : Items.OrderBy(i => SortKey(i, column))).ToList();
        }
    }

    protected T? Current
    {
        get
        {
            var ordered = Ordered;
            return ordered.Count > 0 ? ordered[Math.Clamp(Selected, 0, ordered.Count - 1)] : default;
        }
    }

    public virtual void Run()
    {
        if (!Reload())
            return;

        while (true)
        {
            if (_quit)
                return;

            // ресайз во время блокирующей загрузки: без этого кадр рисовался под старый размер
            UiSize.Sync();
            var ordered = Ordered;
            Paint();
            ScreenBuffer.SetTitle($"1cAdmin — {ScreenName} · {ordered.Count}");
            var timeout = _statusUntil > 0 ? 1000 : -1;
            var input = Interactive.WaitInputOrResize(() => { Painter.Invalidate(); Paint(); }, timeout);

            if (input.Kind == InputKind.Tick)
            {
                // только гашение временных статусов — данные обновляются по R
                if (_statusUntil > 0 && Environment.TickCount64 > _statusUntil)
                {
                    _status = "";
                    _statusUntil = 0;
                    Painter.Invalidate();
                    Paint();
                }
                continue;
            }
            if (input.Kind == InputKind.MouseIgnored)
                continue;
            if (input.Kind == InputKind.WheelUp || input.Kind == InputKind.WheelDown)
            {
                Move(ordered.Count, input.Kind == InputKind.WheelUp ? -1 : 1);
                continue;
            }
            if (input.Kind == InputKind.MouseClick)
            {
                var line = input.MouseY;
                var column = _table?.HitColumn(line, input.MouseX) ?? -1;
                if (column > 0)
                {
                    if (SortColumn == column)
                        SortDesc = !SortDesc;
                    else
                    {
                        SortColumn = column;
                        SortDesc = false;
                    }
                }
                else
                {
                    var row = _table?.HitRow(line) ?? -1;
                    if (row >= 0)
                    {
                        var now = Environment.TickCount64;
                        var doubleClick = row == _lastClickRow && now - _lastClickAt < 400;
                        _lastClickRow = row;
                        _lastClickAt = now;
                        Selected = row;
                        if (doubleClick && Current is not null)
                            OnEnter(Current);
                    }
                }
                continue;
            }

            switch (input.Key)
            {
                case ConsoleKey.UpArrow:
                    Move(ordered.Count, -1);
                    break;
                case ConsoleKey.DownArrow:
                    Move(ordered.Count, 1);
                    break;
                case ConsoleKey.PageUp:
                    Move(ordered.Count, -MaxRows());
                    break;
                case ConsoleKey.PageDown:
                    Move(ordered.Count, MaxRows());
                    break;
                case ConsoleKey.Home:
                    Selected = 0;
                    break;
                case ConsoleKey.End:
                    Selected = Math.Max(0, ordered.Count - 1);
                    break;
                case ConsoleKey.R:
                    Reload();
                    break;
                case ConsoleKey.Escape:
                case ConsoleKey.Backspace:
                case ConsoleKey.LeftArrow:
                    if (!OnEscape())
                        return;
                    break;
                case ConsoleKey.Enter when Current is not null:
                    OnEnter(Current);
                    break;
                default:
                    OnKey(input, Current);
                    break;
            }
        }
    }

    private void Move(int count, int delta)
    {
        if (count == 0)
            return;
        Selected = Math.Clamp(Selected + delta, 0, count - 1);
    }

    // ---------- точка расширения для потомков ----------

    protected abstract void OnEnter(T item);

    protected virtual void OnKey(InputEvent input, T? current) { }

    /// <summary>true — остаться на экране, false — выйти.</summary>
    protected virtual bool OnEscape() => false;

    // ---------- загрузка и отрисовка ----------

    protected bool Reload(bool quiet = false)
    {
        var key = Current is null ? "" : ItemKey(Current);

        if (!quiet)
        {
            // кадр «Загрузка…» показываем немедленно, до блокирующего вызова rac
            PaintLoading('|');
        }
        using var spinner = quiet ? null : new Spinner(PaintLoading);
        try
        {
            Items = LoadItems();
            _loaded = true;
            RestoreSelection(key);
            _refreshedAt = DateTime.Now.ToString("HH:mm:ss");
            if (!quiet)
            {
                _status = "";
                _statusUntil = 0;
            }
            return true;
        }
        catch (RacException ex)
        {
            if (!_loaded)
            {
                ShowError(ex);
                return false;
            }
            Status("не удалось обновить: " + FirstLine(ex.Message), 6000);
            return true;
        }
    }

    /// <summary>Кадр с индикатором загрузки; вызывается и из фонового потока спиннера.</summary>
    private void PaintLoading(char spinner)
    {
        _status = $"{spinner} {LoadingText}";
        _statusUntil = 0;
        Paint();
    }

    /// <summary>Крутит индикатор в статус-строке, пока UI-поток занят вызовом rac.</summary>
    private sealed class Spinner : IDisposable
    {
        private readonly Action<char> _tick;
        private volatile bool _stop;
        private readonly Thread _thread;

        public Spinner(Action<char> tick)
        {
            _tick = tick;
            _thread = new Thread(Animate);
            _thread.Start();
        }

        private void Animate()
        {
            const string frames = "|/-\\";
            var i = 0;
            while (!_stop)
            {
                _tick(frames[i]);
                Thread.Sleep(120);
                i = (i + 1) % frames.Length;
            }
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join();
        }
    }

    private void RestoreSelection(string key)
    {
        if (key.Length == 0)
            return;
        var ordered = Ordered;
        for (var i = 0; i < ordered.Count; i++)
            if (ItemKey(ordered[i]) == key)
            {
                Selected = i;
                return;
            }
    }

    protected string RenderFrame()
    {
        var ordered = Ordered;
        Selected = ordered.Count == 0 ? 0 : Math.Clamp(Selected, 0, ordered.Count - 1);

        var maxRows = MaxRows();
        if (Selected < _scroll)
            _scroll = Selected;
        if (Selected >= _scroll + maxRows)
            _scroll = Selected - maxRows + 1;

        var columns = Columns;
        // DataTable сам окно рисует (firstVisible/visibleCount) и подсвечивает по
        // абсолютному индексу — передаём все строки, а не срез, иначе он отрежет
        // окно второй раз и таблица будет уменьшаться по мере прокрутки
        var rows = new List<string[]>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
            rows.Add(ToRow(ordered[i], i == Selected));
        if (rows.Count == 0)
        {
            var empty = new string[columns.Length];
            Array.Fill(empty, "");
            empty[Math.Min(1, empty.Length - 1)] = EmptyText;
            rows.Add(empty);
        }

        var range = ordered.Count > maxRows ? $"показаны {_scroll + 1}–{Math.Min(ordered.Count, _scroll + maxRows)} · " : "";
        // важный статус (акцент) или обычная подсказка; время последнего обновления — тихо, справа
        var hint = (_status.Length > 0 ? Theme.Header(_status) : Theme.Hint(Hint))
                   + Theme.Faint($"  {range}{Selected + 1}/{ordered.Count}")
                   + (_refreshedAt.Length > 0 ? Theme.Hint($"  ·  обновлено {_refreshedAt} · [R]") : "");

        var table = new DataTable(MakeTitle(ordered.Count), columns, rows, hint, Selected, _scroll, maxRows, SortColumn, SortDesc);
        _table = table;
        return table.Render(UiSize.Width);
    }

    protected void Paint() => Painter.Paint(RenderFrame());

    /// <summary>Загружает данные и возвращает кадр — для тестов и режима --smoke (без терминала).</summary>
    public string LoadFrame()
    {
        if (!Reload(quiet: true))
            throw new InvalidOperationException("не удалось загрузить данные экрана");
        return RenderFrame();
    }

    /// <summary>Сообщение в статус-строке; ms = 0 — пока не заменят другим.</summary>
    protected void Status(string text, int ms = 0)
    {
        _status = text;
        _statusUntil = ms > 0 ? Environment.TickCount64 + ms : 0;
    }

    protected void ShowStatus(string text)
    {
        Status(text);
        Painter.Paint(RenderFrame());
    }

    /// <summary>Гасит статус-строку (после блокирующих операций — иначе прежний текст
    /// висит, например «Подключение к кластеру…» после выхода из кластера).</summary>
    protected void ClearStatus()
    {
        Status("");
        Painter.Paint(RenderFrame());
    }

    protected void Show(Dialog dialog) => DialogHost.Show(dialog, RenderFrame, Painter.Paint);

    protected void ShowMessage(string title, string body, DialogKind kind = DialogKind.Info) =>
        Show(new MessageDialog(title, body, kind));

    protected void ShowError(RacException ex) => Show(new MessageDialog("Ошибка", UiText.Explain(ex), DialogKind.Danger));

    protected static string FirstLine(string text)
    {
        var index = text.IndexOf('\n');
        return index < 0 ? text : text[..index];
    }
}
