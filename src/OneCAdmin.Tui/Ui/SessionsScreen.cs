using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;
using Spectre.Console;
using static OneCAdmin.Tui.Ui.UiHelpers;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Экран сеансов: стрелки/мышь по таблице, вьюпорт фиксированной высоты, колонка
/// «База», сортировка кликом по заголовку колонки (повторный клик меняет направление).
/// Может работать в режиме фильтра по одной информационной базе.
/// </summary>
internal sealed class SessionsScreen
{
    internal static int MaxRows() => Math.Max(1, Console.WindowHeight - 8);

    private static readonly DataTable.Column[] Columns =
    [
        new("", 1),
        new("Пользователь", 10),
        new("База", 8),
        new("Тип сеанса", 8),
        new("Хост", 6),
        new("Начат", 11),
        new("Активность", 11),
        new("Сп.", 3),
        new("Блок.", 5),
        new("Память", 6),
        new("Захвачено СУБД", 8),
    ];

    private readonly RacClusterProvider _provider;
    private readonly string _clusterId;
    private readonly ClusterConnection _connection;
    private readonly string? _infobaseId;
    private readonly string? _infobaseName;

    private List<SessionInfo> _sessions = new();
    private Dictionary<string, string> _ibNames = new();
    private int _selected;
    private int _scroll;
    private int? _sortColumn;
    private bool _sortDesc;
    private DataTable? _table;
    private readonly ScreenPainter _painter = new();

    private SessionsScreen(RacClusterProvider provider, string clusterId, ClusterConnection connection,
        string? infobaseId, string? infobaseName)
    {
        _provider = provider;
        _clusterId = clusterId;
        _connection = connection;
        _infobaseId = infobaseId;
        _infobaseName = infobaseName;
    }

    public static void Show(RacClusterProvider provider, string clusterId, ClusterConnection connection,
        string? infobaseId = null, string? infobaseName = null) =>
        new SessionsScreen(provider, clusterId, connection, infobaseId, infobaseName).Run();

    private IEnumerable<SessionInfo> Visible =>
        _infobaseId is null ? _sessions : _sessions.Where(s => s.InfobaseId == _infobaseId);

    private List<SessionInfo> Ordered
    {
        get
        {
            var query = Visible;
            IOrderedEnumerable<SessionInfo> ordered = _sortColumn switch
            {
                1 => OrderBy(query, s => s.UserName),
                2 => OrderBy(query, s => _ibNames.GetValueOrDefault(s.InfobaseId, "")),
                3 => OrderBy(query, s => SessionTypeLabel(s.SessionType)),
                4 => OrderBy(query, s => s.Host),
                5 => OrderBy(query, s => s.StartedAt),
                6 => OrderBy(query, s => s.LastActiveAt),
                7 => OrderBy(query, s => s.Hibernate),
                8 => OrderBy(query, s => Math.Max(s.BlockedByDbms, s.BlockedByLs)),
                9 => OrderBy(query, s => s.MemoryTotal),
                10 => OrderBy(query, s => s.DurationCurrentDbms),
                _ => OrderBy(query, s => s.UserName),
            };
            return ordered.ThenBy(s => s.SessionNumber).ToList();
        }
    }

    private IOrderedEnumerable<SessionInfo> OrderBy<T>(IEnumerable<SessionInfo> query, Func<SessionInfo, T> key) =>
        _sortColumn is not null && _sortDesc ? query.OrderByDescending(key) : query.OrderBy(key);

    private void Run()
    {
        if (!Reload())
            return;

        ScreenBuffer.EnableMouse();
        try
        {
            while (true)
            {
                var ordered = Ordered;
                Paint(ordered);
                var input = Interactive.WaitInputOrResize(() => { _painter.Invalidate(); Paint(Ordered); });

                if (input.Kind == InputKind.MouseClick)
                {
                    // координаты INPUT_RECORD 0-based; кадр рисуется с первой строки окна
                    var line = input.MouseY;
                    var column = _table?.HitColumn(line, input.MouseX) ?? -1;
                    if (column > 0)
                    {
                        if (_sortColumn == column)
                            _sortDesc = !_sortDesc;
                        else
                        {
                            _sortColumn = column;
                            _sortDesc = false;
                        }
                    }
                    else
                    {
                        var row = _table?.HitRow(line) ?? -1;
                        if (row >= 0)
                            _selected = row;
                    }
                    continue;
                }
                if (input.Kind == InputKind.WheelUp || input.Kind == InputKind.WheelDown)
                {
                    if (ordered.Count > 0)
                    {
                        var delta = input.Kind == InputKind.WheelUp ? -1 : 1;
                        _selected = Math.Clamp(_selected + delta, 0, ordered.Count - 1);
                    }
                    continue;
                }
                if (input.Kind == InputKind.MouseIgnored)
                    continue;

                switch (input.Key)
                {
                    case ConsoleKey.UpArrow when ordered.Count > 0:
                        _selected = (_selected - 1 + ordered.Count) % ordered.Count;
                        break;
                    case ConsoleKey.DownArrow when ordered.Count > 0:
                        _selected = (_selected + 1) % ordered.Count;
                        break;
                    case ConsoleKey.PageUp when ordered.Count > 0:
                        _selected = Math.Max(0, _selected - MaxRows());
                        break;
                    case ConsoleKey.PageDown when ordered.Count > 0:
                        _selected = Math.Min(ordered.Count - 1, _selected + MaxRows());
                        break;
                    case ConsoleKey.Home when ordered.Count > 0:
                        _selected = 0;
                        break;
                    case ConsoleKey.End when ordered.Count > 0:
                        _selected = ordered.Count - 1;
                        break;
                    case ConsoleKey.R:
                        if (!Reload())
                            return;
                        _painter.Invalidate();
                        break;
                    case ConsoleKey.Enter when ordered.Count > 0:
                        ScreenBuffer.ShowCursor();
                        if (TerminateFlow(ordered[_selected]))
                        {
                            if (!Reload())
                                return;
                        }
                        _painter.Invalidate();
                        break;
                    case ConsoleKey.Escape:
                    case ConsoleKey.Backspace:
                    case ConsoleKey.LeftArrow:
                        return;
                }
            }
        }
        finally
        {
            ScreenBuffer.DisableMouse();
            ScreenBuffer.ShowCursor();
        }
    }

    private bool Reload()
    {
        try
        {
            _sessions = AnsiConsole.Status().Start("Загружаем сеансы…", ctx =>
                _provider.ListSessionsAsync(_clusterId).GetAwaiter().GetResult().ToList());
        }
        catch (RacException ex)
        {
            ShowError(ex);
            _sessions = new List<SessionInfo>();
            _ibNames = new Dictionary<string, string>();
            return false;
        }

        // имена баз для колонки «База»; при ошибке остаёмся без имён, сеансы важнее
        try
        {
            _ibNames = _provider.ListInfobasesAsync(_clusterId).GetAwaiter().GetResult()
                .ToDictionary(b => b.Id, b => b.Name);
        }
        catch (RacException)
        {
            _ibNames = new Dictionary<string, string>();
        }
        return true;
    }

    private void Paint(List<SessionInfo> ordered)
    {
        if (_selected >= ordered.Count)
            _selected = Math.Max(0, ordered.Count - 1);

        var maxRows = MaxRows();
        if (_selected < _scroll)
            _scroll = _selected;
        if (_selected >= _scroll + maxRows)
            _scroll = _selected - maxRows + 1;

        var title = DataTable.Bold(_connection.Name);
        if (_infobaseName is not null)
            title += " " + DataTable.Green(_infobaseName);
        title += $" — сеансов: {DataTable.Green(ordered.Count.ToString())}";
        if (ordered.Count > maxRows)
            title += " " + DataTable.Dim($"(показаны {_scroll + 1}–{Math.Min(ordered.Count, _scroll + maxRows)})");

        var rows = new List<string[]>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            var sel = i == _selected;
            var baseName = _ibNames.TryGetValue(s.InfobaseId, out var name)
                ? Trunc(name, 20)
                : (string.IsNullOrEmpty(s.InfobaseId) ? "-" : Trunc(s.InfobaseId, 8));
            var blocked = (s.BlockedByDbms, s.BlockedByLs) switch
            {
                ( > 0, _) => "СУБД",
                (_, > 0) => "LS",
                _ => "-",
            };
            rows.Add(
            [
                sel ? "▶" : " ",
                string.IsNullOrEmpty(s.UserName) ? "(без имени)" : s.UserName,
                baseName,
                SessionTypeLabel(s.SessionType),
                s.Host,
                FormatTime(s.StartedAt),
                FormatTime(s.LastActiveAt),
                s.Hibernate ? "да" : "-",
                blocked,
                (s.MemoryTotal / 1024.0 / 1024.0).ToString("F0"),
                FormatDurationMs(s.DurationCurrentDbms),
            ]);
        }

        if (rows.Count == 0)
            rows.Add([" ", "— нет сеансов —", "", "", "", "", "", "", "", "", ""]);

        var hint = DataTable.Dim(
            "↑↓ — выбор · колесо/клик — выбор строки · клик по заголовку — сортировка · Enter — снять · R — обновить · Esc — назад · " +
            $"{_selected + 1}/{ordered.Count}" + MouseDebug());

        _table = new DataTable(title, Columns, rows, hint, _selected, _scroll, maxRows, _sortColumn, _sortDesc);
        _painter.Paint(_table.Render(Console.WindowWidth));
    }

    /// <summary>true — нужно перечитать список.</summary>
    private bool TerminateFlow(SessionInfo session)
    {
        var name = string.IsNullOrEmpty(session.UserName) ? "(без имени)" : session.UserName;
        var result = false;
        ScreenBuffer.WithPrompts(() =>
        {
            if (!AnsiConsole.Confirm($"Снять сеанс {session.SessionNumber} ({name}, {session.AppId}, {session.Host})?", false))
                return;

            try
            {
                AnsiConsole.Status().Start("Снимаем сеанс…", ctx =>
                    _provider.TerminateSessionAsync(_clusterId, session.Id).GetAwaiter().GetResult());
                AnsiConsole.MarkupLine($"[green]Сеанс {session.SessionNumber} снят.[/]");
                WaitEnter();
            }
            catch (RacException ex)
            {
                ShowError(ex);
            }
            result = true;
        });
        return result;
    }
}
