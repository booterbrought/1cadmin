using OneCAdmin.Core.Models;
using OneCAdmin.Core.Platform;
using OneCAdmin.Core.Rac;
using Spectre.Console;
using static OneCAdmin.Tui.Ui.UiHelpers;

namespace OneCAdmin.Tui.Ui;

/// <summary>
/// Экран информационных баз: список со стрелками/мышью, Enter — свойства базы,
/// S — сеансы базы, сортировка кликом по заголовку. При ошибке прав запрашивает
/// логин/пароль администратора ИБ и может сохранить их в настройках кластера.
/// </summary>
internal sealed class InfobasesScreen
{
    private static readonly (string Key, string Label)[] StringProps =
    {
        ("descr", "Описание"),
        ("db-server", "Сервер БД"),
        ("db-name", "Имя базы данных"),
        ("db-user", "Пользователь БД"),
        ("db-pwd", "Пароль БД"),
        ("permission-code", "Код разрешения (блокировка)"),
        ("denied-message", "Сообщение при блокировке"),
    };

    private static readonly (string Key, string Label, (string Value, string Label)[] Options)[] ChoiceProps =
    {
        ("dbms", "Тип СУБД",
        [
            ("MSSQLServer", "MSSQLServer — MS SQL Server"),
            ("PostgreSQL", "PostgreSQL"),
            ("IBMDB2", "IBMDB2 — IBM DB2"),
            ("OracleDatabase", "OracleDatabase — Oracle"),
        ]),
        ("sessions-deny", "Блокировка начала сеансов",
        [
            ("off", "off — разрешены"),
            ("on", "on — ЗАПРЕЩЕНЫ"),
        ]),
        ("scheduled-jobs-deny", "Блокировка регламентных заданий",
        [
            ("off", "off — выполняются"),
            ("on", "on — ЗАПРЕЩЕНЫ"),
        ]),
        ("license-distribution", "Выдача лицензий сервером",
        [
            ("allow", "allow — разрешена"),
            ("deny", "deny — ЗАПРЕЩЕНА"),
        ]),
    };

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["infobase"] = "Идентификатор",
        ["name"] = "Имя базы",
        ["descr"] = "Описание",
        ["dbms"] = "Тип СУБД",
        ["db-server"] = "Сервер БД",
        ["db-name"] = "Имя базы данных",
        ["db-user"] = "Пользователь БД",
        ["db-pwd"] = "Пароль БД",
        ["locale"] = "Локаль",
        ["security-level"] = "Защита соединений",
        ["sessions-deny"] = "Блокировка начала сеансов",
        ["scheduled-jobs-deny"] = "Блокировка регл. заданий",
        ["license-distribution"] = "Выдача лицензий сервером",
        ["permission-code"] = "Код разрешения (блокировка)",
        ["denied-message"] = "Сообщение при блокировке",
        ["denied-from"] = "Блокировка с",
        ["denied-to"] = "Блокировка по",
        ["denied-parameter"] = "Параметр блокировки",
        ["users-count"] = "Пользователей",
        ["connections-count"] = "Соединений",
        ["sessions-count"] = "Сеансов",
    };

    private static readonly DataTable.Column[] Columns =
    [
        new("", 1),
        new("Имя базы", 8),
        new("Описание", 10),
        new("СУБД", 6),
        new("Сервер БД", 8),
        new("База данных", 8),
    ];

    private readonly PlatformInstallation _platform;
    private readonly Action<ClusterConnection>? _persist;
    private ClusterConnection _connection;
    private RacClusterProvider _provider;
    private string _clusterId = "";
    private bool _credentialsChanged;

    private List<InfobaseInfo> _infobases = new();
    private int _selected;
    private int _scroll;
    private int? _sortColumn;
    private bool _sortDesc;
    private DataTable? _table;
    private readonly ScreenPainter _painter = new();

    private InfobasesScreen(PlatformInstallation platform, ClusterConnection connection, Action<ClusterConnection>? persist)
    {
        _platform = platform;
        _connection = connection;
        _persist = persist;
        _provider = new RacClusterProvider(connection, platform);
    }

    public static void Show(PlatformInstallation platform, ClusterConnection connection, Action<ClusterConnection>? persist) =>
        new InfobasesScreen(platform, connection, persist).Run();

    private sealed record PropertyRow(string Key, string Label, string Value, bool Editable);

    private void Run()
    {
        if (!LoadClusterId())
            return;
        if (!Reload())
            return;

        ScreenBuffer.EnableMouse();
        try
        {
            while (true)
            {
                var ordered = Ordered;
                PaintList(ordered);
                var input = Interactive.WaitInputOrResize(() => { _painter.Invalidate(); PaintList(Ordered); });

                if (input.Kind == InputKind.MouseClick)
                {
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
                        _selected = Math.Clamp(_selected + (input.Kind == InputKind.WheelUp ? -1 : 1), 0, ordered.Count - 1);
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
                        _selected = Math.Max(0, _selected - SessionsScreen.MaxRows());
                        break;
                    case ConsoleKey.PageDown when ordered.Count > 0:
                        _selected = Math.Min(ordered.Count - 1, _selected + SessionsScreen.MaxRows());
                        break;
                    case ConsoleKey.R:
                        if (!Reload())
                            return;
                        _painter.Invalidate();
                        break;
                    case ConsoleKey.Enter when ordered.Count > 0:
                        ScreenBuffer.ShowCursor();
                        PropertiesScreen(ordered[_selected]);
                        _painter.Invalidate();
                        if (!Reload())
                            return;
                        break;
                    case ConsoleKey.S when ordered.Count > 0:
                    {
                        var b = ordered[_selected];
                        ScreenBuffer.ShowCursor();
                        SessionsScreen.Show(_provider, _clusterId, _connection, b.Id, b.Name);
                        _painter.Invalidate();
                        break;
                    }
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

    private List<InfobaseInfo> Ordered
    {
        get
        {
            IOrderedEnumerable<InfobaseInfo> ordered = _sortColumn switch
            {
                1 => OrderBy(_infobases, b => b.Name),
                2 => OrderBy(_infobases, b => b.Descr),
                3 => OrderBy(_infobases, b => b.Dbms),
                4 => OrderBy(_infobases, b => b.DbServer),
                5 => OrderBy(_infobases, b => b.DbName),
                _ => OrderBy(_infobases, b => b.Name),
            };
            return ordered.ToList();
        }
    }

    private IOrderedEnumerable<InfobaseInfo> OrderBy<T>(IEnumerable<InfobaseInfo> query, Func<InfobaseInfo, T> key) =>
        _sortColumn is not null && _sortDesc ? query.OrderByDescending(key) : query.OrderBy(key);

    private bool LoadClusterId()
    {
        try
        {
            _clusterId = _provider.ListClustersAsync().GetAwaiter().GetResult()[0].Id;
            return true;
        }
        catch (RacException ex)
        {
            ShowError(ex);
            return false;
        }
    }

    private bool Reload()
    {
        try
        {
            _infobases = AnsiConsole.Status().Start("Загружаем базы…", ctx =>
                _provider.ListInfobasesAsync(_clusterId).GetAwaiter().GetResult().ToList());
            return true;
        }
        catch (RacException ex)
        {
            ShowError(ex);
            _infobases = new List<InfobaseInfo>();
            return false;
        }
    }

    private void PaintList(List<InfobaseInfo> ordered)
    {
        if (_selected >= ordered.Count)
            _selected = Math.Max(0, ordered.Count - 1);

        var maxRows = SessionsScreen.MaxRows();
        if (_selected < _scroll)
            _scroll = _selected;
        if (_selected >= _scroll + maxRows)
            _scroll = _selected - maxRows + 1;

        var title = DataTable.Bold(_connection.Name) + $" — баз: {DataTable.Green(ordered.Count.ToString())}";
        if (ordered.Count > maxRows)
            title += " " + DataTable.Dim($"(показаны {_scroll + 1}–{Math.Min(ordered.Count, _scroll + maxRows)})");

        var rows = new List<string[]>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var b = ordered[i];
            rows.Add(
            [
                i == _selected ? "▶" : " ",
                b.Name,
                b.Descr,
                b.Dbms,
                b.DbServer,
                b.DbName,
            ]);
        }

        if (rows.Count == 0)
            rows.Add([" ", "— нет баз —", "", "", "", ""]);

        var hint = DataTable.Dim(
            "↑↓ — выбор · колесо/клик — выбор строки · клик по заголовку — сортировка · Enter — свойства · S — сеансы · R — обновить · Esc — назад · " +
            $"{_selected + 1}/{ordered.Count}" + MouseDebug());

        _table = new DataTable(title, Columns, rows, hint, _selected, _scroll, maxRows, _sortColumn, _sortDesc);
        _painter.Paint(_table.Render(Console.WindowWidth));
    }

    // ---------- свойства базы ----------

    private void PropertiesScreen(InfobaseInfo infobase)
    {
        if (!ReloadInfo(infobase.Id, out var info))
            return;

        var selected = 0;
        var scroll = 0;
        DataTable? table = null;
        var painter = new ScreenPainter();

        var columns = new[]
        {
            new DataTable.Column("", 1),
            new DataTable.Column("Свойство", 10),
            new DataTable.Column("Значение", 12),
        };

        void PaintProps()
        {
            var rows = BuildRows(info);
            if (selected >= rows.Count)
                selected = Math.Max(0, rows.Count - 1);

            var maxRows = SessionsScreen.MaxRows();
            if (selected < scroll)
                scroll = selected;
            if (selected >= scroll + maxRows)
                scroll = selected - maxRows + 1;

            var title = DataTable.Bold(infobase.Name) + " — свойства (" + DataTable.Green("✎") + " — можно менять)";
            var dataRows = rows.Select(r => new[]
            {
                r.Editable ? "✎" : " ",
                r.Label,
                string.IsNullOrEmpty(r.Value) ? "—" : r.Value,
            }).ToList();

            var hint = DataTable.Dim("↑↓ — выбор · Enter — изменить (только ✎) · S — сеансы базы · Esc — назад");

            table = new DataTable(title, columns, dataRows, hint, selected, scroll, maxRows, null, false);
            painter.Paint(table.Render(Console.WindowWidth));
        }

        while (true)
        {
            var rows = BuildRows(info);
            PaintProps();
            var input = Interactive.WaitInputOrResize(() => { painter.Invalidate(); PaintProps(); });

            if (input.Kind == InputKind.MouseClick)
            {
                var row = table?.HitRow(input.MouseY) ?? -1;
                if (row >= 0)
                    selected = row;
                continue;
            }
            if (input.Kind == InputKind.WheelUp || input.Kind == InputKind.WheelDown)
            {
                if (rows.Count > 0)
                    selected = Math.Clamp(selected + (input.Kind == InputKind.WheelUp ? -1 : 1), 0, rows.Count - 1);
                continue;
            }
            if (input.Kind == InputKind.MouseIgnored)
                continue;

            switch (input.Key)
            {
                case ConsoleKey.UpArrow when rows.Count > 0:
                    selected = (selected - 1 + rows.Count) % rows.Count;
                    break;
                case ConsoleKey.DownArrow when rows.Count > 0:
                    selected = (selected + 1) % rows.Count;
                    break;
                case ConsoleKey.Enter when rows.Count > 0:
                {
                    ScreenBuffer.ShowCursor();
                    var row = rows[selected];
                    if (row.Editable && EditProperty(infobase.Id, info, row.Key))
                    {
                        if (!ReloadInfo(infobase.Id, out info))
                            return;
                    }
                    painter.Invalidate();
                    break;
                }
                case ConsoleKey.S:
                    ScreenBuffer.ShowCursor();
                    SessionsScreen.Show(_provider, _clusterId, _connection, infobase.Id, infobase.Name);
                    painter.Invalidate();
                    break;
                case ConsoleKey.Escape:
                case ConsoleKey.Backspace:
                case ConsoleKey.LeftArrow:
                    return;
            }
        }
    }

    private bool ReloadInfo(string infobaseId, out InfobaseInfo info)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                info = AnsiConsole.Status().Start("Загружаем свойства базы…", ctx =>
                    _provider.GetInfobaseAsync(_clusterId, infobaseId).GetAwaiter().GetResult());
                if (_credentialsChanged && _persist is not null)
                {
                    var saveConfirmed = false;
                    ScreenBuffer.WithPrompts(() =>
                        saveConfirmed = AnsiConsole.Confirm("Сохранить учётные данные администратора ИБ в настройках кластера?", true));
                    if (saveConfirmed)
                        _persist(_connection);
                }
                _credentialsChanged = false;
                return true;
            }
            catch (RacException ex) when (IsCredentialsError(ex) && attempt < 3)
            {
                AnsiConsole.MarkupLine("[yellow]Для свойств базы нужны права администратора информационной базы.[/]");
                UpdateCredentials();
            }
            catch (RacException ex)
            {
                ShowError(ex);
                info = new InfobaseInfo();
                return false;
            }
        }
    }

    private static bool IsCredentialsError(RacException ex) =>
        ex.Message.Contains("Недостаточно прав", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("Аутентификац", StringComparison.OrdinalIgnoreCase);

    private void UpdateCredentials()
    {
        ScreenBuffer.WithPrompts(() =>
        {
            var user = AnsiConsole.Prompt(new TextPrompt<string>("Администратор информационной базы:")
                .AllowEmpty()
                .DefaultValue(_connection.InfobaseUser ?? ""));
            var pwd = AnsiConsole.Prompt(new TextPrompt<string>("Пароль администратора ИБ:")
                .PromptStyle("red")
                .AllowEmpty()
                .DefaultValue(_connection.InfobasePassword ?? ""));

            _connection = _connection with
            {
                InfobaseUser = string.IsNullOrWhiteSpace(user) ? null : user.Trim(),
                InfobasePassword = string.IsNullOrEmpty(pwd) ? null : pwd,
            };
        });
        _credentialsChanged = true;

        _provider.Dispose();
        _provider = new RacClusterProvider(_connection, _platform);
    }

    private static List<PropertyRow> BuildRows(InfobaseInfo info)
    {
        var rows = new List<PropertyRow>();
        var used = new HashSet<string>();

        foreach (var (key, _) in Labels)
        {
            if (!info.Raw.TryGetValue(key, out var value))
                continue;
            rows.Add(new PropertyRow(key, Label(key), value, IsEditable(key)));
            used.Add(key);
        }

        foreach (var (key, value) in info.Raw)
        {
            if (!used.Add(key))
                continue;
            rows.Add(new PropertyRow(key, key, value, false));
        }

        return rows;
    }

    private static bool IsEditable(string key) =>
        StringProps.Any(p => p.Key == key) || ChoiceProps.Any(p => p.Key == key);

    private static string Label(string key) =>
        Labels.TryGetValue(key, out var label) ? label : key;

    private bool EditProperty(string infobaseId, InfobaseInfo info, string key)
    {
        var current = info.Raw.GetValueOrDefault(key, "");
        var label = Label(key);

        string? newValue = null;
        var proceed = false;
        var saved = false;

        ScreenBuffer.WithPrompts(() =>
        {
            var choiceProp = ChoiceProps.FirstOrDefault(p => p.Key == key);
            if (choiceProp.Key == key && choiceProp.Label is not null)
            {
                var choice = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title($"{Markup.Escape(label)} (сейчас: {Markup.Escape(current)})")
                        .AddChoices(choiceProp.Options.Select(o => o.Label).Concat(["← Отмена"])));
                if (choice == "← Отмена")
                    return;
                newValue = choiceProp.Options.First(o => o.Label == choice).Value;
            }
            else
            {
                newValue = AnsiConsole.Prompt(new TextPrompt<string>($"{Markup.Escape(label)}:")
                    .AllowEmpty()
                    .DefaultValue(current));
            }

            if (newValue == current)
                return;

            if (!AnsiConsole.Confirm($"Изменить «{Markup.Escape(label)}» на «{Markup.Escape(newValue)}»?", false))
                return;
            proceed = true;
        });

        if (!proceed)
            return false;

        try
        {
            AnsiConsole.Status().Start("Сохраняем…", ctx =>
                _provider.UpdateInfobaseAsync(_clusterId, infobaseId,
                    new Dictionary<string, string> { [key] = newValue! }).GetAwaiter().GetResult());
            AnsiConsole.MarkupLine($"[green]Сохранено: {Markup.Escape(label)} = {Markup.Escape(newValue)}.[/]");
            WaitEnter();
            saved = true;
        }
        catch (RacException ex)
        {
            ShowError(ex);
        }
        return saved;
    }
}
