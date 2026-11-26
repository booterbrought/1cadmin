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

    protected override int AutoRefreshMs => 5000;
    protected override DataTable.Column[] Columns => SessionColumns;
    protected override string Hint => "↑↓ — выбор · Enter — снять сеанс · R — обновить · Esc — назад";
    protected override string EmptyText => "— нет сеансов —";
    protected override string LoadingText => "Загрузка сеансов…";
    protected override string ItemKey(SessionInfo item) => item.Id;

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

    protected override void OnEnter(SessionInfo session)
    {
        var user = string.IsNullOrEmpty(session.UserName) ? "(без имени)" : session.UserName;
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
