using OneCAdmin.Core.Models;
using OneCAdmin.Core.Rac;

namespace OneCAdmin.Tui.Ui;

/// <summary>Соединения рабочих процессов: список с автообновлением, разрыв соединения.</summary>
internal sealed class ConnectionsScreen : ListScreen<ConnectionInfo>
{
    private static readonly DataTable.Column[] ConnectionColumns =
    [
        new("", 1),
        new("Сеанс", 6),
        new("База", 8),
        new("Приложение", 10, Flex: true),
        new("Хост", 6),
        new("Подключено", 11),
        new("Процесс", 12),
        new("Блок.", 5),
    ];

    private readonly ClusterContext _ctx;
    private Dictionary<string, string> _processNames = new();

    public ConnectionsScreen(ClusterContext ctx) => _ctx = ctx;

    protected override DataTable.Column[] Columns => ConnectionColumns;
    protected override string Hint => "[↑↓] — выбор · [Enter] — разорвать соединение · [R] — обновить · [Esc] — назад";
    protected override string EmptyText => "— нет соединений —";
    protected override string LoadingText => "Загрузка соединений…";
    protected override string ItemKey(ConnectionInfo item) => item.Id;

    protected override string ScreenName => "Соединения";

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint($"  › Соединения  — {count}");

    protected override List<ConnectionInfo> LoadItems()
    {
        var connections = _ctx.Provider.ListConnectionsAsync(_ctx.ClusterId).GetAwaiter().GetResult();
        _ctx.RefreshInfobaseNames();
        try
        {
            _processNames = _ctx.Provider.ListProcessesAsync(_ctx.ClusterId).GetAwaiter().GetResult()
                .ToDictionary(p => p.Id, p => $"{p.Host}:{p.Port}");
        }
        catch (RacException)
        {
            _processNames = new Dictionary<string, string>();
        }
        // служебные соединения агента (база 000…, conn-id 0) показываем в конце
        return connections
            .OrderBy(c => UiText.ShortGuid(c.InfobaseId) == "—" ? 1 : 0)
            .ThenBy(c => c.Host).ThenBy(c => c.ConnId.PadLeft(6, '0'))
            .ToList();
    }

    protected override string[] ToRow(ConnectionInfo c, bool selected) =>
    [
        selected ? "❯" : " ",
        c.SessionNumber == "0" ? "—" : c.SessionNumber,
        _ctx.InfobaseName(c.InfobaseId),
        c.Application,
        c.Host,
        UiText.FormatTime(c.ConnectedAt),
        _processNames.GetValueOrDefault(c.ProcessId, UiText.ShortGuid(c.ProcessId)),
        Math.Max(c.BlockedByLs, c.BlockedByDbms) > 0 ? "да" : "-",
    ];

    protected override object? SortKey(ConnectionInfo c, int column) => column switch
    {
        1 => long.TryParse(c.SessionNumber, out var n) ? n : 0,
        2 => _ctx.InfobaseName(c.InfobaseId),
        3 => c.Application,
        4 => c.Host,
        5 => c.ConnectedAt,
        6 => _processNames.GetValueOrDefault(c.ProcessId, ""),
        7 => Math.Max(c.BlockedByLs, c.BlockedByDbms),
        _ => c.Host,
    };

    protected override void OnEnter(ConnectionInfo connection)
    {
        var what = connection.SessionNumber == "0"
            ? $"Служебное соединение {connection.Application} ({connection.Host})"
            : $"Соединение сеанса {connection.SessionNumber}: {connection.Application} · {connection.Host}";
        var confirm = new ConfirmDialog("Разорвать соединение?",
            $"{what}\nБаза: {_ctx.InfobaseName(connection.InfobaseId)}",
            DialogKind.Danger, "Разорвать", "Отмена");
        Show(confirm);
        if (!confirm.Result)
            return;

        try
        {
            _ctx.Provider.DisconnectAsync(_ctx.ClusterId, connection.ProcessId, connection.Id).GetAwaiter().GetResult();
            Status("✓ соединение разорвано", 4000);
            Reload(quiet: true);
        }
        catch (RacException ex)
        {
            ShowError(ex);
        }
    }
}
