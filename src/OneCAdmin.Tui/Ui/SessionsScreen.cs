using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>Сеансы кластера: список с автообновлением, снятие сеанса, фильтр по одной базе.</summary>
internal class SessionsScreen : ListScreen<SessionInfo>
{
    private static readonly DataTable.Column[] SessionColumns =
    [
        new("", 1),
        new("Пользователь", 10, Flex: true),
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

    private readonly ClusterContext _ctx;
    private readonly string? _infobaseId;
    private readonly string? _infobaseName;

    public SessionsScreen(ClusterContext ctx, string? infobaseId = null, string? infobaseName = null)
    {
        _ctx = ctx;
        _infobaseId = infobaseId;
        _infobaseName = infobaseName;
    }

    protected override DataTable.Column[] Columns => SessionColumns;
    protected override string Hint => "[↑↓] — выбор · [Enter] — подробности · [D] — снять сеанс · [R] — обновить · [Esc] — назад";
    protected override string EmptyText => "— нет сеансов —";
    protected override string LoadingText => "Загрузка сеансов…";
    protected override string ItemKey(SessionInfo item) => item.Id;

    protected override string ScreenName => "Сеансы";

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint(" › Сеансы") +
        (_infobaseName is null ? "" : " " + Theme.Fg(Theme.Accent, _infobaseName)) +
        Theme.Faint($"  — {count}");

    protected override List<SessionInfo> LoadItems()
    {
        var sessions = _ctx.Provider.ListSessionsAsync(_ctx.ClusterId).GetAwaiter().GetResult();
        _ctx.RefreshInfobaseNames();
        IEnumerable<SessionInfo> query = sessions;
        if (_infobaseId is not null)
            query = query.Where(s => s.InfobaseId == _infobaseId);
        return query.OrderBy(s => s.UserName).ThenBy(s => s.SessionNumber).ToList();
    }

    protected override string[] ToRow(SessionInfo s, bool selected)
    {
        var blocked = (s.BlockedByDbms, s.BlockedByLs) switch
        {
            ( > 0, _) => "СУБД",
            (_, > 0) => "LS",
            _ => "-",
        };
        return
        [
            selected ? "❯" : " ",
            string.IsNullOrEmpty(s.UserName) ? "(без имени)" : s.UserName,
            _ctx.InfobaseName(s.InfobaseId),
            UiText.SessionTypeLabel(s.SessionType),
            s.Host,
            UiText.FormatTime(s.StartedAt),
            UiText.FormatTime(s.LastActiveAt),
            s.Hibernate ? "да" : "-",
            blocked,
            (s.MemoryTotal / 1024.0 / 1024.0).ToString("F0"),
            UiText.FormatDurationMs(s.DurationCurrentDbms),
        ];
    }

    protected override object? SortKey(SessionInfo s, int column) => column switch
    {
        1 => s.UserName,
        2 => _ctx.InfobaseName(s.InfobaseId),
        3 => UiText.SessionTypeLabel(s.SessionType),
        4 => s.Host,
        5 => s.StartedAt,
        6 => s.LastActiveAt,
        7 => s.Hibernate,
        8 => Math.Max(s.BlockedByDbms, s.BlockedByLs),
        9 => s.MemoryTotal,
        10 => s.DurationCurrentDbms,
        _ => s.UserName,
    };

    protected override void OnEnter(SessionInfo session) =>
        Show(new PropertiesDialog($"Сеанс {session.SessionNumber}: {UserName(session)}", Details(session)));

    protected override void OnKey(InputEvent input, SessionInfo? current)
    {
        if (input.Key == ConsoleKey.D && current is not null)
            Kill(current);
    }

    private static string UserName(SessionInfo session) =>
        string.IsNullOrEmpty(session.UserName) ? "(без имени)" : session.UserName;

    /// <summary>Все свойства сеанса, сгруппованные по смыслу; пустые не показываются.
    /// internal — используется тестами превью.</summary>
    internal List<PropertiesDialog.Row> Details(SessionInfo s)
    {
        var rows = new List<PropertiesDialog.Row> { PropertiesDialog.Row.Section("Сеанс") };
        Add(rows, "Номер", s.SessionNumber);
        Add(rows, "Идентификатор", s.Id);
        Add(rows, "Пользователь", UserName(s));
        Add(rows, "База", _ctx.InfobaseName(s.InfobaseId));
        Add(rows, "Тип", UiText.SessionTypeLabel(s.SessionType));
        Add(rows, "Хост", s.Host);
        Add(rows, "Начат", UiText.FormatTime(s.StartedAt));
        Add(rows, "Последняя активность", UiText.FormatTime(s.LastActiveAt));
        if (s.Hibernate)
            Add(rows, "Спящий режим", "да");

        rows.Add(PropertiesDialog.Row.Section("Нагрузка и память"));
        Add(rows, "Память", s.MemoryTotal > 0 ? UiText.FormatBytes(s.MemoryTotal) : "");
        Add(rows, "Передано из СУБД", s.DbmsBytesAll > 0 ? UiText.FormatBytes(s.DbmsBytesAll) : "");
        Add(rows, "Время захвата СУБД (всего)", s.DurationAllDbms > 0 ? UiText.FormatDurationMs(s.DurationAllDbms) : "");
        Add(rows, "Время захвата СУБД (вызов)", s.DurationCurrentDbms > 0 ? UiText.FormatDurationMs(s.DurationCurrentDbms) : "");
        if (s.BlockedByDbms > 0)
            Add(rows, "Ожидание СУБД", UiText.FormatDurationMs(s.BlockedByDbms));
        if (s.BlockedByLs > 0)
            Add(rows, "Ожидание менеджера (LS)", UiText.FormatDurationMs(s.BlockedByLs));

        UiText.AppendExtraFields(rows, s.Raw,
            new HashSet<string>(StringComparer.Ordinal)
            {
                "session", "session-id", "infobase", "user-name", "host", "app-id", "session-type",
                "started-at", "last-active-at", "hibernate", "memory-total", "dbms-bytes-all",
                "duration-all-dbms", "duration-current-dbms", "blocked-by-dbms", "blocked-by-ls",
            });
        return rows;
    }

    private static void Add(List<PropertiesDialog.Row> rows, string label, string value)
    {
        if (!string.IsNullOrEmpty(value))
            rows.Add(PropertiesDialog.Row.Field(label, value));
    }

    private void Kill(SessionInfo session)
    {
        var user = UserName(session);
        var confirm = new ConfirmDialog("Снять сеанс?",
            $"Сеанс {session.SessionNumber}: {user}\n{_ctx.InfobaseName(session.InfobaseId)} · {session.AppId} · {session.Host} · начат {UiText.FormatTime(session.StartedAt)}",
            DialogKind.Danger, "Снять", "Отмена");
        Show(confirm);
        if (!confirm.Result)
            return;

        try
        {
            _ctx.Provider.TerminateSessionAsync(_ctx.ClusterId, session.Id).GetAwaiter().GetResult();
            Status($"✓ сеанс {session.SessionNumber} снят", 4000);
            Reload(quiet: true);
        }
        catch (RacException ex)
        {
            ShowError(ex);
        }
    }
}
