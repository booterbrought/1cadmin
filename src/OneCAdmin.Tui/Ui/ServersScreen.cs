using OneCAdmin.Core.Models;

namespace OneCAdmin.Tui.Ui;

/// <summary>Рабочие серверы кластера: список и редактирование параметров.</summary>
internal sealed class ServersScreen : ListScreen<EntityInfo>
{
    private static readonly DataTable.Column[] ServerColumns =
    [
        new("", 1),
        new("Имя сервера", 10, Flex: true),
        new("Агент", 12),
        new("Порты", 10),
        new("Роль", 10),
        new("Лимит баз", 9),
        new("Лимит соединений", 9),
        new("Предел памяти", 9),
    ];

    private readonly ClusterContext _ctx;

    public ServersScreen(ClusterContext ctx) => _ctx = ctx;

    protected override DataTable.Column[] Columns => ServerColumns;
    protected override string Hint => "[Enter] — свойства сервера · [R] — обновить · [Esc] — назад";
    protected override string EmptyText => "— нет рабочих серверов —";
    protected override string LoadingText => "Загрузка серверов…";
    protected override string ItemKey(EntityInfo item) => item.Id;

    protected override string ScreenName => "Рабочие серверы";

    protected override string MakeTitle(int count) =>
        Theme.Header(_ctx.ClusterName) + Theme.Faint($"  › Рабочие серверы  — {count}");

    protected override List<EntityInfo> LoadItems() =>
        _ctx.Provider.ListServersAsync(_ctx.ClusterId).GetAwaiter().GetResult()
            .OrderBy(s => s.Get("using") == "main" ? 0 : 1).ThenBy(s => s.Get("agent-host")).ToList();

    protected override string[] ToRow(EntityInfo s, bool selected) =>
    [
        selected ? "❯" : " ",
        s.Name,
        $"{s.Get("agent-host")}:{s.Get("agent-port")}",
        s.Get("port-range"),
        s.Get("using") == "main" ? "центральный" : "обычный",
        s.Get("infobases-limit"),
        s.Get("connections-limit"),
        UiText.KbToSize(s.Get("memory-limit")),
    ];

    protected override object? SortKey(EntityInfo s, int column) => column switch
    {
        1 => s.Name,
        2 => s.Get("agent-host"),
        3 => s.Get("port-range"),
        4 => s.Get("using"),
        5 => long.TryParse(s.Get("infobases-limit"), out var v) ? v : 0,
        6 => long.TryParse(s.Get("connections-limit"), out var v) ? v : 0,
        7 => long.TryParse(s.Get("memory-limit"), out var v) ? v : 0,
        _ => s.Get("name"),
    };

    protected override void OnEnter(EntityInfo server)
    {
        new PropertiesScreen($"Сервер {server.Name}", Specs.Server,
            () => _ctx.Provider.GetServerInfoAsync(_ctx.ClusterId, server.Id).GetAwaiter().GetResult().Raw,
            changes => _ctx.Provider.UpdateServerAsync(_ctx.ClusterId, server.Id, changes).GetAwaiter().GetResult())
            .Run();
        Painter.Invalidate();
        Reload(quiet: true);
    }
}
